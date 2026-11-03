using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Controls;
using Islet.Platform.Audio;

namespace Islet.App.Controls;

/// <summary>
/// CTL-17: one row per app playing through the speakers: icon, name, volume slider and mute. It
/// refreshes once a second while it's on screen (and never otherwise); a slider being dragged
/// isn't overwritten by the refresh.
/// </summary>
public sealed class MixerView : StackPanel
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private static readonly Dictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);

    private readonly IslandPalette _palette;
    private readonly DispatcherTimer _refresh;
    private readonly Dictionary<string, Row> _rows = [];
    private readonly TextBlock _empty;

    public MixerView(IslandPalette palette)
    {
        _palette = palette;
        _empty = new TextBlock { Text = "Nothing is playing sound.", FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, Margin = new Thickness(4, 6, 0, 0) };
        Children.Add(_empty);
        _refresh = UiTimers.Create(TimeSpan.FromSeconds(1), (_, _) => Refresh(), Dispatcher);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Refresh();
                UiTimers.Start(_refresh);
            }
            else
            {
                UiTimers.Stop(_refresh);
            }
        };
        Unloaded += (_, _) => UiTimers.Stop(_refresh);
    }

    public int AppCount => _rows.Count;

    public void Refresh()
    {
        var apps = Mixer.Group(AudioSessions.Snapshot());
        foreach (var gone in _rows.Keys.Except(apps.Select(a => a.Name)).ToList())
        {
            Children.Remove(_rows[gone].Panel);
            _rows.Remove(gone);
        }

        // Children: the empty line, then one row per app in the mixer's order.
        for (var i = 0; i < apps.Count; i++)
        {
            if (!_rows.TryGetValue(apps[i].Name, out var row))
            {
                row = new Row(this, apps[i]);
                _rows[apps[i].Name] = row;
            }

            row.Update(apps[i]);
            var at = Children.IndexOf(row.Panel);
            if (at != i + 1)
            {
                if (at >= 0)
                {
                    Children.RemoveAt(at);
                }

                Children.Insert(Math.Min(i + 1, Children.Count), row.Panel);
            }
        }

        _empty.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static ImageSource? IconFor(string? exe)
    {
        if (exe is null || !File.Exists(exe))
        {
            return null;
        }

        if (!Icons.TryGetValue(exe, out var image))
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                image = icon is null ? null : Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                image?.Freeze();
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or System.ComponentModel.Win32Exception)
            {
                image = null;
            }

            Icons[exe] = image;
        }

        return image;
    }

    private sealed class Row
    {
        private readonly Slider _slider;
        private readonly Button _mute;
        private readonly TextBlock _percent;
        private MixerApp _app;

        public Row(MixerView owner, MixerApp app)
        {
            _app = app;
            Panel = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

            var icon = IconFor(app.ExePath);
            UIElement badge = icon is not null
                ? new Image { Source = icon, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center }
                : new TextBlock { Text = app.Name == Mixer.SystemSoundsName ? "" : "", FontFamily = IconFont, FontSize = 15, Foreground = owner._palette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            Panel.Children.Add(badge);

            var name = new TextBlock { Text = app.Name, FontFamily = TextFont, FontSize = 12, Foreground = owner._palette.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 1);
            Panel.Children.Add(name);

            _slider = new Slider { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0), IsMoveToPointEnabled = true };
            IslandStyles.AccentSlider(_slider, owner._palette.Accent);
            System.Windows.Automation.AutomationProperties.SetName(_slider, $"{app.Name} volume");
            _slider.ValueChanged += (_, e) =>
            {
                if (_slider.IsMouseCaptureWithin || _slider.IsKeyboardFocusWithin)
                {
                    AudioSessions.SetVolume(_app.ProcessIds, (float)(e.NewValue / 100));
                    _percent!.Text = $"{e.NewValue:0}%";
                }
            };
            Grid.SetColumn(_slider, 2);
            Panel.Children.Add(_slider);

            _percent = new TextBlock { FontFamily = TextFont, FontSize = 11, Foreground = owner._palette.TextSecondary, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            Grid.SetColumn(_percent, 3);
            Panel.Children.Add(_percent);

            _mute = new Button { FontFamily = IconFont, FontSize = 13, Width = 28, Height = 26, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = owner._palette.TextPrimary, Cursor = System.Windows.Input.Cursors.Hand };
            _mute.Click += (_, _) => AudioSessions.SetMuted(_app.ProcessIds, !_app.Muted);
            Grid.SetColumn(_mute, 4);
            Panel.Children.Add(_mute);
        }

        public Grid Panel { get; }

        public void Update(MixerApp app)
        {
            _app = app;
            if (!_slider.IsMouseCaptureWithin)
            {
                _slider.Value = app.Percent;
                _percent.Text = $"{app.Percent}%";
            }

            _mute.Content = app.Muted ? "" : "";
            System.Windows.Automation.AutomationProperties.SetName(_mute, app.Muted ? $"Unmute {app.Name}" : $"Mute {app.Name}");
            Panel.Opacity = app.Playing ? 1 : 0.7;
        }
    }
}
