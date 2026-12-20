namespace WindowsOptimizer.Core.Services;

using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.Core.Infrastructure;

public sealed class AdminRightsChecker : IAdminRightsChecker
{
    private readonly ILogger<AdminRightsChecker> _logger;
    private bool? _cachedIsAdmin;

    public AdminRightsChecker(ILogger<AdminRightsChecker>? logger = null)
    {
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<AdminRightsChecker>.Instance;
    }

    public bool IsRunningAsAdmin()
    {
        if (_cachedIsAdmin.HasValue) return _cachedIsAdmin.Value;

        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            _cachedIsAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            return _cachedIsAdmin.Value;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking admin rights");
            _cachedIsAdmin = false;
            return false;
        }
    }

    public Task<bool> RequestAdminRightsAsync(string? arguments = null)
    {
        if (IsRunningAsAdmin()) return Task.FromResult(true);

        try
        {
            var exePath = Environment.ProcessPath ?? "WindowsOptimizer.exe";
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments ?? "",
                UseShellExecute = true,
                Verb = "runas"
            };

            var process = Process.Start(psi);
            // Do not wait: the caller closes this instance as soon as the elevated one starts
            return Task.FromResult(process != null);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _logger.LogWarning("User cancelled UAC prompt");
            return Task.FromResult(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error requesting admin rights");
            return Task.FromResult(false);
        }
    }

    public bool IsUacEnabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
            
            var enableLua = key?.GetValue("EnableLUA") as int? ?? 1;
            return enableLua == 1;
        }
        catch
        {
            return true;
        }
    }
}