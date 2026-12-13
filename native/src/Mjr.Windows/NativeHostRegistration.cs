using System.IO;
using Microsoft.Win32;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Registrasi host native messaging di Windows (bagian 3f, file BARU):
/// menulis manifest JSON (lewat Mjr.Core) + entri registry HKCU untuk
/// Chrome dan Firefox. Idempotent: registrasi ulang menulis nilai yang
/// sama. Batal-pendaftaran hanya membersihkan apa yang ditulisnya:
/// subkey registry <c>com.mjrbrowser.host</c> milik MJR + file manifest
/// MJR; kunci registry milik aplikasi lain tidak disentuh (parent key
/// NativeMessagingHosts tidak pernah dihapus).
/// Status dibaca dari kondisi nyata (nilai registry + file manifest +
/// keberadaan exe host), bukan hardcode. Tidak ada jaringan.
/// </summary>
public static class NativeHostRegistration
{
    private const string ChromeParentPath = @"SOFTWARE\Google\Chrome\NativeMessagingHosts";
    private const string FirefoxParentPath = @"SOFTWARE\Mozilla\NativeMessagingHosts";

    /// <summary>Status registrasi per browser, dibaca dari registry + file manifest + exe host yang nyata.</summary>
    public sealed record RegistrationStatus(
        bool ChromeRegistered, bool FirefoxRegistered,
        string? ChromeManifestPath, string? FirefoxManifestPath,
        string? HostExePath, string Detail);

    public static RegistrationStatus GetStatus()
    {
        var settings = MjrSettings.Load();
        var exePath = ExtensionHostRegistration.ResolveHostExePath(settings);
        var chromeValue = ReadRegistryValue(ChromeParentPath, ExtensionHostRegistration.HostName);
        var firefoxValue = ReadRegistryValue(FirefoxParentPath, ExtensionHostRegistration.HostName);
        var chromeManifest = ExtensionHostRegistration.ChromeManifestPath;
        var firefoxManifest = ExtensionHostRegistration.FirefoxManifestPath;
        var chromeOk = chromeValue != null
            && string.Equals(chromeValue, chromeManifest, StringComparison.OrdinalIgnoreCase)
            && File.Exists(chromeManifest);
        var firefoxOk = firefoxValue != null
            && string.Equals(firefoxValue, firefoxManifest, StringComparison.OrdinalIgnoreCase)
            && File.Exists(firefoxManifest);
        var detail = "Host: " + (exePath ?? "Mjr.NativeHost.exe tidak ditemukan")
            + " · Chrome: " + (chromeOk ? "terdaftar" : "belum terdaftar")
            + " · Firefox: " + (firefoxOk ? "terdaftar" : "belum terdaftar") + ".";
        return new(chromeOk, firefoxOk, chromeManifest, firefoxManifest, exePath, detail);
    }

    /// <summary>Terdaftar = Chrome terdaftar (jalur utama penawaran satu-kali). Firefox dibaca terpisah di <see cref="GetStatus"/>.</summary>
    public static bool IsRegistered() => GetStatus().ChromeRegistered;

    /// <summary>
    /// Daftarkan host (idempotent). Menulis manifest dulu, lalu registry;
    /// bila exe host tidak ditemukan, registry tidak ditulis dan hasilnya
    /// gagal jujur. Mengembalikan pesan status untuk ditampilkan.
    /// </summary>
    public static (bool Ok, string Message) Register()
    {
        if (!OperatingSystem.IsWindows())
            return (false, "Registrasi host hanya didukung di Windows.");
        var settings = MjrSettings.Load();
        var written = ExtensionHostRegistration.WriteManifestFiles(settings);
        if (!written.Ok)
            return (false, written.Error ?? "Gagal menulis manifest.");
        try
        {
            WriteRegistryValue(ChromeParentPath, ExtensionHostRegistration.HostName, written.ChromePath!);
            WriteRegistryValue(FirefoxParentPath, ExtensionHostRegistration.HostName, written.FirefoxPath!);
        }
        catch (Exception ex)
        {
            return (false, "Manifest tertulis, registry gagal: " + ex.Message);
        }
        var status = GetStatus();
        if (!status.ChromeRegistered || !status.FirefoxRegistered)
            return (false, "Registrasi belum lengkap — periksa lagi status di jendela ini. " + status.Detail);
        return (true, "Host terdaftar untuk Chrome dan Firefox. " + status.Detail);
    }

    /// <summary>
    /// Batalkan pendaftaran: hapus subkey registry MJR + file manifest MJR
    /// saja. Subkey yang sudah tidak ada = sudah batal (sukses). Parent
    /// key dan kunci aplikasi lain tidak disentuh.
    /// </summary>
    public static (bool Ok, string Message) Unregister()
    {
        if (!OperatingSystem.IsWindows())
            return (false, "Batal-pendaftaran host hanya didukung di Windows.");
        try
        {
            RemoveRegistrySubKey(ChromeParentPath, ExtensionHostRegistration.HostName);
            RemoveRegistrySubKey(FirefoxParentPath, ExtensionHostRegistration.HostName);
        }
        catch (Exception ex)
        {
            return (false, "Gagal menghapus entri registry: " + ex.Message);
        }
        var removed = ExtensionHostRegistration.RemoveManifestFiles();
        var status = GetStatus();
        if (status.ChromeRegistered || status.FirefoxRegistered)
            return (false, "Batal-pendaftaran belum lengkap. " + status.Detail);
        return (true, "Pendaftaran host dibatalkan (registry MJR dihapus, "
            + removed.Count + " file manifest MJR dihapus). " + status.Detail);
    }

    private static string? ReadRegistryValue(string parentPath, string subKeyName)
    {
        try
        {
            using var parent = Registry.CurrentUser.OpenSubKey(parentPath, writable: false);
            using var key = parent?.OpenSubKey(subKeyName, writable: false);
            return key?.GetValue("") as string;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteRegistryValue(string parentPath, string subKeyName, string manifestPath)
    {
        using var parent = Registry.CurrentUser.CreateSubKey(parentPath);
        using var key = parent.CreateSubKey(subKeyName);
        key.SetValue("", manifestPath, RegistryValueKind.String);
    }

    private static void RemoveRegistrySubKey(string parentPath, string subKeyName)
    {
        using var parent = Registry.CurrentUser.OpenSubKey(parentPath, writable: true);
        if (parent == null) return;
        // Hanya subkey MJR; parent (NativeMessagingHosts) + subkey aplikasi
        // lain dibiarkan. throwOnMissingSubKey: false = sudah batal = sukses.
        parent.DeleteSubKeyTree(subKeyName, throwOnMissingSubKey: false);
    }
}
