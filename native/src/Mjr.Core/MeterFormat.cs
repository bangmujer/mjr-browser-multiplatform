using System.Globalization;
using System.Text.Json;

namespace Mjr.Core;

/// <summary>Hasil cek AVG: cocok, atau belum terverifikasi (tanpa AVG / tidak cocok — pemanggil tidak boleh menganggapnya gagal mutlak).</summary>
public enum MeterAvgStatus { Matched, Unverified }

/// <summary>Bacaan meter: 3 nilai fasa (presisi penuh) + string tampilnya + AVG opsional.</summary>
public sealed record MeterReading(
    List<double> Phases,
    List<string> PhaseStrings,
    double? Avg,
    string? AvgString,
    MeterAvgStatus Status);

/// <summary>
/// Aturan format baca meter — port PURE (tanpa API platform) dari
/// `MeterFormat` Android (MeterFormat.kt, Batch E) / `MeterReading`
/// iOS (MeterOCR.swift), supaya bisa dipakai dialog konfirmasi
/// Windows + Linux.
///
/// Tahap E1: HANYA aturan format + cek AVG di sini. Tidak ada mesin
/// OCR di file ini, tidak ada model, tidak ada angka akurasi.
/// Pembacaan on-device (RowNet/CoreML di iOS) TIDAK di-port.
/// Nilai yang diisi ke form SELALU lewat layar konfirmasi dan SELALU
/// hanya 3 nilai fasa; AVG tidak pernah diisi.
///
/// Perilaku yang dipertahankan persis dari iOS/Android:
/// - Tegangan: hanya 3 digit pertama tiap baris; AVG dihapus
///   (baris ke-4 kartu tegangan adalah Hz, bukan AVG).
/// - Arus: nol depan dibuang ("031,9" -&gt; "31,9"; "0,5" tetap "0,5"),
///   titik diterima sebagai pemisah desimal, lalu disamakan ke koma.
/// - Arus yang bagian integer-nya &gt;= 3 digit ("954,6") hanya 3 digit
///   depan yang DITAMPILKAN/DIISI, tanpa koma/desimal — TAPI nilai
///   presisi penuhnya tetap dipakai untuk cek AVG. String tanpa
///   pemisah ("1056", koma hilang di bacaan) TIDAK dipotong, supaya
///   dikoreksi manual, bukan diam-diam jadi angka yang tampak meyakinkan.
/// - Cek AVG memakai toleransi resolusi tampil (avgTolerance), seperti
///   correctedPhases iOS; jalur AI memakai toleransi tetap 0,02.
/// </summary>
public static class MeterFormat
{
    /// <summary>Angka dari string tampilan (koma atau titik diterima).</summary>
    public static double? ParseDisplayString(string s)
    {
        var t = s.Trim().Replace(',', '.');
        if (t.Length == 0) return null;
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        return double.IsFinite(v) ? v : null;
    }

    /// <summary>Judul kartu tegangan? (Cina/Indonesia/Inggris).</summary>
    public static bool IsVoltageTitle(string title)
    {
        var t = title.ToLowerInvariant();
        return t.Contains("电压") || t.Contains("tegangan") || t.Contains("voltage");
    }

    /// <summary>Jumlah desimal pada string tampilan ("88,52" -&gt; 2, "229" -&gt; 0).</summary>
    public static int DecimalsOf(string text)
    {
        var sep = text.IndexOfAny(new[] { ',', '.' });
        if (sep < 0) return 0;
        return text.Length - sep - 1;
    }

    /// <summary>
    /// Toleransi cek AVG, mengikuti resolusi tampil meter: 2 desimal
    /// -&gt; 0,02; 3 desimal (kA) -&gt; 0,002; 1 desimal -&gt; 0,2.
    /// Dibatasi 0,002...0,2. Port avgTolerance iOS.
    /// </summary>
    public static double AvgTolerance(IReadOnlyList<string> phaseTexts)
    {
        var d = phaseTexts.Count == 0 ? 2 : phaseTexts.Max(DecimalsOf);
        return Math.Min(0.2, Math.Max(0.002, 0.02 * Math.Pow(10, 2 - d)));
    }

    /// <summary>Format tampil meter: dua desimal, pemisah koma (88,52). Port displayString iOS (tanpa argumen decimals).</summary>
    public static string DisplayString(double value) =>
        value.ToString("F2", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Format tampil dengan jumlah desimal tertentu ("1,093"). Port displayString(_:decimals:) iOS.</summary>
    public static string DisplayString(double value, int decimals) =>
        value.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>
    /// "031,9" -&gt; "31,9"; "031.9" -&gt; "31,9"; "0,5" tetap "0,5".
    /// Port stripLeadingZero iOS.
    /// </summary>
    public static string StripLeadingZero(string text)
    {
        var t = text.Replace('.', ',');
        var sep = t.IndexOf(',');
        if (sep < 0)
        {
            var digits = new string(t.Where(char.IsDigit).ToArray()).TrimStart('0');
            return digits.Length == 0 ? "0" : digits;
        }
        var intPart = t[..sep];
        var fracPart = t[(sep + 1)..];
        var strippedInt = intPart.TrimStart('0');
        var head = strippedInt.Length == 0 ? "0" : strippedInt;
        return head + "," + fracPart;
    }

    /// <summary>
    /// Terapkan aturan tampil per jenis kartu (port normalized iOS).
    /// Mengembalikan bacaan ASLI tanpa perubahan kalau bentuknya tidak
    /// memenuhi syarat aturan (mis. digit tegangan kurang dari 3),
    /// supaya tidak ada angka yang ditebak.
    /// Untuk arus, `Phases` hasil adalah nilai PRESISI PENUH (sebelum
    /// pemotongan tampil) — cek AVG harus memakai nilai ini, bukan
    /// string yang sudah dipotong. Hanya `PhaseStrings` yang dipotong
    /// untuk tampil/isi.
    /// </summary>
    public static MeterReading Normalized(MeterReading reading, bool isVoltage)
    {
        if (isVoltage)
        {
            var strings = new List<string>();
            var values = new List<double>();
            foreach (var text in reading.PhaseStrings)
            {
                var digits = new string(text.Where(char.IsDigit).ToArray());
                var head = digits.Length > 3 ? digits[..3] : digits;
                if (head.Length != 3) return reading;
                if (!double.TryParse(head, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return reading;
                strings.Add(head);
                values.Add(v);
            }
            if (values.Count != 3) return reading;
            return reading with
            {
                Phases = values,
                PhaseStrings = strings,
                Avg = null,
                AvgString = null,
                Status = MeterAvgStatus.Unverified,
            };
        }
        var curStrings = new List<string>();
        var curValues = new List<double>();
        foreach (var text in reading.PhaseStrings)
        {
            var t = StripLeadingZero(text);
            var v = ParseDisplayString(t);
            if (v == null) return reading;
            curStrings.Add(t);
            curValues.Add(v.Value);
        }
        if (curValues.Count != 3) return reading;
        // Desimal AVG dihitung dari string presisi penuh, sebelum
        // pemotongan tampil di bawah.
        var d = curStrings.Count == 0 ? 2 : curStrings.Max(DecimalsOf);
        var displayStrings = curStrings.Select(text =>
        {
            // Pemotongan 3 digit hanya kalau pemisah desimal memang ada:
            // string tanpa pemisah ("1056") ditampilkan apa adanya supaya
            // dikoreksi manual, bukan dipotong diam-diam.
            if (!text.Contains(',')) return text;
            var intPart = text[..text.IndexOf(',')];
            var digits = new string(intPart.Where(char.IsDigit).ToArray());
            return digits.Length >= 3 ? digits[..3] : text;
        }).ToList();
        return reading with
        {
            Phases = curValues,
            PhaseStrings = displayStrings,
            AvgString = reading.Avg.HasValue ? DisplayString(reading.Avg.Value, d) : null,
        };
    }

    /// <summary>
    /// Cek AVG atas nilai PRESISI PENUH dengan toleransi resolusi tampil.
    /// Tanpa AVG (layar 3 baris, mis. Acrel) hasilnya false — pemanggil
    /// harus memperlakukannya sebagai "cek dilewati", BUKAN "tidak cocok".
    /// </summary>
    public static bool AvgMatches(IReadOnlyList<double> phases, double? avg, IReadOnlyList<string> phaseTexts)
    {
        if (phases.Count != 3 || avg == null) return false;
        var mean = phases.Sum() / 3.0;
        return Math.Abs(mean - avg.Value) <= AvgTolerance(phaseTexts);
    }

    /// <summary>Cek AVG jalur AI iOS (validate): toleransi tetap 0,02.</summary>
    public static bool AvgMatchesStrict(IReadOnlyList<double> phases, double? avg)
    {
        if (phases.Count != 3 || avg == null) return false;
        var mean = phases.Sum() / 3.0;
        return Math.Abs(mean - avg.Value) <= 0.02;
    }

    /// <summary>
    /// Validasi AVG untuk nilai yang sudah pasti (jalur AI) — port
    /// MeterReading.validate iOS: string tampil 2 desimal, status
    /// MATCHED hanya kalau cocok dalam 0,02; tanpa AVG -&gt; UNVERIFIED.
    /// </summary>
    public static MeterReading Validate(IReadOnlyList<double> phases, double? avg)
    {
        var strings = phases.Select(p => DisplayString(p)).ToList();
        if (phases.Count != 3 || avg == null)
        {
            return new MeterReading(phases.ToList(), strings, null, null, MeterAvgStatus.Unverified);
        }
        var ok = AvgMatchesStrict(phases, avg);
        return new MeterReading(
            phases.ToList(), strings, avg, DisplayString(avg.Value),
            ok ? MeterAvgStatus.Matched : MeterAvgStatus.Unverified);
    }

    /// <summary>
    /// String yang DIISI ke form: phaseStrings hasil normalized.
    /// Selalu tepat 3 string, atau list kosong kalau bacaan tidak lengkap
    /// (pemanggil tidak boleh mengisi apa pun dalam kasus itu).
    /// </summary>
    public static IReadOnlyList<string> FillStrings(MeterReading reading, bool isVoltage)
    {
        var n = Normalized(reading, isVoltage);
        return n.PhaseStrings.Count == 3 ? n.PhaseStrings : Array.Empty<string>();
    }
}

/// <summary>
/// Mesin pembaca on-device — STUB tahap E1, sengaja belum tersedia
/// (port Android MeterOcrEngine). Tidak ada model RowNet/CoreML di
/// build desktop ini, tidak ada dependensi OCR baru, tidak ada klaim
/// akurasi. Signature dipertahankan untuk tahap berikutnya.
/// </summary>
public static class MeterOcrEngine
{
    /// <summary>False selama belum ada mesin OCR on-device yang nyata di build ini.</summary>
    public const bool Available = false;

    /// <summary>Selalu null di tahap E1. `imageBytes` adalah byte foto ASLI (tidak diubah di sini).</summary>
    public static MeterReading? Read(byte[] imageBytes, bool isVoltage) => null;
}

/// <summary>Foto bukti: decode data URL di memori saja, tidak pernah menulis file.</summary>
public static class MeterPhoto
{
    /// <summary>
    /// Decode data URL gambar ("data:image/...;base64,...") menjadi byte.
    /// Null untuk bentuk lain. Byte hasil adalah byte foto apa adanya.
    /// </summary>
    public static byte[]? DecodeDataUrl(string? dataUrl)
    {
        if (dataUrl == null) return null;
        const string prefix = "data:image/";
        if (!dataUrl.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var comma = dataUrl.IndexOf(',');
        if (comma < 0) return null;
        var header = dataUrl[..comma];
        if (!header.Contains(";base64", StringComparison.Ordinal)) return null;
        try { return Convert.FromBase64String(dataUrl[(comma + 1)..]); }
        catch { return null; }
    }
}

/// <summary>Payload dari auto-normal.js (window.MjrMeterOCR.postMessage).</summary>
public sealed record MeterRequest(
    string ItemId,
    int CardIndex,
    /// <summary>"photo" (foto Site Photo sudah ada) atau "capture" (minta kamera).</summary>
    string Type,
    string Title,
    /// <summary>Data URL foto, hanya untuk type=photo; null untuk capture.</summary>
    string? ImageDataUrl);

/// <summary>Host form inspeksi — konteks Auto Normal saja (port Android MeterOcrFlow.INSPECTION_HOST).</summary>
public static class MeterInspection
{
    public const string Host = "10.128.4.218";

    public static bool IsInspectionUrl(string url)
    {
        try { return new Uri(url).Host == Host; }
        catch { return false; }
    }
}

public static class MeterRequestParser
{
    /// <summary>Parse JSON string dari bridge. Null kalau bentuknya tidak dikenal.</summary>
    public static MeterRequest? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            if (type != "photo" && type != "capture") return null;
            var image = root.TryGetProperty("image", out var img) ? img.GetString() : null;
            return new MeterRequest(
                root.TryGetProperty("itemId", out var id) ? id.GetString() ?? "" : "",
                root.TryGetProperty("cardIndex", out var ci) && ci.TryGetInt32(out var n) ? n : -1,
                type,
                root.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "",
                string.IsNullOrEmpty(image) ? null : image);
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Skrip isi/batal untuk __mjrMeterFill / __mjrMeterDone (auto-normal.js).</summary>
public static class MeterFillScript
{
    /// <summary>Panggil __mjrMeterFill(itemId, cardIndex, [3 string]) — HANYA 3 nilai fasa, AVG tidak pernah ikut.</summary>
    public static string BuildFillScript(MeterRequest request, IReadOnlyList<string> values)
    {
        if (values.Count != 3) throw new ArgumentException("Isi meter harus tepat 3 nilai fasa.", nameof(values));
        return "if(window.__mjrMeterFill){window.__mjrMeterFill(" +
            JsonSerializer.Serialize(request.ItemId) + "," + request.CardIndex + "," +
            JsonSerializer.Serialize(values) + ");}";
    }

    /// <summary>Panggil __mjrMeterDone(itemId, cardIndex) — tombol aktif lagi, simpanan file asli dilepas JS.</summary>
    public static string BuildDoneScript(MeterRequest request) =>
        "if(window.__mjrMeterDone){window.__mjrMeterDone(" +
        JsonSerializer.Serialize(request.ItemId) + "," + request.CardIndex + ");}";
}

/// <summary>
/// Jawaban JSON fallback AI ("rows": [fasa1, fasa2, fasa3, avg?]) —
/// port Android MeterAiResponse (diadaptasi dari prompt iOS, tanpa
/// asumsi 4 baris — layar 3 baris tanpa AVG diterima).
/// </summary>
public static class MeterAiResponse
{
    public const string Prompt =
        "Baca display meter listrik di foto ini. Display menunjukkan 3 nilai fasa (baris 1-3) " +
        "dan kadang 1 nilai AVG (baris 4). Kembalikan HANYA JSON ini, tanpa teks lain: " +
        "{\"rows\": [nilai1, nilai2, nilai3, nilaiAVG]}. " +
        "Angka desimal pakai titik (contoh 88.52). Jangan sertakan satuan. " +
        "Kalau tidak ada baris AVG, kembalikan hanya 3 nilai. " +
        "Kalau ada baris yang tidak terbaca, isi null untuk baris itu.";

    public const string SystemPrompt =
        "Kamu pembaca display meter. Jawab HANYA dengan JSON yang diminta, tanpa penjelasan.";

    /// <summary>
    /// Ambil objek JSON pertama dari jawaban (toleran pagar kode markdown),
    /// terima angka maupun string angka. Mengembalikan 3 nilai (tanpa AVG)
    /// atau 4 nilai (dengan AVG); null kalau bentuknya tidak bisa dipakai.
    /// </summary>
    public static IReadOnlyList<double?>? ParseRows(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)]);
            if (!doc.RootElement.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return null;
            if (rows.GetArrayLength() != 3 && rows.GetArrayLength() != 4) return null;
            var list = new List<double?>();
            foreach (var el in rows.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var d) && double.IsFinite(d)) list.Add(d);
                else if (el.ValueKind == JsonValueKind.String) list.Add(MeterFormat.ParseDisplayString(el.GetString() ?? ""));
                else list.Add(null);
            }
            return list;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Format angka hasil AI untuk kolom edit (koma, tanpa nol ekor: 229,6 / 88,52 / 229).</summary>
    public static string FormatAiNumber(double value)
    {
        var s = value.ToString("F3", CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');
        return s.Replace('.', ',');
    }
}
