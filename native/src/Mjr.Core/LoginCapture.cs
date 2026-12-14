using System.Text.Json;

namespace Mjr.Core;

/// <summary>
/// Tawaran simpan login (port pola Chrome/iOS): login-capture.js
/// mengirim JSON {mjrLogin:true, host, username, password} lewat
/// MjrLog saat form password disubmit. Kelas ini murni logika:
/// parse, putuskan tawaran, terapkan simpan/perbarui ke daftar
/// entri PasswordStore. Nilai kata sandi TIDAK pernah ditulis ke
/// log di mana pun; ia hanya hidup di memori sampai user memilih.
/// </summary>
public sealed record LoginSubmission(string Host, string Username, string Password);

public enum LoginOffer
{
    /// <summary>Tidak ditawarkan (host di daftar jangan-tanya, atau
    /// kredensial identik sudah tersimpan).</summary>
    None,
    /// <summary>Belum ada entri host+username ini: tawarkan simpan.</summary>
    SaveNew,
    /// <summary>Entri host+username ada tapi kata sandi beda:
    /// tawarkan perbarui.</summary>
    UpdateExisting,
}

public static class LoginCapture
{
    /// <summary>Parse pesan MjrLog; null bila bukan pesan login
    /// atau tidak valid. Panggil SEBELUM jalur LogMessage biasa
    /// supaya kata sandi tidak pernah sampai status bar/log.</summary>
    public static LoginSubmission? TryParse(string message)
    {
        if (string.IsNullOrEmpty(message) ||
            !message.Contains("\"mjrLogin\"", StringComparison.Ordinal))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("mjrLogin", out var flag) ||
                flag.ValueKind != JsonValueKind.True)
                return null;
            var host = Get(root, "host").Trim().ToLowerInvariant();
            var username = Get(root, "username").Trim();
            var password = Get(root, "password");
            if (host.Length == 0 || password.Length == 0) return null;
            return new LoginSubmission(host, username, password);
        }
        catch
        {
            return null;
        }
    }

    private static string Get(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) &&
        v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? ""
            : "";

    /// <summary>Putuskan tawaran untuk satu submit. neverSaveHosts
    /// dari MjrSettings.PasswordNeverSaveHosts (usulan field baru).</summary>
    public static LoginOffer Decide(
        LoginSubmission sub,
        IReadOnlyList<PasswordEntry> entries,
        IReadOnlyCollection<string> neverSaveHosts)
    {
        if (neverSaveHosts.Any(h =>
                string.Equals(h.Trim(), sub.Host, StringComparison.OrdinalIgnoreCase)))
            return LoginOffer.None;
        var existing = Find(entries, sub);
        if (existing == null) return LoginOffer.SaveNew;
        return existing.Password == sub.Password
            ? LoginOffer.None
            : LoginOffer.UpdateExisting;
    }

    public static PasswordEntry? Find(
        IReadOnlyList<PasswordEntry> entries, LoginSubmission sub) =>
        entries.FirstOrDefault(e =>
            string.Equals(e.Site, sub.Host, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(e.Username, sub.Username, StringComparison.Ordinal));

    /// <summary>Terapkan pilihan Simpan/Perbarui ke daftar entri
    /// (mutasi list; pemanggil menyimpan via PasswordStore.Save).</summary>
    public static void Apply(List<PasswordEntry> entries, LoginSubmission sub)
    {
        var existing = Find(entries, sub);
        if (existing != null)
        {
            existing.Password = sub.Password;
            return;
        }
        entries.Add(new PasswordEntry
        {
            Id = Guid.NewGuid().ToString("N"),
            Site = sub.Host,
            Username = sub.Username,
            Password = sub.Password,
        });
    }
}
