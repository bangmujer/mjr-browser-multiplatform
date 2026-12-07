using CefSharp;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// IKeyboardHandler CefSharp (v0.8.2, parity iOS Cmd+ → Ctrl+).
/// OnKeyDown WPF tidak menerima tombol saat fokus di halaman web
/// (CEF makan input keyboard sendiri), jadi pintasan harus ditangkap
/// di sini — satu handler per tab, dipasang di NewTab.
/// Hanya KeyDown (bukan RawKeyDown) supaya satu tekan = satu aksi.
/// </summary>
public sealed class MjrKeyboardHandler : IKeyboardHandler
{
    private readonly MainWindow _window;

    public MjrKeyboardHandler(MainWindow window) => _window = window;

    public bool OnKeyEvent(IWebBrowser chromiumWebBrowser, IBrowser browser, KeyType type,
        int windowsKeyCode, int nativeKeyCode, CefEventFlags modifiers, bool isSystemKey)
    {
        if (type != KeyType.KeyDown) return false;
        var key = KeyboardShortcuts.NormalizeWindowsKeyCode(windowsKeyCode);
        if (key == null) return false;
        var match = KeyboardShortcuts.Resolve(
            (modifiers & CefEventFlags.ControlDown) != 0,
            (modifiers & CefEventFlags.ShiftDown) != 0,
            (modifiers & CefEventFlags.AltDown) != 0,
            key);
        if (match == null) return false;
        return _window.HandleShortcut(match.Value);
    }

    public bool OnPreKeyEvent(IWebBrowser chromiumWebBrowser, IBrowser browser, KeyType type,
        int windowsKeyCode, int nativeKeyCode, CefEventFlags modifiers, bool isSystemKey,
        ref bool isKeyboardShortcut)
    {
        isKeyboardShortcut = false;
        return false;
    }
}
