namespace WindowsOptimizer.Core.Services;

using System.ServiceProcess;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public sealed class ServiceManager : IServiceManager
{
    private readonly ILogger<ServiceManager> _logger;
    private readonly IAdminRightsChecker _adminChecker;
    private static readonly HashSet<string> CriticalServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "PlugPlay", "EventLog", "EventSystem",
        "WinDefend", "WscSvc", "SecurityHealthService", "WSearch", "Themes",
        "AudioSrv", "Audiosrv", "Dhcp", "Dnscache", "LanmanWorkstation",
        "Tcpip", "Nsi", "Netman", "NlaSvc", "Wcmsvc", "WlanSvc",
        "CryptSvc", "TrustedInstaller", "AppIDSvc", "KeyIso", "LsaSrv",
        "SamSs", "Spooler", "Schedule", "TimeBrokerSvc", "StateRepository",
        "ClipSVC", "AppXSvc", "LicenseManager", "TokenBroker", "UserManager",
        "WerSvc", "WaaSMedicSvc", "UsoSvc", "wuauserv", "BITS",
        "Power", "ProfSvc", "UserProfile", "DispBrokerDesktopSvc",
        "TextInputManagementService", "InputService", "TouchKeyboardService"
    };

    public ServiceManager(ILogger<ServiceManager> logger, IAdminRightsChecker adminChecker)
    {
        _logger = logger;
        _adminChecker = adminChecker;
    }

    public async Task<IReadOnlyList<ServiceInfo>> GetAllServicesAsync(CancellationToken ct = default)
    {
        var services = new List<ServiceInfo>();
        var knownServices = KnownServices.Definitions.ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);

        try
        {
            var allServices = ServiceController.GetServices();
            
            foreach (var sc in allServices)
            {
                ct.ThrowIfCancellationRequested();
                
                try
                {
                    var definition = knownServices.GetValueOrDefault(sc.ServiceName);
                    var category = definition?.Category ?? ServiceOptimizationCategory.Optional;
                    var recommendation = definition?.Recommendation ?? ServiceRecommendation.Investigate;
                    var reason = definition?.RecommendationReason ?? "Servicio no catalogado. Investigar antes de modificar.";
                    var displayName = definition?.DisplayName ?? sc.DisplayName;
                    var description = definition?.Description ?? "Sin descripción disponible.";
                    var isCritical = CriticalServices.Contains(sc.ServiceName);
                    var canBeModified = !isCritical && _adminChecker.IsRunningAsAdmin();

                    var startupType = GetStartupType(sc.ServiceName);
                    
                    services.Add(new ServiceInfo(
                        Name: sc.ServiceName,
                        DisplayName: displayName,
                        Description: description,
                        CurrentStatus: (ServiceStatus)(int)sc.Status,
                        CurrentStartupType: startupType,
                        Category: category,
                        Recommendation: recommendation,
                        RecommendationReason: reason,
                        IsCritical: isCritical,
                        CanBeModified: canBeModified
                    ));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error reading service {ServiceName}", sc.ServiceName);
                    services.Add(new ServiceInfo(
                        Name: sc.ServiceName,
                        DisplayName: sc.DisplayName,
                        Description: "Error al leer información del servicio.",
                        CurrentStatus: (ServiceStatus)(int)sc.Status,
                        CurrentStartupType: ServiceStartupType.Manual,
                        Category: ServiceOptimizationCategory.NotRecommended,
                        Recommendation: ServiceRecommendation.Investigate,
                        RecommendationReason: "No se pudo obtener información completa.",
                        IsCritical: CriticalServices.Contains(sc.ServiceName),
                        CanBeModified: false
                    ));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enumerating services");
            throw;
        }

        return services.OrderBy(s => s.DisplayName).ToList();
    }

    public async Task<ServiceInfo?> GetServiceAsync(string serviceName, CancellationToken ct = default)
    {
        try
        {
            var sc = ServiceController.GetServices().FirstOrDefault(s => 
                s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
            
            if (sc == null) return null;

            var definition = KnownServices.GetDefinition(serviceName);
            var category = definition?.Category ?? ServiceOptimizationCategory.Optional;
            var recommendation = definition?.Recommendation ?? ServiceRecommendation.Investigate;
            var reason = definition?.RecommendationReason ?? "Servicio no catalogado.";
            var displayName = definition?.DisplayName ?? sc.DisplayName;
            var description = definition?.Description ?? "Sin descripción disponible.";
            var isCritical = CriticalServices.Contains(serviceName);
            var canBeModified = !isCritical && _adminChecker.IsRunningAsAdmin();
            var startupType = GetStartupType(serviceName);

            return new ServiceInfo(
                Name: sc.ServiceName,
                DisplayName: displayName,
                Description: description,
                CurrentStatus: (ServiceStatus)(int)sc.Status,
                CurrentStartupType: startupType,
                Category: category,
                Recommendation: recommendation,
                RecommendationReason: reason,
                IsCritical: isCritical,
                CanBeModified: canBeModified
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting service {ServiceName}", serviceName);
            return null;
        }
    }

    public async Task<ServiceOperationResult> SetStartupTypeAsync(string serviceName, ServiceStartupType startupType, CancellationToken ct = default)
    {
        if (!_adminChecker.IsRunningAsAdmin())
        {
            return new ServiceOperationResult(false, serviceName, "Se requieren permisos de administrador");
        }

        var validation = await ValidateServiceModificationAsync(serviceName, startupType, ct);
        if (!validation.Success)
        {
            return validation;
        }

        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\{serviceName}", true);
            
            if (key == null)
            {
                return new ServiceOperationResult(false, serviceName, "Servicio no encontrado en el registro");
            }

            key.SetValue("Start", (int)startupType, Microsoft.Win32.RegistryValueKind.DWord);
            
            _logger.LogInformation("Changed startup type of {ServiceName} to {StartupType}", serviceName, startupType);
            
            return new ServiceOperationResult(true, serviceName, 
                $"Tipo de inicio cambiado a {startupType}. Requiere reinicio para efecto completo.");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Some services (e.g. TrkWks) have a protected registry key; the Service Control Manager still accepts the change.
            return await SetStartupTypeWithScAsync(serviceName, startupType);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting startup type for {ServiceName}", serviceName);
            return new ServiceOperationResult(false, serviceName, $"Error: {ex.Message}", ex);
        }
    }

    public async Task<ServiceOperationResult> StartServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (!_adminChecker.IsRunningAsAdmin())
        {
            return new ServiceOperationResult(false, serviceName, "Se requieren permisos de administrador");
        }

        try
        {
            using var sc = new ServiceController(serviceName);
            if (sc.Status == ServiceControllerStatus.Running)
            {
                return new ServiceOperationResult(true, serviceName, "El servicio ya está en ejecución");
            }

            var timeoutMs = timeout ?? TimeSpan.FromSeconds(30);
            sc.Start();
            sc.WaitForStatus(ServiceControllerStatus.Running, timeoutMs);
            
            _logger.LogInformation("Started service {ServiceName}", serviceName);
            return new ServiceOperationResult(true, serviceName, "Servicio iniciado correctamente");
        }
        catch (InvalidOperationException ex)
        {
            return new ServiceOperationResult(false, serviceName, $"Servicio no encontrado o no se puede iniciar: {ex.Message}", ex);
        }
        catch (System.ServiceProcess.TimeoutException)
        {
            return new ServiceOperationResult(false, serviceName, "Tiempo de espera agotado al iniciar el servicio");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error starting service {ServiceName}", serviceName);
            return new ServiceOperationResult(false, serviceName, $"Error: {ex.Message}", ex);
        }
    }

    public async Task<ServiceOperationResult> StopServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (!_adminChecker.IsRunningAsAdmin())
        {
            return new ServiceOperationResult(false, serviceName, "Se requieren permisos de administrador");
        }

        var validation = await ValidateServiceModificationAsync(serviceName, ServiceStartupType.Disabled, ct);
        if (!validation.Success && CriticalServices.Contains(serviceName))
        {
            return validation;
        }

        try
        {
            using var sc = new ServiceController(serviceName);
            if (sc.Status == ServiceControllerStatus.Stopped)
            {
                return new ServiceOperationResult(true, serviceName, "El servicio ya está detenido");
            }

            var timeoutMs = timeout ?? TimeSpan.FromSeconds(30);
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, timeoutMs);
            
            _logger.LogInformation("Stopped service {ServiceName}", serviceName);
            return new ServiceOperationResult(true, serviceName, "Servicio detenido correctamente");
        }
        catch (InvalidOperationException ex)
        {
            return new ServiceOperationResult(false, serviceName, $"Servicio no encontrado o no se puede detener: {ex.Message}", ex);
        }
        catch (System.ServiceProcess.TimeoutException)
        {
            return new ServiceOperationResult(false, serviceName, "Tiempo de espera agotado al detener el servicio");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error stopping service {ServiceName}", serviceName);
            return new ServiceOperationResult(false, serviceName, $"Error: {ex.Message}", ex);
        }
    }

    public async Task<ServiceOperationResult> RestartServiceAsync(string serviceName, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var stopResult = await StopServiceAsync(serviceName, timeout, ct);
        if (!stopResult.Success) return stopResult;
        
        return await StartServiceAsync(serviceName, timeout, ct);
    }

    public async Task<IReadOnlyList<ServiceOriginalState>> BackupServicesAsync(IEnumerable<string> serviceNames, CancellationToken ct = default)
    {
        var results = new List<ServiceOriginalState>();
        
        foreach (var name in serviceNames)
        {
            ct.ThrowIfCancellationRequested();
            
            try
            {
                var startupType = GetStartupType(name);
                using var sc = new ServiceController(name);
                var status = (ServiceStatus)(int)sc.Status;
                
                results.Add(new ServiceOriginalState(
                    ServiceName: name,
                    OriginalStartupType: startupType,
                    OriginalStatus: status,
                    CapturedAt: DateTime.UtcNow
                ));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not backup service {ServiceName}", name);
            }
        }
        
        return results;
    }

    public async Task<ServiceOperationResult> RestoreServiceAsync(ServiceOriginalState originalState, CancellationToken ct = default)
    {
        try
        {
            // Untouched services must not count as failures (nor require elevation)
            var startupChanged = GetStartupType(originalState.ServiceName) != originalState.OriginalStartupType;
            using var sc = new ServiceController(originalState.ServiceName);
            var running = sc.Status == ServiceControllerStatus.Running;
            var mustStart = originalState.OriginalStatus == ServiceStatus.Running && !running;
            var mustStop = startupChanged && originalState.OriginalStatus == ServiceStatus.Stopped && running;

            if (!startupChanged && !mustStart)
            {
                return new ServiceOperationResult(true, originalState.ServiceName, "Sin cambios");
            }

            if (!_adminChecker.IsRunningAsAdmin())
            {
                return new ServiceOperationResult(false, originalState.ServiceName, "Se requieren permisos de administrador");
            }

            if (startupChanged)
            {
                var setResult = await SetStartupTypeAsync(originalState.ServiceName, originalState.OriginalStartupType, ct);
                if (!setResult.Success) return setResult;
            }

            if (mustStart)
            {
                var start = await StartServiceAsync(originalState.ServiceName, ct: ct);
                if (!start.Success) return start;
            }
            else if (mustStop)
            {
                await StopServiceAsync(originalState.ServiceName, ct: ct);
            }

            return new ServiceOperationResult(true, originalState.ServiceName, "Servicio restaurado a su estado original");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring service {ServiceName}", originalState.ServiceName);
            return new ServiceOperationResult(false, originalState.ServiceName, $"Error: {ex.Message}", ex);
        }
    }

    public async Task<bool> IsServiceCriticalAsync(string serviceName, CancellationToken ct = default)
    {
        return CriticalServices.Contains(serviceName);
    }

    public async Task<ServiceOperationResult> ValidateServiceModificationAsync(string serviceName, ServiceStartupType targetStartupType, CancellationToken ct = default)
    {
        if (CriticalServices.Contains(serviceName))
        {
            return new ServiceOperationResult(false, serviceName, 
                $"El servicio '{serviceName}' es CRÍTICO para el funcionamiento de Windows y no puede ser modificado.");
        }

        if (!_adminChecker.IsRunningAsAdmin())
        {
            return new ServiceOperationResult(false, serviceName, "Se requieren permisos de administrador para modificar servicios");
        }

        if (!ServiceController.GetServices().Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase)))
        {
            return new ServiceOperationResult(false, serviceName, "Servicio no encontrado en el sistema");
        }

        var definition = KnownServices.GetDefinition(serviceName);
        // Only disabling is refused: a backup must be able to put these back
        if (targetStartupType == ServiceStartupType.Disabled && definition?.Category == ServiceOptimizationCategory.NotRecommended)
        {
            return new ServiceOperationResult(false, serviceName, 
                $"No se recomienda modificar '{serviceName}': {definition.RecommendationReason}");
        }

        return new ServiceOperationResult(true, serviceName, "Validación exitosa");
    }

    private static async Task<ServiceOperationResult> SetStartupTypeWithScAsync(string serviceName, ServiceStartupType startupType)
    {
        var mode = startupType switch
        {
            ServiceStartupType.Automatic => "auto",
            ServiceStartupType.Manual => "demand",
            ServiceStartupType.Disabled => "disabled",
            _ => "delayed-auto"
        };
        using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sc.exe", $"config \"{serviceName}\" start= {mode}")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        var output = (await proc.StandardOutput.ReadToEndAsync()).Trim();
        await proc.WaitForExitAsync();
        return proc.ExitCode == 0
            ? new ServiceOperationResult(true, serviceName, $"Tipo de inicio cambiado a {startupType}. Requiere reinicio para efecto completo.")
            : new ServiceOperationResult(false, serviceName, $"Windows no permite cambiar este servicio (sc.exe código {proc.ExitCode}): {output}");
    }

    private ServiceStartupType GetStartupType(string serviceName)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\{serviceName}");
            
            if (key?.GetValue("Start") is int value && Enum.IsDefined(typeof(ServiceStartupType), value))
            {
                return (ServiceStartupType)value;
            }
        }
        catch { }
        
        return ServiceStartupType.Manual;
    }
}