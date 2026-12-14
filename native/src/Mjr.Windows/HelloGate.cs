using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Gerbang buka PasswordsWindow (port BiometricAuth iOS → Windows).
///
/// BATAS JUJUR Windows Hello: UserConsentVerifier adalah API WinRT
/// (Windows.Security.Credentials.UI). Proyek ini TFM-nya
/// net8.0-windows polos (Mjr.Windows.csproj baris 5) — proyeksi
/// WinRT TIDAK tersedia di TFM itu. Hello asli butuh salah satu:
///   1. TFM diganti net8.0-windows10.0.19041.0 (keputusan Muse
///      utama; CefSharp/WPF tetap jalan, tapi target OS minimum
///      naik dan publish/CI harus diverifikasi ulang), atau
///   2. paket Microsoft.Windows.CsWinRT + proyeksi manual.
/// Selama itu belum dilakukan, yang jalan adalah PIN aplikasi
/// (PBKDF2-SHA256, salt acak, disimpan di MjrSettings) — BUKAN
/// Windows Hello, dan UI tidak boleh mengklaim Hello.
/// TryWindowsHelloAsync di bawah adalah titik sambungnya: hari ini
/// selalu mengembalikan Unavailable dengan alasan, tidak pura-pura.
/// </summary>
public static class HelloGate
{
    public enum HelloResult { Verified, Cancelled, Unavailable }

    /// <summary>Titik sambung Windows Hello asli. Belum aktif:
    /// butuh TFM windows10.0.19041.0 atau CsWinRT (lihat ringkasan
    /// kelas). Mengembalikan Unavailable secara jujur.</summary>
    public static Task<HelloResult> TryWindowsHelloAsync(string reason)
    {
        // Implementasi sesudah TFM naik (referensi untuk Muse utama):
        //   var availability = await UserConsentVerifier
        //       .CheckAvailabilityAsync();
        //   if (availability != UserConsentVerifierAvailability.Available)
        //       return HelloResult.Unavailable;
        //   var result = await UserConsentVerifier
        //       .RequestVerificationAsync(reason);
        //   return result == UserConsentVerificationResult.Verified
        //       ? HelloResult.Verified : HelloResult.Cancelled;
        // Catatan: dari proses desktop non-packaged, dialog Hello
        // butuh HWND pemilik via IInitializeWithWindow interop
        // (UserConsentVerifierInterop.RequestVerificationForWindowAsync).
        _ = reason;
        return Task.FromResult(HelloResult.Unavailable);
    }

    // --- PIN aplikasi (yang benar-benar jalan hari ini) ---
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

    /// <summary>Minta izin buka kata sandi: Hello bila tersedia
    /// (belum), lalu PIN bila terpasang, lalu tawarkan pasang PIN.
    /// Mengembalikan true bila boleh membuka PasswordsWindow.</summary>
    public static async Task<bool> RequestUnlockAsync(Window owner)
    {
        var hello = await TryWindowsHelloAsync(
            "Buka kata sandi tersimpan MJR Browser");
        if (hello == HelloResult.Verified) return true;
        if (hello == HelloResult.Cancelled) return false;

        var settings = MjrSettings.Load();
        if (!HasPin(settings))
        {
            var choice = MessageBox.Show(owner,
                "Kata sandi belum dikunci PIN. Pasang PIN sekarang?\n\n"
                + "(Windows Hello belum aktif di build ini.)",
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
