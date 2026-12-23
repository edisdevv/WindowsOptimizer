namespace WindowsOptimizer.App.ViewModels;

using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

internal static class ChangeSafety
{
    /// <summary>Honors "create restore point automatically". Returns false if the user backs out.</summary>
    public static async Task<bool> EnsureRestorePointAsync(IRestorePointManager restorePoints, IDialogService dialog)
    {
        if (!Properties.Settings.Default.AutoCreateRestorePoint) return true;

        // Callers only turn busy afterwards, and this can take a minute.
        Interlocked.Increment(ref ViewModelBase.Operations);
        RestorePointInfo point;
        try { point = await Task.Run(() => restorePoints.CreateRestorePointAsync("LagOS - Antes de optimizar")); }
        finally { Interlocked.Decrement(ref ViewModelBase.Operations); }
        if (point.Success) return true;

        return await dialog.ShowConfirmationAsync(
            "Punto de restauración no creado",
            $"{point.ErrorMessage}\n\n¿Continuar sin punto de restauración?",
            "Continuar", "Cancelar");
    }

    public static async Task<bool> EnsureAdminAsync(IAdminRightsChecker admin, IDialogService dialog)
    {
        if (admin.IsRunningAsAdmin()) return true;
        await dialog.ShowWarningAsync("Se necesita administrador",
            "Esta sección cambia ajustes del sistema. Cierra LagOS y ábrela con «Ejecutar como administrador».");
        return false;
    }

    public static Task LogAsync(IChangeLogManager changeLog, ChangeType type, string name, string kind, string what, bool success, string? error = null) =>
        changeLog.LogChangeAsync(new ChangeLogEntry(
            Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow, Type: type,
            TargetName: name, TargetType: kind, PreviousValue: "", NewValue: what,
            WasSuccessful: success, ErrorMessage: success ? null : error));

    /// <summary>Services the app considers unnecessary: safe to disable, not critical, not already disabled.</summary>
    public static IEnumerable<ServiceInfo> UnnecessaryServices(IEnumerable<ServiceInfo> all) =>
        all.Where(s => s.Category == ServiceOptimizationCategory.SafeToDisable
                       && !s.IsCritical
                       && s.CurrentStartupType != ServiceStartupType.Disabled);

    /// <summary>Disables a service, stops it if running, and remembers its original state for later re-enabling.</summary>
    public static async Task<ServiceOperationResult> DisableServiceAsync(IServiceManager services, ServiceInfo svc)
    {
        // Measure before stopping, otherwise there is nothing left to measure.
        var ram = svc.CurrentStatus == ServiceStatus.Running
            ? (await Task.Run(() => ServiceMemory.Measure(new[] { svc.Name }))).GetValueOrDefault(svc.Name)
            : 0;

        var result = await Task.Run(() => services.SetStartupTypeAsync(svc.Name, ServiceStartupType.Disabled));
        if (!result.Success) return result;

        DisabledServicesStore.Add(new DisabledServiceRecord(
            svc.Name, svc.DisplayName, svc.Description, svc.CurrentStartupType, svc.CurrentStatus, DateTime.UtcNow, ram));

        // Best effort: if it can't stop now, the Disabled setting still applies at next boot.
        if (svc.CurrentStatus == ServiceStatus.Running)
            await Task.Run(() => services.StopServiceAsync(svc.Name));

        return result;
    }

    /// <summary>Disables each service (remembering its original state) and logs every result.</summary>
    public static async Task<(int Done, int Failed)> DisableServicesAsync(IServiceManager services, IChangeLogManager changeLog, IEnumerable<ServiceInfo> targets)
    {
        int done = 0, failed = 0;
        foreach (var svc in targets.ToList())
        {
            var res = await DisableServiceAsync(services, svc);
            if (res.Success) done++; else failed++;
            await changeLog.LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow,
                Type: ChangeType.ServiceStartupTypeChanged, TargetName: svc.Name, TargetType: "Service",
                PreviousValue: svc.CurrentStartupType.ToString(), NewValue: ServiceStartupType.Disabled.ToString(),
                WasSuccessful: res.Success, ErrorMessage: res.Success ? null : res.Message));
        }
        return (done, failed);
    }

    /// <summary>Puts a service back as it was before LagOS disabled it, and logs it. Null when it worked, or the reason it failed.</summary>
    public static async Task<string?> RestoreServiceAsync(IServiceManager services, IChangeLogManager changeLog, DisabledServiceRecord rec)
    {
        var res = await Task.Run(() => services.RestoreServiceAsync(
            new ServiceOriginalState(rec.Name, rec.OriginalStartupType, rec.OriginalStatus, rec.DisabledAtUtc)));
        await changeLog.LogChangeAsync(new ChangeLogEntry(
            Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow,
            Type: ChangeType.ServiceStartupTypeChanged, TargetName: rec.Name, TargetType: "Service",
            PreviousValue: ServiceStartupType.Disabled.ToString(), NewValue: rec.OriginalStartupType.ToString(),
            WasSuccessful: res.Success, ErrorMessage: res.Success ? null : res.Message));
        if (!res.Success) return res.Message;
        DisabledServicesStore.Remove(rec.Name);
        return null;
    }

    public static async Task LogPrivacyResultsAsync(IChangeLogManager changeLog, IEnumerable<PrivacyOperationResult> results)
    {
        foreach (var r in results)
        {
            await changeLog.LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12],
                Timestamp: DateTime.UtcNow,
                Type: ChangeType.PrivacySettingChanged,
                TargetName: KnownPrivacySettings.GetDefinition(r.SettingId)?.Name ?? r.SettingId, // readable name, not the internal id
                TargetType: "Privacy",
                PreviousValue: "",
                NewValue: r.Message,
                WasSuccessful: r.Success,
                ErrorMessage: r.Success ? null : r.Message));
        }
    }
}
