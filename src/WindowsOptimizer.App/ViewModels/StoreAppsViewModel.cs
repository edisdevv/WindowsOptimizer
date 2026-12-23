namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class StoreAppRow : ObservableObject
{
    public StoreAppRow(StoreApp app) => App = app;

    public StoreApp App { get; }
    public string Name => App.Name;
    public string Description => App.Description;
    public string? Warning => App.Warning;

    [ObservableProperty] private bool _isSelected;
}

public partial class StoreAppsViewModel : ViewModelBase
{
    private readonly IChangeLogManager _changeLog;
    private readonly IAdminRightsChecker _admin;
    private readonly IDialogService _dialog;

    [ObservableProperty] private IReadOnlyList<StoreAppRow> _installed = Array.Empty<StoreAppRow>();
    [ObservableProperty] private IReadOnlyList<StoreAppRow> _missing = Array.Empty<StoreAppRow>();

    public StoreAppsViewModel(IChangeLogManager changeLog, IAdminRightsChecker admin, IDialogService dialog, ILogger<StoreAppsViewModel> logger) : base(logger)
    {
        _changeLog = changeLog;
        _admin = admin;
        _dialog = dialog;
    }

    public async Task RefreshAsync()
    {
        if (IsBusy) return;
        SetBusy(true, "Buscando las apps instaladas...");
        try { await ReadAsync(); }
        catch (Exception ex) { Logger.LogError(ex, "Cannot list store apps"); }
        finally { SetBusy(false); }
    }

    private async Task ReadAsync()
    {
        var names = await StoreApps.GetInstalledAsync();
        var selected = Installed.Where(r => r.IsSelected).Select(r => r.App).ToHashSet(); // keep the marks when coming back to the page
        Installed = StoreApps.All.Where(a => names.Contains(a.PackageId)).Select(a => new StoreAppRow(a) { IsSelected = selected.Contains(a) }).ToList();
        Missing = StoreApps.All.Where(a => !names.Contains(a.PackageId)).Select(a => new StoreAppRow(a)).ToList();
    }

    [RelayCommand]
    private void SelectRecommended()
    {
        foreach (var r in Installed) r.IsSelected = r.App.Recommended;
    }

    [RelayCommand]
    private async Task RemoveAsync()
    {
        var apps = Installed.Where(r => r.IsSelected).Select(r => r.App).ToList();
        if (apps.Count == 0)
        {
            await _dialog.ShowInfoAsync("Nada seleccionado", "Marca primero las apps que quieres quitar.");
            return;
        }
        if (!await ChangeSafety.EnsureAdminAsync(_admin, _dialog)) return;

        var warnings = apps.Where(a => a.Warning != null).Select(a => $"• {a.Name}: {a.Warning}").Distinct().ToList();
        if (!await _dialog.ShowConfirmationAsync("Quitar apps",
                $"Se desinstalarán {apps.Count} apps y se borrarán sus datos en este equipo:\n\n{string.Join(", ", apps.Select(a => a.Name))}" +
                (warnings.Count > 0 ? "\n\nTen en cuenta:\n" + string.Join("\n", warnings) : ""), "Quitar", "Cancelar")) return;

        SetBusy(true, $"Quitando {apps.Count} apps. Puede tardar un minuto...");
        try
        {
            var failed = await StoreApps.RemoveAsync(apps);
            foreach (var a in apps)
                await ChangeSafety.LogAsync(_changeLog, ChangeType.AppUninstalled, a.Name, "StoreApp", "Desinstalada", !failed.Contains(a), "Windows no dejó quitarla");
            await ReadAsync();
            await _dialog.ShowInfoAsync("Listo", $"Apps quitadas: {apps.Count - failed.Count} de {apps.Count}." +
                (failed.Count > 0 ? $"\n\nWindows no dejó quitar: {string.Join(", ", failed.Select(a => a.Name))}" : ""));
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Store app removal failed");
            await _dialog.ShowErrorAsync("Error", ex.Message);
        }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task InstallAsync(StoreAppRow? row)
    {
        if (row == null) return;
        try { Process.Start(new ProcessStartInfo(row.App.StoreUri) { UseShellExecute = true }); }
        catch (Exception ex) { await _dialog.ShowErrorAsync("No se pudo abrir la Tienda", ex.Message); }
    }
}
