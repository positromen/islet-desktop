using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Islet.App.Themes;
using Islet.Core.Activities;

namespace Islet.App.Island;

/// <summary>
/// The prototype's banner rows, drawn in place of the one-line peek: agent done (green check,
/// project, "Done", time taken), tool failed (red mark, project, what failed, "Open"), battery (a
/// charge sweep, the state, the percentage), volume (a bar and the number) and Now playing (the
/// cover, "Now playing" in the track's colour and the title; the island's own bars sit at the end).
/// Drawn, not composed of elements, so a banner costs one visual.
/// </summary>
public sealed class BannerRow : FrameworkElement
{
    private static readonly Typeface Text = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface TextBold = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface Heavy = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface Icons = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly SolidColorBrush Ink = Brush(ActivityBanner.Ink);
    private static readonly SolidColorBrush Muted = Brush(ActivityBanner.Muted);
    private static readonly SolidColorBrush Green = Brush(ActivityBanner.Green);
    private static readonly SolidColorBrush Red = Brush(ActivityBanner.Red);
    private static readonly SolidColorBrush Black = Brush("#000000");
    private static readonly SolidColorBrush Track = Brush("#1E2026");
    private static readonly LinearGradientBrush Charge = Frozen(new LinearGradientBrush(Color.FromArgb(10, 52, 199, 123), Color.FromArgb(82, 52, 199, 123), 0));

    private ActivityBanner? _banner;
    private string? _glyph;
    private SolidColorBrush _accent = Ink;
    private ImageSource? _art;

    public BannerRow() => IsHitTestVisible = false;

    public ActivityBanner? Banner => _banner;

    /// <summary>What to draw; <paramref name="glyph"/> is the activity's own (battery level, volume).</summary>
    public void Show(ActivityBanner? banner, string? glyph, Color accent, ImageSource? art)
    {
        _banner = banner;
        _glyph = glyph;
        _accent = Brush(accent);
        _art = art;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (_banner is not { } banner || ActualWidth < 40)
        {
            return;
        }

        var w = ActualWidth;
        var mid = ActualHeight / 2;
        switch (banner.Kind)
        {
            case BannerKind.AgentDone or BannerKind.AgentFailed:
                {
                    var done = banner.Kind == BannerKind.AgentDone;
                    drawingContext.DrawEllipse(done ? Green : Red, null, new Point(9 + 11, mid), 11, 11);
                    var mark = done ? Line("", Icons, 12, Black) : Line("!", Heavy, 14, Black);
                    Draw(drawingContext, mark, 20 - (mark.Width / 2), mid);
                    var trailing = banner.Trailing is { } t ? Line(t, done ? Text : TextBold, 12, done ? Muted : Red) : null;
                    var right = w - 16 - (trailing?.Width ?? 0);
                    var x = Row(drawingContext, banner, 41, mid, right - 10);
                    if (trailing is not null && x < right)
                    {
                        Draw(drawingContext, trailing, right, mid);
                    }

                    break;
                }

            case BannerKind.Battery:
                {
                    var color = banner.Charging ? Green : banner.Level <= 0.2 ? Red : Ink;
                    if (banner.Charging && banner.Level is { } level)
                    {
                        drawingContext.DrawRectangle(Charge, null, new Rect(0, 0, w * Math.Clamp(level, 0, 1), ActualHeight));
                    }

                    if (_glyph is { Length: > 0 } glyph)
                    {
                        Draw(drawingContext, Line(glyph, Icons, 18, color), 12, mid);
                    }

                    var trailing = banner.Trailing is { } t ? Line(t, TextBold, 12, color) : null;
                    var right = w - 16 - (trailing?.Width ?? 0);
                    Row(drawingContext, banner, 42, mid, right - 10);
                    if (trailing is not null)
                    {
                        Draw(drawingContext, trailing, right, mid);
                    }

                    break;
                }

            case BannerKind.Volume:
                {
                    if (_glyph is { Length: > 0 } glyph)
                    {
                        Draw(drawingContext, Line(glyph, Icons, 16, Ink), 14, mid);
                    }

                    var number = Line(banner.Trailing ?? string.Empty, Text, 12, Ink);
                    var barLeft = 44.0;
                    var barRight = w - 16 - 26;
                    if (barRight > barLeft)
                    {
                        var bar = new Rect(barLeft, mid - 2.5, barRight - barLeft, 5);
                        drawingContext.DrawRoundedRectangle(Track, null, bar, 2.5, 2.5);
                        var fill = bar with { Width = bar.Width * Math.Clamp(banner.Level ?? 0, 0, 1) };
                        if (fill.Width > 0)
                        {
                            drawingContext.DrawRoundedRectangle(Ink, null, fill, 2.5, 2.5);
                        }
                    }

                    Draw(drawingContext, number, w - 16 - number.Width, mid);
                    break;
                }

            case BannerKind.NowPlaying:
                {
                    var cover = new Rect(8, mid - 15, 30, 30);
                    if (_art is not null)
                    {
                        drawingContext.PushClip(new RectangleGeometry(cover, 9, 9));
                        drawingContext.DrawImage(_art, cover);
                        drawingContext.Pop();
                    }
                    else
                    {
                        drawingContext.DrawRoundedRectangle(_accent, null, cover, 9, 9);
                        Draw(drawingContext, Line("", Icons, 14, Black), cover.Left + 8, mid);
                    }

                    // The island's bars sit at the right end; the text stops short of them.
                    var room = w - 48 - 44;
                    var label = Line("Now playing", Heavy, 11, _accent, room);
                    var title = Line(banner.Name, TextBold, 12, Ink, room);
                    drawingContext.DrawText(label, new Point(48, mid - label.Height + 1));
                    drawingContext.DrawText(title, new Point(48, mid - 1));
                    break;
                }

            default:
                break;
        }
    }

    // Bold name then grey detail, stopping at maxRight; returns where the text ended.
    private double Row(DrawingContext dc, ActivityBanner banner, double x, double mid, double maxRight)
    {
        var name = Line(banner.Name, TextBold, 12, Ink, Math.Max(10, maxRight - x));
        Draw(dc, name, x, mid);
        x += name.WidthIncludingTrailingWhitespace + 10;
        if (banner.Detail is { } detail && maxRight - x > 24)
        {
            var grey = Line(detail, Text, 12, Muted, maxRight - x);
            Draw(dc, grey, x, mid);
            x += grey.WidthIncludingTrailingWhitespace;
        }

        return x;
    }

    private static void Draw(DrawingContext dc, FormattedText text, double x, double mid) =>
        dc.DrawText(text, new Point(x, mid - (text.Height / 2)));

    private FormattedText Line(string text, Typeface face, double size, Brush brush, double maxWidth = double.PositiveInfinity)
    {
        var line = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (!double.IsPositiveInfinity(maxWidth))
        {
            line.MaxTextWidth = Math.Max(1, maxWidth);
        }

        return line;
    }

    private static SolidColorBrush Brush(string hex) => Brush(IslandPalette.ParseColor(hex, Colors.White));

    private static SolidColorBrush Brush(Color color) => Frozen(new SolidColorBrush(color));

    private static T Frozen<T>(T brush)
        where T : Freezable
    {
        brush.Freeze();
        return brush;
    }
}
