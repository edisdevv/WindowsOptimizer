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
    private readonly GuidedViewModel _guided;
    private readonly ServicesViewModel _services;
    private readonly StoreAppsViewModel _storeApps;
    private readonly ToolsViewModel _tools;

    /// <summary>The guided page offers it when it ends.</summary>
    public IAsyncRelayCommand RestartPcCommand => _tools.RestartPcCommand;

    [ObservableProperty]
    private NavigationPage _currentPage = NavigationPage.Dashboard;

    [ObservableProperty]
    private string _appVersion = "1.5.0";

    [ObservableProperty]
    private SystemInfo? _systemInfo;

    [ObservableProperty]
    private string? _updateText;

    public bool IsDarkMode => _theme.IsDarkMode;
    public bool IsLightMode => !_theme.IsDarkMode;

    public MainViewModel(
        INavigationService navigation,
        IThemeService theme,
        IDialogService dialog,
        IAdminRightsChecker adminChecker,
        GuidedViewModel guided,
        ServicesViewModel services,
        StoreAppsViewModel storeApps,
        ToolsViewModel tools,
        ILogger<MainViewModel> logger) : base(logger)
    {
        _navigation = navigation;
        _theme = theme;
        _dialog = dialog;
        _adminChecker = adminChecker;
        _logger = logger;
        _guided = guided;
        _services = services;
        _storeApps = storeApps;
        _tools = tools;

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

    /// <summary>Applies what is ticked and restarts. Saying no to one question only skips that step.</summary>
    [RelayCommand]
    private async Task ApplyAndRestartAsync()
    {
        await WaitForOperationsAsync();
        if (_guided.HasPendingAnswers)
        {
            _navigation.NavigateTo(NavigationPage.Guided); // progress and result only show there
            await _guided.ConfirmAndApplyAsync();
        }
        await _services.DisableUnnecessaryCommand.ExecuteAsync(null);
        if (_storeApps.Installed.Any(r => r.IsSelected)) await _storeApps.RemoveCommand.ExecuteAsync(null);
        await _tools.RestartPcCommand.ExecuteAsync(null); // last: the restart force-closes programs
    }

    [RelayCommand]
    private async Task ExitAsync()
    {
        var result = await _dialog.ShowConfirmationAsync("Salir", "¿Estás seguro de que quieres salir de LagOS?");
        if (result)
        {
            // Leaving in the middle of a game would leave the Gaming profile on until the next start
            if (App.Services?.GetService(typeof(GameMode)) is GameMode game) await game.RevertAsync();
            Application.Current.Shutdown();
        }
    }

    [RelayCommand]
    private async Task OpenUpdateAsync()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UpdateCheck.ReleasesPage) { UseShellExecute = true }); }
        catch (Exception ex) { await _dialog.ShowErrorAsync("No se pudo abrir", ex.Message); }
    }

    private async Task CheckForUpdateAsync()
    {
        if (await UpdateCheck.NewerThanAsync(AppVersion) is { } version) UpdateText = $"Descargar la versión {version}";
    }

    public async Task InitializeAsync()
    {
        _ = CheckForUpdateAsync(); // never delays the start
        if (!Properties.Settings.Default.CheckAdminOnStartup) return;
        if (_adminChecker.IsRunningAsAdmin() || !_adminChecker.IsUacEnabled()) return;

        var restart = await _dialog.ShowConfirmationAsync(
            "Permisos de Administrador requeridos",
            "LagOS necesita permisos de administrador para gestionar servicios y configuraciones del sistema.\n\n" +
            "¿Reiniciar la aplicación como Administrador?",
            "Reiniciar como Admin", "Continuar sin Admin");

        if (restart)
        {
            await App.RestartAsAdminAsync(_adminChecker);
        }
    }
}
