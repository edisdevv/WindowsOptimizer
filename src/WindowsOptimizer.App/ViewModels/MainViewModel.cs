namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Windows;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class MainViewModel : ViewModelBase
{
    private readonly INavigationService _navigation;
    private readonly IThemeService _theme;
    private readonly IDialogService _dialog;
    private readonly IAdminRightsChecker _adminChecker;
    private readonly ILogger<MainViewModel> _logger;

    [ObservableProperty]
    private NavigationPage _currentPage = NavigationPage.Dashboard;

    [ObservableProperty]
    private string _appVersion = "1.0.0";

    [ObservableProperty]
    private SystemInfo? _systemInfo;

    public bool IsDarkMode => _theme.IsDarkMode;
    public bool IsLightMode => !_theme.IsDarkMode;

    public MainViewModel(
        INavigationService navigation,
        IThemeService theme,
        IDialogService dialog,
        IAdminRightsChecker adminChecker,
        ILogger<MainViewModel> logger) : base(logger)
    {
        _navigation = navigation;
        _theme = theme;
        _dialog = dialog;
        _adminChecker = adminChecker;
        _logger = logger;

        _navigation.Navigated += OnNavigated;
        _theme.ThemeChanged += () =>
        {
            OnPropertyChanged(nameof(IsDarkMode));
            OnPropertyChanged(nameof(IsLightMode));
        };
    }

    private void OnNavigated(NavigationPage page)
    {
        CurrentPage = page;
    }

    [RelayCommand]
    private void Navigate(NavigationPage page) => _navigation.NavigateTo(page);

    [RelayCommand]
    private void SetDarkTheme() => _theme.SetDarkMode(true);

    [RelayCommand]
    private void SetLightTheme() => _theme.SetDarkMode(false);

    [RelayCommand]
    private async Task ExitAsync()
    {
        var result = await _dialog.ShowConfirmationAsync("Salir", "¿Estás seguro de que quieres salir de Windows Optimizer?");
        if (result)
        {
            Application.Current.Shutdown();
        }
    }

    public async Task InitializeAsync()
    {
        if (!Properties.Settings.Default.CheckAdminOnStartup) return;
        if (_adminChecker.IsRunningAsAdmin() || !_adminChecker.IsUacEnabled()) return;

        var restart = await _dialog.ShowConfirmationAsync(
            "Permisos de Administrador requeridos",
            "Windows Optimizer necesita permisos de administrador para gestionar servicios y configuraciones del sistema.\n\n" +
            "¿Reiniciar la aplicación como Administrador?",
            "Reiniciar como Admin", "Continuar sin Admin");

        if (restart)
        {
            await App.RestartAsAdminAsync(_adminChecker);
        }
    }
}
