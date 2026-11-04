using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.App.Music;
using Islet.App.Themes;
using Islet.Core.Music;
using Islet.Platform.Media;

namespace Islet.App.Island.Modes;

/// <summary>Views that need the island palette (raised tiles, secondary text, accent).</summary>
public interface IPaletteAware
{
    void ApplyPalette(IslandPalette palette);
}

/// <summary>
/// The expanded Music mode (MUS-01…06, 10, 16): artwork, marquee title, artist and album, a
/// seekable progress bar, controls that follow what the app supports, and a session picker.
/// The progress timer runs only while this view is on screen and something plays.
/// </summary>
public sealed class MusicView : Grid, IPaletteAware
{
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly MusicService _music;
    private readonly Border _art = new() { Width = 76, Height = 76, CornerRadius = new CornerRadius(14), Cursor = Cursors.Hand };
    private readonly TextBlock _artGlyph = new() { Text = "", FontFamily = IconFont, FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas _titleClip = new() { Height = 22, ClipToBounds = true };
    private readonly TextBlock _title = new() { FontFamily = DisplayFont, FontSize = 17, FontWeight = FontWeights.SemiBold };
    private readonly TranslateTransform _marquee = new();
    private readonly TextBlock _subtitle = new() { FontFamily = TextFont, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
    private readonly Grid _bar = new() { Height = 16, Background = Brushes.Transparent, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Border _track = new() { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _elapsed = new() { FontFamily = TextFont, FontSize = 11 };
    private readonly TextBlock _total = new() { FontFamily = TextFont, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Border _previous;
    private readonly Border _playPause;
    private readonly Border _next;
    private readonly TextBlock _playGlyph = new();
    private readonly Border _picker;
    private readonly TextBlock _pickerText = new() { FontFamily = TextFont, FontSize = 12 };
    private readonly TextBlock _lyric = new() { FontFamily = TextFont, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), MinHeight = 18 };
    private readonly Border _lyricsToggle;
    private readonly TextBlock _lyricsToggleText = new() { FontFamily = TextFont, FontSize = 12, Text = "Lyrics" };
    private readonly StackPanel _empty = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Grid _content = new();
    private readonly DispatcherTimer _timer;
    private IslandPalette? _palette;
    private string? _marqueeFor;
    private bool _seeking;

    public MusicView(MusicService music, RenderLoop renderLoop)
    {
        _ = renderLoop;
        _music = music;
        _timer = UiTimers.Create(TimeSpan.FromMilliseconds(250), (_, _) => UpdateProgress(), Dispatcher);

        // Artwork (click = bring the player forward).
        var artGrid = new Grid();
        artGrid.Children.Add(_artGlyph);
        _art.Child = artGrid;
        _art.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_music.Current is { } s)
            {
                AppActivator.Activate(s.Id[..s.Id.LastIndexOf('#')]);
            }
        };
        System.Windows.Automation.AutomationProperties.SetName(_art, "Show the player");

        // Title, subtitle, progress.
        _title.RenderTransform = _marquee;
        _titleClip.Children.Add(_title);
        _bar.Children.Add(_track);
        _bar.Children.Add(_fill);
        _bar.Cursor = Cursors.Hand;
        _bar.MouseLeftButtonDown += (_, e) => BeginSeek(e);
        _bar.MouseMove += (_, e) =>
        {
            if (_seeking)
            {
                ShowSeek(e.GetPosition(_bar).X);
            }
        };
        _bar.MouseLeftButtonUp += (_, e) => EndSeek(e);
        var times = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        times.Children.Add(_elapsed);
        times.Children.Add(_total);
        foreach (var t in new[] { _elapsed, _total })
        {
            System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        }

        var info = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(_titleClip);
        info.Children.Add(_subtitle);
        info.Children.Add(_bar);
        info.Children.Add(times);

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.Children.Add(_art);
        SetColumn(info, 1);
        top.Children.Add(info);

        // Controls.
        _previous = Button("", "Previous track", () => _ = _music.PreviousAsync());
        _playPause = Button(string.Empty, "Play or pause", () => _ = _music.TogglePlayPauseAsync(), _playGlyph);
        _next = Button("", "Next track", () => _ = _music.NextAsync());
        _picker = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 12, 5), Cursor = Cursors.Hand, Child = _pickerText, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _picker.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            ShowPicker();
        };
        System.Windows.Automation.AutomationProperties.SetName(_picker, "Choose the player");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(_previous);
        buttons.Children.Add(_playPause);
        buttons.Children.Add(_next);
        _lyricsToggle = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 12, 5), Cursor = Cursors.Hand, Child = _lyricsToggleText, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        _lyricsToggle.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _music.SetLyricsEnabled(!_music.LyricsEnabled);
        };
        System.Windows.Automation.AutomationProperties.SetName(_lyricsToggle, "Show synced lyrics");
        var controls = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        controls.Children.Add(_lyricsToggle);
        controls.Children.Add(buttons);
        controls.Children.Add(_picker);

        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _content.Children.Add(top);
        SetRow(_lyric, 1);
        _content.Children.Add(_lyric);
        SetRow(controls, 2);
        _content.Children.Add(controls);
        _content.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_content);
        Children.Add(_empty);

        Loaded += (_, _) =>
        {
            _music.Changed += OnMusicChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            _music.Changed -= OnMusicChanged;
            UiTimers.Stop(_timer);
        };
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _palette = palette;
        _artGlyph.Foreground = palette.TextSecondary;
        _title.Foreground = palette.TextPrimary;
        _subtitle.Foreground = palette.TextSecondary;
        _elapsed.Foreground = palette.TextSecondary;
        _total.Foreground = palette.TextSecondary;
        _track.Background = palette.Raised;
        _pickerText.Foreground = palette.TextSecondary;
        _picker.Background = palette.Raised;
        _lyric.Foreground = palette.TextPrimary;
        foreach (var b in new[] { _previous, _playPause, _next })
        {
            ((TextBlock)b.Child).Foreground = palette.TextPrimary;
        }

        _empty.Children.Clear();
        _empty.Children.Add(new TextBlock { Text = "Nothing playing", FontFamily = DisplayFont, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = palette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
        _empty.Children.Add(new TextBlock { Text = "Start music in any app to see it here.", FontFamily = TextFont, FontSize = 13, Foreground = palette.TextSecondary, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
        Refresh();
    }

    private Border Button(string glyph, string name, Action click, TextBlock? glyphBlock = null)
    {
        var text = glyphBlock ?? new TextBlock();
        text.Text = glyph.Length > 0 ? glyph : text.Text;
        text.FontFamily = IconFont;
        text.FontSize = 16;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        var button = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = text, Margin = new Thickness(6, 0, 6, 0) };
        button.MouseEnter += (_, _) => button.Background = _palette?.Raised ?? Brushes.Transparent;
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (button.IsEnabled)
            {
                click();
            }
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    private void OnMusicChanged(object? sender, EventArgs e) => Refresh();

    private void Refresh()
    {
        if (_palette is null)
        {
            return;
        }

        var session = _music.Current;
        var has = session is not null && !session.Track.IsEmpty;
        _content.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        if (!has)
        {
            UiTimers.Stop(_timer);
            return;
        }

        var track = session!.Track;
        _title.Text = track.Title;
        _subtitle.Text = string.Join(" · ", new[] { track.Artist, track.Album }.Where(t => !string.IsNullOrWhiteSpace(t)));
        // An image brush on the rounded border clips the artwork to its corners.
        _art.Background = _music.CurrentArtwork?.Image is { } image
            ? new ImageBrush(image) { Stretch = Stretch.UniformToFill }
            : _palette.Raised;
        _artGlyph.Visibility = _music.CurrentArtwork is null ? Visibility.Visible : Visibility.Collapsed;
        _fill.Background = new SolidColorBrush(_music.CurrentArtwork?.Accent ?? _palette.Accent);

        _playGlyph.Text = session.IsPlaying ? "" : "";
        SetEnabled(_previous, session.Controls.HasFlag(MediaControls.Previous));
        SetEnabled(_next, session.Controls.HasFlag(MediaControls.Next));
        SetEnabled(_playPause, session.Controls.HasFlag(MediaControls.PlayPause));
        _bar.Cursor = session.Controls.HasFlag(MediaControls.Seek) ? Cursors.Hand : Cursors.Arrow;

        var others = _music.Snapshot.Sessions.Count;
        _picker.Visibility = others > 1 ? Visibility.Visible : Visibility.Collapsed;
        _pickerText.Text = $"{session.AppName}  ";
        _pickerText.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe Fluent Icons, Segoe UI");

        _lyricsToggle.Background = _music.LyricsEnabled ? new SolidColorBrush(_palette.Accent) : _palette.Raised;
        _lyricsToggleText.Foreground = _music.LyricsEnabled ? _palette.OnAccent : _palette.TextSecondary;
        _lyricsToggleText.Text = _music.LyricsEnabled ? "Lyrics on" : "Lyrics";

        UpdateProgress();
        if (session.IsPlaying && IsLoaded)
        {
            UiTimers.Start(_timer);
        }
        else
        {
            UiTimers.Stop(_timer);
        }

        UpdateMarquee();
    }

    private static void SetEnabled(Border button, bool enabled)
    {
        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : 0.35;
    }

    private void UpdateProgress()
    {
        if (_seeking || _music.Current is not { Timeline: { } timeline } session)
        {
            return;
        }

        var position = timeline.PositionAt(DateTimeOffset.Now, session.IsPlaying);
        var fraction = timeline.HasDuration ? (position - timeline.Start) / timeline.Duration : 0;
        _fill.Width = Math.Clamp(fraction, 0, 1) * Math.Max(0, _bar.ActualWidth);
        _elapsed.Text = Format(position - timeline.Start);
        _total.Text = timeline.HasDuration ? Format(timeline.Duration) : string.Empty;

        // MUS-08: the line being sung now; plain or missing lyrics say so quietly.
        var lyrics = _music.CurrentLyrics;
        _lyric.Text = !_music.LyricsEnabled ? string.Empty
            : lyrics.IsSynced ? lyrics.LineAt(position - timeline.Start)?.Text ?? "♪"
            : lyrics.Instrumental ? "Instrumental"
            : lyrics.Plain is not null ? "Lyrics aren't synced for this track"
            : "No lyrics";
    }

    /// <summary>MUS-02: long titles scroll slowly back and forth; short ones stay still.</summary>
    private void UpdateMarquee()
    {
        _titleClip.Width = Math.Max(0, ((FrameworkElement)_titleClip.Parent).ActualWidth);
        _title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var overflow = _title.DesiredSize.Width - _titleClip.Width;
        var key = $"{_title.Text}|{Math.Round(overflow)}";
        if (key == _marqueeFor)
        {
            return;
        }

        _marqueeFor = key;
        _marquee.BeginAnimation(TranslateTransform.XProperty, null);
        _marquee.X = 0;
        if (overflow <= 4 || _titleClip.Width <= 0)
        {
            return;
        }

        var seconds = Math.Max(3, overflow / 30);
        var scroll = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        scroll.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        scroll.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
        scroll.KeyFrames.Add(new EasingDoubleKeyFrame(-overflow - 8, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + seconds)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        scroll.KeyFrames.Add(new EasingDoubleKeyFrame(-overflow - 8, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4 + seconds))));
        scroll.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(4 + (2 * seconds))), new SineEase { EasingMode = EasingMode.EaseInOut }));
        _marquee.BeginAnimation(TranslateTransform.XProperty, scroll);
    }

    private void BeginSeek(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_music.Current?.Controls.HasFlag(MediaControls.Seek) != true)
        {
            return;
        }

        _seeking = true;
        _bar.CaptureMouse();
        ShowSeek(e.GetPosition(_bar).X);
    }

    private void ShowSeek(double x) =>
        _fill.Width = Math.Clamp(x, 0, _bar.ActualWidth);

    private void EndSeek(MouseButtonEventArgs e)
    {
        if (!_seeking)
        {
            return;
        }

        _seeking = false;
        _bar.ReleaseMouseCapture();
        e.Handled = true;
        if (_music.Current?.Timeline is { HasDuration: true } t && _bar.ActualWidth > 0)
        {
            var fraction = Math.Clamp(e.GetPosition(_bar).X / _bar.ActualWidth, 0, 1);
            _ = _music.SeekAsync(t.Start + (t.Duration * fraction));
        }
    }

    private void ShowPicker()
    {
        var menu = new ContextMenu { PlacementTarget = _picker };
        foreach (var session in _music.Snapshot.Sessions)
        {
            var label = session.Track.IsEmpty ? session.AppName : $"{session.AppName}: {session.Track.Title}";
            var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = session.Id == _music.Current?.Id };
            var id = session.Id;
            item.Click += (_, _) => _music.Pick(id);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private static string Format(TimeSpan t) => t.TotalHours >= 1
        ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
