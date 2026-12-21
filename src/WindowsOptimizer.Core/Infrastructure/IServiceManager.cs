namespace WindowsOptimizer.Core.Infrastructure;

using WindowsOptimizer.Core.Models;

public interface IServiceManager
{
    Task<IReadOnlyList<ServiceInfo>> GetAllServicesAsync(CancellationToken ct = default);
    Task<ServiceInfo?> GetServiceAsync(string serviceName, CancellationToken ct = default);
    Task<ServiceOperationResult> SetStartupTypeAsync(string serviceName, ServiceStartupType startupType, CancellationToken ct = default);
    Task<ServiceOperationResult> StartServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default);
    Task<ServiceOperationResult> StopServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default);
    Task<ServiceOperationResult> RestartServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default);
    Task<IReadOnlyList<ServiceOriginalState>> BackupServicesAsync(IEnumerable<string> serviceNames, CancellationToken ct = default);
    Task<ServiceOperationResult> RestoreServiceAsync(ServiceOriginalState originalState, CancellationToken ct = default);
    Task<bool> IsServiceCriticalAsync(string serviceName, CancellationToken ct = default);
    Task<ServiceOperationResult> ValidateServiceModificationAsync(string serviceName, ServiceStartupType targetStartupType, CancellationToken ct = default);
}

public interface ISystemInfoProvider
{
    Task<SystemInfo> GetSystemInfoAsync(CancellationToken ct = default);
    Task<OptimizationSummary> GetOptimizationSummaryAsync(CancellationToken ct = default);
}

public interface IPrivacyManager
{
    Task<IReadOnlyList<PrivacySetting>> GetAllPrivacySettingsAsync(CancellationToken ct = default);
    Task<PrivacySetting?> GetPrivacySettingAsync(string settingId, CancellationToken ct = default);
    Task<PrivacyOperationResult> SetPrivacySettingAsync(string settingId, bool enabled, CancellationToken ct = default);
    Task<IReadOnlyList<PrivacyOperationResult>> ApplyRecommendedPrivacySettingsAsync(CancellationToken ct = default);
    Task<PrivacySettingAvailability> CheckSettingAvailabilityAsync(string settingId, CancellationToken ct = default);
}

public interface IBackupManager
{
    Task<BackupEntry> CreateServicesBackupAsync(string description, IReadOnlyCollection<string>? serviceNames = null, CancellationToken ct = default);
    Task<BackupEntry> CreatePrivacyBackupAsync(string description, CancellationToken ct = default);
    Task<BackupEntry> CreateFullBackupAsync(string description, CancellationToken ct = default);
    Task<IReadOnlyList<BackupEntry>> ListBackupsAsync(CancellationToken ct = default);
    Task<RestoreOperationResult> RestoreBackupAsync(string backupId, CancellationToken ct = default);
    Task<bool> DeleteBackupAsync(string backupId, CancellationToken ct = default);
    Task<BackupEntry?> GetBackupAsync(string backupId, CancellationToken ct = default);
    Task<string> ExportBackupAsync(string backupId, string filePath, CancellationToken ct = default);
    Task<BackupEntry> ImportBackupAsync(string filePath, CancellationToken ct = default);
}

public interface IRestorePointManager
{
    Task<RestorePointInfo> CreateRestorePointAsync(string description, CancellationToken ct = default);
    Task<bool> IsSystemRestoreEnabledAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RestorePointInfo>> ListRestorePointsAsync(CancellationToken ct = default);

    /// <summary>Schedules a System Restore to the given point. Windows restarts the PC to apply it.</summary>
    Task<(bool Success, string Message)> RestoreToPointAsync(string sequenceNumber, CancellationToken ct = default);
}

public interface IChangeLogManager
{
    Task LogChangeAsync(ChangeLogEntry entry, CancellationToken ct = default);
    Task<IReadOnlyList<ChangeLogEntry>> GetChangeLogAsync(DateTime? since = null, int? limit = null, CancellationToken ct = default);
    Task ClearChangeLogAsync(CancellationToken ct = default);
}

public interface IAdminRightsChecker
{
    bool IsRunningAsAdmin();
    Task<bool> RequestAdminRightsAsync(string? arguments = null);
    bool IsUacEnabled();
}