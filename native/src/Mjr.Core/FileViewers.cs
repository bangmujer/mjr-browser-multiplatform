using System.IO;
using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Mjr.Core;

/// <summary>
/// Penampil berkas File Saya (port NativeFileEditors iOS): plist
/// XML + biner bplist00, hex dump, CSV, dan SQLite — semua parse
/// manual, tanpa paket tambahan (proyek tidak punya Microsoft.Data.Sqlite).
/// Hanya-baca; tidak ada yang menulis balik ke berkas asal.
/// </summary>
public abstract record PlistValue
{
    public sealed record Dict(List<(string Key, PlistValue Value)> Items) : PlistValue;
    public sealed record Array(List<PlistValue> Items) : PlistValue;
    public sealed record Text(string Value) : PlistValue;
    public sealed record Integer(long Value) : PlistValue;
    public sealed record Real(double Value) : PlistValue;
    public sealed record Bool(bool Value) : PlistValue;
    public sealed record Date(DateTime Value) : PlistValue;
    public sealed record Data(byte[] Value) : PlistValue;
    public sealed record Uid(long Value) : PlistValue;

    public string TypeLabel => this switch
    {
        Dict => "Dictionary",
        Array => "Array",
        Text => "String",
        Integer => "Integer",
        Real => "Real",
        Bool => "Boolean",
        Date => "Date",
        Data => "Data",
        Uid => "UID",
        _ => "?",
    };

    public string Display => this switch
    {
        Dict d => d.Items.Count + " kunci",
        Array a => a.Items.Count + " item",
        Text t => t.Value,
        Integer i => i.Value.ToString(CultureInfo.InvariantCulture),
        Real r => r.Value.ToString("R", CultureInfo.InvariantCulture),
        Bool b => b.Value ? "true" : "false",
        Date d => d.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC",
        Data d => d.Value.Length + " byte",
        Uid u => u.Value.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };
}

public static class PlistFile
{
    public static bool IsBinary(byte[] bytes) =>
        bytes.Length >= 8 && Encoding.ASCII.GetString(bytes, 0, 8) == "bplist00";

    /// <summary>Parse plist XML atau biner; null + error bila gagal.</summary>
    public static PlistValue? Parse(byte[] bytes, out string? error)
    {
        error = null;
        try
        {
            return IsBinary(bytes) ? ParseBinary(bytes) : ParseXml(bytes);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static PlistValue ParseXml(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var doc = XDocument.Load(stream);
        var root = doc.Root?.Elements().FirstOrDefault()
            ?? throw new InvalidDataException("Plist XML kosong.");
        return FromXml(root);
    }

    private static PlistValue FromXml(XElement el) => el.Name.LocalName switch
    {
        "dict" => new PlistValue.Dict(ReadDict(el)),
        "array" => new PlistValue.Array(el.Elements().Select(FromXml).ToList()),
        "string" => new PlistValue.Text(el.Value),
        "integer" => new PlistValue.Integer(long.Parse(el.Value.Trim(), CultureInfo.InvariantCulture)),
        "real" => new PlistValue.Real(ParseReal(el.Value.Trim())),
        "true" => new PlistValue.Bool(true),
        "false" => new PlistValue.Bool(false),
        "date" => new PlistValue.Date(DateTime.Parse(el.Value.Trim(),
            CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal)),
        "data" => new PlistValue.Data(Convert.FromBase64String(
            string.Concat(el.Value.Where(c => !char.IsWhiteSpace(c))))),
        _ => new PlistValue.Text(el.Value),
    };

    private static List<(string, PlistValue)> ReadDict(XElement el)
    {
        var items = new List<(string, PlistValue)>();
        var children = el.Elements().ToList();
        for (var i = 0; i + 1 < children.Count; i += 2)
            items.Add((children[i].Value, FromXml(children[i + 1])));
        return items;
    }

    private static double ParseReal(string s) => s switch
    {
        "nan" => double.NaN,
        "+infinity" => double.PositiveInfinity,
        "-infinity" => double.NegativeInfinity,
        _ => double.Parse(s, CultureInfo.InvariantCulture),
    };

    // --- bplist00 (format biner Apple, parse manual) ---
    private static PlistValue ParseBinary(byte[] b)
    {
        if (b.Length < 40) throw new InvalidDataException("bplist terlalu pendek.");
        var trailer = b.Length - 32;
        var offsetSize = b[trailer + 6];
        var refSize = b[trailer + 7];
        var objectCount = (long)ReadBE(b, trailer + 8, 8);
        var topObject = (long)ReadBE(b, trailer + 16, 8);
        var offsetTableAt = (long)ReadBE(b, trailer + 24, 8);
        if (objectCount <= 0 || objectCount > 10_000_000)
            throw new InvalidDataException("Jumlah objek bplist tidak masuk akal.");
        var offsets = new long[objectCount];
        for (var i = 0; i < objectCount; i++)
            offsets[i] = (long)ReadBE(b, (int)(offsetTableAt + i * offsetSize), offsetSize);

        PlistValue ReadObject(long index, int depth)
        {
            if (depth > 100) throw new InvalidDataException("bplist terlalu dalam.");
            if (index < 0 || index >= objectCount)
                throw new InvalidDataException("Referensi bplist di luar jangkauan.");
            var pos = (int)offsets[index];
            var marker = b[pos++];
            var type = marker >> 4;
            var info = marker & 0x0F;
            long Length()
            {
                if (info != 0x0F) return info;
                var intMarker = b[pos++];
                var size = 1 << (intMarker & 0x0F);
                var value = (long)ReadBE(b, pos, size);
                pos += size;
                return value;
            }
            switch (type)
            {
                case 0x0:
                    return info switch
                    {
                        0x8 => new PlistValue.Bool(false),
                        0x9 => new PlistValue.Bool(true),
                        _ => new PlistValue.Text(""),
                    };
                case 0x1:
                {
                    var size = 1 << info;
                    var value = (long)ReadBE(b, pos, size);
                    // int 8/16 byte bisa negatif (two's complement).
                    if (size == 8 && value < 0) { /* sudah signed */ }
                    return new PlistValue.Integer(value);
                }
                case 0x2:
                {
                    var size = 1 << info;
                    return size == 4
                        ? new PlistValue.Real(BitConverter.Int32BitsToSingle((int)ReadBE(b, pos, 4)))
                        : new PlistValue.Real(BitConverter.Int64BitsToDouble((long)ReadBE(b, pos, 8)));
                }
                case 0x3:
                {
                    var seconds = BitConverter.Int64BitsToDouble((long)ReadBE(b, pos, 8));
                    // Epoch plist: 2001-01-01 UTC.
                    return new PlistValue.Date(
                        new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds));
                }
                case 0x4:
                {
                    var len = Length();
                    return new PlistValue.Data(b.AsSpan(pos, (int)len).ToArray());
                }
                case 0x5:
                {
                    var len = Length();
                    return new PlistValue.Text(Encoding.ASCII.GetString(b, pos, (int)len));
                }
                case 0x6:
                {
                    var len = Length();
                    return new PlistValue.Text(Encoding.BigEndianUnicode.GetString(b, pos, (int)len * 2));
                }
                case 0x8:
                    return new PlistValue.Uid((long)ReadBE(b, pos, info + 1));
                case 0xA:
                {
                    var len = Length();
                    var items = new List<PlistValue>();
                    for (var i = 0; i < len; i++)
                    {
                        var r = (long)ReadBE(b, pos, refSize);
                        pos += refSize;
                        items.Add(ReadObject(r, depth + 1));
                    }
                    return new PlistValue.Array(items);
                }
                case 0xD:
                {
                    var len = Length();
                    var keys = new long[len];
                    for (var i = 0; i < len; i++)
                    {
                        keys[i] = (long)ReadBE(b, pos, refSize);
                        pos += refSize;
                    }
                    var items = new List<(string, PlistValue)>();
                    for (var i = 0; i < len; i++)
                    {
                        var r = (long)ReadBE(b, pos, refSize);
                        pos += refSize;
                        var key = ReadObject(keys[i], depth + 1) is PlistValue.Text t
                            ? t.Value : keys[i].ToString(CultureInfo.InvariantCulture);
                        items.Add((key, ReadObject(r, depth + 1)));
                    }
                    return new PlistValue.Dict(items);
                }
                default:
                    throw new InvalidDataException("Tipe objek bplist tidak dikenal: 0x" + type.ToString("X"));
            }
        }

        return ReadObject(topObject, 0);
    }

    private static ulong ReadBE(byte[] b, int pos, int size)
    {
        ulong value = 0;
        for (var i = 0; i < size; i++)
            value = (value << 8) | b[pos + i];
        return value;
    }
}

public static class HexDump
{
    /// <summary>Baris hex klasik: offset, 16 byte hex, ASCII.</summary>
    public static List<string> Format(byte[] bytes, long baseOffset = 0)
    {
        var lines = new List<string>();
        for (var i = 0; i < bytes.Length; i += 16)
        {
            var chunk = Math.Min(16, bytes.Length - i);
            var hex = new StringBuilder();
            var ascii = new StringBuilder();
            for (var j = 0; j < 16; j++)
            {
                if (j == 8) hex.Append(' ');
                if (j < chunk)
                {
                    hex.Append(bytes[i + j].ToString("X2")).Append(' ');
                    var c = bytes[i + j];
                    ascii.Append(c is >= 0x20 and < 0x7F ? (char)c : '.');
                }
                else
                {
                    hex.Append("   ");
                }
            }
            lines.Add($"{baseOffset + i:X8}  {hex} |{ascii}|");
        }
        return lines;
    }

    /// <summary>Cari pola teks (UTF-8) atau hex (mis. DEADBEEF) di byte.</summary>
    public static long Find(byte[] bytes, string query, long from = 0)
    {
        if (string.IsNullOrWhiteSpace(query)) return -1;
        var trimmed = query.Trim().Replace(" ", "");
        byte[] pattern;
        if (trimmed.Length % 2 == 0 && trimmed.All(Uri.IsHexDigit)
            && trimmed.Any(char.IsDigit) && trimmed.Length >= 4)
        {
            pattern = Convert.FromHexString(trimmed);
        }
        else
        {
            pattern = Encoding.UTF8.GetBytes(query.Trim());
        }
        for (var i = (int)Math.Max(0, from); i + pattern.Length <= bytes.Length; i++)
        {
            var match = true;
            for (var j = 0; j < pattern.Length; j++)
                if (bytes[i + j] != pattern[j]) { match = false; break; }
            if (match) return i;
        }
        return -1;
    }
}

public sealed record CsvTable(List<string> Headers, List<List<string>> Rows, char Delimiter);

public static class CsvFile
{
    /// <summary>Parse CSV/TSV: deteksi pemisah , ; tab, kutip RFC 4180.</summary>
    public static CsvTable Parse(string text, int maxRows = 5000)
    {
        var delimiter = DetectDelimiter(text);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
            }
            else if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (c == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString());
                field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
                if (rows.Count > maxRows) break;
            }
            else field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        if (rows.Count == 0) return new CsvTable([], [], delimiter);
        var headers = rows[0];
        var data = rows.Skip(1).Take(maxRows).ToList();
        return new CsvTable(headers, data, delimiter);
    }

    private static char DetectDelimiter(string text)
    {
        var firstLine = text.Split('\n', 2)[0];
        var counts = new[] { ',', ';', '\t' }
            .Select(d => (d, count: firstLine.Count(c => c == d)))
            .OrderByDescending(x => x.count)
            .ToList();
        return counts[0].count > 0 ? counts[0].d : ',';
    }
}

/// <summary>Satu entri skema sqlite_master.</summary>
public sealed record SqliteSchemaEntry(
    string Type, string Name, string TableName, long RootPage, string? Sql);

public sealed record SqliteInfo(
    int PageSize, long PageCount, int Encoding, List<SqliteSchemaEntry> Schema);

/// <summary>
/// Pembaca SQLite hanya-baca parse manual: header 100 byte +
/// b-tree tabel sqlite_master (halaman 1) + baris tabel dari
/// rootpage-nya. Tanpa WAL replay — berkas -wal yang belum
/// checkpoint tidak terbaca (dinyatakan jujur di UI).
/// </summary>
public static class SqliteFile
{
    public static bool IsSqlite(byte[] bytes) =>
        bytes.Length >= 16
        && Encoding.ASCII.GetString(bytes, 0, 15) == "SQLite format 3";

    public static SqliteInfo? Parse(byte[] bytes, out string? error)
    {
        error = null;
        try
        {
            if (!IsSqlite(bytes)) throw new InvalidDataException("Bukan berkas SQLite.");
            var pageSize = ReadU16(bytes, 16);
            if (pageSize == 1) pageSize = 65536;
            var pageCount = ReadU32(bytes, 28);
            var encoding = (int)ReadU32(bytes, 56);
            var schema = new List<SqliteSchemaEntry>();
            foreach (var record in ReadTableRecords(bytes, pageSize, 1))
            {
                // sqlite_master: type, name, tbl_name, rootpage, sql
                if (record.Count < 5) continue;
                schema.Add(new SqliteSchemaEntry(
                    AsText(record[0]), AsText(record[1]), AsText(record[2]),
                    AsLong(record[3]), record[4] as string));
            }
            return new SqliteInfo(pageSize, pageCount, encoding, schema);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Baris-baris satu tabel (maks maxRows), nilai apa adanya.</summary>
    public static List<List<object?>> ReadRows(
        byte[] bytes, int pageSize, long rootPage, int maxRows = 500)
    {
        if (rootPage <= 0) return [];
        return ReadTableRecords(bytes, pageSize, rootPage).Take(maxRows).ToList();
    }

    /// <summary>Nama kolom dari CREATE TABLE (parse sederhana).</summary>
    public static List<string> ColumnNames(string? sql)
    {
        var columns = new List<string>();
        if (string.IsNullOrEmpty(sql)) return columns;
        var open = sql.IndexOf('(');
        var close = sql.LastIndexOf(')');
        if (open < 0 || close <= open) return columns;
        var body = sql[(open + 1)..close];
        var depth = 0;
        var current = new StringBuilder();
        var parts = new List<string>();
        foreach (var c in body)
        {
            if (c == '(') depth++;
            if (c == ')') depth--;
            if (c == ',' && depth == 0)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        if (current.Length > 0) parts.Add(current.ToString());
        foreach (var part in parts)
        {
            var trimmed = part.Trim().TrimStart('"', '`', '[');
            var name = trimmed.Split([' ', '\t', '"', '`', ']'], 2)[0];
            if (name.Length == 0) continue;
            if (name.Equals("PRIMARY", StringComparison.OrdinalIgnoreCase)
                || name.Equals("FOREIGN", StringComparison.OrdinalIgnoreCase)
                || name.Equals("UNIQUE", StringComparison.OrdinalIgnoreCase)
                || name.Equals("CHECK", StringComparison.OrdinalIgnoreCase)
                || name.Equals("CONSTRAINT", StringComparison.OrdinalIgnoreCase))
                continue;
            columns.Add(name);
        }
        return columns;
    }

    private static IEnumerable<List<object?>> ReadTableRecords(
        byte[] b, int pageSize, long pageNumber)
    {
        var pageStart = (pageNumber - 1) * pageSize;
        if (pageStart < 0 || pageStart >= b.Length) yield break;
        var headerAt = (int)pageStart + (pageNumber == 1 ? 100 : 0);
        if (headerAt + 8 > b.Length) yield break;
        var type = b[headerAt];
        var cellCount = ReadU16(b, headerAt + 3);
        var cellPtrAt = headerAt + (type == 0x05 ? 12 : 8);
        if (type == 0x05) // interior tabel
        {
            for (var i = 0; i < cellCount; i++)
            {
                var cellAt = (int)pageStart + ReadU16(b, cellPtrAt + i * 2);
                var child = ReadU32(b, cellAt);
                foreach (var r in ReadTableRecords(b, pageSize, child))
                    yield return r;
            }
            var rightmost = ReadU32(b, headerAt + 8);
            foreach (var r in ReadTableRecords(b, pageSize, rightmost))
                yield return r;
        }
        else if (type == 0x0D) // leaf tabel
        {
            for (var i = 0; i < cellCount; i++)
            {
                var cellAt = (int)pageStart + ReadU16(b, cellPtrAt + i * 2);
                var pos = cellAt;
                var payloadLen = ReadVarint(b, ref pos);
                _ = ReadVarint(b, ref pos); // rowid
                var payload = ReadPayload(b, pageSize, pos, payloadLen, tableLeaf: true);
                yield return ParseRecord(payload);
            }
        }
    }

    private static byte[] ReadPayload(
        byte[] b, int pageSize, int pos, long payloadLen, bool tableLeaf)
    {
        // Rumus overflow SQLite untuk leaf tabel.
        var usable = pageSize; // reserved space diasumsikan 0
        var maxLocal = usable - 35;
        if (payloadLen <= maxLocal)
            return b.AsSpan(pos, (int)payloadLen).ToArray();
        var minLocal = (usable - 12) * 32 / 255 - 23;
        var local = minLocal + (payloadLen - minLocal) % (usable - 4);
        if (local > maxLocal) local = minLocal;
        var result = new List<byte>();
        result.AddRange(b.AsSpan(pos, (int)local).ToArray());
        var overflowPage = ReadU32(b, pos + (int)local);
        while (overflowPage != 0 && result.Count < payloadLen)
        {
            var start = (overflowPage - 1) * pageSize;
            if (start < 0 || start + 4 > b.Length) break;
            var next = ReadU32(b, (int)start);
            var take = (int)Math.Min(pageSize - 4, payloadLen - result.Count);
            result.AddRange(b.AsSpan((int)start + 4, take).ToArray());
            overflowPage = next;
        }
        return result.ToArray();
    }

    private static List<object?> ParseRecord(byte[] payload)
    {
        var pos = 0;
        var headerLen = ReadVarint(payload, ref pos);
        var serialTypes = new List<long>();
        while (pos < headerLen)
            serialTypes.Add(ReadVarint(payload, ref pos));
        var values = new List<object?>();
        var at = (int)headerLen;
        foreach (var serial in serialTypes)
        {
            switch (serial)
            {
                case 0: values.Add(null); break;
                case 1: values.Add((long)(sbyte)payload[at]); at += 1; break;
                case 2: values.Add((long)(short)ReadU16(payload, at)); at += 2; break;
                case 3: values.Add((long)SignExtend(ReadBE(payload, at, 3), 24)); at += 3; break;
                case 4: values.Add((long)(int)ReadU32(payload, at)); at += 4; break;
                case 5: values.Add(SignExtend(ReadBE(payload, at, 6), 48)); at += 6; break;
                case 6: values.Add((long)ReadBE(payload, at, 8)); at += 8; break;
                case 7:
                    values.Add(BitConverter.Int64BitsToDouble((long)ReadBE(payload, at, 8)));
                    at += 8;
                    break;
                case 8: values.Add(0L); break;
                case 9: values.Add(1L); break;
                default:
                    if (serial >= 12 && serial % 2 == 0)
                    {
                        var len = (int)((serial - 12) / 2);
                        values.Add(payload.AsSpan(at, len).ToArray());
                        at += len;
                    }
                    else if (serial >= 13)
                    {
                        var len = (int)((serial - 13) / 2);
                        values.Add(Encoding.UTF8.GetString(payload, at, len));
                        at += len;
                    }
                    else values.Add(null);
                    break;
            }
        }
        return values;
    }

    private static long SignExtend(ulong value, int bits)
    {
        var shift = 64 - bits;
        return (long)(value << shift) >> shift;
    }

    private static ulong ReadBE(byte[] b, int pos, int size)
    {
        ulong value = 0;
        for (var i = 0; i < size; i++)
            value = (value << 8) | b[pos + i];
        return value;
    }

    private static int ReadU16(byte[] b, int pos) => (b[pos] << 8) | b[pos + 1];

    private static long ReadU32(byte[] b, int pos) =>
        ((long)b[pos] << 24) | ((long)b[pos + 1] << 16)
        | ((long)b[pos + 2] << 8) | b[pos + 3];

    private static long ReadVarint(byte[] b, ref int pos)
    {
        long value = 0;
        for (var i = 0; i < 9; i++)
        {
            var current = b[pos++];
            if (i == 8)
            {
                value = (value << 8) | current;
                break;
            }
            value = (value << 7) | (uint)(current & 0x7F);
            if ((current & 0x80) == 0) break;
        }
        return value;
    }

    private static string AsText(object? value) => value switch
    {
        string s => s,
        byte[] bytes => Encoding.UTF8.GetString(bytes),
        null => "",
        _ => value.ToString() ?? "",
    };

    private static long AsLong(object? value) => value switch
    {
        long l => l,
        int i => i,
        _ => 0,
    };
}
