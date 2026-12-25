using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Speicherlupe.Core;

namespace Speicherlupe.App;

/// <summary>Ein dünner Balken: Anteil am Ganzen, Füllung und Spur.</summary>
public sealed class ShareBar : FrameworkElement
{
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(ShareBar), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(ShareBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(ShareBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        double w = ActualWidth, h = ActualHeight, r = h / 2;
        if (w <= 0 || h <= 0) return;
        drawing.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        if (Share > 0) drawing.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Clamp(w * Share, h, w), h), r, r);
    }
}

public sealed record Segment(string Name, long Size, double Share, Brush Fill);

/// <summary>Der große Balken: ein Ganzes, in seine Teile zerlegt. Nennt jeden Teil beim Überfahren.</summary>
public sealed class SegmentBar : FrameworkElement
{
    private const double Gap = 2, Radius = 4;
    private IReadOnlyList<Segment> _segments = [];
    private readonly List<(Rect Rect, Segment Segment)> _hit = [];
    private readonly ToolTip _tip = new();

    public SegmentBar() { Height = 28; ToolTip = _tip; ToolTipService.SetInitialShowDelay(this, 0); ToolTipService.SetShowDuration(this, 60000); }

    public void Show(IReadOnlyList<Segment> segments)
    {
        _segments = segments;
        System.Windows.Automation.AutomationProperties.SetName(this, "Aufteilung: " + string.Join(", ", segments.Select(s => $"{s.Name} {Texts.Size(s.Size)}")));
        InvalidateVisual();
    }

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext drawing)
    {
        _hit.Clear();
        var shown = _segments.Where(s => s.Share > 0).ToList();
        if (shown.Count == 0 || ActualWidth <= 0) return;
        const double least = 3;
        var space = ActualWidth - Gap * (shown.Count - 1);
        var spare = Math.Max(0, space - least * shown.Count);
        var total = shown.Sum(s => s.Share);
        double x = 0;
        foreach (var segment in shown)
        {
            var width = least + spare * segment.Share / total;
            var rect = new Rect(x, 0, width, ActualHeight);
            var radius = Math.Min(Radius, width / 2);
            drawing.DrawRoundedRectangle(segment.Fill, null, rect, radius, radius);
            var text = new FormattedText(Texts.Percent(segment.Share), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12.5, InkOn(segment.Fill), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (text.Width + 16 <= width) drawing.DrawText(text, new Point(x + 8, (ActualHeight - text.Height) / 2));
            _hit.Add((new Rect(x - Gap / 2, 0, width + Gap, ActualHeight), segment));
            x += width + Gap;
        }
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        foreach (var (rect, segment) in _hit)
            if (rect.Contains(at)) { _tip.Content = $"{segment.Name}: {Texts.Size(segment.Size)} ({Texts.Percent(segment.Share)})"; return; }
    }

    private static SolidColorBrush InkOn(Brush fill)
    {
        static double Linear(byte part) { var c = part / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var color = ((SolidColorBrush)fill).Color;
        var light = 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        return light > 0.24 ? Look.Brush("#191919") : Look.Brush("#ffffff");
    }
}
