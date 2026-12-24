namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.IO;
using WindowsOptimizer.App.Properties;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly IThemeService _theme;
    private readonly IDialogService _dialog;
    private readonly IAdminRightsChecker _adminChecker;
    private readonly ILogger<SettingsViewModel> _logger;

    public bool IsDarkMode => _theme.IsDarkMode;
    public bool FollowsWindows => _theme.FollowsWindows;

    private static readonly int[] ScalePercents = { 90, 100, 110, 125 };
    public IReadOnlyList<string> Scales { get; } = ScalePercents.Select(p => $"{p} %").ToList();

    /// <summary>Position in <see cref="Scales"/>.</summary>
    public int ScaleIndex
    {
        get => Math.Max(0, Array.IndexOf(ScalePercents, Properties.Settings.Default.Scale));
        set
        {
            if (value < 0 || value == ScaleIndex) return;
            _theme.SetScale(ScalePercents[value]);
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    private bool _startMinimized;

    [ObservableProperty]
    private bool _checkAdminOnStartup;

    [ObservableProperty]
    private bool _autoCreateRestorePoint;

    private static readonly string[] LanguageCodes = { Lang.Auto, Lang.Spanish, Lang.English };
    public IReadOnlyList<string> Languages { get; } = new[] { "Automático (Windows)", "Español", "English" };

    /// <summary>Position in <see cref="Languages"/>. Texts are translated as they are drawn, so a change needs a restart.</summary>
    public int LanguageIndex
    {
        get => Math.Max(0, Array.IndexOf(LanguageCodes, Properties.Settings.Default.Language));
        set
        {
            if (value < 0 || value == LanguageIndex) return;
            Properties.Settings.Default.Language = LanguageCodes[value];
            Properties.Settings.Default.Save();
            OnPropertyChanged();
            _ = OfferRestartAsync();
        }
    }

    private async Task OfferRestartAsync()
    {
        if (await _dialog.ShowConfirmationAsync("Idioma", "LagOS debe reiniciarse para cambiar el idioma.", "Reiniciar", "Más tarde"))
            App.Restart();
    }

    [ObservableProperty]
    private string _appVersion = typeof(SettingsViewModel).Assembly.GetName().Version!.ToString(3);

    [ObservableProperty]
    private string _frameworkVersion;

    [ObservableProperty]
    private bool _isAdmin;

    public SettingsViewModel(
        IThemeService theme,
        IDialogService dialog,
        IAdminRightsChecker adminChecker,
        ILogger<SettingsViewModel> logger) : base(logger)
    {
        _theme = theme;
        _dialog = dialog;
        _adminChecker = adminChecker;
        _logger = logger;

        _theme.ThemeChanged += () =>
        {
            OnPropertyChanged(nameof(IsDarkMode));
            OnPropertyChanged(nameof(FollowsWindows));
        };
        FrameworkVersion = $".NET {Environment.Version.Major}.{Environment.Version.Minor}";
        IsAdmin = _adminChecker.IsRunningAsAdmin();

        LoadSettings();
    }

    [RelayCommand]
    internal static void OpenRepository() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/edisdevv/WindowsOptimizer") { UseShellExecute = true });

    [RelayCommand]
    internal static void OpenInstagram() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://instagram.com/edisonlagoss") { UseShellExecute = true });

    [RelayCommand]
    private void ToggleTheme()
    {
        _theme.ToggleTheme();
    }

    [RelayCommand]
    private void ToggleFollowWindows()
    {
        if (_theme.FollowsWindows) _theme.SetDarkMode(_theme.IsDarkMode); // keeps what is on screen
        else _theme.FollowWindows();
    }

    [RelayCommand]
    private async Task CheckAdminRightsAsync()
    {
        var isAdmin = _adminChecker.IsRunningAsAdmin();
        IsAdmin = isAdmin;

        if (isAdmin)
        {
            await _dialog.ShowInfoAsync("Permisos", "La aplicación se está ejecutando con permisos de administrador.");
        }
        else
        {
            var result = await _dialog.ShowConfirmationAsync(
                "Permisos requeridos",
                "La aplicación no tiene permisos de administrador.\n\n" +
                "Algunas funciones (modificar servicios, configuraciones de sistema) requieren elevación.\n\n" +
                "¿Reiniciar como administrador?",
                "Reiniciar", "Continuar sin admin");

            if (result)
            {
                await App.RestartAsAdminAsync(_adminChecker);
            }
        }
    }

    [RelayCommand]
    private async Task OpenSystemSettingsAsync(string setting)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = setting,
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(psi);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error opening system setting {Setting}", setting);
            await _dialog.ShowErrorAsync("Error", $"No se pudo abrir: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ViewLogsAsync()
    {
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowsOptimizer", "Logs", "changelog.json");

        if (File.Exists(logPath))
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = logPath,
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(psi);
        }
        else
        {
            await _dialog.ShowInfoAsync("Logs", "No hay archivo de historial aún.");
        }
    }

    [RelayCommand]
    private async Task OpenDataFolderAsync()
    {
        var dataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WindowsOptimizer");

        if (Directory.Exists(dataPath))
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = dataPath,
                UseShellExecute = true
            };
            System.Diagnostics.Process.Start(psi);
        }
        else
        {
            await _dialog.ShowInfoAsync("Datos", "La carpeta de datos no existe aún.");
        }
    }

    [RelayCommand]
    private async Task ResetSettingsAsync()
    {
        var confirm = await _dialog.ShowConfirmationAsync(
            "Restablecer configuración",
            "¿Restablecer todas las configuraciones de la aplicación a valores por defecto?\n\n" +
            "Esto no afecta las optimizaciones aplicadas al sistema, solo la configuración de la app.",
            "Restablecer", "Cancelar");

        if (!confirm) return;

        try
        {
            Properties.Settings.Default.Reset();
            Properties.Settings.Default.Save();
            
            StartMinimized = false;
            CheckAdminOnStartup = true;
            AutoCreateRestorePoint = false;
            OnPropertyChanged(nameof(LanguageIndex));
            
            _theme.SetDarkMode(true);
            _theme.SetScale(100);
            OnPropertyChanged(nameof(ScaleIndex));
            
            await _dialog.ShowInfoAsync("Completado", "Configuración restablecida.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resetting settings");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
    }

    private void LoadSettings()
    {
        try
        {
            var settings = Properties.Settings.Default;
            StartMinimized = settings.StartMinimized;
            CheckAdminOnStartup = settings.CheckAdminOnStartup;
            AutoCreateRestorePoint = settings.AutoCreateRestorePoint;
        }
        catch { }
    }

    partial void OnStartMinimizedChanged(bool value)
    {
        Properties.Settings.Default.StartMinimized = value;
        Properties.Settings.Default.Save();
    }

    partial void OnCheckAdminOnStartupChanged(bool value)
    {
        Properties.Settings.Default.CheckAdminOnStartup = value;
        Properties.Settings.Default.Save();
    }

    partial void OnAutoCreateRestorePointChanged(bool value)
    {
        Properties.Settings.Default.AutoCreateRestorePoint = value;
        Properties.Settings.Default.Save();
    }
}
