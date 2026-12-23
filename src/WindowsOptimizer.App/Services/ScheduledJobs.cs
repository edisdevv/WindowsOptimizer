namespace WindowsOptimizer.App.Services;

using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.Core.Extensions;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed record JobDef(string Id, string Title, string Description, string Frequency = "Cada día");

/// <summary>
/// Recurring maintenance run by the Windows Task Scheduler (folder \LagOS\), so it works with the app closed.
/// The task starts "LagOS.exe --auto &lt;id&gt;", which runs the job without a window and exits.
/// </summary>
public static class ScheduledJobs
{
    public static readonly IReadOnlyList<JobDef> All = new[]
    {
        new JobDef("cache", "Borrar caché", "Elimina temporales, caché de gráficos, informes de error y miniaturas."),
        new JobDef("restorepoint", "Crear punto de restauración", "Crea un punto al que volver si algo sale mal."),
        new JobDef("reapply", "Reaplicar tus ajustes", "Después de una actualización grande de Windows, vuelve a aplicar los ajustes que haya cambiado.", "Al iniciar sesión"),
    };

    public static readonly IReadOnlyList<string> Frequencies = new[] { "Cada día", "Cada lunes", "Cada domingo", "Al iniciar sesión" };

    private const string Folder = @"\LagOS\";

    private static string Quote(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>The PowerShell lines that register the task. Runs elevated, only while the user is signed in.</summary>
    public static string[] BuildRegisterLines(string id, string frequency, string time, string exePath, string runLevel = "Highest")
    {
        var trigger = frequency switch
        {
            "Cada lunes" => $"New-ScheduledTaskTrigger -Weekly -DaysOfWeek Monday -At {Quote(time)}",
            "Cada domingo" => $"New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At {Quote(time)}",
            "Al iniciar sesión" => "New-ScheduledTaskTrigger -AtLogOn",
            _ => $"New-ScheduledTaskTrigger -Daily -At {Quote(time)}",
        };
        return new[]
        {
            $"$a = New-ScheduledTaskAction -Execute {Quote(exePath)} -Argument '--auto {id}'",
            $"$t = {trigger}",
            $"$p = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel {runLevel}",
            "$s = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 1)", // runs a missed task when the PC was off
            $"Register-ScheduledTask -TaskName {Quote(id)} -TaskPath {Quote(Folder)} -Action $a -Trigger $t -Principal $p -Settings $s -Force -ErrorAction Stop | Out-Null",
        };
    }

    public static bool IsValidTime(string time) => Regex.IsMatch(time, @"^([01]?\d|2[0-3]):[0-5]\d$");

    public static Task<(bool Ok, string Output)> ScheduleAsync(string id, string frequency, string time) =>
        PowerShellRunner.RunAsync(BuildRegisterLines(id, frequency, time, Environment.ProcessPath ?? "LagOS.exe"));

    public static Task<(bool Ok, string Output)> RemoveAsync(string id) =>
        PowerShellRunner.RunAsync(new[] { $"Unregister-ScheduledTask -TaskName {Quote(id)} -TaskPath {Quote(Folder)} -Confirm:$false -ErrorAction Stop" });

    /// <summary>One line of text per scheduled job id ("Cada día · próxima: …"). Jobs that are not scheduled are absent.</summary>
    public static async Task<Dictionary<string, string>> QueryAsync()
    {
        var ids = string.Join(",", All.Select(j => Quote(j.Id)));
        var (_, output) = await PowerShellRunner.RunAsync(new[]
        {
            $"foreach ($n in {ids}) {{ $t = Get-ScheduledTask -TaskPath {Quote(Folder)} -TaskName $n -ErrorAction SilentlyContinue; " +
            "if ($t) { $i = $t | Get-ScheduledTaskInfo; $g = $t.Triggers[0]; " +
            "\"$n|$($g.CimClass.CimClassName)|$($g.DaysOfWeek)|$($g.StartBoundary)|$($i.NextRunTime.ToString('o'))|$($i.LastRunTime.ToString('o'))|$($i.LastTaskResult)\" } }",
        });

        var result = new Dictionary<string, string>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Trim().Split('|');
            if (f.Length < 7) continue;
            result[f[0]] = Describe(f);
        }
        return result;
    }

    private static string Describe(string[] f)
    {
        var freq = f[1].Contains("Logon") ? "Al iniciar sesión"
            : f[1].Contains("Weekly") ? (f[2] == "1" ? "Cada domingo" : "Cada lunes") // DaysOfWeek flags: 1 = Sunday, 2 = Monday
            : "Cada día";
        var text = $"Programada: {freq}";
        if (DateTime.TryParse(f[3], CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) && !freq.StartsWith("Al "))
            text += $" a las {start:HH:mm}";
        if (DateTime.TryParse(f[4], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var next) && next.Year > 2000)
            text += $" · próxima: {next.ToLocalTime():g}";
        text += DateTime.TryParse(f[5], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var last) && last.Year > 2000
            ? $" · última: {last.ToLocalTime():g}" + (f[6] == "0" ? "" : $" (código {f[6]})")
            : " · aún no se ha ejecutado";
        return text;
    }

    private static IHost CreateHost() => Host.CreateDefaultBuilder().ConfigureServices(s => s.AddWindowsOptimizerCore()
        .AddSingleton<TweakEngine>().AddSingleton<AppliedChanges>()).Build();

    /// <summary>Headless entry point for "LagOS.exe --auto id". Returns the process exit code.</summary>
    public static async Task<int> RunAsync(string id)
    {
        var job = All.FirstOrDefault(j => j.Id == id);
        if (job == null) return 2;
        try
        {
            using var host = CreateHost();
            bool ok;
            string message;
            if (id == "reapply")
            {
                var (done, failed) = await host.Services.GetRequiredService<AppliedChanges>().ReapplyAsync(Environment.OSVersion.Version.Build, async () =>
                {
                    if (Properties.Settings.Default.AutoCreateRestorePoint)
                        await host.Services.GetRequiredService<IRestorePointManager>().CreateRestorePointAsync("LagOS - Reaplicar ajustes");
                });
                if (done.Count + failed.Count == 0) return 0; // almost every sign-in: nothing to tell
                ok = failed.Count == 0;
                message = $"Ajustes reaplicados: {done.Count}" + (ok ? "" : $" · {string.Join("; ", failed)}");
                if (done.Count > 0) Toast.Show("Windows se actualizó", $"Ajustes que LagOS volvió a aplicar: {done.Count}. Reinicia el equipo para que todo haga efecto.");
            }
            else if (id == "cache")
            {
                ok = true;
                message = $"{AppSize.Format(await CacheCleaner.CleanAsync())} liberados";
            }
            else
            {
                var point = await host.Services.GetRequiredService<IRestorePointManager>().CreateRestorePointAsync("LagOS - Programado");
                ok = point.Success;
                message = ok ? "Punto de restauración creado" : point.ErrorMessage ?? "No se pudo crear";
            }

            await host.Services.GetRequiredService<IChangeLogManager>().LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow, Type: ChangeType.ScheduledTaskRun,
                TargetName: $"Tarea programada: {job.Title}", TargetType: "Scheduled", PreviousValue: "", NewValue: message,
                WasSuccessful: ok, ErrorMessage: ok ? null : message));
            return ok ? 0 : 1;
        }
        catch (Exception)
        {
            return 1;
        }
    }

    /// <summary>Headless entry point for "LagOS.exe --apply file.json|preset". It asks nothing: whoever typed the command already chose. 0 = done, 1 = something failed, 2 = unknown file or preset.</summary>
    public static async Task<int> ApplyAsync(string what)
    {
        try
        {
            using var host = CreateHost();
            return await ApplyAsync(what, host.Services.GetRequiredService<TweakEngine>(), host.Services.GetRequiredService<IRestorePointManager>(), host.Services.GetRequiredService<IChangeLogManager>());
        }
        catch (Exception)
        {
            return 1;
        }
    }

    public static async Task<int> ApplyAsync(string what, TweakEngine engine, IRestorePointManager points, IChangeLogManager changeLog)
    {
        IReadOnlyList<SystemTweak> tweaks;
        try
        {
            tweaks = SystemTweaks.Preset(what)?.Select(SystemTweaks.Get).ToList() ?? TweakFile.Read(await File.ReadAllTextAsync(what)).Tweaks;
        }
        catch (Exception)
        {
            return 2;
        }

        var states = await engine.ReadAsync(tweaks);
        var pending = tweaks.Where(t => states[t.Id] == TweakState.Off).ToList();
        if (pending.Count == 0) return 0;
        if (Properties.Settings.Default.AutoCreateRestorePoint)
        {
            var point = await points.CreateRestorePointAsync("LagOS - Línea de comandos");
            if (!point.Success)
            {
                await ChangeSafety.LogAsync(changeLog, ChangeType.RestorePointCreated, "Punto de restauración", "RestorePoint", "No se pudo crear", false, point.ErrorMessage);
                return 1;
            }
        }

        var code = 0;
        foreach (var tweak in pending)
        {
            var (ok, message) = await engine.SetAsync(tweak, true);
            await ChangeSafety.LogAsync(changeLog, ChangeType.SystemTweakChanged, tweak.Title, "Tweak", "Activado (línea de comandos)", ok, message);
            if (!ok) code = 1;
        }
        return code;
    }
}
