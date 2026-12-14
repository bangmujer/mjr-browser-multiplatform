using System.Windows;
using System.Windows.Media;
using Mjr.Core;

namespace Mjr.Windows;

/// <summary>
/// Bar progres per segmen (port SegmentBarView iOS): satu sel per
/// segmen, isi sel = fraksi segmen itu. Warna dari token tema
/// MjrAccent/MjrBorder/MjrMuted bila ada, fallback teal/abu.
/// Pemakaian: <c>new SegmentBarControl { Model = model }</c> lalu
/// panggil <see cref="Refresh"/> tiap JobsChanged (throttle manager
/// 250 ms sudah cukup).
/// </summary>
public sealed class SegmentBarControl : FrameworkElement
{
    public SegmentProgressModel? Model { get; set; }

    public SegmentBarControl()
    {
        Height = 8;
        MinWidth = 120;
    }

    public void Refresh() => InvalidateVisual();

    private Brush Brush(string key, Color fallback) =>
        TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var model = Model;
        var w = ActualWidth;
        var h = ActualHeight;
        if (model == null || w <= 0 || h <= 0) return;

        var track = Brush("MjrBorder", Color.FromRgb(0xD0, 0xD0, 0xD0));
        var fill = Brush("MjrAccent", Color.FromRgb(0x0F, 0x76, 0x6E));
        var failed = new SolidColorBrush(Color.FromRgb(0xD9, 0x2B, 0x2B));

        // Prefix resume (sudah ada sebelum segmen) digambar penuh di kiri.
        var x = 0.0;
        if (model.Total > 0 && model.Existing > 0)
        {
            var pw = w * model.Existing / model.Total;
            dc.DrawRectangle(fill, null, new Rect(0, 0, pw, h));
            x = pw;
        }

        var segments = model.Segments;
        if (segments.Count == 0) return;
        var gap = segments.Count > 1 ? 1.0 : 0.0;
        var cellW = (w - x - gap * (segments.Count - 1)) / segments.Count;
        if (cellW < 1) cellW = 1;
        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            var cx = x + i * (cellW + gap);
            dc.DrawRectangle(track, null, new Rect(cx, 0, cellW, h));
            var fw = cellW * seg.Fraction;
            if (fw > 0)
                dc.DrawRectangle(
                    seg.State == SegmentState.Failed ? failed : fill,
                    null, new Rect(cx, 0, fw, h));
        }
    }
}
