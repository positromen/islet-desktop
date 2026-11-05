using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Islet.App.Accessibility;

/// <summary>
/// WPF-UI's title bar buttons carry no accessible name, so Narrator reads them as "button".
/// Registered once at start; names them in every window that uses the title bar.
/// </summary>
public static class TitleBarNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["TitleBarMinimizeButton"] = "Minimize",
        ["TitleBarMaximizeButton"] = "Maximize",
        ["TitleBarRestoreButton"] = "Restore",
        ["TitleBarCloseButton"] = "Close",
        ["TitleBarHelpButton"] = "Help",
    };

    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(Wpf.Ui.Controls.TitleBar), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            // The buttons' own templates are applied after the title bar loads.
            var bar = (FrameworkElement)sender;
            bar.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
                Serilog.Log.Debug("Title bar buttons named: {Count}", Apply(bar)));
        }));

    private static int Apply(DependencyObject parent)
    {
        var named = 0;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement element
                && (Names.TryGetValue(AutomationProperties.GetAutomationId(element) ?? string.Empty, out var label) || Names.TryGetValue(element.Name, out label))
                && string.IsNullOrEmpty(AutomationProperties.GetName(element)))
            {
                AutomationProperties.SetName(element, label);
                named++;
            }

            named += Apply(child);
        }

        return named;
    }
}
