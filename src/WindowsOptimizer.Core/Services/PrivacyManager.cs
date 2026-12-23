namespace WindowsOptimizer.Core.Services;

using Microsoft.Extensions.Logging;
using System.Diagnostics;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class PrivacyManager : IPrivacyManager
{
    private readonly ILogger<PrivacyManager> _logger;
    private readonly IAdminRightsChecker _adminChecker;
    private readonly ISystemInfoProvider _systemInfo;
    private readonly RegistryPath _registry;
    private readonly ChangeJournal _journal;

    public PrivacyManager(ILogger<PrivacyManager> logger, IAdminRightsChecker adminChecker, ISystemInfoProvider systemInfo, RegistryPath registry, ChangeJournal journal)
    {
        _logger = logger;
        _adminChecker = adminChecker;
        _systemInfo = systemInfo;
        _registry = registry;
        _journal = journal;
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
                bool currentValue;
                if (IsScheduledTask(def))
                {
                    var state = await ReadScheduledTaskAsync(def, ct);
                    if (state == null) availability = PrivacySettingAvailability.NotSupported;
                    currentValue = state ?? false;
                }
                else
                {
                    if (IsService(def) && !KeyExists(def)) availability = PrivacySettingAvailability.NotSupported;
                    currentValue = ReadRegistryValue(def);
                }
                var recommendedValue = GetRecommendedValue(def, currentValue);
                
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
            if (IsScheduledTask(def))
            {
                var before = await ReadScheduledTaskAsync(def, ct);
                var previous = _journal.Start($"privacy|{def.Id}", before == true ? "on" : "off", enabled ? "on" : "off");
                success = await SetScheduledTaskAsync(def, enabled, ct);
                _journal.End($"privacy|{def.Id}", previous, success);
            }
            else
            {
                // A service that is not installed must not get half a registry key
                success = (!IsService(def) || KeyExists(def)) && WriteRegistryValue(def, enabled);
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
        
        if (def.Availability == PrivacySettingAvailability.RequiresProEdition && sysInfo.Edition < WindowsEdition.Pro)
            return PrivacySettingAvailability.RequiresProEdition;

        if (def.Availability == PrivacySettingAvailability.RequiresEnterpriseEdition && sysInfo.Edition < WindowsEdition.Enterprise)
            return PrivacySettingAvailability.RequiresEnterpriseEdition;

        // Anything stored machine-wide needs elevation to be written
        return def.Scope == PrivacySettingScope.Machine && !_adminChecker.IsRunningAsAdmin()
            ? PrivacySettingAvailability.RequiresAdmin
            : PrivacySettingAvailability.Available;
    }

    private static bool IsService(PrivacySettingDefinition def)
        => def.RegistryPath.StartsWith(@"SYSTEM\CurrentControlSet\Services\");

    private static bool IsScheduledTask(PrivacySettingDefinition def) => def.RegistryPath.StartsWith(@"\");

    /// <summary>Full path, as <see cref="RegistryPath"/> and the journal use it.</summary>
    public static string KeyOf(PrivacySettingDefinition def)
        => (def.Scope == PrivacySettingScope.User ? @"HKCU\" : @"HKLM\") + def.RegistryPath;

    private bool KeyExists(PrivacySettingDefinition def)
    {
        using var key = _registry.Open(KeyOf(def));
        return key != null;
    }

    /// <summary>Null when the task does not exist or cannot be queried.</summary>
    private static async Task<bool?> ReadScheduledTaskAsync(PrivacySettingDefinition def, CancellationToken ct)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/Query /TN \"{def.RegistryPath}\" /XML",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process == null) return null;

            var errors = process.StandardError.ReadToEndAsync(ct);
            var xml = await process.StandardOutput.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            await errors;
            if (process.ExitCode != 0) return null;

            var settings = System.Xml.Linq.XDocument.Parse(xml.Trim()).Root?
                .Elements().FirstOrDefault(e => e.Name.LocalName == "Settings");
            var enabled = settings?.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled")?.Value;
            return !string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // A missing value means Windows' default, which is "on" for all these settings
    private bool ReadRegistryValue(PrivacySettingDefinition def)
    {
        var value = _registry.Get(KeyOf(def), def.RegistryValueName);
        if (value == null) return true;

        return !string.Equals(value.ToString(), def.RegistryValueWhenDisabled.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private bool WriteRegistryValue(PrivacySettingDefinition def, bool enabled)
    {
        try
        {
            // What there was before LagOS, unless that was "off" too
            if (enabled && _registry.Restore(KeyOf(def), def.RegistryValueName) && ReadRegistryValue(def)) return true;

            // Turning a policy back on means removing the policy, not forcing a new one
            var value = enabled && def.RegistryPath.StartsWith(@"SOFTWARE\Policies\") ? null
                : enabled ? def.RegistryValueWhenEnabled : def.RegistryValueWhenDisabled;
            _registry.Set(KeyOf(def), def.RegistryValueName, value);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error writing registry for {SettingId}", def.Id);
            return false;
        }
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

    // true = the feature stays on
    private static bool GetRecommendedValue(PrivacySettingDefinition def, bool currentValue)
    {
        return def.Id switch
        {
            // Protection features stay on
            "MrtTask" or "SmartScreenEnabled" => true,
            // Never changed in bulk: turning these off breaks video calls
            "LetAppsAccessCamera" or "LetAppsAccessMicrophone" => currentValue,
            _ => false
        };
    }

}
