namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

public partial class ServicesViewModel : ViewModelBase
{
    private readonly IServiceManager _serviceManager;
    private readonly IBackupManager _backupManager;
    private readonly IChangeLogManager _changeLog;
    private readonly IDialogService _dialog;
    private readonly ILogger<ServicesViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<ServiceViewItem> _services = new();

    [ObservableProperty]
    private ObservableCollection<ServiceViewItem> _filteredServices = new();

    [ObservableProperty]
    private ServiceViewItem? _selectedService;

    [ObservableProperty]
    private ServiceCategoryFilter _currentFilter = ServiceCategoryFilter.All;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private int _totalServices;

    [ObservableProperty]
    private int _safeCount;

    [ObservableProperty]
    private int _optionalCount;

    [ObservableProperty]
    private int _notRecommendedCount;

    [ObservableProperty]
    private int _criticalCount;

    public IReadOnlyList<ServiceFilterOption> FilterOptions { get; } = new ServiceFilterOption[]
    {
        new(ServiceCategoryFilter.All, "Todos"),
        new(ServiceCategoryFilter.Safe, "Seguros"),
        new(ServiceCategoryFilter.Optional, "Opcionales"),
        new(ServiceCategoryFilter.NotRecommended, "No recomendados"),
        new(ServiceCategoryFilter.Critical, "Críticos")
    };

    public ServicesViewModel(
        IServiceManager serviceManager,
        IBackupManager backupManager,
        IChangeLogManager changeLog,
        IDialogService dialog,
        ILogger<ServicesViewModel> logger) : base(logger)
    {
        _serviceManager = serviceManager;
        _backupManager = backupManager;
        _changeLog = changeLog;
        _dialog = dialog;
        _logger = logger;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Cargando servicios...");
        try
        {
            var services = await _serviceManager.GetAllServicesAsync();
            Services.Clear();
            
            foreach (var svc in services)
            {
                Services.Add(new ServiceViewItem(svc));
            }

            UpdateCounts();
            ApplyFilter();
            
            TotalServices = Services.Count;
            _logger.LogInformation("Loaded {Count} services", Services.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading services");
            StatusMessage = "Error al cargar servicios";
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private void ApplyFilter()
    {
        var query = Services.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.ToLowerInvariant();
            query = query.Where(s => 
                s.DisplayName.ToLowerInvariant().Contains(search) ||
                s.Name.ToLowerInvariant().Contains(search) ||
                s.Description.ToLowerInvariant().Contains(search));
        }

        query = CurrentFilter switch
        {
            ServiceCategoryFilter.Safe => query.Where(s => s.Category == ServiceOptimizationCategory.SafeToDisable),
            ServiceCategoryFilter.Optional => query.Where(s => s.Category == ServiceOptimizationCategory.Optional),
            ServiceCategoryFilter.NotRecommended => query.Where(s => s.Category == ServiceOptimizationCategory.NotRecommended),
            ServiceCategoryFilter.Critical => query.Where(s => s.Category == ServiceOptimizationCategory.Critical),
            _ => query
        };

        FilteredServices.Clear();
        foreach (var item in query.OrderBy(s => s.DisplayName))
        {
            FilteredServices.Add(item);
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = "";
    }

    [RelayCommand]
    private async Task ToggleServiceAsync(ServiceViewItem? item)
    {
        if (item == null) return;

        if (!item.CanBeModified)
        {
            await _dialog.ShowWarningAsync("No disponible", 
                $"El servicio '{item.DisplayName}' no puede ser modificado.\n" +
                (item.IsCritical ? "Es un servicio crítico del sistema." : "Se requieren permisos de administrador."));
            return;
        }

        var action = item.CurrentStatus == ServiceStatus.Running ? "detener" : "iniciar";
        var confirm = await _dialog.ShowConfirmationAsync(
            $"Confirmar {action}",
            $"¿Estás seguro de que quieres {action} el servicio '{item.DisplayName}'?\n\n" +
            $"Descripción: {item.Description}",
            action == "iniciar" ? "Iniciar" : "Detener", "Cancelar");

        if (!confirm) return;

        SetBusy(true, $"{action} servicio {item.DisplayName}...");
        try
        {
            ServiceOperationResult result;
            if (item.CurrentStatus == ServiceStatus.Running)
            {
                result = await Task.Run(() => _serviceManager.StopServiceAsync(item.Name));
            }
            else
            {
                result = await Task.Run(() => _serviceManager.StartServiceAsync(item.Name));
            }

            if (result.Success)
            {
                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.ServiceStatusChanged,
                    TargetName: item.Name,
                    TargetType: "Service",
                    PreviousValue: item.CurrentStatus.ToString(),
                    NewValue: (item.CurrentStatus == ServiceStatus.Running ? ServiceStatus.Stopped : ServiceStatus.Running).ToString(),
                    WasSuccessful: true));

                // Reload to get updated status
                await LoadAsync();
            }
            else
            {
                await _dialog.ShowErrorAsync("Error", result.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error toggling service {Service}", item.Name);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task ChangeStartupTypeAsync(ServiceViewItem? item)
    {
        if (item == null) return;

        if (!item.CanBeModified)
        {
            await _dialog.ShowWarningAsync("No disponible", 
                $"El servicio '{item.DisplayName}' no puede ser modificado.");
            return;
        }

        var options = new[]
        {
            (ServiceStartupType.Automatic, "Automático"),
            (ServiceStartupType.Manual, "Manual"),
            (ServiceStartupType.Disabled, "Deshabilitado")
        };

        var currentType = item.CurrentStartupType;
        var recommendation = item.Recommendation;

        // For MVP, we'll show a simple dialog to change startup type
        var message = $"Servicio: {item.DisplayName}\n" +
                      $"Tipo actual: {currentType}\n" +
                      $"Recomendación: {recommendation}\n\n" +
                      $"¿Cambiar tipo de inicio a?";

        // Simple implementation - toggle between current and recommended
        var targetType = recommendation switch
        {
            ServiceRecommendation.Disable => ServiceStartupType.Disabled,
            ServiceRecommendation.SetToManual => ServiceStartupType.Manual,
            _ => currentType == ServiceStartupType.Automatic ? ServiceStartupType.Manual : ServiceStartupType.Automatic
        };

        var confirm = await _dialog.ShowConfirmationAsync(
            "Cambiar tipo de inicio",
            $"{message}\n\nNuevo tipo: {targetType}",
            "Cambiar", "Cancelar");

        if (!confirm) return;

        SetBusy(true, $"Cambiando tipo de inicio de {item.DisplayName}...");
        try
        {
            var validation = await _serviceManager.ValidateServiceModificationAsync(item.Name, targetType);
            if (!validation.Success)
            {
                await _dialog.ShowWarningAsync("No recomendado", validation.Message);
                return;
            }

            var result = await _serviceManager.SetStartupTypeAsync(item.Name, targetType);
            if (result.Success)
            {
                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.ServiceStartupTypeChanged,
                    TargetName: item.Name,
                    TargetType: "Service",
                    PreviousValue: currentType.ToString(),
                    NewValue: targetType.ToString(),
                    WasSuccessful: true));

                await _dialog.ShowInfoAsync("Éxito", 
                    $"Tipo de inicio cambiado a {targetType}.\n" +
                    (targetType == ServiceStartupType.Disabled ? "Requiere reinicio para efecto completo." : ""));
                
                await LoadAsync();
            }
            else
            {
                await _dialog.ShowErrorAsync("Error", result.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error changing startup type for {Service}", item.Name);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task BackupSelectedAsync(System.Collections.IList? items)
    {
        var selected = items?.Cast<ServiceViewItem>().Where(s => !s.IsCritical).Select(s => s.Name).ToList() ?? new();
        if (selected.Count == 0)
        {
            await _dialog.ShowWarningAsync("Sin selección", "Selecciona en la lista al menos un servicio no crítico para crear la copia de seguridad.");
            return;
        }

        var description = await _dialog.ShowInputAsync(
            "Copiar servicios",
            $"Crear copia de seguridad de {selected.Count} servicio(s).\nDescripción:",
            "Copia manual de servicios seleccionados");

        if (string.IsNullOrWhiteSpace(description)) return;

        SetBusy(true, "Creando copia de seguridad...");
        try
        {
            var backup = await _backupManager.CreateServicesBackupAsync(description, selected);
            await _dialog.ShowInfoAsync("Éxito", 
                $"Copia de seguridad creada: {backup.Id}\n" +
                $"{backup.ItemsCount} servicios guardados");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating backup");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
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

    private void UpdateCounts()
    {
        SafeCount = Services.Count(s => s.Category == ServiceOptimizationCategory.SafeToDisable);
        OptionalCount = Services.Count(s => s.Category == ServiceOptimizationCategory.Optional);
        NotRecommendedCount = Services.Count(s => s.Category == ServiceOptimizationCategory.NotRecommended);
        CriticalCount = Services.Count(s => s.Category == ServiceOptimizationCategory.Critical);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnCurrentFilterChanged(ServiceCategoryFilter value) => ApplyFilter();
}

public enum ServiceCategoryFilter
{
    All,
    Safe,
    Optional,
    NotRecommended,
    Critical
}

public sealed record ServiceFilterOption(ServiceCategoryFilter Value, string Label)
{
    public override string ToString() => Label;
}

public partial class ServiceViewItem : ObservableObject
{
    public ServiceViewItem(ServiceInfo info)
    {
        Name = info.Name;
        DisplayName = info.DisplayName;
        Description = info.Description;
        CurrentStatus = info.CurrentStatus;
        CurrentStartupType = info.CurrentStartupType;
        Category = info.Category;
        Recommendation = info.Recommendation;
        RecommendationReason = info.RecommendationReason;
        IsCritical = info.IsCritical;
        CanBeModified = info.CanBeModified;
    }

    public string Name { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public ServiceStatus CurrentStatus { get; }
    public ServiceStartupType CurrentStartupType { get; }
    public ServiceOptimizationCategory Category { get; }
    public ServiceRecommendation Recommendation { get; }
    public string RecommendationReason { get; }
    public bool IsCritical { get; }
    public bool CanBeModified { get; }
}
