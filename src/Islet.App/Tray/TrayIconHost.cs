using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using Islet.App.Hosting;
using Islet.App.Shell;
using Islet.Core;
using Islet.Platform.Windows;
using Microsoft.Extensions.Logging;

namespace Islet.App.Tray;

/// <summary>
/// PLT-17: the tray icon and its menu. Show/hide Pip and "Pause 1 h" join the menu in M4,
/// when those features exist.
/// </summary>
internal sealed class TrayIconHost(IShell shell, Islet.App.Pet.PetController pet, Islet.App.Developer.DeveloperActions developerActions, Islet.App.SystemStatus.DashboardService dashboard, ILogger<TrayIconHost> logger) : IDisposable
{
    private TaskbarIcon? _icon;
    private System.Drawing.Icon? _image;

    public void Create()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open settings", shell.ShowSettings, isDefault: true));
        var island = Item("Hide island", shell.ToggleIslandVisible);
        menu.Items.Add(island);
        menu.Opened += (_, _) => island.Header = shell.IsIslandVisible ? "Hide island" : "Show island";

        // PET-08/09
        var petItem = Item("Hide pet", () =>
        {
            if (pet.IsShowing)
            {
                pet.HideToTray();
            }
            else
            {
                pet.ShowPet();
            }
        });
        menu.Items.Add(petItem);
        menu.Items.Add(Item("Find My Pet", pet.FindMe));
        menu.Items.Add(Item("System dashboard", dashboard.Open));
        menu.Opened += (_, _) => petItem.Header = pet.IsShowing ? "Hide pet" : "Show pet";

        if (AppInfo.IsDebugBuild)
        {
            var developer = new MenuItem { Header = "Developer" };
            var groups = new Dictionary<string, MenuItem>();
            MenuItem? hud = null;
            foreach (var action in developerActions.All)
            {
                var item = Item(action.Label, action.Run);
                if (action.Id == Islet.App.Developer.DeveloperActions.HudId)
                {
                    item.IsCheckable = true;
                    hud = item;
                }

                if (action.Group is null)
                {
                    developer.Items.Add(item);
                }
                else
                {
                    if (!groups.TryGetValue(action.Group, out var group))
                    {
                        group = new MenuItem { Header = action.Group };
                        groups[action.Group] = group;
                        developer.Items.Add(group);
                    }

                    group.Items.Add(item);
                }
            }

            menu.Opened += (_, _) =>
            {
                if (hud is not null)
                {
                    hud.IsChecked = shell.IsHudVisible;
                }
            };
            menu.Items.Add(new Separator());
            menu.Items.Add(developer);
        }

        menu.Items.Add(new Separator());
        var quit = new MenuItem { Header = $"Quit {Branding.AppName}" };
        quit.Click += OnQuitClick;
        menu.Items.Add(quit);

        _image = LoadIcon();
        _icon = new TaskbarIcon
        {
            ToolTipText = Branding.AppName,
            Icon = _image,
            ContextMenu = menu,
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(shell.ShowSettings),
        };

        // Efficiency Mode would throttle the whole process, including later animations.
        _icon.ForceCreate(enablesEfficiencyMode: false);
        logger.LogInformation("Tray icon created");
    }

    public void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
        _image?.Dispose();
        _image = null;
    }

    private static MenuItem Item(string header, Action action, bool isDefault = false)
    {
        var item = new MenuItem { Header = header };
        if (isDefault)
        {
            item.FontWeight = FontWeights.SemiBold;
        }

        item.Click += (_, _) => action();
        return item;
    }

    // Event handler (async void allowed).
    private async void OnQuitClick(object sender, RoutedEventArgs e) => await shell.QuitAsync();

    private static System.Drawing.Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/islet.ico"))
            ?? throw new InvalidOperationException("The tray icon resource is missing.");
        using var stream = resource.Stream;
        var size = WindowStyles.SmallIconSize();
        return new System.Drawing.Icon(stream, size, size);
    }
}
