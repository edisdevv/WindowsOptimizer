namespace WindowsOptimizer.App.Services;

public enum NavigationPage
{
    Dashboard,
    Guided,
    Profiles,
    Services,
    Privacy,
    Restore,
    Apps,
    StoreApps,
    Startup,
    Info,
    Tweaks,
    Tools,
    Programs,
    Scheduler,
    Settings,
    DiskAnalyzer,
    Cleanup,
    DiskHealth,
    Drivers,
    GameMode
}

public interface INavigationService
{
    event Action<NavigationPage>? Navigated;
    NavigationPage CurrentPage { get; }
    void NavigateTo(NavigationPage page);
    void NavigateToDashboard();
    void NavigateToServices();
    void NavigateToPrivacy();
    void NavigateToRestore();
    void NavigateToSettings();
}