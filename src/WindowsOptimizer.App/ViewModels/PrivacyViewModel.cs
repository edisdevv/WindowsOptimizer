namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

public partial class PrivacyViewModel : ViewModelBase
{
    private readonly IPrivacyManager _privacyManager;
    private readonly IBackupManager _backupManager;
    private readonly IChangeLogManager _changeLog;
    private readonly IDialogService _dialog;
    private readonly IRestorePointManager _restorePoints;
    private readonly ILogger<PrivacyViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<PrivacySettingViewItem> _settings = new();

    [ObservableProperty]
    private ObservableCollection<PrivacySettingViewItem> _filteredSettings = new();

    [ObservableProperty]
    private PrivacySettingViewItem? _selectedSetting;

    [ObservableProperty]
    private string _currentCategory = "Todas";

    [ObservableProperty]
    private ObservableCollection<string> _categories = new();

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private int _totalSettings;

    [ObservableProperty]
    private int _configuredCount;

    [ObservableProperty]
    private int _recommendedCount;

    [ObservableProperty]
    private bool _isAdmin;

    public PrivacyViewModel(
        IPrivacyManager privacyManager,
        IBackupManager backupManager,
        IChangeLogManager changeLog,
        IDialogService dialog,
        IRestorePointManager restorePoints,
        ILogger<PrivacyViewModel> logger) : base(logger)
    {
        _privacyManager = privacyManager;
        _backupManager = backupManager;
        _changeLog = changeLog;
        _dialog = dialog;
        _restorePoints = restorePoints;
        _logger = logger;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Cargando configuraciones de privacidad...");
        try
        {
            var settings = await _privacyManager.GetAllPrivacySettingsAsync();
            Settings.Clear();
            
            foreach (var s in settings)
            {
                Settings.Add(new PrivacySettingViewItem(s));
            }

            // Clearing the list also clears the combo selection, so remember it
            var selected = CurrentCategory ?? "Todas";
            Categories.Clear();
            Categories.Add("Todas");
            foreach (var cat in settings.Select(s => s.Category).Distinct().OrderBy(c => c))
            {
                Categories.Add(cat);
            }

            CurrentCategory = Categories.Contains(selected) ? selected : "Todas";

            UpdateCounts();
            ApplyFilter();
            
            TotalSettings = Settings.Count;
            _logger.LogInformation("Loaded {Count} privacy settings", Settings.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading privacy settings");
            await _dialog.ShowErrorAsync("Error", $"No se pudieron cargar las configuraciones: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private void ApplyFilter()
    {
        var query = Settings.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.ToLowerInvariant();
            query = query.Where(s => 
                s.Name.ToLowerInvariant().Contains(search) ||
                s.Description.ToLowerInvariant().Contains(search) ||
                s.Category.ToLowerInvariant().Contains(search) ||
                Lang.T(s.Name).ToLowerInvariant().Contains(search) ||
                Lang.T(s.Description).ToLowerInvariant().Contains(search));
        }

        if (CurrentCategory is not (null or "Todas"))
        {
            query = query.Where(s => s.Category == CurrentCategory);
        }

        FilteredSettings.Clear();
        foreach (var item in query.OrderBy(s => s.Category).ThenBy(s => s.Name))
        {
            FilteredSettings.Add(item);
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = "";
    }

    [RelayCommand]
    private async Task ToggleSettingAsync(PrivacySettingViewItem? item)
    {
        if (item == null) return;

        try
        {
            await ChangeSettingAsync(item);
        }
        finally
        {
            item.Refresh();
        }
    }

    private async Task ChangeSettingAsync(PrivacySettingViewItem item)
    {

        if (item.Availability != PrivacySettingAvailability.Available && 
            item.Availability != PrivacySettingAvailability.RequiresAdmin)
        {
            var msg = item.Availability switch
            {
                PrivacySettingAvailability.RequiresProEdition => "Requiere Windows Pro o superior",
                PrivacySettingAvailability.RequiresEnterpriseEdition => "Requiere Windows Enterprise/Education",
                PrivacySettingAvailability.BlockedByPolicy => "Bloqueado por política de grupo",
                PrivacySettingAvailability.NotSupported => "No soportado en esta versión",
                _ => "No disponible"
            };
            await _dialog.ShowWarningAsync("No disponible", $"{msg}: {item.Name}");
            return;
        }

        var newValue = !item.CurrentValue;
        var action = newValue ? "Activar" : "Desactivar";
        
        var confirm = await _dialog.ShowConfirmationAsync(
            action,
            $"¿{action} '{item.Name}'?\n\n{(newValue ? item.Description : item.WhatChangesWhenDisabled)}\n\n" +
            (item.RequiresRestart ? "⚠ Requiere reinicio para efecto completo." : ""),
            action, "Cancelar");

        if (!confirm) return;

        SetBusy(true, newValue ? $"Activando {item.Name}..." : $"Desactivando {item.Name}...");
        try
        {
            var result = await _privacyManager.SetPrivacySettingAsync(item.Id, newValue);
            if (result.Success)
            {
                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.PrivacySettingChanged,
                    TargetName: item.Name,
                    TargetType: "Privacy",
                    PreviousValue: item.CurrentValue ? "Activado" : "Desactivado",
                    NewValue: newValue ? "Activado" : "Desactivado",
                    WasSuccessful: true));

                item.CurrentValue = newValue;
                UpdateCounts();

                if (result.RequiresRestart)
                {
                    await _dialog.ShowInfoAsync("Reinicio requerido", 
                        "Esta configuración requiere reiniciar el equipo para surtir efecto completo.");
                }
            }
            else
            {
                await _dialog.ShowErrorAsync("Error", result.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error toggling privacy setting {Setting}", item.Id);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task ApplyRecommendedAsync()
    {
        var confirm = await _dialog.ShowConfirmationAsync(
            "Aplicar recomendadas",
            "¿Aplicar todas las configuraciones de privacidad recomendadas?\n\n" +
            "Esto modificará múltiples configuraciones a la vez.",
            "Aplicar", "Cancelar");

        if (!confirm) return;

        if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

        SetBusy(true, "Aplicando configuraciones recomendadas...");
        try
        {
            var results = await _privacyManager.ApplyRecommendedPrivacySettingsAsync();
            var success = results.Count(r => r.Success);
            var failed = results.Count(r => !r.Success);
            var requiresRestart = results.Any(r => r.RequiresRestart);
            await ChangeSafety.LogPrivacyResultsAsync(_changeLog, results);

            await _dialog.ShowInfoAsync("Completado", 
                $"Configuraciones aplicadas: {success}\n" +
                $"Fallidas: {failed}\n" +
                (requiresRestart ? "\n⚠ Se recomienda reiniciar el equipo." : ""));

            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error applying recommended settings");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task BackupAsync()
    {
        var description = await _dialog.ShowInputAsync(
            "Copiar privacidad",
            "Crear copia de seguridad de todas las configuraciones de privacidad.\nDescripción:",
            "Copia manual de configuraciones de privacidad");

        if (string.IsNullOrWhiteSpace(description)) return;

        SetBusy(true, "Creando copia de seguridad...");
        try
        {
            var backup = await _backupManager.CreatePrivacyBackupAsync(description);
            await _dialog.ShowInfoAsync("Éxito", 
                $"Copia de seguridad creada: {backup.Id}\n" +
                $"{backup.ItemsCount} configuraciones guardadas");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating privacy backup");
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
        ConfiguredCount = Settings.Count(s => s.CurrentValue);
        RecommendedCount = Settings.Count(s => s.CurrentValue == s.RecommendedValue);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnCurrentCategoryChanged(string value) => ApplyFilter();
}

public partial class PrivacySettingViewItem : ObservableObject
{
    public PrivacySettingViewItem(PrivacySetting setting)
    {
        Id = setting.Id;
        Name = setting.Name;
        Description = setting.Description;
        Category = setting.Category;
        CurrentValue = setting.CurrentValue;
        RecommendedValue = setting.RecommendedValue;
        Scope = setting.Scope;
        Availability = setting.Availability;
        RegistryPath = setting.RegistryPath;
        RegistryValueName = setting.RegistryValueName;
        WhatChangesWhenDisabled = setting.WhatChangesWhenDisabled;
        RequiresRestart = setting.RequiresRestart;
        GroupPolicyPath = setting.GroupPolicyPath;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string Category { get; }
    public PrivacySettingScope Scope { get; }
    public PrivacySettingAvailability Availability { get; }
    public string RegistryPath { get; }
    public string RegistryValueName { get; }
    public string WhatChangesWhenDisabled { get; }
    public bool RequiresRestart { get; }
    public string? GroupPolicyPath { get; }
    public bool RecommendedValue { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(IsRecommended))]
    private bool _currentValue;

    public void Refresh() => OnPropertyChanged(nameof(CurrentValue));

    public string AvailabilityText => Availability switch
    {
        PrivacySettingAvailability.Available => "Disponible",
        PrivacySettingAvailability.RequiresAdmin => "Requiere administrador",
        PrivacySettingAvailability.RequiresProEdition => "Requiere Windows Pro+",
        PrivacySettingAvailability.RequiresEnterpriseEdition => "Requiere Windows Enterprise",
        PrivacySettingAvailability.BlockedByPolicy => "Bloqueado por política",
        PrivacySettingAvailability.NotSupported => "No soportado",
        _ => "Desconocido"
    };

    public string StatusText => CurrentValue ? "Activado" : "Desactivado";
    public bool IsRecommended => CurrentValue == RecommendedValue;
}
