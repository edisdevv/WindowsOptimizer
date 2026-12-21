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
    private Task FullOptimizeAsync() => RunShortcutAsync("Optimización completa",
        "• Desactivar los servicios innecesarios\n• Desactivar las opciones de privacidad innecesarias\n• Borrar la caché del equipo",
        services: true, privacy: true, cache: true);

    [RelayCommand]
    private Task OptimizeServicesAsync() => RunShortcutAsync("Optimización de servicios",
        "• Desactivar los servicios innecesarios", services: true, privacy: false, cache: false);

    [RelayCommand]
    private Task OptimizePrivacyAsync() => RunShortcutAsync("Optimización de privacidad",
        "• Desactivar las opciones de privacidad innecesarias", services: false, privacy: true, cache: false);

    private async Task RunShortcutAsync(string title, string what, bool services, bool privacy, bool cache)
    {
        var ok = await _dialog.ShowConfirmationAsync(title, $"Se hará lo siguiente:\n\n{what}\n\nPodrás revertir servicios y privacidad desde sus secciones.", "Aplicar", "Cancelar");
        if (!ok) return;
        if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

        SetBusy(true, $"{title}...");
        var report = new List<string>();
        try
        {
            if (services)
            {
                if (!IsAdmin) report.Add("Servicios: omitido, requiere administrador.");
                else
                {
                    var all = await _serviceManager.GetAllServicesAsync();
                    int done = 0, failed = 0;
                    foreach (var svc in ChangeSafety.UnnecessaryServices(all).Where(s => s.CanBeModified).ToList())
                    {
                        var res = await ChangeSafety.DisableServiceAsync(_serviceManager, svc);
                        if (res.Success) done++; else failed++;
                        await _changeLog.LogChangeAsync(new ChangeLogEntry(
                            Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow,
                            Type: ChangeType.ServiceStartupTypeChanged, TargetName: svc.Name, TargetType: "Service",
                            PreviousValue: svc.CurrentStartupType.ToString(), NewValue: ServiceStartupType.Disabled.ToString(),
                            WasSuccessful: res.Success, ErrorMessage: res.Success ? null : res.Message));
                    }
                    report.Add($"Servicios desactivados: {done}" + (failed > 0 ? $" ({failed} fallaron)" : ""));
                }
            }

            if (privacy)
            {
                var results = await _privacyManager.ApplyRecommendedPrivacySettingsAsync();
                await ChangeSafety.LogPrivacyResultsAsync(_changeLog, results);
                var good = results.Count(r => r.Success);
                report.Add($"Privacidad: {good} aplicadas" + (results.Count > good ? $", {results.Count - good} fallidas" : ""));
            }

            if (cache)
            {
                SetBusy(true, "Borrando caché...");
                report.Add($"Caché borrada: {AppSize.Format(await CacheCleaner.CleanAsync())} liberados.");
            }

            await _dialog.ShowInfoAsync($"{title} completada", string.Join("\n", report));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in {Title}", title);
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
        var result = await Task.Run(() => _restorePoints.CreateRestorePointAsync("LagOS - Punto de restauración manual"));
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
