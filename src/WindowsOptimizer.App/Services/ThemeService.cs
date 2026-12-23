namespace WindowsOptimizer.App.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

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
            _isDarkMode = FollowsWindows ? WindowsIsDark() : Properties.Settings.Default.IsDarkMode;
            ApplyScale(Properties.Settings.Default.Scale);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read theme preference");
        }

        // The title bar is drawn by Windows, so every new window has to be told the theme
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((s, _) => ApplyTitleBar((Window)s)));

        ApplyTheme();

        // Comes back on this same thread. Windows sends it for many settings, so only a real change repaints.
        SystemEvents.UserPreferenceChanged += (_, _) =>
        {
            if (FollowsWindows && WindowsIsDark() != _isDarkMode) Show(!_isDarkMode);
        };
    }

    public event Action? ThemeChanged;

    public bool IsDarkMode => _isDarkMode;

    public void ToggleTheme() => SetDarkMode(!_isDarkMode);

    public bool FollowsWindows => Properties.Settings.Default.FollowWindowsTheme;

    public void SetDarkMode(bool dark)
    {
        Save(() =>
        {
            Properties.Settings.Default.IsDarkMode = dark;
            Properties.Settings.Default.FollowWindowsTheme = false;
        });
        Show(dark);
    }

    public void FollowWindows()
    {
        Save(() => Properties.Settings.Default.FollowWindowsTheme = true);
        Show(WindowsIsDark());
    }

    public void SetScale(int percent)
    {
        ApplyScale(percent);
        Save(() => Properties.Settings.Default.Scale = percent);
    }

    private static bool WindowsIsDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    private static void ApplyScale(int percent)
    {
        Application.Current.Resources["UiScale"] = new ScaleTransform(percent / 100.0, percent / 100.0);
        Application.Current.Resources["UiMinWidth"] = Math.Min(10.0 * percent, SystemParameters.WorkArea.Width); // 1000 at 100 %, the narrowest the pages were designed for
    }

    private void Show(bool dark)
    {
        _isDarkMode = dark;
        ApplyTheme();
        ThemeChanged?.Invoke();
    }

    private void Save(Action change)
    {
        try
        {
            change();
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

        // DWMWA_CAPTION_COLOR, as 0x00BBGGRR: only Windows 11 paints it
        var sidebar = ((SolidColorBrush)Application.Current.FindResource("SidebarBackground")).Color;
        int caption = sidebar.R | sidebar.G << 8 | sidebar.B << 16;
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));

        // Windows 10 only repaints the title bar on activation changes (WM_NCACTIVATE)
        SendMessage(handle, 0x0086, window.IsActive ? IntPtr.Zero : new IntPtr(1), IntPtr.Zero);
        SendMessage(handle, 0x0086, window.IsActive ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
