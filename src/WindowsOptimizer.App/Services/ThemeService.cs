namespace WindowsOptimizer.App.Services;

using Microsoft.Extensions.Logging;
using System.Windows;
using WindowsOptimizer.App.Properties;

public sealed class ThemeService : IThemeService
{
    private readonly ILogger<ThemeService> _logger;
    private bool _isDarkMode = true;

    public ThemeService(ILogger<ThemeService> logger)
    {
        _logger = logger;
        LoadTheme();
    }

    public bool IsDarkMode => _isDarkMode;

    public void ToggleTheme() => SetDarkMode(!_isDarkMode);

    public void SetDarkMode(bool dark)
    {
        _isDarkMode = dark;
        ApplyTheme();
        SaveTheme();
    }

    private void LoadTheme()
    {
        try
        {
            var settings = Properties.Settings.Default;
            _isDarkMode = settings.IsDarkMode;
        }
        catch
        {
            _isDarkMode = true;
        }
        ApplyTheme();
    }

    private void SaveTheme()
    {
        try
        {
            var settings = Properties.Settings.Default;
            settings.IsDarkMode = _isDarkMode;
            settings.Save();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save theme preference");
        }
    }

    private void ApplyTheme()
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dict = Application.Current.Resources.MergedDictionaries
                .FirstOrDefault(d => d.Source?.OriginalString.Contains("Brushes.xaml") == true);
            
            if (dict != null)
            {
                var brushes = new ResourceDictionary { Source = new Uri("Styles/Brushes.xaml", UriKind.Relative) };
                var idx = Application.Current.Resources.MergedDictionaries.IndexOf(dict);
                Application.Current.Resources.MergedDictionaries.RemoveAt(idx);
                Application.Current.Resources.MergedDictionaries.Insert(idx, brushes);
            }
        });
    }
}