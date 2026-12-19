namespace WindowsOptimizer.Core.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Management;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class SystemInfoProvider : ISystemInfoProvider
{
    private readonly ILogger<SystemInfoProvider> _logger;
    private readonly IAdminRightsChecker _adminChecker;
    private SystemInfo? _cachedSystemInfo;
    private OptimizationSummary? _cachedOptimizationSummary;

    public SystemInfoProvider(ILogger<SystemInfoProvider> logger, IAdminRightsChecker adminChecker)
    {
        _logger = logger;
        _adminChecker = adminChecker;
    }

    public async Task<SystemInfo> GetSystemInfoAsync(CancellationToken ct = default)
    {
        if (_cachedSystemInfo != null) return _cachedSystemInfo;

        try
        {
            var machineName = Environment.MachineName;
            var isAdmin = _adminChecker.IsRunningAsAdmin();
            
            var (version, versionDisplayName, buildNumber, edition) = GetWindowsVersionInfo();
            var architecture = GetSystemArchitecture();
            var (totalMemory, memoryDisplay) = GetMemoryInfo();
            var osVersionString = $"{versionDisplayName} Build {buildNumber}";

            _cachedSystemInfo = new SystemInfo(
                MachineName: machineName,
                Version: version,
                VersionDisplayName: versionDisplayName,
                BuildNumber: buildNumber,
                Edition: edition,
                Architecture: architecture,
                TotalPhysicalMemoryBytes: totalMemory,
                InstalledRamDisplay: memoryDisplay,
                IsAdmin: isAdmin,
                OsVersionString: osVersionString
            );

            return _cachedSystemInfo;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting system info");
            throw;
        }
    }

    public async Task<OptimizationSummary> GetOptimizationSummaryAsync(CancellationToken ct = default)
    {
        if (_cachedOptimizationSummary != null) return _cachedOptimizationSummary;

        try
        {
            var serviceManager = new ServiceManager(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ServiceManager>.Instance,
                _adminChecker);
            
            var services = await serviceManager.GetAllServicesAsync(ct);
            
            var totalAnalyzed = services.Count;
            var optimized = services.Count(s => s.CurrentStartupType == ServiceStartupType.Disabled 
                && s.Category == ServiceOptimizationCategory.SafeToDisable);
            var criticalProtected = services.Count(s => s.IsCritical && s.CurrentStartupType != ServiceStartupType.Disabled);

            _cachedOptimizationSummary = new OptimizationSummary(
                TotalServicesAnalyzed: totalAnalyzed,
                ServicesOptimized: optimized,
                PrivacySettingsApplied: 0,
                CriticalServicesProtected: criticalProtected,
                LastOptimizationDate: DateTime.MinValue
            );

            return _cachedOptimizationSummary;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting optimization summary");
            return new OptimizationSummary(0, 0, 0, 0, DateTime.MinValue);
        }
    }

    public void InvalidateCache()
    {
        _cachedSystemInfo = null;
        _cachedOptimizationSummary = null;
    }

    private (WindowsVersion version, string displayName, int buildNumber, WindowsEdition edition) GetWindowsVersionInfo()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key == null) return (WindowsVersion.Unknown, "Unknown", 0, WindowsEdition.Unknown);

            var buildStr = key.GetValue("CurrentBuildNumber")?.ToString() ?? "0";
            var buildNumber = int.TryParse(buildStr, out var bn) ? bn : 0;
            
            var displayName = key.GetValue("ProductName")?.ToString() ?? "Windows";
            var editionId = key.GetValue("EditionID")?.ToString() ?? "";
            var releaseId = key.GetValue("ReleaseId")?.ToString() ?? "";

            var version = buildNumber >= 22000 ? WindowsVersion.Windows11 : WindowsVersion.Windows10;
            var edition = ParseEdition(editionId);

            return (version, displayName, buildNumber, edition);
        }
        catch
        {
            return (WindowsVersion.Unknown, "Unknown", 0, WindowsEdition.Unknown);
        }
    }

    private WindowsEdition ParseEdition(string editionId)
    {
        return editionId switch
        {
            "Professional" => WindowsEdition.Pro,
            "Enterprise" => WindowsEdition.Enterprise,
            "Education" => WindowsEdition.Education,
            "ProEducation" => WindowsEdition.ProEducation,
            "ProfessionalWorkstation" => WindowsEdition.ProForWorkstations,
            "IoTEnterprise" => WindowsEdition.IoT,
            "ServerStandard" or "ServerDatacenter" => WindowsEdition.Server,
            _ => WindowsEdition.Home
        };
    }

    private SystemArchitecture GetSystemArchitecture()
    {
        var arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "";
        var archW64 = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? "";
        
        if (archW64.Contains("ARM64", StringComparison.OrdinalIgnoreCase) || 
            arch.Contains("ARM64", StringComparison.OrdinalIgnoreCase))
            return SystemArchitecture.ARM64;
        
        if (archW64.Contains("AMD64", StringComparison.OrdinalIgnoreCase) || 
            arch.Contains("AMD64", StringComparison.OrdinalIgnoreCase))
            return SystemArchitecture.X64;
        
        if (arch.Contains("X86", StringComparison.OrdinalIgnoreCase))
            return SystemArchitecture.X86;
        
        return IntPtr.Size == 8 ? SystemArchitecture.X64 : SystemArchitecture.X86;
    }

    private (long bytes, string display) GetMemoryInfo()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (var obj in searcher.Get())
            {
                if (obj["TotalPhysicalMemory"] is ulong bytes)
                {
                    var gb = bytes / (1024.0 * 1024.0 * 1024.0);
                    return ((long)bytes, $"{gb:F1} GB");
                }
            }
        }
        catch { }
        
        return (0, "Desconocido");
    }
}