namespace WindowsOptimizer.App.Services;

public enum NavigationPage
{
    Dashboard,
    Profiles,
    Services,
    Privacy,
    Restore,
    Apps,
    Info,
    Tools,
    Programs,
    Scheduler,
    Settings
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