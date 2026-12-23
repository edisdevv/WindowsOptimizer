namespace WindowsOptimizer.App.ViewModels;

using WindowsOptimizer.App.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;
using WindowsOptimizer.Core.Services;

public partial class RestoreViewModel : ViewModelBase
{
    private readonly IBackupManager _backupManager;
    private readonly IRestorePointManager _restorePointManager;
    private readonly IChangeLogManager _changeLog;
    private readonly IDialogService _dialog;
    private readonly AppliedChanges _applied;
    private readonly IAdminRightsChecker _admin;
    private readonly ILogger<RestoreViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<BackupEntry> _backups = new();

    [ObservableProperty]
    private ObservableCollection<RestorePointInfo> _restorePoints = new();

    [ObservableProperty]
    private ObservableCollection<ChangeLogEntry> _changeLogEntries = new();

    [ObservableProperty]
    private BackupEntry? _selectedBackup;

    [ObservableProperty]
    private bool _isSystemRestoreEnabled;

    [ObservableProperty]
    private DateTime? _logSince = DateTime.UtcNow.AddDays(-30);

    [ObservableProperty]
    private int _logLimit = 100;

    public int[] LogLimits { get; } = { 50, 100, 200, 500, 1000 };

    public RestoreViewModel(
        IBackupManager backupManager,
        IRestorePointManager restorePointManager,
        IChangeLogManager changeLog,
        IDialogService dialog,
        AppliedChanges applied,
        IAdminRightsChecker admin,
        ILogger<RestoreViewModel> logger) : base(logger)
    {
        _backupManager = backupManager;
        _restorePointManager = restorePointManager;
        _changeLog = changeLog;
        _dialog = dialog;
        _applied = applied;
        _admin = admin;
        _logger = logger;
    }

    [RelayCommand]
    private async Task UndoAllAsync()
    {
        if (IsBusy || !await ChangeSafety.EnsureAdminAsync(_admin, _dialog)) return;
        var failed = new List<string>();
        IReadOnlyList<AppliedChange> changes;
        try
        {
            changes = _applied.Read();
            if (changes.Count == 0)
            {
                await _dialog.ShowInfoAsync("Deshacer todo", "LagOS no tiene ningún cambio que deshacer.");
                return;
            }
            var names = string.Join("\n", changes.Take(15).Select(c => $"• {c.Name}")) + (changes.Count > 15 ? $"\n• y {changes.Count - 15} más" : "");
            if (!await _dialog.ShowConfirmationAsync("¿Deshacer todo?",
                    $"Cada cambio volverá a como estaba antes de LagOS:\n\n{names}\n\nLas apps desinstaladas y los archivos borrados no vuelven.", "Deshacer todo", "Cancelar")
                || !await ChangeSafety.EnsureRestorePointAsync(_restorePointManager, _dialog)) return;

            for (var i = 0; i < changes.Count; i++)
            {
                SetBusy(true, $"Deshaciendo {i + 1} de {changes.Count}: {changes[i].Name}...");
                if (await changes[i].Undo() is { } error) failed.Add($"• {changes[i].Name}: {error}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Undo all failed");
            await _dialog.ShowErrorAsync("Error", ex.Message);
            return;
        }
        finally { SetBusy(false); }

        await LoadAsync();
        var result = $"Cambios deshechos: {changes.Count - failed.Count} de {changes.Count}.\n\nReinicia el equipo para que todo haga efecto.";
        if (failed.Count == 0) await _dialog.ShowInfoAsync("Deshacer todo", result);
        else await _dialog.ShowWarningAsync("Deshacer todo", $"{result}\n\nNo se pudieron deshacer:\n{string.Join("\n", failed)}");
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        SetBusy(true, "Cargando datos de restauración...");
        try
        {
            await LoadBackupsAsync();
            await LoadRestorePointsAsync();
            await LoadChangeLogAsync();
            
            IsSystemRestoreEnabled = await _restorePointManager.IsSystemRestoreEnabledAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading restore view");
            await _dialog.ShowErrorAsync("Error", $"No se pudieron cargar los datos: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LoadBackupsAsync()
    {
        var backups = await _backupManager.ListBackupsAsync();
        Backups.Clear();
        foreach (var b in backups)
        {
            Backups.Add(b with { CreatedAt = b.CreatedAt.ToLocalTime() }); // stored in UTC
        }
    }

    private async Task LoadRestorePointsAsync()
    {
        var points = await Task.Run(() => _restorePointManager.ListRestorePointsAsync());
        RestorePoints.Clear();
        foreach (var p in points)
        {
            RestorePoints.Add(p);
        }
    }

    private async Task LoadChangeLogAsync()
    {
        var entries = await _changeLog.GetChangeLogAsync(LogSince?.ToUniversalTime(), LogLimit);
        ChangeLogEntries.Clear();
        foreach (var e in entries)
        {
            ChangeLogEntries.Add(e with { Timestamp = e.Timestamp.ToLocalTime() });
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadAsync();
    }

    [RelayCommand]
    private async Task CreateFullBackupAsync()
    {
        var description = await _dialog.ShowInputAsync(
            "Crear copia completa",
            "Crear copia de seguridad completa (servicios + privacidad).\nDescripción:",
            "Copia completa automática");

        if (string.IsNullOrWhiteSpace(description)) return;

        SetBusy(true, "Creando copia de seguridad completa...");
        try
        {
            var backup = await _backupManager.CreateFullBackupAsync(description);
            await _dialog.ShowInfoAsync("Éxito", 
                $"Copia completa creada: {backup.Id}\n" +
                $"{backup.ItemsCount} elementos guardados");
            await LoadBackupsAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating full backup");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task RestoreBackupAsync(BackupEntry? backup)
    {
        if (backup == null) return;

        var confirm = await _dialog.ShowConfirmationAsync(
            "Restaurar copia",
            $"¿Restaurar la copia de seguridad '{backup.Id}'?\n\n" +
            $"Tipo: {EnumLabelConverter.Label(backup.Type)}\n" +
            $"Fecha: {backup.CreatedAt:yyyy-MM-dd HH:mm}\n" +
            $"Elementos: {backup.ItemsCount}\n\n" +
            "Esto revertirá los cambios a su estado anterior.",
            "Restaurar", "Cancelar");

        if (!confirm) return;

        SetBusy(true, "Restaurando copia de seguridad...");
        try
        {
            var result = await Task.Run(() => _backupManager.RestoreBackupAsync(backup.Id));
            
            if (result.Success)
            {
                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.BackupRestored,
                    TargetName: backup.Id,
                    TargetType: "Backup",
                    PreviousValue: "",
                    NewValue: $"{result.RestoredItemsCount} elementos restaurados",
                    WasSuccessful: true));
                await LoadChangeLogAsync();

                await _dialog.ShowInfoAsync("Éxito", 
                    $"Restauración completada:\n" +
                    $"- Elementos restaurados: {result.RestoredItemsCount}\n" +
                    $"- Fallidos: {result.FailedItemsCount}");
                
                await LoadBackupsAsync();
            }
            else
            {
                await _dialog.ShowErrorAsync("Error", result.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring backup {BackupId}", backup.Id);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task DeleteBackupAsync(BackupEntry? backup)
    {
        if (backup == null) return;

        var confirm = await _dialog.ShowConfirmationAsync(
            "Eliminar copia",
            $"¿Eliminar la copia de seguridad '{backup.Id}'?\n\n" +
            "Esta acción no se puede deshacer.",
            "Eliminar", "Cancelar");

        if (!confirm) return;

        SetBusy(true, "Eliminando...");
        try
        {
            var success = await _backupManager.DeleteBackupAsync(backup.Id);
            if (success)
            {
                await _dialog.ShowInfoAsync("Eliminado", "Copia de seguridad eliminada correctamente.");
                await LoadBackupsAsync();
            }
            else
            {
                await _dialog.ShowErrorAsync("Error", "No se pudo eliminar la copia de seguridad.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting backup {BackupId}", backup.Id);
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task ExportBackupAsync(BackupEntry? backup)
    {
        if (backup == null) return;

        var dialog = new SaveFileDialog
        {
            Title = Lang.T("Exportar copia de seguridad"),
            Filter = "LagOS Backup (*.wobackup)|*.wobackup|JSON (*.json)|*.json",
            FileName = $"WindowsOptimizer_{backup.Type}_{backup.Id}.wobackup"
        };

        if (dialog.ShowDialog() == true)
        {
            SetBusy(true, "Exportando...");
            try
            {
                await _backupManager.ExportBackupAsync(backup.Id, dialog.FileName);
                await _dialog.ShowInfoAsync("Éxito", $"Copia exportada a:\n{dialog.FileName}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exporting backup");
                await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    [RelayCommand]
    private async Task ImportBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = Lang.T("Importar copia de seguridad"),
            Filter = "LagOS Backup (*.wobackup)|*.wobackup|JSON (*.json)|*.json"
        };

        if (dialog.ShowDialog() == true)
        {
            SetBusy(true, "Importando...");
            try
            {
                var backup = await _backupManager.ImportBackupAsync(dialog.FileName);
                await _dialog.ShowInfoAsync("Éxito", 
                    $"Copia importada: {backup.Id}\n" +
                    $"Tipo: {EnumLabelConverter.Label(backup.Type)}\n" +
                    $"Elementos: {backup.ItemsCount}");
                await LoadBackupsAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error importing backup");
                await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }
    }

    [RelayCommand]
    private async Task RestoreToLatestAsync()
    {
        var latest = RestorePoints.OrderByDescending(p => p.CreationTime).FirstOrDefault();
        if (latest == null)
        {
            await _dialog.ShowWarningAsync("Sin puntos de restauración", "Aún no hay ningún punto al que volver. Crea uno primero.");
            return;
        }
        await RestoreToPointAsync(latest);
    }

    [RelayCommand]
    private async Task RestoreToPointAsync(RestorePointInfo? point)
    {
        if (point == null) return;

        var confirm = await _dialog.ShowConfirmationAsync(
            "Volver a un punto de restauración",
            $"Vas a volver el sistema a:\n\n• {point.Description}\n• {point.CreationTime:dd/MM/yyyy HH:mm}\n\n" +
            "Se desharán los cambios hechos en Windows, programas y controladores después de esa fecha " +
            "(tus documentos no se tocan).\n\nWindows se REINICIARÁ para completarlo. Guarda tu trabajo antes de continuar.",
            "Restaurar y reiniciar", "Cancelar");
        if (!confirm) return;

        SetBusy(true, "Programando restauración...");
        try
        {
            var (ok, message) = await Task.Run(() => _restorePointManager.RestoreToPointAsync(point.SequenceNumber));
            await _changeLog.LogChangeAsync(new ChangeLogEntry(
                Id: Guid.NewGuid().ToString("N")[..12],
                Timestamp: DateTime.UtcNow,
                Type: ChangeType.BackupRestored,
                TargetName: point.Description,
                TargetType: "RestorePoint",
                PreviousValue: "",
                NewValue: $"Seq {point.SequenceNumber}",
                WasSuccessful: ok,
                ErrorMessage: ok ? null : message));
            await LoadChangeLogAsync();

            if (ok) await _dialog.ShowInfoAsync("Restauración programada", message);
            else await _dialog.ShowErrorAsync("No se pudo restaurar", message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring to point");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task CreateRestorePointAsync()
    {
        var description = await _dialog.ShowInputAsync(
            "Crear punto de restauración",
            "Descripción para el punto de restauración:",
            $"LagOS - {DateTime.Now:yyyy-MM-dd HH:mm}");

        if (string.IsNullOrWhiteSpace(description)) return;

        SetBusy(true, "Creando punto de restauración...");
        try
        {
            var result = await Task.Run(() => _restorePointManager.CreateRestorePointAsync(description));
            
            if (result.Success)
            {
                await _changeLog.LogChangeAsync(new ChangeLogEntry(
                    Id: Guid.NewGuid().ToString("N")[..12],
                    Timestamp: DateTime.UtcNow,
                    Type: ChangeType.RestorePointCreated,
                    TargetName: "Punto de restauración",
                    TargetType: "RestorePoint",
                    PreviousValue: "",
                    NewValue: description,
                    WasSuccessful: true));
                await LoadChangeLogAsync();

                await _dialog.ShowInfoAsync("Éxito", "Punto de restauración creado.");
                
                await LoadRestorePointsAsync();
            }
            else
            {
                await _dialog.ShowWarningAsync("No disponible", 
                    $"No se pudo crear: {result.ErrorMessage}\n\n" +
                    "Verifica que la protección del sistema esté activada y tengas permisos de administrador.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating restore point");
            await _dialog.ShowErrorAsync("Error", $"Error: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task RefreshLogsAsync()
    {
        await LoadChangeLogAsync();
    }

    [RelayCommand]
    private async Task ClearLogsAsync()
    {
        var confirm = await _dialog.ShowConfirmationAsync(
            "Limpiar historial",
            "¿Eliminar todo el historial de cambios?\nEsta acción no se puede deshacer.",
            "Limpiar", "Cancelar");

        if (!confirm) return;

        await _changeLog.ClearChangeLogAsync();
        ChangeLogEntries.Clear();
        await _dialog.ShowInfoAsync("Completado", "Historial de cambios limpiado.");
    }
}
