namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class AppsViewModel : ViewModelBase
{
    private readonly AppUninstaller _uninstaller = new();
    private readonly IChangeLogManager _changeLog;
    private readonly IRestorePointManager _restorePoints;
    private readonly IDialogService _dialog;
    private List<InstalledAppItem> _all = new();
    private long _sessionFreed;

    public ObservableCollection<InstalledAppItem> FilteredApps { get; } = new();

    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        var ok = await _dialog.ShowConfirmationAsync("Borrar caché",
            "Se borrarán archivos temporales, caché de Internet y de miniaturas, y informes de errores. Los archivos en uso se conservan.",
            "Borrar", "Cancelar");
        if (!ok) return;

        SetBusy(true, "Borrando caché...");
        try
        {
            var freed = await CacheCleaner.CleanAsync();
            _sessionFreed += freed;
            FreedText = AppSize.Format(_sessionFreed);
            FreedCaption = $"Última: caché — {AppSize.Format(freed)}";
            await _dialog.ShowInfoAsync("Caché borrada", $"Espacio liberado: {AppSize.Format(freed)}");
        }
        finally { SetBusy(false); }
    }

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private int _sortIndex;

    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    private string _freedText = "0 MB";

    [ObservableProperty]
    private string _freedCaption = "Aún no has desinstalado nada en esta sesión.";

    public AppsViewModel(IChangeLogManager changeLog, IRestorePointManager restorePoints, IDialogService dialog,
        ILogger<AppsViewModel> logger) : base(logger)
    {
        _changeLog = changeLog;
        _restorePoints = restorePoints;
        _dialog = dialog;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Buscando aplicaciones instaladas...");
        try
        {
            // Inside Task.Run: each item reads its icon from disk
            _all = await Task.Run(() => _uninstaller.GetInstalledApps().Select(a => new InstalledAppItem(a)).ToList());
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error listing apps");
            await _dialog.ShowErrorAsync("Error", $"No se pudieron leer las aplicaciones: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    [RelayCommand]
    private async Task UninstallAsync(InstalledAppItem? item)
    {
        if (item == null) return;

        SetBusy(true, "Analizando archivos de la aplicación...");
        CleanupPlan plan;
        try { plan = await Task.Run(() => _uninstaller.BuildPlan(item.App, _all.Select(a => a.App).ToList())); }
        finally { SetBusy(false); }

        var details = new List<string>();
        details.AddRange(plan.Folders.Take(8).Select(f => $"• {f.Path}  ({AppSize.Format(f.Bytes)})"));
        if (plan.Folders.Count > 8) details.Add($"• …y {plan.Folders.Count - 8} carpetas más");
        if (plan.Files.Count > 0) details.Add($"• {plan.Files.Count} acceso(s) directo(s)");
        if (plan.RegistryKeys.Count > 0) details.Add($"• {plan.RegistryKeys.Count} clave(s) de configuración en el registro");

        var message = $"Se abrirá el desinstalador de '{item.Name}'.\n\n" +
                      (plan.IsEmpty
                          ? "No se encontraron archivos adicionales que borrar."
                          : $"Si se completa, también se borrarán sus restos (≈ {AppSize.Format(plan.TotalBytes)}):\n{string.Join("\n", details)}") +
                      "\n\nEsta acción no se puede deshacer.";

        if (!await _dialog.ShowConfirmationAsync("Desinstalar aplicación", message, "Desinstalar", "Cancelar")) return;
        if (!await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

        SetBusy(true, $"Desinstalando {item.Name}... completa el desinstalador que se abrió.");
        try
        {
            var result = await _uninstaller.UninstallAsync(item.App, plan);

            await _changeLog.LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12],
                Timestamp: DateTime.UtcNow,
                Type: ChangeType.AppUninstalled,
                TargetName: item.Name,
                TargetType: "App",
                PreviousValue: item.Version,
                NewValue: result.Completed ? $"Liberado {AppSize.Format(result.FreedBytes)}" : result.Message,
                WasSuccessful: result.Completed,
                ErrorMessage: result.Completed ? null : result.Message));

            if (!result.Completed)
            {
                await _dialog.ShowWarningAsync("No se desinstaló", result.Message);
                return;
            }

            _sessionFreed += result.FreedBytes;
            FreedText = AppSize.Format(_sessionFreed);
            FreedCaption = $"Última: {item.Name} — {(result.IsEstimate ? "≈ " : "")}{AppSize.Format(result.FreedBytes)}" +
                           (result.IsEstimate ? " (tamaño declarado por la app)" : "");

            var text = $"'{item.Name}' se desinstaló.\n\nEspacio liberado: {(result.IsEstimate ? "≈ " : "")}{AppSize.Format(result.FreedBytes)}";
            if (result.Failed.Count > 0)
                text += $"\n\nNo se pudo borrar (puede requerir administrador o estar en uso):\n{string.Join("\n", result.Failed.Select(f => $"• {f}"))}";
            await _dialog.ShowInfoAsync("Listo", text);

            await LoadAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error uninstalling {App}", item.Name);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ApplyFilter()
    {
        IEnumerable<InstalledAppItem> q = _all;
        if (!string.IsNullOrWhiteSpace(SearchText))
            q = q.Where(a => a.Name.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase)
                          || a.Publisher.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase));
        q = SortIndex == 1 ? q.OrderByDescending(a => a.App.EstimatedSizeBytes).ThenBy(a => a.Name)
                           : q.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);

        FilteredApps.Clear();
        foreach (var a in q) FilteredApps.Add(a);
        Summary = $"{FilteredApps.Count} de {_all.Count} aplicaciones";
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSortIndexChanged(int value) => ApplyFilter();
}

public sealed class InstalledAppItem
{
    public InstalledAppItem(InstalledApp app)
    {
        App = app;
        Icon = AppUninstaller.LoadIcon(app);
    }

    public InstalledApp App { get; }
    public System.Windows.Media.ImageSource? Icon { get; }
    public string Name => App.Name;
    public string Publisher => App.Publisher;
    public string Version => App.Version;
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
    public string SizeText => App.EstimatedSizeBytes > 0 ? AppSize.Format(App.EstimatedSizeBytes) : "—";
    public string Detail => string.Join(" · ", new[] { Publisher, string.IsNullOrEmpty(Version) ? "" : $"v{Version}" }.Where(s => s.Length > 0));
}

public static class AppSize
{
    public static string Format(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB"
        : bytes >= 1L << 20 ? $"{bytes / (1024.0 * 1024):0.#} MB"
        : bytes >= 1L << 10 ? $"{bytes / 1024.0:0} KB"
        : $"{bytes} B";
}
