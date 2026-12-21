namespace WindowsOptimizer.App.Services;

public enum NavigationPage
{
    Dashboard,
    Services,
    Privacy,
    Restore,
    Apps,
    Info,
    Tools,
    Programs,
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