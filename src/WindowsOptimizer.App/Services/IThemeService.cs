namespace WindowsOptimizer.App.Services;

public interface IThemeService
{
    bool IsDarkMode { get; }
    void ToggleTheme();
    void SetDarkMode(bool dark);
}