namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public partial class ProfilesViewModel : ViewModelBase
{
    private readonly TweakEngine _engine;
    private readonly IServiceManager _serviceManager;
    private readonly IDialogService _dialog;
    private readonly IRestorePointManager _restorePoints;
    private readonly IChangeLogManager _changeLog;
    private readonly IAdminRightsChecker _admin;
    private readonly ILogger<ProfilesViewModel> _logger;

    public IReadOnlyList<OptimizationProfile> Profiles => OptimizationProfiles.All;
    public GameModeViewModel Game { get; }

    [ObservableProperty]
    private bool _showCommands;

    public ProfilesViewModel(TweakEngine engine, IServiceManager serviceManager, IDialogService dialog, IRestorePointManager restorePoints,
        IChangeLogManager changeLog, IAdminRightsChecker admin, GameMode gameMode, ILogger<ProfilesViewModel> logger) : base(logger)
    {
        Game = new GameModeViewModel(gameMode);
        _engine = engine;
        _serviceManager = serviceManager;
        _dialog = dialog;
        _restorePoints = restorePoints;
        _changeLog = changeLog;
        _admin = admin;
        _logger = logger;
    }

    [RelayCommand]
    private async Task ApplyAsync(OptimizationProfile? profile)
    {
        if (profile == null || !await EnsureAdminAsync()) return;
        var ok = await _dialog.ShowConfirmationAsync($"Perfil {profile.Name}",
            $"Se hará lo siguiente:\n\n• Desactivar hasta {profile.Services.Length} servicios\n• Aplicar {profile.Steps.Length} ajustes\n\n" +
            "Podrás deshacerlo con «Revertir» en este perfil.", "Aplicar", "Cancelar");
        if (!ok || !await ChangeSafety.EnsureRestorePointAsync(_restorePoints, _dialog)) return;

        SetBusy(true, $"Aplicando el perfil {profile.Name}...");
        try
        {
            var all = await _serviceManager.GetAllServicesAsync();
            var (done, failed) = await ChangeSafety.DisableServicesAsync(_serviceManager, _changeLog,
                all.Where(s => profile.Services.Contains(s.Name, StringComparer.OrdinalIgnoreCase)
                               && !s.IsCritical && s.CanBeModified && s.CurrentStartupType != ServiceStartupType.Disabled));

            var states = await _engine.ReadAsync(profile.Steps);
            // What is already on is not touched, so "Revertir" only undoes what LagOS did
            var failures = await RunStepsAsync(profile.Steps.Where(s => states[s.Id] == TweakState.Off), s => _engine.SetAsync(s, true));
            await LogAsync(profile, "Aplicado", failures.Count == 0 && failed == 0);

            await _dialog.ShowInfoAsync($"Perfil {profile.Name} aplicado",
                $"Servicios desactivados: {done}" + (failed > 0 ? $" ({failed} fallaron)" : "") +
                $"\nAjustes aplicados: {profile.Steps.Length - failures.Count} de {profile.Steps.Length}" +
                (failures.Count > 0 ? "\n\nFallaron:\n" + string.Join("\n", failures) : "") +
                "\n\nAlgunos cambios (ratón, extensiones) se ven al volver a iniciar sesión.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Profile {Profile} failed", profile.Name);
            await _dialog.ShowErrorAsync("Error", $"No se pudo aplicar el perfil: {ex.Message}");
        }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task RevertAsync(OptimizationProfile? profile)
    {
        if (profile == null || !await EnsureAdminAsync()) return;
        var ok = await _dialog.ShowConfirmationAsync($"Revertir {profile.Name}",
            "Se reactivarán los servicios que desactivó LagOS de este perfil y sus ajustes volverán a como los tenías antes.",
            "Revertir", "Cancelar");
        if (!ok) return;

        SetBusy(true, $"Revirtiendo el perfil {profile.Name}...");
        try
        {
            int restored = 0, failed = 0;
            foreach (var rec in DisabledServicesStore.Load().Where(r => profile.Services.Contains(r.Name, StringComparer.OrdinalIgnoreCase)))
            {
                if (await ChangeSafety.RestoreServiceAsync(_serviceManager, _changeLog, rec) == null) restored++; else failed++;
            }

            var failures = await RunStepsAsync(profile.Steps.Where(_engine.IsChanged).ToList(), _engine.RestoreAsync);
            await LogAsync(profile, "Revertido", failures.Count == 0 && failed == 0);

            await _dialog.ShowInfoAsync($"Perfil {profile.Name} revertido",
                $"Servicios reactivados: {restored}" + (failed > 0 ? $" ({failed} fallaron)" : "") +
                (failures.Count > 0 ? "\n\nFallaron:\n" + string.Join("\n", failures) : "\nAjustes devueltos a como estaban."));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Revert {Profile} failed", profile.Name);
            await _dialog.ShowErrorAsync("Error", $"No se pudo revertir el perfil: {ex.Message}");
        }
        finally { SetBusy(false); }
    }

    private static async Task<List<string>> RunStepsAsync(IEnumerable<SystemTweak> steps, Func<SystemTweak, Task<(bool Ok, string Message)>> run)
    {
        var failures = new List<string>();
        foreach (var step in steps)
        {
            var (ok, message) = await run(step);
            if (!ok) failures.Add($"• {step.Title}: {message}");
        }
        return failures;
    }

    private Task LogAsync(OptimizationProfile profile, string what, bool success) =>
        _changeLog.LogChangeAsync(new ChangeLogEntry(
            Id: Guid.NewGuid().ToString("N")[..12], Timestamp: DateTime.UtcNow, Type: ChangeType.ProfileApplied,
            TargetName: $"Perfil {profile.Name}", TargetType: "Profile", PreviousValue: "", NewValue: what,
            WasSuccessful: success, ErrorMessage: success ? null : "Algunos pasos fallaron"));

    private async Task<bool> EnsureAdminAsync()
    {
        if (_admin.IsRunningAsAdmin()) return true;
        await _dialog.ShowWarningAsync("Se necesita administrador",
            "Los perfiles cambian servicios y ajustes del sistema. Cierra LagOS y ábrela con WindowsOptimizer_Admin.bat o con «Ejecutar como administrador».");
        return false;
    }
}
