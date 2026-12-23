namespace WindowsOptimizer.App.Services;

public interface IThemeService
{
    event Action? ThemeChanged;
    bool IsDarkMode { get; }
    void ToggleTheme();
    void SetDarkMode(bool dark);
    bool FollowsWindows { get; }
    void FollowWindows();
    void SetScale(int percent);
}
