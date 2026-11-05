using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Islet.App.Themes;
using Islet.Core.Phone;
using Islet.Core.Tools;
using Islet.Platform.Phone;

namespace Islet.App.Phone;

/// <summary>
/// PHN-04/05: the PC side of a phone session. Opening it starts the session; it shows the QR, the
/// link, the PIN, the certificate fingerprint, the time left, progress and what arrived. It stays
/// open when the owner turns to the phone; Stop or closing it ends the session.
/// </summary>
public sealed class PhoneWindow : Window
{
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");

    private readonly PhoneService _phone;
    private readonly IslandPalette _palette;
    private readonly TransferDirection _direction;
    private readonly IReadOnlyList<OfferedFile> _offered;
    private readonly StackPanel _body = new();
    private string? _qrFor;
    private BitmapSource? _qr;

    private PhoneWindow(PhoneService phone, IslandPalette palette, TransferDirection direction, IReadOnlyList<OfferedFile> offered)
    {
        _phone = phone;
        _palette = palette;
        _direction = direction;
        _offered = offered;
        Title = direction == TransferDirection.Receive ? "Islet: receive from phone" : "Islet: send to phone";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = true;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Content = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(20),
            BorderBrush = palette.Stroke,
            BorderThickness = new Thickness(1),
            Child = _body,
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        _phone.Changed += OnChanged;
        Closed += async (_, _) =>
        {
            _phone.Changed -= OnChanged;
            Shown = null;
            await _phone.StopAsync();
        };
        Loaded += async (_, _) =>
        {
            Build();
            await _phone.StartAsync(_direction, _offered);
        };
    }

    public static PhoneWindow? Shown { get; private set; }

    /// <summary>Opens the window and starts a session; an open one is closed first.</summary>
    public static void Open(PhoneService phone, IslandPalette palette, TransferDirection direction, IReadOnlyList<OfferedFile> offered)
    {
        Shown?.Close();
        var window = new PhoneWindow(phone, palette, direction, offered);
        var area = SystemParameters.WorkArea;
        window.Left = area.Right - window.Width - 24;
        window.Top = area.Top + 80;
        Shown = window;
        window.Show();
    }

    private void OnChanged(object? sender, EventArgs e) => Build();

    private void Build()
    {
        _body.Children.Clear();
        var receive = _direction == TransferDirection.Receive;
        var header = new DockPanel { LastChildFill = true };
        var stop = Pill(_phone.Running ? "Stop" : "Close", Close);
        DockPanel.SetDock(stop, Dock.Right);
        header.Children.Add(stop);
        header.Children.Add(new TextBlock { Text = receive ? "Receive from phone" : "Send to phone", FontFamily = DisplayFont, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        _body.Children.Add(header);

        if (_phone.Problem is { } problem)
        {
            _body.Children.Add(Line(problem, 13, _palette.TextPrimary, top: 14));
            return;
        }

        if (_phone is not { Running: true, Server: { } server, Session: { } session })
        {
            _body.Children.Add(Line("Starting…", 13, _palette.TextSecondary, top: 14));
            return;
        }

        _body.Children.Add(Line(receive ? "1. Scan with your phone's camera.  2. If Chrome warns \"not private\", tap Advanced → Proceed.  3. Type the PIN." : "Scan with your phone, accept the warning, type the PIN, then tap Download.", 12.5, _palette.TextSecondary, top: 8));
        var link = server.Link.ToString();
        if (_qrFor != link)
        {
            _qrFor = link;
            _qr = QrCodes.Png(link, 8) is { } png ? Bitmap(png) : null;
        }

        // A new Image each time: the window is rebuilt every second, and an element can have only one parent.
        if (_qr is not null)
        {
            _body.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(10), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = new Image { Source = _qr, Width = 220, Height = 220 } });
        }

        _body.Children.Add(Line("PIN", 12, _palette.TextSecondary, top: 14, center: true));
        _body.Children.Add(new TextBlock { Text = $"{session.Pin[..3]} {session.Pin[3..]}", FontFamily = DisplayFont, FontSize = 40, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center });
        var left = session.Remaining;
        _body.Children.Add(Line(string.Create(CultureInfo.CurrentCulture, $"Ends in {(int)left.TotalMinutes}:{left.Seconds:00}  ·  {link.Split('?')[0]}"), 11.5, _palette.TextSecondary, top: 6, center: true));
        if (_phone.Fingerprint is { } fingerprint)
        {
            _body.Children.Add(Line($"Certificate {LanRules.Readable(fingerprint, 6)}…", 11, _palette.TextSecondary, top: 2, center: true));
        }

        if (session.WrongPins > 0)
        {
            _body.Children.Add(Line($"{session.WrongPins} wrong PIN{(session.WrongPins == 1 ? string.Empty : "s")}; the session locks at {TransferSession.MaxPinAttempts}.", 12, new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x5F)), top: 8, center: true));
        }

        if (_phone.Progress is { } progress)
        {
            _body.Children.Add(Line($"Receiving {progress}", 13, _palette.TextPrimary, top: 12));
        }

        if (!receive)
        {
            _body.Children.Add(Line(string.Create(CultureInfo.CurrentCulture, $"{_offered.Count} file{(_offered.Count == 1 ? string.Empty : "s")} offered · {_phone.Downloads} downloaded"), 12.5, _palette.TextSecondary, top: 12));
        }

        foreach (var file in _phone.Received.Reverse().Take(5))
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
            var show = Pill("Show", () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file.Path}\"") { UseShellExecute = false })?.Dispose());
            DockPanel.SetDock(show, Dock.Right);
            row.Children.Add(show);
            row.Children.Add(new TextBlock { Text = $"{Path.GetFileName(file.Path)}  ·  {file.Bytes / 1048576.0:0.0} MB", FontFamily = TextFont, FontSize = 12.5, Foreground = _palette.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            _body.Children.Add(row);
        }

        if (receive)
        {
            _body.Children.Add(Line($"Files are saved in {PhoneService.Inbox}", 11, _palette.TextSecondary, top: 12));
        }
    }

    private static BitmapImage Bitmap(byte[] png)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static TextBlock Line(string text, double size, Brush brush, double top, bool center = false) => new()
    {
        Text = text,
        FontFamily = TextFont,
        FontSize = size,
        Foreground = brush,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, top, 0, 0),
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
        TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
    };

    private Border Pill(string text, Action act)
    {
        var pill = new Border
        {
            Background = _palette.Raised,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(14, 5, 14, 5),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontFamily = TextFont, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary },
        };
        pill.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            act();
        };
        return pill;
    }
}
