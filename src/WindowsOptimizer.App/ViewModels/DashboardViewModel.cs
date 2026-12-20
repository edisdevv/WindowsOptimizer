namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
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
    private readonly INavigationService _navigation;
    private readonly IRestorePointManager _restorePoints;
    private readonly IChangeLogManager _changeLog;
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

    public ObservableCollection<ChangeLogEntry> RecentChanges { get; } = new();

    public DashboardViewModel(
        ISystemInfoProvider systemInfoProvider,
        IServiceManager serviceManager,
        IPrivacyManager privacyManager,
        IBackupManager backupManager,
        IDialogService dialog,
        INavigationService navigation,
        IRestorePointManager restorePoints,
        IChangeLogManager changeLog,
        ILogger<DashboardViewModel> logger) : base(logger)
    {
        _systemInfoProvider = systemInfoProvider;
        _serviceManager = serviceManager;
        _privacyManager = privacyManager;
        _backupManager = backupManager;
        _dialog = dialog;
        _navigation = navigation;
        _restorePoints = restorePoints;
        _changeLog = changeLog;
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
            CriticalServicesProtected = summary.CriticalServicesProtected;

            var privacy = await _privacyManager.GetAllPrivacySettingsAsync();
            PrivacySettingsApplied = privacy.Count(p => p.Availability != PrivacySettingAvailability.NotSupported
                && p.Category != "Permisos Apps" && p.CurrentValue == p.RecommendedValue);

            var changes = await _changeLog.GetChangeLogAsync(limit: 5);
            RecentChanges.Clear();
            foreach (var change in changes) RecentChanges.Add(change);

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
        if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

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

                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.ServiceStartupTypeChanged,
                    TargetName: svc.Name,
                    TargetType: "Service",
                    PreviousValue: svc.CurrentStartupType.ToString(),
                    NewValue: ServiceStartupType.Disabled.ToString(),
                    WasSuccessful: res.Success,
                    ErrorMessage: res.Success ? null : res.Message));
            }

            var privacyResults = await _privacyManager.ApplyRecommendedPrivacySettingsAsync();
            var privacySuccess = privacyResults.Count(r => r.Success);
            await ChangeSafety.LogPrivacyResultsAsync(_changeLog, privacyResults);

            await _dialog.ShowInfoAsync(
                "Optimización Completada",
                $"Servicios optimizados: {success}\n" +
                $"Servicios fallidos: {failed}\n" +
                $"Configuraciones de privacidad: {privacySuccess} aplicadas, {privacyResults.Count - privacySuccess} fallidas" +
                (IsAdmin ? "" : "\n\nSin permisos de administrador no se modifican los servicios."));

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
        var confirm = await _dialog.ShowConfirmationAsync(
            "Crear punto de restauración", "¿Crear ahora un punto de restauración del sistema?", "Crear", "Cancelar");
        if (!confirm) return;

        SetBusy(true, "Creando punto de restauración...");
        var result = await Task.Run(() => _restorePoints.CreateRestorePointAsync("Windows Optimizer - Punto de restauración manual"));
        SetBusy(false);

        if (result.Success)
        {
            await _dialog.ShowInfoAsync("Éxito", "Windows aceptó la creación del punto de restauración.\n(Windows puede omitirlo si ya creó otro en las últimas 24 horas.)");
        }
        else
        {
            await _dialog.ShowWarningAsync("No disponible", 
                $"No se pudo crear el punto de restauración: {result.ErrorMessage}\n\n" +
                "Asegúrate de que la protección del sistema esté activada y tengas permisos de administrador.");
        }
    }

    [RelayCommand]
    private void NavigateToServices() => _navigation.NavigateToServices();

    [RelayCommand]
    private void NavigateToPrivacy() => _navigation.NavigateToPrivacy();

    [RelayCommand]
    private void NavigateToRestore() => _navigation.NavigateToRestore();
}
