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
        Loaded += (_, _) => Navigation.Navigate(typeof(GeneralPage));
        Closed += (_, _) => _pages.Clear();
    }

    public void ShowPage(Type page) => Navigation.Navigate(page);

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
