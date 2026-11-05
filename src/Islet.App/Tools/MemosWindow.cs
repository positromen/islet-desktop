using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Themes;

namespace Islet.App.Tools;

/// <summary>
/// TLS-18: the voice memos. Record or stop at the top; each memo plays, pauses, renames (type and
/// Enter) and deletes to the Recycle Bin. Esc or a click away closes; playback stops with it.
/// </summary>
public sealed class MemosWindow : Window
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly VoiceMemoService _memos;
    private readonly IslandPalette _palette;
    private readonly StackPanel _rows = new();
    private readonly Border _record = new();
    private readonly TextBlock _status;
    private readonly MediaPlayer _player = new();
    private string? _playing;
    private string? _renaming;
    private bool _closing;

    public MemosWindow(VoiceMemoService memos, IslandPalette palette)
    {
        _memos = memos;
        _palette = palette;
        Title = "Islet voice memos";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 400;
        Height = 440;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        _status = new TextBlock { FontFamily = TextFont, FontSize = 12, Foreground = palette.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 10, 0, 6) };
        _record.CornerRadius = new CornerRadius(16);
        _record.Padding = new Thickness(16, 8, 16, 8);
        _record.Cursor = Cursors.Hand;
        _record.HorizontalAlignment = HorizontalAlignment.Left;
        _record.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _ = _memos.ToggleAsync();
        };
        System.Windows.Automation.AutomationProperties.SetName(_record, "Record or stop");

        var title = new TextBlock { Text = "Voice memos", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = palette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        var top = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_record, Dock.Right);
        top.Children.Add(_record);
        top.Children.Add(title);

        var layout = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        layout.Children.Add(top);
        layout.Children.Add(_status);
        layout.Children.Add(new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(16),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = layout,
        };

        _player.MediaEnded += (_, _) =>
        {
            _playing = null;
            Refresh();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _renaming is null)
            {
                e.Handled = true;
                CloseQuietly();
            }
        };
        Deactivated += (_, _) => CloseQuietly();
        Loaded += (_, _) => Activate();
        _memos.Changed += OnChanged;
        Closed += (_, _) =>
        {
            _memos.Changed -= OnChanged;
            _player.Close();
        };
        Refresh();
    }

    /// <summary>The window on screen, if any (dev checks and the Tools tile toggle it).</summary>
    public static MemosWindow? Shown { get; private set; }

    public static void Toggle(VoiceMemoService memos, IslandPalette palette)
    {
        if (Shown is { } open)
        {
            open.CloseQuietly();
            return;
        }

        var window = new MemosWindow(memos, palette);
        var area = SystemParameters.WorkArea;
        window.Left = area.Left + ((area.Width - window.Width) / 2);
        window.Top = area.Top + 120;
        Shown = window;
        window.Closed += (_, _) => Shown = null;
        window.Show();
    }

    private void OnChanged(object? sender, EventArgs e) => Refresh();

    private void CloseQuietly()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        Close();
    }

    private void Refresh()
    {
        var recording = _memos.Recording;
        _record.Background = recording ? new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)) : new SolidColorBrush(_palette.Accent);
        _record.Child = new TextBlock
        {
            Text = recording ? "Stop" : "Record",
            FontFamily = TextFont,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = recording ? Brushes.White : _palette.OnAccent,
        };

        var memos = VoiceMemoService.List();
        _status.Text = _memos.Problem
            ?? (recording ? "Recording… the microphone closes when you press Stop." : memos.Count == 0 ? "No memos yet. Press Record to start one." : $"Saved in {VoiceMemoService.Folder}");
        _rows.Children.Clear();
        foreach (var memo in memos)
        {
            _rows.Children.Add(Row(memo));
        }
    }

    private Border Row(VoiceMemo memo)
    {
        var playing = string.Equals(_playing, memo.Path, StringComparison.OrdinalIgnoreCase);
        var play = Button(playing ? "" : "", icon: true, () =>
        {
            if (playing)
            {
                _player.Pause();
                _playing = null;
            }
            else
            {
                _player.Open(new Uri(memo.Path));
                _player.Play();
                _playing = memo.Path;
            }

            Refresh();
        });
        System.Windows.Automation.AutomationProperties.SetName(play, playing ? $"Pause {memo.Name}" : $"Play {memo.Name}");

        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(Button("Rename", icon: false, () =>
        {
            _renaming = memo.Path;
            Refresh();
        }));
        actions.Children.Add(Button("Delete", icon: false, () =>
        {
            if (playing)
            {
                _player.Close();
                _playing = null;
            }

            if (!_memos.Delete(memo))
            {
                _status.Text = "That memo is in use or can't be deleted.";
            }
        }));

        FrameworkElement name;
        if (string.Equals(_renaming, memo.Path, StringComparison.OrdinalIgnoreCase))
        {
            var box = new TextBox
            {
                Text = memo.Name,
                FontFamily = TextFont,
                FontSize = 13,
                Foreground = _palette.TextPrimary,
                CaretBrush = _palette.TextPrimary,
                Background = _palette.Raised,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 3, 6, 3),
            };
            System.Windows.Automation.AutomationProperties.SetName(box, "New name");
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    var problem = _memos.Rename(memo, box.Text);
                    _renaming = problem is null ? null : _renaming;
                    Refresh();
                    if (problem is not null)
                    {
                        _status.Text = problem;
                    }
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    _renaming = null;
                    Refresh();
                }
            };
            box.Loaded += (_, _) =>
            {
                box.Focus();
                box.SelectAll();
            };
            name = box;
        }
        else
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = memo.Name, FontFamily = TextFont, FontSize = 13.5, Foreground = _palette.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock
            {
                Text = string.Create(CultureInfo.CurrentCulture, $"{memo.Created:d MMM, HH:mm} · {memo.Bytes / 1024.0:0} KB"),
                FontFamily = TextFont,
                FontSize = 11,
                Foreground = _palette.TextSecondary,
            });
            name = text;
        }

        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(10, 0, 8, 0);
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(play, Dock.Left);
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(play);
        row.Children.Add(actions);
        row.Children.Add(name);
        return new Border { Child = row, Background = playing ? _palette.Raised : Brushes.Transparent, CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 4) };
    }

    private Border Button(string text, bool icon, Action act)
    {
        var button = new Border
        {
            Background = _palette.Raised,
            CornerRadius = new CornerRadius(12),
            Padding = icon ? new Thickness(8, 6, 8, 6) : new Thickness(10, 4, 10, 4),
            Margin = new Thickness(4, 0, 0, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontFamily = icon ? IslandFonts.Icons : TextFont,
                FontSize = icon ? 14 : 12,
                Foreground = _palette.TextPrimary,
            },
        };
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            act();
        };
        return button;
    }
}
