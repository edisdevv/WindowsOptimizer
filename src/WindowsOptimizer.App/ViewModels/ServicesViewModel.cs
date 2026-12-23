namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

public partial class ServicesViewModel : ViewModelBase
{
    private readonly IServiceManager _serviceManager;
    private readonly IChangeLogManager _changeLog;
    private readonly IRestorePointManager _restorePoints;
    private readonly IAdminRightsChecker _adminChecker;
    private readonly IDialogService _dialog;
    private readonly ILogger<ServicesViewModel> _logger;

    private List<ServiceInfo> _candidates = new();
    private bool _loaded;
    private readonly DispatcherTimer _ramTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly List<double> _ramHist = new();

    /// <summary>Optional services the user can pick one by one.</summary>
    public ObservableCollection<CandidateItem> Candidates { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DisableUnnecessaryCommand))]
    private int _selectedCount;

    [ObservableProperty]
    private double _ramPercent;

    [ObservableProperty]
    private string _ramLabel = "…";

    [ObservableProperty]
    private IReadOnlyList<double> _ramHistory = Array.Empty<double>();

    /// <summary>Services this app disabled and that are still disabled.</summary>
    public ObservableCollection<DisabledServiceItem> DisabledServices { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCandidates))]
    private int _candidateCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDisabled), nameof(NoDisabled))]
    private int _disabledCount;

    [ObservableProperty]
    private bool _isAdmin;

    /// <summary>Top RAM consumers among the disabled services, for the bar chart.</summary>
    public ObservableCollection<DisabledServiceItem> RamChart { get; } = new();

    [ObservableProperty]
    private string _savedHeadline = "";

    [ObservableProperty]
    private string _savedCaption = "";

    [ObservableProperty]
    private double _systemRamFraction;

    [ObservableProperty]
    private string _systemRamText = "";

    public bool HasChart => RamChart.Count > 0;

    public bool HasCandidates => CandidateCount > 0;
    public bool HasDisabled => DisabledCount > 0;
    public bool NoDisabled => DisabledCount == 0;

    public ServicesViewModel(
        IServiceManager serviceManager,
        IChangeLogManager changeLog,
        IRestorePointManager restorePoints,
        IAdminRightsChecker adminChecker,
        IDialogService dialog,
        ILogger<ServicesViewModel> logger) : base(logger)
    {
        _serviceManager = serviceManager;
        _changeLog = changeLog;
        _restorePoints = restorePoints;
        _adminChecker = adminChecker;
        _dialog = dialog;
        _logger = logger;
        _ramTimer.Tick += (_, _) => ReadRam();
    }

    /// <summary>Called when the page is shown/hidden so RAM is only polled while visible.</summary>
    public void StartRam() { ReadRam(); _ramTimer.Start(); }
    public void StopRam() => _ramTimer.Stop();

    private void ReadRam()
    {
        var (used, total) = ServiceMemory.System();
        if (total <= 0) return;
        RamPercent = (double)used / total * 100;
        RamLabel = $"{RamPercent:0}%";
        _ramHist.Add(RamPercent);
        if (_ramHist.Count > Controls.Sparkline.Capacity) _ramHist.RemoveAt(0);
        RamHistory = _ramHist.ToList();
    }

    private bool CanDisable() => SelectedCount > 0;

    [RelayCommand]
    private void SelectAll() { foreach (var c in Candidates) c.IsSelected = true; }

    [RelayCommand]
    private void SelectNone() { foreach (var c in Candidates) c.IsSelected = false; }

    private void UpdateSelected() => SelectedCount = Candidates.Count(c => c.IsSelected);

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Analizando servicios...");
        try
        {
            IsAdmin = _adminChecker.IsRunningAsAdmin();
            var all = (await _serviceManager.GetAllServicesAsync()).ToList();
            // Only catalogued services (unknown ones default to "Optional" and must not be offered blindly).
            _candidates = all.Where(s => KnownServices.GetDefinition(s.Name) is { } d
                                         && d.Category is ServiceOptimizationCategory.SafeToDisable or ServiceOptimizationCategory.Optional
                                         && !s.IsCritical && s.CurrentStartupType != ServiceStartupType.Disabled)
                             .OrderBy(s => s.Category).ThenBy(s => s.DisplayName).ToList();
            CandidateCount = _candidates.Count;
            var marked = Candidates.Where(c => c.IsSelected).Select(c => c.Name).ToHashSet();
            Candidates.Clear();
            // Pre-check the safe ones only the first time; after that the marks are the user's.
            foreach (var c in _candidates)
                Candidates.Add(new CandidateItem(c, _loaded ? marked.Contains(c.Name) : c.Category == ServiceOptimizationCategory.SafeToDisable, UpdateSelected));
            _loaded = true;
            UpdateSelected();

            // Show only what we disabled and is still disabled; forget the rest (re-enabled elsewhere, or uninstalled).
            var records = new List<DisabledServiceRecord>();
            foreach (var rec in DisabledServicesStore.Load().OrderBy(r => r.DisplayName))
            {
                var current = all.FirstOrDefault(s => s.Name.Equals(rec.Name, StringComparison.OrdinalIgnoreCase));
                if (current == null || current.CurrentStartupType != ServiceStartupType.Disabled)
                {
                    DisabledServicesStore.Remove(rec.Name);
                    continue;
                }
                records.Add(rec);
            }

            var maxRam = records.Select(r => r.RamBytes).DefaultIfEmpty(0).Max();
            DisabledServices.Clear();
            foreach (var rec in records) DisabledServices.Add(new DisabledServiceItem(rec, maxRam));
            DisabledCount = DisabledServices.Count;

            RamChart.Clear();
            foreach (var item in DisabledServices.Where(i => i.Record.RamBytes > 0).OrderByDescending(i => i.Record.RamBytes).Take(6))
                RamChart.Add(item);
            OnPropertyChanged(nameof(HasChart));

            var saved = records.Sum(r => r.RamBytes);
            const string SharedNote = "Algunos servicios comparten proceso con otros de Windows y su RAM no se puede medir por separado.";
            if (records.Count > 0)
            {
                SavedHeadline = saved > 0 ? $"{ServiceMemory.Format(saved)} de RAM liberada" : $"{records.Count} servicios desactivados";
                SavedCaption = saved > 0
                    ? $"Memoria que usaban los {records.Count} servicios desactivados. {SharedNote}"
                    : SharedNote;
            }
            else
            {
                var running = _candidates.Where(s => s.CurrentStatus == ServiceStatus.Running).Select(s => s.Name).ToList();
                var estimate = (await Task.Run(() => ServiceMemory.Measure(running))).Values.Sum();
                if (estimate > 0)
                {
                    SavedHeadline = $"≈ {ServiceMemory.Format(estimate)} de RAM por liberar";
                    SavedCaption = $"Estimación con los servicios innecesarios en ejecución. {SharedNote}";
                }
                else if (running.Count > 0)
                {
                    SavedHeadline = "La RAM se medirá al desactivar";
                    SavedCaption = SharedNote;
                }
                else
                {
                    SavedHeadline = "Sin RAM que liberar por ahora";
                    SavedCaption = "Los servicios innecesarios no están en ejecución.";
                }
            }

            var (used, total) = ServiceMemory.System();
            SystemRamFraction = total > 0 ? (double)used / total : 0;
            SystemRamText = total > 0 ? $"RAM del sistema en uso: {ServiceMemory.Format(used)} de {ServiceMemory.Format(total)}" : "";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading services");
            await _dialog.ShowErrorAsync("Error", $"No se pudieron cargar los servicios: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisable))]
    private async Task DisableUnnecessaryAsync()
    {
        var ticked = Candidates.Where(c => c.IsSelected).Select(c => c.Name).ToHashSet();
        if (ticked.Count == 0) return;
        // Read again: another page may have changed them, and the state saved to turn them back on must be the current one.
        var chosen = (await _serviceManager.GetAllServicesAsync())
            .Where(s => ticked.Contains(s.Name) && s.CurrentStartupType != ServiceStartupType.Disabled).ToList();
        if (chosen.Count == 0) return;

        if (!await EnsureAdminAsync()) return;

        var names = string.Join("\n", chosen.Select(s => $"• {s.DisplayName}"));
        var confirm = await _dialog.ShowConfirmationAsync(
            "Desactivar servicios",
            $"Se desactivarán {chosen.Count} servicios:\n\n{names}\n\n" +
            "Podrás volver a activar cada uno desde «Servicios».",
            "Desactivar", "Cancelar");
        if (!confirm) return;
        if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

        SetBusy(true, "Desactivando servicios...");
        try
        {
            var done = new List<string>();
            var failed = new List<string>();
            foreach (var svc in chosen)
            {
                var res = await ChangeSafety.DisableServiceAsync(_serviceManager, svc);
                (res.Success ? done : failed).Add(res.Success ? svc.DisplayName : $"{svc.DisplayName} ({res.Message})");
                await LogAsync(ChangeType.ServiceStartupTypeChanged, svc.Name, svc.CurrentStartupType.ToString(),
                    ServiceStartupType.Disabled.ToString(), res);
            }

            await LoadAsync();
            var msg = $"Servicios desactivados: {done.Count}";
            if (failed.Count > 0) msg += $"\n\nNo se pudieron desactivar:\n{string.Join("\n", failed.Select(f => $"• {f}"))}";
            await _dialog.ShowInfoAsync(failed.Count == 0 ? "Listo" : "Completado con avisos", msg);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error disabling services");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task EnableServiceAsync(DisabledServiceItem? item)
    {
        if (item == null || !await EnsureAdminAsync()) return;

        var confirm = await _dialog.ShowConfirmationAsync(
            "Activar servicio",
            $"¿Volver a activar '{item.DisplayName}'?\n\nQuedará como estaba antes: inicio {item.OriginalStartupType}.",
            "Activar", "Cancelar");
        if (!confirm) return;

        SetBusy(true, $"Activando {item.DisplayName}...");
        try
        {
            var (ok, error) = await RestoreOneAsync(item.Record);
            if (!ok)
            {
                await _dialog.ShowErrorAsync("Error", error);
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enabling {Service}", item.Name);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task RevertAllAsync()
    {
        if (DisabledServices.Count == 0 || !await EnsureAdminAsync()) return;

        var confirm = await _dialog.ShowConfirmationAsync(
            "Revertir cambios",
            $"Se volverán a activar {DisabledServices.Count} servicios, cada uno con su configuración original.",
            "Revertir todo", "Cancelar");
        if (!confirm) return;

        SetBusy(true, "Revirtiendo cambios...");
        try
        {
            var failed = new List<string>();
            foreach (var item in DisabledServices.ToList())
            {
                var (ok, error) = await RestoreOneAsync(item.Record);
                if (!ok) failed.Add($"{item.DisplayName} ({error})");
            }

            await LoadAsync();
            if (failed.Count > 0)
                await _dialog.ShowErrorAsync("Algunos servicios no se activaron", string.Join("\n", failed.Select(f => $"• {f}")));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reverting services");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    private async Task<(bool Ok, string Error)> RestoreOneAsync(DisabledServiceRecord rec)
    {
        var original = new ServiceOriginalState(rec.Name, rec.OriginalStartupType, rec.OriginalStatus, rec.DisabledAtUtc);
        var res = await Task.Run(() => _serviceManager.RestoreServiceAsync(original));
        await LogAsync(ChangeType.ServiceStartupTypeChanged, rec.Name, ServiceStartupType.Disabled.ToString(),
            rec.OriginalStartupType.ToString(), res);

        if (res.Success) DisabledServicesStore.Remove(rec.Name);
        return (res.Success, res.Message);
    }

    private async Task<bool> EnsureAdminAsync()
    {
        if (_adminChecker.IsRunningAsAdmin()) return true;

        var restart = await _dialog.ShowConfirmationAsync(
            "Permisos de administrador",
            "Para cambiar servicios la aplicación debe ejecutarse como administrador.\n\n¿Reiniciar como administrador ahora?",
            "Reiniciar", "Cancelar");
        if (restart) await App.RestartAsAdminAsync(_adminChecker);
        return false;
    }

    private Task LogAsync(ChangeType type, string name, string previous, string next, ServiceOperationResult res) =>
        _changeLog.LogChangeAsync(new ChangeLogEntry(
            Id: Guid.NewGuid().ToString("N")[..12],
            Timestamp: DateTime.UtcNow,
            Type: type,
            TargetName: name,
            TargetType: "Service",
            PreviousValue: previous,
            NewValue: next,
            WasSuccessful: res.Success,
            ErrorMessage: res.Success ? null : res.Message));
}

public sealed class DisabledServiceItem
{
    public DisabledServiceItem(DisabledServiceRecord record, long maxRamBytes)
    {
        Record = record;
        RamFraction = maxRamBytes > 0 ? (double)record.RamBytes / maxRamBytes : 0;
    }

    public double RamFraction { get; }
    public string RamText => Record.RamBytes > 0 ? ServiceMemory.Format(Record.RamBytes) : "—";

    public DisabledServiceRecord Record { get; }
    public string Name => Record.Name;
    public string DisplayName => Record.DisplayName;
    public string Description => string.IsNullOrWhiteSpace(Record.Description) ? "Sin descripción" : Record.Description;
    public ServiceStartupType OriginalStartupType => Record.OriginalStartupType;
    public string DisabledAt => Record.DisabledAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
}

public sealed partial class CandidateItem : ObservableObject
{
    private readonly Action _changed;

    public CandidateItem(ServiceInfo info, bool selected, Action changed)
    {
        Info = info;
        _isSelected = selected;
        _changed = changed;
    }

    public ServiceInfo Info { get; }
    public string DisplayName => Info.DisplayName;
    public string Description => Info.Description;
    public string Reason => $"Desactívalo si: {Info.RecommendationReason}";
    public string Name => Info.Name;
    public string Tag => Info.Category == ServiceOptimizationCategory.SafeToDisable ? "Recomendado" : "Opcional";

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _changed();
}
