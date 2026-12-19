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
    private bool _isPaneOpen = true;

    [ObservableProperty]
    private string _appVersion = "1.0.0";

    [ObservableProperty]
    private SystemInfo? _systemInfo;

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
    }

    private void OnNavigated(NavigationPage page)
    {
        CurrentPage = page;
    }

    [RelayCommand]
    private void Navigate(NavigationPage page)
    {
        _navigation.NavigateTo(page);
        IsPaneOpen = false;
    }

    [RelayCommand]
    private void TogglePane()
    {
        IsPaneOpen = !IsPaneOpen;
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        _theme.ToggleTheme();
    }

    [RelayCommand]
    private async Task ExitAsync()
    {
        var result = await _dialog.ShowConfirmationAsync("Salir", "¿Estás seguro de que quieres salir de Windows Optimizer?");
        if (result)
        {
            Application.Current.Shutdown();
        }
    }

    [RelayCommand]
    private void NavigateToServices() => _navigation.NavigateToServices();

    [RelayCommand]
    private void NavigateToPrivacy() => _navigation.NavigateToPrivacy();

    [RelayCommand]
    private void NavigateToRestore() => _navigation.NavigateToRestore();

    public async Task InitializeAsync()
    {
        SetBusy(true, "Cargando información del sistema...");
        try
        {
            // Verificar permisos de administrador al inicio
            var isAdmin = _adminChecker.IsRunningAsAdmin();
            if (!isAdmin && _adminChecker.IsUacEnabled())
            {
                SetBusy(true, "Se requieren permisos de administrador...");
                var result = await _dialog.ShowConfirmationAsync(
                    "Permisos de Administrador requeridos",
                    "Windows Optimizer necesita permisos de administrador para gestionar servicios y configuraciones del sistema.\n\n" +
                    "¿Reiniciar la aplicación como Administrador?",
                    "Reiniciar como Admin", "Continuar sin Admin");

                if (result)
                {
                    await _adminChecker.RequestAdminRightsAsync();
                    Application.Current.Shutdown();
                    return;
                }
            }

            // System info will be loaded by Dashboard
        }
        finally
        {
            SetBusy(false);
        }
    }
}
