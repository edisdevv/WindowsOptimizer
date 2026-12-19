namespace WindowsOptimizer.Core.Models;

public enum TelemetryLevel
{
    Security = 0,
    Basic = 1,
    Enhanced = 2,
    Full = 3,
    NotConfigured = -1
}

public enum PrivacySettingScope
{
    User,
    Machine,
    Both
}

public enum PrivacySettingAvailability
{
    Available,
    RequiresAdmin,
    RequiresProEdition,
    RequiresEnterpriseEdition,
    NotSupported,
    BlockedByPolicy
}

public record PrivacySetting(
    string Id,
    string Name,
    string Description,
    string Category,
    bool CurrentValue,
    bool RecommendedValue,
    PrivacySettingScope Scope,
    PrivacySettingAvailability Availability,
    string RegistryPath,
    string RegistryValueName,
    object? RegistryValueWhenEnabled,
    object? RegistryValueWhenDisabled,
    string WhatChangesWhenDisabled,
    bool RequiresRestart,
    string? GroupPolicyPath = null
);

public record PrivacyOperationResult(
    bool Success,
    string SettingId,
    string Message,
    bool RequiresRestart,
    Exception? Exception = null
);