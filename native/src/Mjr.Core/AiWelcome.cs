namespace Mjr.Core;

/// <summary>Port iOS v1.3.53: saran awal AI Asisten. Pilihan mengisi draft, pengguna mengirim sendiri.</summary>
public static class AiWelcome
{
    public const string Greeting = "Halo, mau dibantu apa?";
    public static readonly string[] Suggestions =
        { "Cara unduh file?", "Cek file saya", "Ringkas halaman ini", "Optimasi kecepatan" };
    public static string ModelLabel(AiSettings settings)
    {
        var provider = settings.Provider;
        var model = settings.ModelFor(provider);
        return provider.DisplayName + " · " + (string.IsNullOrWhiteSpace(model) ? "Model bawaan" : model);
    }
}
