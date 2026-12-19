namespace WindowsOptimizer.Core.Models;

public enum ServiceStartupType
{
    Automatic = 2,
    Manual = 3,
    Disabled = 4,
    AutomaticDelayedStart = 5
}

public enum ServiceStatus
{
    Stopped = 1,
    StartPending = 2,
    StopPending = 3,
    Running = 4,
    ContinuePending = 5,
    PausePending = 6,
    Paused = 7
}

public enum ServiceOptimizationCategory
{
    SafeToDisable,
    Optional,
    NotRecommended,
    Critical
}

public enum ServiceRecommendation
{
    Disable,
    SetToManual,
    KeepAsIs,
    Investigate
}

public record ServiceInfo(
    string Name,
    string DisplayName,
    string Description,
    ServiceStatus CurrentStatus,
    ServiceStartupType CurrentStartupType,
    ServiceOptimizationCategory Category,
    ServiceRecommendation Recommendation,
    string RecommendationReason,
    bool IsCritical,
    bool CanBeModified
);

public record ServiceOriginalState(
    string ServiceName,
    ServiceStartupType OriginalStartupType,
    ServiceStatus OriginalStatus,
    DateTime CapturedAt
);

public record ServiceOperationResult(
    bool Success,
    string ServiceName,
    string Message,
    Exception? Exception = null
);