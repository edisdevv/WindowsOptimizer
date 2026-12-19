namespace WindowsOptimizer.Core.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Diagnostics;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class PrivacyManager : IPrivacyManager
{
    private readonly ILogger<PrivacyManager> _logger;
    private readonly IAdminRightsChecker _adminChecker;
    private readonly ISystemInfoProvider _systemInfo;

    public PrivacyManager(ILogger<PrivacyManager> logger, IAdminRightsChecker adminChecker, ISystemInfoProvider systemInfo)
    {
        _logger = logger;
        _adminChecker = adminChecker;
        _systemInfo = systemInfo;
    }

    public async Task<IReadOnlyList<PrivacySetting>> GetAllPrivacySettingsAsync(CancellationToken ct = default)
    {
        var settings = new List<PrivacySetting>();
        var sysInfo = await _systemInfo.GetSystemInfoAsync(ct);

        foreach (var def in KnownPrivacySettings.Definitions)
        {
            ct.ThrowIfCancellationRequested();
            
            try
            {
                var availability = await CheckSettingAvailabilityAsync(def.Id, ct);
                var currentValue = ReadRegistryValue(def);
                var recommendedValue = GetRecommendedValue(def, sysInfo);
                
                settings.Add(new PrivacySetting(
                    Id: def.Id,
                    Name: def.Name,
                    Description: def.Description,
                    Category: def.Category,
                    CurrentValue: currentValue,
                    RecommendedValue: recommendedValue,
                    Scope: def.Scope,
                    Availability: availability,
                    RegistryPath: def.RegistryPath,
                    RegistryValueName: def.RegistryValueName,
                    RegistryValueWhenEnabled: def.RegistryValueWhenEnabled,
                    RegistryValueWhenDisabled: def.RegistryValueWhenDisabled,
                    WhatChangesWhenDisabled: def.WhatChangesWhenDisabled,
                    RequiresRestart: def.RequiresRestart,
                    GroupPolicyPath: def.GroupPolicyPath
                ));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading privacy setting {SettingId}", def.Id);
                settings.Add(new PrivacySetting(
                    Id: def.Id,
                    Name: def.Name,
                    Description: def.Description,
                    Category: def.Category,
                    CurrentValue: false,
                    RecommendedValue: false,
                    Scope: def.Scope,
                    Availability: PrivacySettingAvailability.NotSupported,
                    RegistryPath: def.RegistryPath,
                    RegistryValueName: def.RegistryValueName,
                    RegistryValueWhenEnabled: def.RegistryValueWhenEnabled,
                    RegistryValueWhenDisabled: def.RegistryValueWhenDisabled,
                    WhatChangesWhenDisabled: def.WhatChangesWhenDisabled,
                    RequiresRestart: def.RequiresRestart,
                    GroupPolicyPath: def.GroupPolicyPath
                ));
            }
        }

        return settings.OrderBy(s => s.Category).ThenBy(s => s.Name).ToList();
    }

    public async Task<PrivacySetting?> GetPrivacySettingAsync(string settingId, CancellationToken ct = default)
    {
        var all = await GetAllPrivacySettingsAsync(ct);
        return all.FirstOrDefault(s => s.Id.Equals(settingId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<PrivacyOperationResult> SetPrivacySettingAsync(string settingId, bool enabled, CancellationToken ct = default)
    {
        var def = KnownPrivacySettings.GetDefinition(settingId);
        if (def == null)
        {
            return new PrivacyOperationResult(false, settingId, "Configuración no encontrada", false);
        }

        var availability = await CheckSettingAvailabilityAsync(settingId, ct);
        if (availability == PrivacySettingAvailability.BlockedByPolicy)
        {
            return new PrivacyOperationResult(false, settingId, "Bloqueado por política de grupo", false);
        }
        if (availability == PrivacySettingAvailability.NotSupported)
        {
            return new PrivacyOperationResult(false, settingId, "No soportado en esta versión de Windows", false);
        }
        if (availability == PrivacySettingAvailability.RequiresAdmin && !_adminChecker.IsRunningAsAdmin())
        {
            return new PrivacyOperationResult(false, settingId, "Se requieren permisos de administrador", false);
        }
        if (availability == PrivacySettingAvailability.RequiresProEdition && 
            (await _systemInfo.GetSystemInfoAsync(ct)).Edition == WindowsEdition.Home)
        {
            return new PrivacyOperationResult(false, settingId, "Requiere Windows Pro o superior", false);
        }
        if (availability == PrivacySettingAvailability.RequiresEnterpriseEdition && 
            (await _systemInfo.GetSystemInfoAsync(ct)).Edition != WindowsEdition.Enterprise &&
            (await _systemInfo.GetSystemInfoAsync(ct)).Edition != WindowsEdition.Education)
        {
            return new PrivacyOperationResult(false, settingId, "Requiere Windows Enterprise/Education", false);
        }

        try
        {
            bool success;
            if (def.RegistryPath.StartsWith(@"SYSTEM\CurrentControlSet\Services\"))
            {
                success = await SetServiceStartupAsync(def, enabled, ct);
            }
            else if (def.RegistryPath.StartsWith(@"\"))
            {
                success = await SetScheduledTaskAsync(def, enabled, ct);
            }
            else
            {
                success = WriteRegistryValue(def, enabled);
            }

            if (success)
            {
                _logger.LogInformation("Privacy setting {SettingId} set to {Enabled}", settingId, enabled);
                return new PrivacyOperationResult(true, settingId, 
                    enabled ? "Activado correctamente" : "Desactivado correctamente", 
                    def.RequiresRestart);
            }
            
            return new PrivacyOperationResult(false, settingId, "Error al escribir en el registro", false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting privacy {SettingId}", settingId);
            return new PrivacyOperationResult(false, settingId, $"Error: {ex.Message}", def.RequiresRestart, ex);
        }
    }

    public async Task<IReadOnlyList<PrivacyOperationResult>> ApplyRecommendedPrivacySettingsAsync(CancellationToken ct = default)
    {
        var results = new List<PrivacyOperationResult>();
        var settings = await GetAllPrivacySettingsAsync(ct);
        
        foreach (var setting in settings.Where(s => s.Availability == PrivacySettingAvailability.Available 
            || s.Availability == PrivacySettingAvailability.RequiresAdmin))
        {
            ct.ThrowIfCancellationRequested();
            
            if (setting.CurrentValue != setting.RecommendedValue)
            {
                var result = await SetPrivacySettingAsync(setting.Id, setting.RecommendedValue, ct);
                results.Add(result);
            }
        }

        return results;
    }

    public async Task<PrivacySettingAvailability> CheckSettingAvailabilityAsync(string settingId, CancellationToken ct = default)
    {
        var def = KnownPrivacySettings.GetDefinition(settingId);
        if (def == null) return PrivacySettingAvailability.NotSupported;

        var sysInfo = await _systemInfo.GetSystemInfoAsync(ct);
        
        return def.Availability switch
        {
            PrivacySettingAvailability.Available => PrivacySettingAvailability.Available,
            PrivacySettingAvailability.RequiresAdmin => _adminChecker.IsRunningAsAdmin() 
                ? PrivacySettingAvailability.Available 
                : PrivacySettingAvailability.RequiresAdmin,
            PrivacySettingAvailability.RequiresProEdition => sysInfo.Edition >= WindowsEdition.Pro 
                ? PrivacySettingAvailability.Available 
                : PrivacySettingAvailability.RequiresProEdition,
            PrivacySettingAvailability.RequiresEnterpriseEdition => sysInfo.Edition >= WindowsEdition.Enterprise 
                ? PrivacySettingAvailability.Available 
                : PrivacySettingAvailability.RequiresEnterpriseEdition,
            PrivacySettingAvailability.BlockedByPolicy => await IsBlockedByPolicyAsync(def) 
                ? PrivacySettingAvailability.BlockedByPolicy 
                : PrivacySettingAvailability.Available,
            _ => PrivacySettingAvailability.NotSupported
        };
    }

    private bool ReadRegistryValue(PrivacySettingDefinition def)
    {
        try
        {
            var (hive, path) = ParseRegistryPath(def.RegistryPath);
            using var key = hive.OpenSubKey(path, false);
            if (key == null) return false;

            var value = key.GetValue(def.RegistryValueName);
            if (value == null) return false;

            var disabledValue = def.RegistryValueWhenDisabled;
            var enabledValue = def.RegistryValueWhenEnabled;

            if (disabledValue is string ds && enabledValue is string es)
            {
                return !value.ToString()!.Equals(ds, StringComparison.OrdinalIgnoreCase);
            }
            if (disabledValue is int di && enabledValue is int ei)
            {
                return Convert.ToInt32(value) != di;
            }
            if (disabledValue is bool db && enabledValue is bool eb)
            {
                return Convert.ToBoolean(value) != db;
            }

            return !value.Equals(disabledValue);
        }
        catch
        {
            return false;
        }
    }

    private bool WriteRegistryValue(PrivacySettingDefinition def, bool enabled)
    {
        try
        {
            var (hive, path) = ParseRegistryPath(def.RegistryPath);
            using var key = hive.OpenSubKey(path, true) ?? hive.CreateSubKey(path);
            if (key == null) return false;

            var value = enabled ? def.RegistryValueWhenEnabled : def.RegistryValueWhenDisabled;
            
            if (value is int i)
                key.SetValue(def.RegistryValueName, i, RegistryValueKind.DWord);
            else if (value is string s)
                key.SetValue(def.RegistryValueName, s, RegistryValueKind.String);
            else if (value is bool b)
                key.SetValue(def.RegistryValueName, b ? 1 : 0, RegistryValueKind.DWord);
            else
                key.SetValue(def.RegistryValueName, value);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error writing registry for {SettingId}", def.Id);
            return false;
        }
    }

    private async Task<bool> SetServiceStartupAsync(PrivacySettingDefinition def, bool enabled, CancellationToken ct)
    {
        var serviceName = def.RegistryPath.Split('\\').Last();
        var startupType = enabled ? ServiceStartupType.Automatic : ServiceStartupType.Disabled;
        
        using var key = Registry.LocalMachine.OpenSubKey(
            $@"SYSTEM\CurrentControlSet\Services\{serviceName}", true);
        
        if (key == null) return false;
        
        key.SetValue("Start", (int)startupType, RegistryValueKind.DWord);
        return true;
    }

    private async Task<bool> SetScheduledTaskAsync(PrivacySettingDefinition def, bool enabled, CancellationToken ct)
    {
        var taskPath = def.RegistryPath.TrimStart('\\');
        var action = enabled ? "enable" : "disable";
        
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Change /TN \"\\{taskPath}\" /{action.ToUpper()}",
                UseShellExecute = false,
                CreateNoWindow = true,
                Verb = "runas"
            };
            
            using var process = Process.Start(psi);
            if (process == null) return false;
            
            await process.WaitForExitAsync(ct);
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private bool GetRecommendedValue(PrivacySettingDefinition def, SystemInfo sysInfo)
    {
        return def.Id switch
        {
            "TelemetryLevel" => sysInfo.Edition >= WindowsEdition.Pro,
            "DiagTrackService" => true,
            "Wecsvc" => true,
            "Dmwappushsvc" => true,
            "DiagnosticsTrackingService" => true,
            "UsbCeipTask" => true,
            "AitAgentTask" => true,
            "ProgramDataUpdaterTask" => true,
            "MrtTask" => false,
            "SmartScreenEnabled" => false,
            _ => true
        };
    }

    private async Task<bool> IsBlockedByPolicyAsync(PrivacySettingDefinition def)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", false);
            return key?.GetValue("AllowTelemetry") != null;
        }
        catch
        {
            return false;
        }
    }

    private (RegistryKey hive, string path) ParseRegistryPath(string fullPath)
    {
        if (fullPath.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase))
            return (Registry.LocalMachine, fullPath.Substring(18));
        if (fullPath.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase))
            return (Registry.CurrentUser, fullPath.Substring(17));
        if (fullPath.StartsWith(@"SYSTEM\", StringComparison.OrdinalIgnoreCase))
            return (Registry.LocalMachine, fullPath);
        if (fullPath.StartsWith(@"SOFTWARE\", StringComparison.OrdinalIgnoreCase))
            return (Registry.LocalMachine, fullPath);
        
        return (Registry.LocalMachine, fullPath);
    }
}