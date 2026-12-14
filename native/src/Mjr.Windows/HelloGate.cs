using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Mjr.Core;
using Windows.Security.Credentials.UI;

namespace Mjr.Windows;

/// <summary>
/// Gerbang buka PasswordsWindow (port BiometricAuth iOS → Windows).
/// Windows Hello ASLI sejak v0.8.12: TFM net8.0-windows10.0.19041.0
/// memberi proyeksi WinRT; UserConsentVerifier dipanggil lewat
/// interop IInitializeWithWindow (proses desktop non-packaged butuh
/// HWND pemilik). Syarat jujur: PIN/biometrik Windows harus sudah
/// terdaftar di Settings Windows; bila Hello tidak tersedia atau
/// ditolak, fallback PIN aplikasi (PBKDF2-SHA256 210k).
/// </summary>
public static class HelloGate
{
    public enum HelloResult { Verified, Cancelled, Unavailable }

    [ComImport]
    [Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1")]
    [InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
    private interface IUserConsentVerifierInterop
    {
        [PreserveSig]
        int RequestVerificationForWindowAsync(
            IntPtr appWindow,
            [MarshalAs(UnmanagedType.HString)] string message,
            [In] ref Guid riid,
            out IntPtr asyncOperation);
    }

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll",
        PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int RoGetActivationFactory(
        IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll",
        PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(
        string sourceString, int length, out IntPtr hstring);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll",
        PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    /// <summary>Windows Hello asli. Unavailable bila perangkat/PIN
    /// Windows tidak terdaftar atau API gagal — pemanggil lanjut PIN.</summary>
    public static async Task<HelloResult> TryWindowsHelloAsync(
        Window owner, string reason)
    {
        try
        {
            var availability = await UserConsentVerifier
                .CheckAvailabilityAsync();
            if (availability != UserConsentVerifierAvailability.Available)
                return HelloResult.Unavailable;
            var hwnd = new WindowInteropHelper(owner).Handle;
            const string className =
                "Windows.Security.Credentials.UI.UserConsentVerifier";
            if (WindowsCreateString(className, className.Length,
                    out var hstr) != 0)
                return HelloResult.Unavailable;
            try
            {
                var iidInterop = typeof(IUserConsentVerifierInterop).GUID;
                if (RoGetActivationFactory(hstr, ref iidInterop,
                        out var factoryPtr) != 0)
                    return HelloResult.Unavailable;
                var interop = (IUserConsentVerifierInterop)
                    Marshal.GetObjectForIUnknown(factoryPtr);
                Marshal.Release(factoryPtr);
                var iidOp = new Guid(
                    "DF2F9F94-4198-5839-BA4A-34B9E5D7C40E");
                var hr = interop.RequestVerificationForWindowAsync(
                    hwnd, reason, ref iidOp, out var opPtr);
                if (hr != 0 || opPtr == IntPtr.Zero)
                    return HelloResult.Unavailable;
                var op = WinRT.MarshalInterface<
                    global::Windows.Foundation.IAsyncOperation<
                        UserConsentVerificationResult>>.FromAbi(opPtr);
                Marshal.Release(opPtr);
                var result = await op;
                return result == UserConsentVerificationResult.Verified
                    ? HelloResult.Verified
                    : HelloResult.Cancelled;
            }
            finally
            {
                WindowsDeleteString(hstr);
            }
        }
        catch
        {
            return HelloResult.Unavailable;
        }
    }

    // --- PIN aplikasi (fallback bila Hello tidak tersedia) ---
    public static bool HasPin(MjrSettings s) =>
        !string.IsNullOrEmpty(s.PasswordsPinHash);

    public static void SetPin(MjrSettings s, string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            pin, salt, 210_000, HashAlgorithmName.SHA256, 32);
        s.PasswordsPinSalt = Convert.ToBase64String(salt);
        s.PasswordsPinHash = Convert.ToBase64String(hash);
        s.Save();
    }

    public static bool VerifyPin(MjrSettings s, string pin)
    {
        if (!HasPin(s)) return false;
        try
        {
            var salt = Convert.FromBase64String(s.PasswordsPinSalt ?? "");
            var expected = Convert.FromBase64String(s.PasswordsPinHash!);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                pin, salt, 210_000, HashAlgorithmName.SHA256, 32);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Minta izin buka kata sandi: Hello bila tersedia,
    /// lalu PIN bila terpasang, lalu tawarkan pasang PIN.
    /// Mengembalikan true bila boleh membuka PasswordsWindow.</summary>
    public static async Task<bool> RequestUnlockAsync(Window owner)
    {
        var hello = await TryWindowsHelloAsync(owner,
            "Buka kata sandi tersimpan MJR Browser");
        if (hello == HelloResult.Verified) return true;
        if (hello == HelloResult.Cancelled) return false;

        var settings = MjrSettings.Load();
        if (!HasPin(settings))
        {
            var choice = MessageBox.Show(owner,
                "Kata sandi belum dikunci PIN. Pasang PIN sekarang?\n\n"
                + "(Windows Hello tidak tersedia — daftarkan PIN/biometrik di Settings Windows untuk memakai Hello.)",
                "Kunci Kata Sandi",
                MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (choice == MessageBoxResult.Cancel) return false;
            if (choice == MessageBoxResult.No) return true;
            var newPin = PromptPin(owner, "Buat PIN baru (min. 4 digit):");
            if (newPin == null || newPin.Length < 4) return false;
            var confirm = PromptPin(owner, "Ulangi PIN:");
            if (confirm != newPin)
            {
                MessageBox.Show(owner, "PIN tidak sama.",
                    "Kunci Kata Sandi", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }
            SetPin(settings, newPin);
            return true;
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var pin = PromptPin(owner, "Masukkan PIN kata sandi:");
            if (pin == null) return false;
            if (VerifyPin(settings, pin)) return true;
        }
        MessageBox.Show(owner, "PIN salah 3 kali.",
            "Kunci Kata Sandi", MessageBoxButton.OK,
            MessageBoxImage.Warning);
        return false;
    }

    private static string? PromptPin(Window owner, string label)
    {
        var win = new Window
        {
            Title = "Kunci Kata Sandi",
            Width = 340,
            Height = 190,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Margin = new Thickness(0, 0, 0, 8),
        });
        var box = new PasswordBox { MaxLength = 32 };
        panel.Children.Add(box);
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var ok = new Button
        {
            Content = "OK",
            Padding = new Thickness(18, 4, 18, 4),
            IsDefault = true,
        };
        var cancel = new Button
        {
            Content = "Batal",
            Padding = new Thickness(14, 4, 14, 4),
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
        };
        ok.Click += (_, _) => { win.DialogResult = true; win.Close(); };
        row.Children.Add(ok);
        row.Children.Add(cancel);
        panel.Children.Add(row);
        win.Content = panel;
        box.Focus();
        return win.ShowDialog() == true ? box.Password : null;
    }
}
