using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Islet.App.Motion;
using Islet.App.Pet;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Pet;

namespace Islet.App.Island.Modes;

/// <summary>
/// The Pet tab (the prototype called it "Shin"): the moods the pet shows for what the island announces, as tiles.
/// Tap one and the real pet on the taskbar wears it for a few seconds; the tile of the pose he
/// shows now is ringed.
/// </summary>
public sealed class PetModule(Func<PetController> pet) : IIslandModule
{
    public string Id => "pet";

    public string Title => "Pet";

    public string Glyph => "";

    public int Order => 4;

    public double ExpandedHeight => 200;

    public string PeekSummary => "Tap a mood to preview it";

    public object CreateExpandedView() => new PetMoodsView(pet);

    public void Activate()
    {
        // The view refreshes itself while on screen.
    }

    public void Deactivate()
    {
        // Nothing runs while the tab is closed.
    }
}

/// <summary>Eight mood tiles (pose, name); tapping previews the pose on the pet.</summary>
public sealed class PetMoodsView : StackPanel, IPaletteAware
{
    /// <summary>The prototype's eight moods: (pose, label, when he shows it).</summary>
    public static readonly (string Clip, string Label, string When)[] Moods =
    [
        ("wave", "Wave", "Hover / hello"),
        ("joy", "Jump", "Task finished"),
        ("laptop", "Laptop", "Agent working"),
        ("sweat", "Sweat", "Needs you · high CPU"),
        ("dizzy", "Dizzy", "Tool failed"),
        ("charger", "Charger", "Plugged in"),
        ("droop", "Droop", "Low battery · paused"),
        ("dance", "Dance", "Music playing"),
    ];

    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    private static readonly SolidColorBrush Tile = Frozen(0x16, 0x18, 0x1D);
    private static readonly SolidColorBrush TileOn = Frozen(0x23, 0x26, 0x2D);
    private static readonly SolidColorBrush Label = Frozen(0xB4, 0xBA, 0xC4);
    private static readonly Dictionary<string, BitmapSource?> Images = [];

    private readonly Func<PetController> _pet;
    private readonly DispatcherTimer _timer;
    private readonly List<(string Clip, Border Tile)> _tiles = [];
    private IslandPalette? _palette;

    public PetMoodsView(Func<PetController> pet)
    {
        _pet = pet;
        Margin = new Thickness(0, 10, 0, 0);
        _timer = UiTimers.Create(TimeSpan.FromSeconds(0.5), (_, _) => Highlight(), Dispatcher);
        Loaded += (_, _) => UiTimers.Start(_timer);
        Unloaded += (_, _) => UiTimers.Stop(_timer);
    }

    public void ApplyPalette(IslandPalette palette)
    {
        _palette = palette;
        Build();
    }

    private void Build()
    {
        if (_palette is not { } p)
        {
            return;
        }

        Children.Clear();
        _tiles.Clear();
        var grid = new UniformGrid { Columns = Moods.Length, Rows = 1 };
        var character = _pet().Character is SpriteClips.ShinChanClassic ? SpriteClips.ShinChanClassic : SpriteClips.ShinChan;
        foreach (var (clip, label, when) in Moods)
        {
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6) };
            if (Image(character, clip) is { } image)
            {
                content.Children.Add(new Image { Source = image, Height = 54, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center });
            }

            content.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(2, 4, 2, 0), Child = new TextBlock { Text = label, FontFamily = TextFont, FontSize = 10.5, Foreground = Label } });
            var tile = new Border
            {
                Height = 86,
                Margin = new Thickness(3, 0, 3, 0),
                CornerRadius = new CornerRadius(14),
                Background = Tile,
                Child = content,
                Cursor = Cursors.Hand,
                ToolTip = when,
            };
            RenderOptions.SetBitmapScalingMode(tile, BitmapScalingMode.HighQuality);
            System.Windows.Automation.AutomationProperties.SetName(tile, $"Preview {label}");
            var pose = clip;
            tile.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true; // Not a click on the island card.
                _pet().React(pose, 4);
                Highlight();
            };
            _tiles.Add((clip, tile));
            grid.Children.Add(tile);
        }

        Children.Add(grid);
        Children.Add(new TextBlock { Text = "Shin-chan reacts to what the island shows. Tap a mood to preview it.", FontFamily = TextFont, FontSize = 12, Foreground = p.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 10, 0, 0) });
        Highlight();
    }

    // The tile of the pose he wears now gets the prototype's ring.
    private void Highlight()
    {
        if (_palette is not { } p || _tiles.Count == 0)
        {
            return;
        }

        var shown = _pet().ShownClip;
        foreach (var (clip, tile) in _tiles)
        {
            var on = clip == shown;
            tile.Background = on ? TileOn : Tile;
            tile.BorderBrush = on ? p.TextPrimary : null;
            tile.BorderThickness = new Thickness(on ? 1.5 : 0);
        }
    }

    private static BitmapSource? Image(string character, string clip)
    {
        var key = $"{character}/{clip}";
        if (Images.TryGetValue(key, out var cached))
        {
            return cached;
        }

        BitmapSource? image = null;
        foreach (var name in new[] { clip == "dance" ? "dance_1" : $"{clip}_0" }.Concat(SpriteClips.Aliases.GetValueOrDefault(clip, []).Select(a => $"{a}_0")))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri($"pack://application:,,,/Assets/Pets/{character}/{name}.png");
                bitmap.DecodePixelHeight = 108;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
                break;
            }
            catch (IOException)
            {
                // Not in this set; try the alias.
            }
        }

        Images[key] = image;
        return image;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
