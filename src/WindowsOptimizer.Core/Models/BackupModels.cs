namespace WindowsOptimizer.Core.Models;

public enum BackupType
{
    Services,
    Privacy,
    Full
}

public enum RestorePointStatus
{
    Created,
    Failed,
    NotSupported,
    InsufficientSpace
}

public record BackupEntry(
    string Id,
    BackupType Type,
    DateTime CreatedAt,
    string Description,
    string FilePath,
    long SizeBytes,
    int ItemsCount,
    WindowsVersion WindowsVersionAtBackup,
    int BuildNumberAtBackup
);

public record RestoreOperationResult(
    bool Success,
    string BackupId,
    int RestoredItemsCount,
    int FailedItemsCount,
    string Message,
    Exception? Exception = null
);

public record RestorePointInfo(
    bool Success,
    string SequenceNumber,
    string Description,
    DateTime CreationTime,
    RestorePointStatus Status,
    string? ErrorMessage = null
);

public record ChangeLogEntry(
    string Id,
    DateTime Timestamp,
    ChangeType Type,
    string TargetName,
    string TargetType,
    string PreviousValue,
    string NewValue,
    bool WasSuccessful,
    string? ErrorMessage = null
);

public enum ChangeType
{
    ServiceStartupTypeChanged,
    ServiceStatusChanged,
    PrivacySettingChanged,
    RestorePointCreated,
    BackupCreated,
    BackupRestored,
    AppUninstalled,
    ProfileApplied,
    ScheduledTaskRun,
    SystemTweakChanged
}