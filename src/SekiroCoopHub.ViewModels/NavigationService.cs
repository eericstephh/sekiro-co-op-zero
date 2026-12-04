using SekiroCoopHub.Core.Abstractions;

namespace SekiroCoopHub.ViewModels;

public sealed class NavigationService : INavigationService
{
    private readonly Dictionary<string, PageViewModel> _pages = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<PageViewModel>? Navigated;

    public PageViewModel? CurrentPage { get; private set; }

    public void Register(PageViewModel page)
    {
        _pages[page.PageKey] = page;
    }

    public bool TryGet(string key, out PageViewModel? page) => _pages.TryGetValue(key, out page);

    public void Navigate(string pageKey)
    {
        if (!_pages.TryGetValue(pageKey, out var page))
        {
            return;
        }

        if (ReferenceEquals(page, CurrentPage))
        {
            return;
        }

        CurrentPage = page;
        Navigated?.Invoke(this, page);
    }
}
