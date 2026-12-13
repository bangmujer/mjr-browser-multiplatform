namespace Mjr.NativeHost;

/// <summary>
/// Titik masuk host native messaging MJR.
///
/// Diluncurkan browser (Chromium/Firefox) dengan argumen caller
/// (origin ekstensi / path manifest + ID add-on). Argumen caller
/// sengaja TIDAK ditolak di slice ini: ID/origin ekstensi MJR belum
/// ditetapkan, jadi tidak ada allowlist yang benar untuk diperiksa.
/// Pembatasan caller yang sah adalah manifest native messaging
/// (allowed_origins / allowed_extensions) yang ditulis agent lain;
/// main agent WAJIB menambahkan pemeriksaan caller (meniru
/// our_caller upstream) begitu ID ekstensi MJR final — lihat
/// README.md bagian "Berutang".
///
/// Aliran: stdin/stdout biner murni (u32 LE + JSON). TIDAK ADA
/// Console.ReadLine/WriteLine, TIDAK ADA output teks apa pun ke
/// stdout selain pesan framing, TIDAK ADA jendela konsol/GUI.
/// EOF bersih -> keluar 0. Pesan yang tidak dapat di-parse ->
/// jawaban "refused" (fallback browser), bukan keluar.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        // Argumen caller diabaikan di slice ini (lihat komentar class).
        _ = args;

        string hostDirectory;
        try
        {
            hostDirectory = Path.GetDirectoryName(Environment.ProcessPath ?? string.Empty)
                ?? AppContext.BaseDirectory;
            if (string.IsNullOrWhiteSpace(hostDirectory))
            {
                hostDirectory = AppContext.BaseDirectory;
            }
        }
        catch
        {
            hostDirectory = AppContext.BaseDirectory;
        }

        var dispatcher = HostDispatcher.CreateProduction(hostDirectory);

        try
        {
            using var stdin = Console.OpenStandardInput();
            using var stdout = Console.OpenStandardOutput();
            return Serve(stdin, stdout, dispatcher);
        }
        catch (IOException)
        {
            // Pipe browser tertutup / I/O gagal: berhenti diam-diam.
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static int Serve(Stream stdin, Stream stdout, HostDispatcher dispatcher)
    {
        while (true)
        {
            NativeReadResult read;
            try
            {
                read = NativeFraming.ReadMessage(stdin);
            }
            catch (IOException)
            {
                return 0;
            }

            if (read.Kind == NativeReadKind.EndOfInput)
            {
                return 0;
            }

            Reply reply;
            if (read.Kind == NativeReadKind.TooLarge)
            {
                reply = Reply.Failed("too-large", $"a message of {read.DeclaredLength} bytes");
            }
            else
            {
                var message = HostJson.ParseMessage(read.Bytes);
                reply = message == null
                    ? Reply.Failed("refused", "the message could not be read")
                    : dispatcher.Answer(message);
            }

            try
            {
                NativeFraming.WriteMessage(stdout, HostJson.ToJsonBytes(reply));
            }
            catch (IOException)
            {
                // Browser menutup pipe: berhenti diam-diam.
                return 0;
            }
        }
    }
}
