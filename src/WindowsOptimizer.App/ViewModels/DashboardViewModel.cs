namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

public partial class DashboardViewModel : ViewModelBase
{
    private readonly ISystemInfoProvider _systemInfoProvider;
    private readonly IServiceManager _serviceManager;
    private readonly IPrivacyManager _privacyManager;
    private readonly IBackupManager _backupManager;
    private readonly IDialogService _dialog;
    private readonly ILogger<DashboardViewModel> _logger;

    [ObservableProperty]
    private SystemInfo? _systemInfo;

    [ObservableProperty]
    private OptimizationSummary _optimizationSummary = new(0, 0, 0, 0, DateTime.MinValue);

    [ObservableProperty]
    private int _servicesAnalyzed;

    [ObservableProperty]
    private int _servicesOptimized;

    [ObservableProperty]
    private int _privacySettingsApplied;

    [ObservableProperty]
    private int _criticalServicesProtected;

    [ObservableProperty]
    private bool _isAdmin;

    public DashboardViewModel(
        ISystemInfoProvider systemInfoProvider,
        IServiceManager serviceManager,
        IPrivacyManager privacyManager,
        IBackupManager backupManager,
        IDialogService dialog,
        ILogger<DashboardViewModel> logger) : base(logger)
    {
        _systemInfoProvider = systemInfoProvider;
        _serviceManager = serviceManager;
        _privacyManager = privacyManager;
        _backupManager = backupManager;
        _dialog = dialog;
        _logger = logger;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Cargando dashboard...");
        try
        {
            var sysInfo = await _systemInfoProvider.GetSystemInfoAsync();
            SystemInfo = sysInfo;
            IsAdmin = sysInfo.IsAdmin;

            var summary = await _systemInfoProvider.GetOptimizationSummaryAsync();
            OptimizationSummary = summary;
            ServicesAnalyzed = summary.TotalServicesAnalyzed;
            ServicesOptimized = summary.ServicesOptimized;
            PrivacySettingsApplied = summary.PrivacySettingsApplied;
            CriticalServicesProtected = summary.CriticalServicesProtected;

            _logger.LogInformation("Dashboard loaded for {Machine} ({Version})", sysInfo.MachineName, sysInfo.VersionDisplayName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading dashboard");
            StatusMessage = "Error al cargar la información del sistema";
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadAsync();
    }

    [RelayCommand]
    private async Task QuickOptimizeAsync()
    {
        var result = await _dialog.ShowConfirmationAsync(
            "Optimización Rápida",
            "¿Aplicar optimizaciones recomendadas automáticamente?\n\n" +
            "Esto desactivará servicios seguros y aplicará configuraciones de privacidad recomendadas.",
            "Aplicar", "Cancelar");

        if (!result) return;

        SetBusy(true, "Aplicando optimizaciones rápidas...");
        try
        {
            var services = await _serviceManager.GetAllServicesAsync();
            var safeServices = services.Where(s => s.Category == ServiceOptimizationCategory.SafeToDisable 
                && s.CanBeModified 
                && !s.IsCritical 
                && s.CurrentStartupType != ServiceStartupType.Disabled);

            int success = 0, failed = 0;
            foreach (var svc in safeServices)
            {
                var res = await _serviceManager.SetStartupTypeAsync(svc.Name, ServiceStartupType.Disabled);
                if (res.Success) success++; else failed++;
            }

            var privacyResults = await _privacyManager.ApplyRecommendedPrivacySettingsAsync();
            var privacySuccess = privacyResults.Count(r => r.Success);

            await _dialog.ShowInfoAsync(
                "Optimización Completada",
                $"Servicios optimizados: {success}\n" +
                $"Servicios fallidos: {failed}\n" +
                $"Configuraciones de privacidad: {privacySuccess}");

            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in quick optimize");
            await _dialog.ShowErrorAsync("Error", $"Error durante la optimización: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task CreateRestorePointAsync()
    {
        var restoreManager = new RestorePointManager(Microsoft.Extensions.Logging.Abstractions.NullLogger<RestorePointManager>.Instance);
        var result = await restoreManager.CreateRestorePointAsync("Windows Optimizer - Punto de restauración automático");

        if (result.Success)
        {
            await _dialog.ShowInfoAsync("Éxito", $"Punto de restauración creado correctamente.\nSecuencia: {result.SequenceNumber}");
        }
        else
        {
            await _dialog.ShowWarningAsync("No disponible", 
                $"No se pudo crear el punto de restauración: {result.ErrorMessage}\n\n" +
                "Asegúrate de que la protección del sistema esté activada y tengas permisos de administrador.");
        }
    }
}
