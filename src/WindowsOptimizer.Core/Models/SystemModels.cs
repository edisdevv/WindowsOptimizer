namespace WindowsOptimizer.Core.Models;

public enum WindowsVersion
{
    Unknown = 0,
    Windows10 = 10,
    Windows11 = 11
}

public enum SystemArchitecture
{
    X64,
    ARM64,
    X86,
    Unknown
}

public enum WindowsEdition
{
    Unknown,
    Home,
    Pro,
    Enterprise,
    Education,
    ProEducation,
    ProForWorkstations,
    IoT,
    Server
}

public record SystemInfo(
    string MachineName,
    WindowsVersion Version,
    string VersionDisplayName,
    int BuildNumber,
    WindowsEdition Edition,
    SystemArchitecture Architecture,
    long TotalPhysicalMemoryBytes,
    string InstalledRamDisplay,
    bool IsAdmin,
    string OsVersionString
);

public record OptimizationSummary(
    int TotalServicesAnalyzed,
    int ServicesOptimized,
    int PrivacySettingsApplied,
    int CriticalServicesProtected,
    DateTime LastOptimizationDate
);