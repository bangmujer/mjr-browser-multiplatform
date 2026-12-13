using System.Windows;
using System.Windows.Controls;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Layar konfirmasi baca meter, tahap E1 (port Android MeterOcrFlow):
/// 3 kolom fasa yang bisa diedit + AVG opsional yang HANYA dicek dan
/// tidak pernah diisi ke form. "Isi ke form" BARU memanggil callback
/// dengan tepat 3 string hasil aturan format (MeterFormat) — AVG tidak
/// pernah ikut. Batal / tutup dialog = callback selesai (JS melepas
/// simpanan file asli + mengaktifkan lagi tombol "Baca meter").
///
/// Yang BELUM ada di tahap ini (jangan diklaim ada):
/// - OCR on-device: MeterOcrEngine.Available = false. Kolom fasa
///   dimulai kosong; pengguna mengetiknya dari display.
/// - Kamera: type=capture membuka dialog yang sama dengan kolom kosong
///   + catatan. Tidak ada pemindai kamera baru di tahap ini.
/// - Fallback AI HANYA lewat ketukan tombol "Baca pakai AI",
///   memakai AiClient provider aktif + kunci pengguna di tab AI.
///   Yang dikirim hanya salinan foto di memori (byte asli apa adanya,
///   tanpa resize di desktop — tidak ada pustaka gambar ringan lintas
///   platform). Tanpa ketukan itu, tidak ada jaringan dari alur ini.
/// - Pratinjau foto belum ada di dialog desktop (tidak ada pola
///   decode gambar yang terbukti compile di repo ini).
/// Foto bukti TIDAK PERNAH diubah; alur upload halaman tidak disentuh.
/// </summary>
public sealed class MeterConfirmWindow : Window
{
    private readonly MeterRequest _request;
    private readonly bool _isVoltage;
    private readonly byte[]? _photoBytes;
    private readonly Action<IReadOnlyList<string>> _onFill;
    private readonly Action _onDone;
    private bool _settled;

    private readonly TextBox _phaseA = new() { Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBox _phaseB = new() { Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBox _phaseC = new() { Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBox _avgBox = new() { Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
    private readonly Button _aiButton;

    public MeterConfirmWindow(
        MeterRequest request,
        byte[]? photoBytes,
        Action<IReadOnlyList<string>> onFill,
        Action onDone)
    {
        _request = request;
        _photoBytes = photoBytes;
        _onFill = onFill;
        _onDone = onDone;
        _isVoltage = MeterFormat.IsVoltageTitle(request.Title);

        Title = "Periksa angka meter" + (_isVoltage ? " (tegangan)" : "");
        Width = 460;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Thickness(20) };
        root.Children.Add(new TextBlock
        {
            Text = request.Type == "photo"
                ? "Tahap E1: belum ada OCR on-device di desktop (tidak ada model RowNet di build ini). Foto diterima di memori saja, tidak disimpan. Ketik 3 angka dari display, atau ketuk \"Baca pakai AI\" di bawah (hanya salinan foto yang dikirim, atas ketukanmu)."
                : "Tahap E1: kamera belum tersedia untuk baca meter di desktop. Pilih dulu foto Site Photo di kartu ini lalu ketuk \"Baca meter\" lagi, atau ketik 3 angka dari display di bawah.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            Margin = new Thickness(0, 0, 0, 12),
        });
        if (photoBytes != null)
        {
            root.Children.Add(new TextBlock
            {
                Text = $"Foto di memori: {photoBytes.Length / 1024} KB (tidak disimpan, tidak diubah).",
                TextWrapping = TextWrapping.Wrap,
                Foreground = System.Windows.Media.Brushes.Gray,
                Margin = new Thickness(0, 0, 0, 12),
            });
        }

        AddLabelled(root, "Fasa A", "mis. 88,52", _phaseA);
        AddLabelled(root, "Fasa B", "mis. 88,52", _phaseB);
        AddLabelled(root, "Fasa C", "mis. 88,52", _phaseC);
        AddLabelled(root, "AVG (opsional — hanya dicek, TIDAK diisi ke form)", "kosongkan kalau layar tidak menampilkan AVG", _avgBox);
        root.Children.Add(_status);

        _phaseA.TextChanged += (_, _) => RefreshStatus();
        _phaseB.TextChanged += (_, _) => RefreshStatus();
        _phaseC.TextChanged += (_, _) => RefreshStatus();
        _avgBox.TextChanged += (_, _) => RefreshStatus();

        _aiButton = new Button
        {
            Content = "Baca pakai AI (hanya salinan foto)",
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 4, 0, 0),
            Visibility = photoBytes != null ? Visibility.Visible : Visibility.Collapsed,
        };
        _aiButton.Click += OnAiButtonClick;
        root.Children.Add(_aiButton);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var fillBtn = new Button { Content = "Isi ke form", Padding = new Thickness(16, 4, 16, 4) };
        fillBtn.Click += (_, _) => OnFillClicked();
        var cancelBtn = new Button { Content = "Batal", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(8, 0, 0, 0) };
        cancelBtn.Click += (_, _) => Close();
        row.Children.Add(fillBtn);
        row.Children.Add(cancelBtn);
        root.Children.Add(row);

        Content = new ScrollViewer { Content = root };
        Closed += (_, _) => NotifyDone();
        RefreshStatus();
    }

    private static void AddLabelled(StackPanel root, string label, string hint, TextBox box)
    {
        root.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold });
        box.ToolTip = hint;
        root.Children.Add(box);
    }

    private void RefreshStatus()
    {
        var raw = new[] { _phaseA.Text, _phaseB.Text, _phaseC.Text };
        var phases = raw.Select(MeterFormat.ParseDisplayString).ToList();
        if (phases.Any(p => p == null))
        {
            _status.Text = "Isi ketiga kolom fasa dengan angka dulu.";
            return;
        }
        var avgText = _avgBox.Text.Trim();
        if (avgText.Length == 0)
        {
            _status.Text = "AVG kosong — cek AVG dilewati (layar 3 baris / belum ada pembacaan). Periksa angkanya, lalu isi ke form.";
            return;
        }
        var avg = MeterFormat.ParseDisplayString(avgText);
        if (avg == null)
        {
            _status.Text = "AVG bukan angka — cek AVG dilewati.";
            return;
        }
        // Cek atas nilai PRESISI PENUH, sebelum pemotongan tampil.
        var reading = new MeterReading(
            phases.Select(p => p!.Value).ToList(), raw.ToList(), avg, null, MeterAvgStatus.Unverified);
        var normalized = MeterFormat.Normalized(reading, _isVoltage);
        var mean = normalized.Phases.Sum() / 3.0;
        _status.Text = MeterFormat.AvgMatches(normalized.Phases, avg, raw)
            ? $"Cocok dengan AVG ✓ (rata-rata {MeterFormat.DisplayString(mean)} = AVG {MeterFormat.DisplayString(avg.Value)})."
            : $"Rata-rata {MeterFormat.DisplayString(mean)} ≠ AVG {MeterFormat.DisplayString(avg.Value)} — periksa lagi angkanya sebelum mengisi.";
    }

    private void OnFillClicked()
    {
        var raw = new[] { _phaseA.Text, _phaseB.Text, _phaseC.Text };
        var phases = raw.Select(MeterFormat.ParseDisplayString).ToList();
        if (phases.Any(p => p == null))
        {
            _status.Text = "Isi ketiga kolom fasa dengan angka dulu.";
            return;
        }
        var avgText = _avgBox.Text.Trim();
        var avg = avgText.Length == 0 ? null : MeterFormat.ParseDisplayString(avgText);
        var reading = new MeterReading(
            phases.Select(p => p!.Value).ToList(), raw.ToList(), avg, null, MeterAvgStatus.Unverified);
        var fill = MeterFormat.FillStrings(reading, _isVoltage);
        if (fill.Count != 3)
        {
            _status.Text = "Bacaan tidak lengkap — tidak ada yang diisi ke form. Periksa angkanya.";
            return;
        }
        if (_settled) return;
        _settled = true;
        _onFill(fill);
        Close();
    }

    private async void OnAiButtonClick(object sender, RoutedEventArgs e)
    {
        if (_photoBytes == null) return;
        _aiButton.IsEnabled = false;
        _status.Text = "Meminta AI membaca foto… (provider + kunci dari tab AI.)";
        try
        {
            using var client = new AiClient(AiSettings.Load());
            var result = await client.ChatAsync(
                new[]
                {
                    new AiMessage { Role = "user", Content = MeterAiResponse.Prompt },
                },
                systemPrompt: MeterAiResponse.SystemPrompt,
                attachment: AiAttachment.FromImageBytes("display.jpg", "image/jpeg", _photoBytes));
            var rows = MeterAiResponse.ParseRows(result.Text)
                ?? throw new InvalidOperationException("AI tidak mengembalikan baris angka. Periksa fotonya atau edit manual.");
            var phases = new[] { rows[0], rows[1], rows[2] };
            if (phases.Any(p => p == null))
            {
                throw new InvalidOperationException("AI tidak membaca semua baris fasa. Periksa fotonya atau edit manual.");
            }
            _phaseA.Text = MeterAiResponse.FormatAiNumber(phases[0]!.Value);
            _phaseB.Text = MeterAiResponse.FormatAiNumber(phases[1]!.Value);
            _phaseC.Text = MeterAiResponse.FormatAiNumber(phases[2]!.Value);
            if (rows.Count == 4 && rows[3] != null)
            {
                _avgBox.Text = MeterAiResponse.FormatAiNumber(rows[3]!.Value);
            }
            RefreshStatus();
        }
        catch (Exception ex)
        {
            _status.Text = "AI gagal: " + ex.Message;
        }
        finally
        {
            _aiButton.IsEnabled = true;
        }
    }

    private void NotifyDone()
    {
        if (_settled) return;
        _settled = true;
        _onDone();
    }
}
