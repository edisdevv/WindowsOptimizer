namespace WindowsOptimizer.Core.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Management;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class RestorePointManager : IRestorePointManager
{
    private readonly ILogger<RestorePointManager> _logger;

    public RestorePointManager(ILogger<RestorePointManager> logger)
    {
        _logger = logger;
    }

    public async Task<RestorePointInfo> CreateRestorePointAsync(string description, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new RestorePointInfo(false, "", description, DateTime.UtcNow, RestorePointStatus.NotSupported, "Solo Windows");
        }

        try
        {
            var scope = new ManagementScope(@"root\default");
            scope.Connect();

            using var classObj = new ManagementClass(scope, new ManagementPath("SystemRestore"), null);
            using var inParams = classObj.GetMethodParameters("CreateRestorePoint");
            
            inParams["Description"] = description;
            inParams["RestorePointType"] = 0; // APPLICATION_INSTALL
            inParams["EventType"] = 100; // BEGIN_SYSTEM_CHANGE

            var returnValue = Create(classObj, inParams);
            if (returnValue != 0)
            {
                // System protection comes turned off on many PCs: turn it on for the Windows drive and try once more.
                using var enable = classObj.GetMethodParameters("Enable");
                enable["Drive"] = Path.GetPathRoot(Environment.SystemDirectory);
                enable["WaitTillEnabled"] = true; // or the second try can come too early
                using var enabled = classObj.InvokeMethod("Enable", enable, null);
                returnValue = Create(classObj, inParams);
            }
            var sequenceNumber = "";
            
            if (returnValue == 0)
            {
                _logger.LogInformation("Created restore point: {Description} (Seq: {Seq})", description, sequenceNumber);
                return new RestorePointInfo(true, sequenceNumber, description, DateTime.UtcNow, RestorePointStatus.Created);
            }
            
            var errorMsg = GetErrorMessage(returnValue);
            _logger.LogWarning("Failed to create restore point: {Error} (Code: {Code})", errorMsg, returnValue);
            return new RestorePointInfo(false, sequenceNumber, description, DateTime.UtcNow, RestorePointStatus.Failed, errorMsg);
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotFound)
        {
            _logger.LogWarning("System Restore not available (WMI class not found)");
            return new RestorePointInfo(false, "", description, DateTime.UtcNow, RestorePointStatus.NotSupported, "Protección del sistema desactivada");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating restore point");
            return new RestorePointInfo(false, "", description, DateTime.UtcNow, RestorePointStatus.Failed, ex.Message);
        }
    }

    // Windows skips the point, and still answers "done", when there is another from the last 24 hours, unless this value is 0.
    private static uint Create(ManagementClass restore, ManagementBaseObject parameters)
    {
        const string frequency = "SystemRestorePointCreationFrequency";
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", writable: true);
        var previous = key?.GetValue(frequency);
        key?.SetValue(frequency, 0, RegistryValueKind.DWord);
        try
        {
            using var outParams = restore.InvokeMethod("CreateRestorePoint", parameters, null);
            return Convert.ToUInt32(outParams["ReturnValue"]);
        }
        finally
        {
            if (previous == null) key?.DeleteValue(frequency, false);
            else key!.SetValue(frequency, previous);
        }
    }

    public async Task<bool> IsSystemRestoreEnabledAsync(CancellationToken ct = default)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore");
            
            var disableSR = key?.GetValue("DisableSR") as int? ?? 0;
            var sessionInterval = key?.GetValue("RPSessionInterval") as int? ?? 0;

            return disableSR == 0 && sessionInterval > 0;
        }
        catch
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<RestorePointInfo>> ListRestorePointsAsync(CancellationToken ct = default)
    {
        var points = new List<RestorePointInfo>();
        
        try
        {
            var scope = new ManagementScope(@"root\default");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM SystemRestore"));
            
            foreach (ManagementObject obj in searcher.Get())
            {
                ct.ThrowIfCancellationRequested();
                
                var seq = obj["SequenceNumber"]?.ToString() ?? "";
                var desc = obj["Description"]?.ToString() ?? "";
                var time = obj["CreationTime"]?.ToString() ?? "";
                
                if (!string.IsNullOrEmpty(time))
                {
                    var dt = ManagementDateTimeConverter.ToDateTime(time);
                    points.Add(new RestorePointInfo(true, seq, desc, dt, RestorePointStatus.Created));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not list restore points");
        }

        return points.OrderByDescending(p => p.CreationTime).ToList();
    }

    public async Task<(bool Success, string Message)> RestoreToPointAsync(string sequenceNumber, CancellationToken ct = default)
    {
        if (!uint.TryParse(sequenceNumber, out var seq))
            return (false, "Número de secuencia no válido");

        try
        {
            var scope = new ManagementScope(@"root\default");
            scope.Connect();

            using var classObj = new ManagementClass(scope, new ManagementPath("SystemRestore"), null);
            using var inParams = classObj.GetMethodParameters("Restore");
            inParams["SequenceNumber"] = seq;

            using var outParams = classObj.InvokeMethod("Restore", inParams, null);
            var code = Convert.ToUInt32(outParams["ReturnValue"]);

            if (code == 0)
            {
                _logger.LogInformation("System restore to point {Seq} scheduled", seq);
                return (true, "Restauración programada. Windows se reiniciará para completarla.");
            }
            return (false, GetErrorMessage(code));
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.AccessDenied)
        {
            return (false, "Acceso denegado (requiere administrador)");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring to point {Seq}", seq);
            return (false, ex.Message);
        }
    }

    private static string GetErrorMessage(uint code)
    {
        return code switch
        {
            0x80042301 => "La protección del sistema está desactivada",
            0x80042302 => "El servicio de restauración no está en ejecución",
            0x80042306 => "Espacio en disco insuficiente",
            0x80042309 => "Punto de restauración ya existe",
            0x80070005 => "Acceso denegado (requiere administrador)",
            _ => $"Error WMI 0x{code:X}"
        };
    }
}