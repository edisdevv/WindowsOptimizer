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

        var point = await Task.Run(() => restorePoints.CreateRestorePointAsync("Windows Optimizer - Antes de optimizar"));
        if (point.Success) return true;

        return await dialog.ShowConfirmationAsync(
            "Punto de restauración no creado",
            $"{point.ErrorMessage}\n\n¿Continuar sin punto de restauración?",
            "Continuar", "Cancelar");
    }

    public static async Task LogPrivacyResultsAsync(IChangeLogManager changeLog, IEnumerable<PrivacyOperationResult> results)
    {
        foreach (var r in results)
        {
            await changeLog.LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12],
                Timestamp: DateTime.UtcNow,
                Type: ChangeType.PrivacySettingChanged,
                TargetName: r.SettingId,
                TargetType: "Privacy",
                PreviousValue: "",
                NewValue: r.Message,
                WasSuccessful: r.Success,
                ErrorMessage: r.Success ? null : r.Message));
        }
    }
}
