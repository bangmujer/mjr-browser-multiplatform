using System.IO;

namespace Mjr.Core;

/// <summary>
/// Artwork tertanam tanpa paket baru: parse manual
/// - MP3 ID3v2.3/v2.4 frame APIC,
/// - FLAC blok PICTURE (tipe 6),
/// - MP4/M4A atom moov/udta/meta/ilst/covr.
/// Mengembalikan byte gambar (JPEG/PNG) atau null. Semua pembacaan
/// dibatasi (tag maks 32 MB, gambar maks 16 MB) dan kegagalan apa
/// pun = null, tidak pernah melempar ke UI.
/// </summary>
public static class EmbeddedArtwork
{
    private const int MaxTagBytes = 32 * 1024 * 1024;
    private const int MaxImageBytes = 16 * 1024 * 1024;

    public static byte[]? TryRead(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open,
                FileAccess.Read, FileShare.ReadWrite);
            var head = new byte[12];
            if (fs.Read(head, 0, head.Length) < 4) return null;
            fs.Position = 0;
            if (head[0] == (byte)'I' && head[1] == (byte)'D'
                && head[2] == (byte)'3')
                return ReadId3(fs);
            if (head[0] == (byte)'f' && head[1] == (byte)'L'
                && head[2] == (byte)'a' && head[3] == (byte)'C')
                return ReadFlac(fs);
            if (head[4] == (byte)'f' && head[5] == (byte)'t'
                && head[6] == (byte)'y' && head[7] == (byte)'p')
                return ReadMp4(fs, fs.Length);
            return null;
        }
        catch
        {
            return null;
        }
    }

    // --- ID3v2 ----------------------------------------------------
    private static byte[]? ReadId3(FileStream fs)
    {
        var header = ReadExact(fs, 10);
        if (header == null) return null;
        var major = header[3];
        if (major is < 2 or > 4) return null;
        var tagSize = SyncSafe(header, 6);
        if (tagSize <= 0 || tagSize > MaxTagBytes) return null;
        var tag = ReadExact(fs, tagSize);
        if (tag == null) return null;
        var pos = 0;
        // Extended header v2.3/v2.4: lewati bila flag bit 6 nyala.
        if ((header[5] & 0x40) != 0 && tag.Length >= 4)
            pos = major == 4 ? SyncSafe(tag, 0) : 4 + Be32(tag, 0);
        while (pos + 10 <= tag.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(tag, pos, 4);
            if (id[0] == '\0') break;
            var size = major == 4 ? SyncSafe(tag, pos + 4) : Be32(tag, pos + 4);
            if (size < 0 || pos + 10 + size > tag.Length) break;
            if (id == "APIC")
                return ParseApic(tag, pos + 10, size);
            pos += 10 + size;
        }
        return null;
    }

    private static byte[]? ParseApic(byte[] tag, int start, int size)
    {
        if (size < 4) return null;
        var end = start + size;
        var encoding = tag[start];
        var p = start + 1;
        // MIME type: string Latin-1 diakhiri NUL.
        while (p < end && tag[p] != 0) p++;
        p++; // NUL
        if (p >= end) return null;
        p++; // picture type
        // Deskripsi diakhiri NUL (1 byte) atau NUL ganda (UTF-16).
        if (encoding is 1 or 2)
        {
            while (p + 1 < end && !(tag[p] == 0 && tag[p + 1] == 0)) p += 2;
            p += 2;
        }
        else
        {
            while (p < end && tag[p] != 0) p++;
            p++;
        }
        if (p >= end) return null;
        var len = end - p;
        if (len <= 0 || len > MaxImageBytes) return null;
        return tag.AsSpan(p, len).ToArray();
    }

    // --- FLAC -----------------------------------------------------
    private static byte[]? ReadFlac(FileStream fs)
    {
        fs.Position = 4;
        while (true)
        {
            var blockHeader = ReadExact(fs, 4);
            if (blockHeader == null) return null;
            var last = (blockHeader[0] & 0x80) != 0;
            var type = blockHeader[0] & 0x7F;
            var length = (blockHeader[1] << 16)
                | (blockHeader[2] << 8) | blockHeader[3];
            if (length < 0 || length > MaxTagBytes) return null;
            if (type == 6)
            {
                var block = ReadExact(fs, length);
                return block == null ? null : ParseFlacPicture(block);
            }
            fs.Seek(length, SeekOrigin.Current);
            if (last) return null;
        }
    }

    private static byte[]? ParseFlacPicture(byte[] b)
    {
        var p = 0;
        if (b.Length < 8) return null;
        p += 4; // picture type
        var mimeLen = Be32(b, p); p += 4;
        if (mimeLen < 0 || p + mimeLen + 4 > b.Length) return null;
        p += mimeLen;
        var descLen = Be32(b, p); p += 4;
        if (descLen < 0 || p + descLen + 20 > b.Length) return null;
        p += descLen + 16; // width/height/depth/colors
        var dataLen = Be32(b, p); p += 4;
        if (dataLen <= 0 || dataLen > MaxImageBytes
            || p + dataLen > b.Length) return null;
        return b.AsSpan(p, dataLen).ToArray();
    }

    // --- MP4 ------------------------------------------------------
    private static byte[]? ReadMp4(FileStream fs, long fileLength)
    {
        var moov = FindAtom(fs, 0, fileLength, "moov");
        if (moov == null) return null;
        var udta = FindAtom(fs, moov.Value.Start, moov.Value.End, "udta");
        if (udta == null) return null;
        var meta = FindAtom(fs, udta.Value.Start, udta.Value.End, "meta");
        if (meta == null) return null;
        // meta = FullBox: 4 byte version/flags sebelum atom anak.
        var ilst = FindAtom(fs, meta.Value.Start + 4, meta.Value.End, "ilst");
        if (ilst == null) return null;
        var covr = FindAtom(fs, ilst.Value.Start, ilst.Value.End, "covr");
        if (covr == null) return null;
        var data = FindAtom(fs, covr.Value.Start, covr.Value.End, "data");
        if (data == null) return null;
        // data atom: 4 byte type + 4 byte locale, lalu gambar.
        var start = data.Value.Start + 8;
        var len = data.Value.End - start;
        if (len <= 0 || len > MaxImageBytes) return null;
        fs.Position = start;
        return ReadExact(fs, (int)len);
    }

    private static (long Start, long End)? FindAtom(
        FileStream fs, long from, long to, string wanted)
    {
        var pos = from;
        while (pos + 8 <= to)
        {
            fs.Position = pos;
            var header = ReadExact(fs, 8);
            if (header == null) return null;
            long size = (uint)Be32(header, 0);
            var type = System.Text.Encoding.ASCII.GetString(header, 4, 4);
            var headerLen = 8;
            if (size == 1)
            {
                var ext = ReadExact(fs, 8);
                if (ext == null) return null;
                size = ((long)Be32(ext, 0) << 32) | (uint)Be32(ext, 4);
                headerLen = 16;
            }
            else if (size == 0)
            {
                size = to - pos;
            }
            if (size < headerLen || pos + size > to) return null;
            if (type == wanted)
                return (pos + headerLen, pos + size);
            pos += size;
        }
        return null;
    }

    // --- helper ---------------------------------------------------
    private static int SyncSafe(byte[] b, int offset) =>
        ((b[offset] & 0x7F) << 21) | ((b[offset + 1] & 0x7F) << 14)
        | ((b[offset + 2] & 0x7F) << 7) | (b[offset + 3] & 0x7F);

    private static int Be32(byte[] b, int offset) =>
        (b[offset] << 24) | (b[offset + 1] << 16)
        | (b[offset + 2] << 8) | b[offset + 3];

    private static byte[]? ReadExact(FileStream fs, int count)
    {
        var buffer = new byte[count];
        var read = 0;
        while (read < count)
        {
            var n = fs.Read(buffer, read, count - read);
            if (n == 0) return null;
            read += n;
        }
        return buffer;
    }
}
