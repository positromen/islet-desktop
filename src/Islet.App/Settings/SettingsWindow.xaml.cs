using Islet.App.Hosting;
using Islet.App.Settings.Pages;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace Islet.App.Settings;

/// <summary>
/// PLT-18: the settings window. Created when opened and released when closed (a "lazy window").
/// Each milestone adds its pages and search entries.
/// </summary>
public partial class SettingsWindow : FluentWindow
{
    private readonly PageProvider _pages;
    private Type _firstPage = typeof(GeneralPage);

    public SettingsWindow(IServiceProvider services, AppInfo info)
    {
        InitializeComponent();
        if (info.SafeMode)
        {
            WindowBackdropType = WindowBackdropType.None;
        }

        _pages = new PageProvider(services);
        Navigation.SetPageProviderService(_pages);
        Search.OriginalItemsSource = SettingsSearch.Entries.ToList();
        Search.SuggestionChosen += OnSuggestionChosen;
        Loaded += (_, _) => Navigation.Navigate(_firstPage);
        Closed += (_, _) => _pages.Clear();
#if DEBUG
        Navigation.Navigated += (_, _) => Dispatcher.BeginInvoke(LogScroll, System.Windows.Threading.DispatcherPriority.ContextIdle);
#endif
    }

#if DEBUG
    // Pages have no ScrollViewer of their own: NavigationView's dynamic scroll viewer scrolls them.
    // Logged so scripts can check a long page really scrolls (extent taller than the viewport).
    private void LogScroll()
    {
        if (Find<NavigationViewContentPresenter>(Navigation) is { } presenter && Find<DynamicScrollViewer>(presenter) is { } scroller)
        {
            Serilog.Log.Debug("Settings scroll: extent {Extent:0} viewport {Viewport:0}", scroller.ExtentHeight, scroller.ViewportHeight);
        }
    }

    private static T? Find<T>(System.Windows.DependencyObject root)
        where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                return found;
            }

            if (Find<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }
#endif

    /// <summary>Before the window has loaded this picks the first page; afterwards it navigates.</summary>
    public void ShowPage(Type page)
    {
        if (IsLoaded)
        {
            Navigation.Navigate(page);
        }
        else
        {
            _firstPage = page;
        }
    }

    private void OnSuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        if (args.SelectedItem is SettingsSearchEntry entry)
        {
            Navigation.Navigate(entry.Page);
        }
    }

    /// <summary>One page instance per window; all of them go away with the window.</summary>
    private sealed class PageProvider(IServiceProvider services) : INavigationViewPageProvider
    {
        private readonly Dictionary<Type, object> _cache = [];

        public object? GetPage(Type pageType)
        {
            if (!_cache.TryGetValue(pageType, out var page))
            {
                page = ActivatorUtilities.CreateInstance(services, pageType);
                _cache[pageType] = page;
            }

            return page;
        }

        public void Clear()
        {
            foreach (var page in _cache.Values.OfType<IDisposable>())
            {
                page.Dispose();
            }

            _cache.Clear();
        }
    }
}
