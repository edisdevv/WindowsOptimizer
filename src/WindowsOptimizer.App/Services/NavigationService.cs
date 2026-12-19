namespace WindowsOptimizer.App.Services;

public sealed class NavigationService : INavigationService
{
    public event Action<NavigationPage>? Navigated;
    public NavigationPage CurrentPage { get; private set; } = NavigationPage.Dashboard;

    public void NavigateTo(NavigationPage page)
    {
        if (CurrentPage == page) return;
        CurrentPage = page;
        Navigated?.Invoke(page);
    }

    public void NavigateToDashboard() => NavigateTo(NavigationPage.Dashboard);
    public void NavigateToServices() => NavigateTo(NavigationPage.Services);
    public void NavigateToPrivacy() => NavigateTo(NavigationPage.Privacy);
    public void NavigateToRestore() => NavigateTo(NavigationPage.Restore);
    public void NavigateToSettings() => NavigateTo(NavigationPage.Settings);
}