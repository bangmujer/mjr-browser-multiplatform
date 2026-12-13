using System.Buffers.Binary;

namespace Mjr.NativeHost;

/// <summary>Hasil pembacaan satu pesan native messaging.</summary>
public enum NativeReadKind
{
    /// <summary>Aliran berakhir bersih sebelum pesan berikutnya (browser menutup stdin).</summary>
    EndOfInput,

    /// <summary>Satu pesan lengkap terbaca. <see cref="NativeReadResult.Bytes"/> berisi JSON-nya.</summary>
    Message,

    /// <summary>
    /// Pesan melebihi <see cref="HostConstants.MaxMessage"/>: isinya sudah
    /// dibuang (dibaca sampai habis) supaya ekstensi mendapat jawaban
    /// "too-large", bukan host yang tertutup. Meniru read_message upstream.
    /// </summary>
    TooLarge,
}

/// <summary>Satu hasil <see cref="NativeFraming.ReadMessage"/>.</summary>
public sealed class NativeReadResult
{
    public required NativeReadKind Kind { get; init; }

    /// <summary>Isi JSON pesan (hanya untuk <see cref="NativeReadKind.Message"/>).</summary>
    public byte[] Bytes { get; init; } = Array.Empty<byte>();

    /// <summary>Panjang yang dinyatakan header (hanya untuk <see cref="NativeReadKind.TooLarge"/>).</summary>
    public int DeclaredLength { get; init; }
}

/// <summary>
/// Framing native messaging: u32 little-endian length + JSON UTF-8,
/// baca/tulis biner murni di stdin/stdout. TIDAK PERNAH memakai
/// Console.ReadLine/WriteLine untuk framing (itu akan merusak aliran
/// biner). Meniru read_message/write_message upstream
/// (crates/nmhost/src/main.rs).
/// </summary>
public static class NativeFraming
{
    /// <summary>
    /// Baca satu pesan. EOF bersih saat membaca header 4 byte berarti
    /// <see cref="NativeReadKind.EndOfInput"/> (meniru UnexpectedEof
    /// upstream). EOF di tengah isi pesan melempar IOException supaya
    /// serve() berhenti, seperti upstream yang mempropagasikan error
    /// read_exact isi pesan.
    /// </summary>
    public static NativeReadResult ReadMessage(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var lengthBytes = new byte[4];
        var headerRead = ReadExactlyOrEof(input, lengthBytes);
        if (!headerRead)
        {
            return new NativeReadResult { Kind = NativeReadKind.EndOfInput };
        }

        var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(lengthBytes);

        if (length < 0)
        {
            // u32 di atas int.MaxValue: perlakukan sebagai terlalu besar
            // tanpa mengalokasikan buffer sebesar itu.
            Drain(input, (long)BinaryPrimitives.ReadUInt32LittleEndian(lengthBytes));
            return new NativeReadResult
            {
                Kind = NativeReadKind.TooLarge,
                DeclaredLength = int.MaxValue,
            };
        }

        if (length > HostConstants.MaxMessage)
        {
            Drain(input, length);
            return new NativeReadResult { Kind = NativeReadKind.TooLarge, DeclaredLength = length };
        }

        var buffer = new byte[length];
        ReadExactlyOrThrow(input, buffer);
        return new NativeReadResult { Kind = NativeReadKind.Message, Bytes = buffer };
    }

    /// <summary>
    /// Tulis satu pesan: header panjang u32 LE + isi, lalu flush.
    /// Meniru write_message upstream.
    /// </summary>
    public static void WriteMessage(Stream output, byte[] json)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(json);

        Span<byte> header = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)json.Length);
        output.Write(header);
        output.Write(json, 0, json.Length);
        output.Flush();
    }

    /// <summary>Bingkai satu payload JSON menjadi byte framing (untuk pengujian).</summary>
    public static byte[] Encode(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var stream = new MemoryStream();
        WriteMessage(stream, json);
        return stream.ToArray();
    }

    /// <summary>
    /// Baca tepat <paramref name="buffer"/> byte. Kembalikan false bila
    /// aliran berakhir sebelum buffer penuh (EOF bersih maupun header
    /// parsial — meniru UnexpectedEof upstream yang diartikan serve
    /// sebagai akhir input). Dipakai hanya untuk header 4 byte.
    /// </summary>
    private static bool ReadExactlyOrEof(Stream input, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = input.Read(buffer, offset, buffer.Length - offset);
            if (read == 0) return false;
            offset += read;
        }

        return true;
    }

    /// <summary>Baca tepat <paramref name="buffer"/> byte atau lempar IOException bila EOF.</summary>
    private static void ReadExactlyOrThrow(Stream input, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = input.Read(buffer, offset, buffer.Length - offset);
            if (read == 0)
            {
                throw new IOException("Aliran native messaging berakhir di tengah isi pesan.");
            }

            offset += read;
        }
    }

    /// <summary>
    /// Buang <paramref name="remaining"/> byte dari aliran tanpa
    /// mengalokasikannya (pesan terlalu besar). Berhenti lebih awal
    /// bila aliran berakhir; pemanggil tetap menjawab "too-large".
    /// </summary>
    private static void Drain(Stream input, long remaining)
    {
        var scratch = new byte[8192];
        while (remaining > 0)
        {
            var want = (int)Math.Min(scratch.Length, remaining);
            var read = input.Read(scratch, 0, want);
            if (read <= 0) return;
            remaining -= read;
        }
    }
}
