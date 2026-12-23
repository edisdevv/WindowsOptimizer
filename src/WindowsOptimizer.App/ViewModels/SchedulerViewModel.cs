namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;

/// <summary>One row of the page: a job plus the frequency and time the user picked.</summary>
public partial class ScheduledJobItem : ObservableObject
{
    public const string NotScheduled = "No programada";

    public ScheduledJobItem(JobDef def)
    {
        Def = def;
        _frequency = def.Frequency;
    }

    public JobDef Def { get; }

    [ObservableProperty] private string _frequency;
    [ObservableProperty] private string _time = "03:00";
    [ObservableProperty] private string _status = ScheduledJobItem.NotScheduled;
}

public partial class SchedulerViewModel : ViewModelBase
{
    private readonly IDialogService _dialog;
    private readonly IAdminRightsChecker _admin;

    public IReadOnlyList<ScheduledJobItem> Jobs { get; } = ScheduledJobs.All.Select(d => new ScheduledJobItem(d)).ToList();
    public IReadOnlyList<string> Frequencies => ScheduledJobs.Frequencies;

    public SchedulerViewModel(IDialogService dialog, IAdminRightsChecker admin, ILogger<SchedulerViewModel> logger) : base(logger)
    {
        _dialog = dialog;
        _admin = admin;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        SetBusy(true, "Leyendo las tareas programadas...");
        try
        {
            var status = await ScheduledJobs.QueryAsync();
            foreach (var j in Jobs) j.Status = status.GetValueOrDefault(j.Def.Id, ScheduledJobItem.NotScheduled);
        }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task ScheduleAsync(ScheduledJobItem? job)
    {
        if (job == null || !await EnsureAdminAsync()) return;
        var time = job.Time.Trim();
        if (job.Frequency != "Al iniciar sesión" && !ScheduledJobs.IsValidTime(time))
        {
            await _dialog.ShowWarningAsync("Hora no válida", "Escribe la hora como HH:mm, por ejemplo 03:00 o 21:30.");
            return;
        }

        SetBusy(true, "Programando la tarea...");
        var (ok, output) = await ScheduledJobs.ScheduleAsync(job.Def.Id, job.Frequency, time);
        SetBusy(false);
        if (!ok) await _dialog.ShowErrorAsync("No se pudo programar", FirstLine(output));
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task RemoveAsync(ScheduledJobItem? job)
    {
        if (job == null || job.Status == ScheduledJobItem.NotScheduled || !await EnsureAdminAsync()) return;
        SetBusy(true, "Quitando la tarea...");
        var (ok, output) = await ScheduledJobs.RemoveAsync(job.Def.Id);
        SetBusy(false);
        if (!ok) await _dialog.ShowErrorAsync("No se pudo quitar", FirstLine(output));
        await RefreshAsync();
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim() is { Length: > 0 } l ? l : "Error desconocido.";

    private async Task<bool> EnsureAdminAsync()
    {
        if (_admin.IsRunningAsAdmin()) return true;
        await _dialog.ShowWarningAsync("Se necesita administrador",
            "Las tareas programadas se crean con permisos elevados. Cierra LagOS y ábrela con WindowsOptimizer_Admin.bat o con «Ejecutar como administrador».");
        return false;
    }
}
