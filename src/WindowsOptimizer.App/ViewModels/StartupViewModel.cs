namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class StartupRow : ObservableObject
{
    public StartupRow(StartupEntry entry) { Entry = entry; IsOn = entry.Enabled; }

    public StartupEntry Entry { get; }
    public string Name => Entry.Name;
    public string Source => Entry.Source;
    public string Command => Entry.Command;
    public bool IsOn { get; private set; }

    public void Show(bool on) { IsOn = on; OnPropertyChanged(nameof(IsOn)); }
}

public partial class StartupViewModel : ViewModelBase
{
    private readonly StartupManager _startup;
    private readonly IChangeLogManager _changeLog;
    private readonly IDialogService _dialog;

    [ObservableProperty] private IReadOnlyList<StartupRow> _rows = Array.Empty<StartupRow>();
    [ObservableProperty] private string _summary = "";

    public StartupViewModel(StartupManager startup, IChangeLogManager changeLog, IDialogService dialog, ILogger<StartupViewModel> logger) : base(logger)
    {
        _startup = startup;
        _changeLog = changeLog;
        _dialog = dialog;
    }

    public void Refresh()
    {
        try { Rows = _startup.GetEntries().Select(e => new StartupRow(e)).ToList(); }
        catch (Exception ex) { Logger.LogError(ex, "Cannot read startup entries"); }
        UpdateSummary();
    }

    private void UpdateSummary() => Summary = $"{Rows.Count(r => r.IsOn)} de {Rows.Count} se abren al iniciar Windows";

    [RelayCommand]
    private async Task ToggleAsync(StartupRow? row)
    {
        if (row == null) return;
        var want = !row.IsOn; // the switch already flipped visually; IsOn still holds the old value
        string? error = null;
        try
        {
            _startup.SetEnabled(row.Entry, want);
            row.Show(want);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Startup toggle failed: {Name}", row.Name);
            row.Show(row.IsOn);
            error = ex.Message;
        }
        UpdateSummary();
        await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, row.Name, "Startup", want ? "Activado al inicio" : "Quitado del inicio", error == null, error);
        if (error != null) await _dialog.ShowErrorAsync("No se pudo cambiar", error);
    }
}
