namespace WindowsOptimizer.App.Services;

using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

public sealed class ThemeService : IThemeService
{
    private const string LightThemeSource = "Styles/Brushes.Light.xaml";

    private readonly ILogger<ThemeService> _logger;
    private bool _isDarkMode = true;
    private ResourceDictionary? _lightTheme;

    public ThemeService(ILogger<ThemeService> logger)
    {
        _logger = logger;

        try
        {
            _isDarkMode = Properties.Settings.Default.IsDarkMode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read theme preference");
        }

        // The title bar is drawn by Windows, so every new window has to be told the theme
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((s, _) => ApplyTitleBar((Window)s)));

        ApplyTheme();
    }

    public event Action? ThemeChanged;

    public bool IsDarkMode => _isDarkMode;

    public void ToggleTheme() => SetDarkMode(!_isDarkMode);

    public void SetDarkMode(bool dark)
    {
        _isDarkMode = dark;
        ApplyTheme();
        SaveTheme();
        ThemeChanged?.Invoke();
    }

    private void SaveTheme()
    {
        try
        {
            Properties.Settings.Default.IsDarkMode = _isDarkMode;
            Properties.Settings.Default.Save();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save theme preference");
        }
    }

    private void ApplyTheme()
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;

        if (_isDarkMode && _lightTheme != null)
        {
            dictionaries.Remove(_lightTheme);
            _lightTheme = null;
        }
        else if (!_isDarkMode && _lightTheme == null)
        {
            _lightTheme = new ResourceDictionary { Source = new Uri(LightThemeSource, UriKind.Relative) };
            dictionaries.Add(_lightTheme);
        }

        foreach (Window window in Application.Current.Windows)
        {
            ApplyTitleBar(window);
        }
    }

    private void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        int useDark = _isDarkMode ? 1 : 0;
        // DWMWA_USE_IMMERSIVE_DARK_MODE; older Windows builds ignore it
        DwmSetWindowAttribute(handle, 20, ref useDark, sizeof(int));

        // Windows 10 only repaints the title bar on activation changes (WM_NCACTIVATE)
        SendMessage(handle, 0x0086, window.IsActive ? IntPtr.Zero : new IntPtr(1), IntPtr.Zero);
        SendMessage(handle, 0x0086, window.IsActive ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
