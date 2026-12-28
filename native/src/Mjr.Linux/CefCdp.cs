using Xilium.CefGlue;
using System.Runtime.InteropServices;

namespace Mjr.Linux;

/// <summary>Submit CDP on CEF's UI thread and wait for the corresponding response.</summary>
internal static class CefCdp
{
    private sealed class UiTask(System.Action action) : CefTask
    {
        protected override void Execute() => action();
    }
    private sealed class Observer : CefDevToolsMessageObserver
    {
        internal int Id;
        internal CefRegistration? Registration;
        internal readonly TaskCompletionSource<string> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override bool OnDevToolsMessage(CefBrowser browser, IntPtr message, int messageSize) => false;
        protected override void OnDevToolsMethodResult(CefBrowser browser, int messageId, bool success, IntPtr result, int resultSize)
        {
            if (messageId != Id) return;
            var text = resultSize == 0 ? "{}" : Marshal.PtrToStringUTF8(result, resultSize) ?? "{}";
            if (success) Completion.TrySetResult(text);
            else Completion.TrySetException(new InvalidOperationException("CEF: " + text));
        }
        protected override void OnDevToolsEvent(CefBrowser browser, string method, IntPtr parameters, int parametersSize) { }
        protected override void OnDevToolsAgentAttached(CefBrowser browser) { }
        protected override void OnDevToolsAgentDetached(CefBrowser browser) =>
            Completion.TrySetException(new InvalidOperationException("DevTools detached."));
    }
    public static async Task<string> CallAsync(CefBrowser browser, string method, System.Action<CefDictionaryValue> configure)
    {
        var observer = new Observer();
        if (!CefRuntime.PostTask(CefThreadId.UI, new UiTask(() =>
        {
            try
            {
                var host = browser.GetHost();
                observer.Registration = host.AddDevToolsMessageObserver(observer);
                using var parameters = CefDictionaryValue.Create();
                configure(parameters);
                observer.Id = host.ExecuteDevToolsMethod(0, method, parameters);
                if (observer.Id == 0) throw new InvalidOperationException("CEF rejected CDP command.");
            }
            catch (Exception e) { observer.Completion.TrySetException(e); }
        }))) throw new InvalidOperationException("CEF UI unavailable.");
        try { return await observer.Completion.Task.WaitAsync(TimeSpan.FromSeconds(15)); }
        finally
        {
            CefRuntime.PostTask(CefThreadId.UI, new UiTask(() =>
            {
                observer.Registration?.Dispose();
                observer.Registration = null;
                // Observer can be collected only after registration is released.
            }));
        }
    }
}
