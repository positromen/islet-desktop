using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Islet.App.Island.Modes;
using Islet.App.Motion;
using Islet.App.Themes;
using Islet.Core.Island;
using Islet.Core.Motion;

namespace Islet.App.Island;

/// <summary>
/// The expanded island: mode row on top (current mode in primary text with a 2 DIP accent
/// underline), module content below. A mode switch slides the new content in 24 DIP (Smooth spring).
/// </summary>
public sealed class ExpandedView : Grid, IAnimated
{
    private const double SlideDistance = 24;
    private const double FadeInSeconds = 0.12;

    private static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly IslandModuleSet _modules;
    private readonly RenderLoop _renderLoop;
    private readonly StackPanel _modeRow = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
    private readonly ContentControl _content = new() { Focusable = false };
    private readonly TranslateTransform _slide = new();
    private readonly Spring _offset = new(0, SpringParameters.Smooth, 0.1);
    private IslandPalette _palette;
    private double _fade = 1;

    public ExpandedView(IslandModuleSet modules, IslandPalette palette, RenderLoop renderLoop)
    {
        _modules = modules;
        _palette = palette;
        _renderLoop = renderLoop;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _content.RenderTransform = _slide;
        SetRow(_content, 1);
        // A narrow island (the owner can shrink it to 360) scales the tab row down instead of cutting it off.
        Children.Add(new Viewbox { Child = _modeRow, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        Children.Add(_content);
        Rebuild();
    }

    /// <summary>Animations off: switch without sliding.</summary>
    public bool ReducedMotion { get; set; }

    public void SetPalette(IslandPalette palette)
    {
        if (palette.SameLook(_palette))
        {
            return; // Settings re-applied with the same look: keep the views (and keyboard focus).
        }

        _palette = palette;
        Rebuild();
    }

    /// <summary>Shows the current module; <paramref name="direction"/> +1 slides in from the right, -1 from the left.</summary>
    public void ShowCurrent(int direction)
    {
        Rebuild();
        if (ReducedMotion || direction == 0)
        {
            _offset.Snap(0);
            _fade = 1;
            Apply();
            return;
        }

        _offset.Snap(SlideDistance * direction);
        _offset.SetTarget(0);
        _fade = 0;
        Apply();
        _renderLoop.Start(this);
    }

    public bool Tick(double seconds)
    {
        _offset.Step(seconds);
        _fade = Math.Min(1, _fade + (seconds / FadeInSeconds));
        Apply();
        return !_offset.IsAtRest || _fade < 1;
    }

    private void Apply()
    {
        _slide.X = _offset.Value;
        _content.Opacity = _fade;
    }

    private void Rebuild()
    {
        _modeRow.Children.Clear();
        foreach (var module in _modules.Modules)
        {
            var current = ReferenceEquals(module, _modules.Current);
            var label = new TextBlock
            {
                Text = RowLabel(module.Title),
                FontFamily = TextFont,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = current ? _palette.OnAccent : _palette.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
            };

            // The prototype's tabs: the current one is a pill in the accent (white with black text by default).
            var tab = new Border
            {
                Child = label,
                Height = 26,
                Padding = new Thickness(11, 0, 11, 0),
                Margin = new Thickness(0, 0, 4, 0),
                CornerRadius = new CornerRadius(13),
                Background = current ? new SolidColorBrush(_palette.Accent) : Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            AutomationPropertiesHelper.Name(tab, module.Title);
            var id = module.Id;
            tab.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true; // Don't let the island treat this as a click on the card.
                _modules.Select(id);
            };
            _modeRow.Children.Add(tab);
        }

        _content.Content = _modules.Current?.CreateExpandedView() switch
        {
            ModePlaceholder p => Placeholder(p),
            UIElement element => element,
            _ => null,
        };
        if (_content.Content is IPaletteAware aware)
        {
            aware.ApplyPalette(_palette);
        }
    }

    /// <summary>The mode row uses short labels so five modes fit in 420 DIP (DESIGN.md §8).</summary>
    private static string RowLabel(string title) => title switch
    {
        "Command center" => "Controls",
        "System status" => "Status",
        _ => title,
    };

    private StackPanel Placeholder(ModePlaceholder placeholder) => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Children =
        {
            new TextBlock { Text = placeholder.Title, FontFamily = DisplayFont, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = placeholder.Body, FontFamily = TextFont, FontSize = 13, Foreground = _palette.TextSecondary, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
        },
    };
}

internal static class AutomationPropertiesHelper
{
    public static void Name(DependencyObject element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);
}
