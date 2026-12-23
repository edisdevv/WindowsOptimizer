namespace WindowsOptimizer.App.Services;

using WindowsOptimizer.Core.Models;

/// <summary>One tweak, as PowerShell lines. Each line runs in order; a failing line stops the step.</summary>
public sealed record ProfileStep(string Title, string Description, string[] Apply, string[] Undo)
{
    public string ApplyText => string.Join("\n", Apply);
}

public sealed record OptimizationProfile(string Name, string Tagline, string[] Services, ProfileStep[] Steps)
{
    public string ServicesText => string.Join(", ", Services.Select(s => KnownServices.GetDefinition(s)?.DisplayName ?? s));
}

public static class OptimizationProfiles
{
    private const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    // The copy of "Ultimate" always gets this GUID, so applying it again reuses it instead of piling up plans.
    private const string OwnPlan = "1a905a7c-5e0f-4f0e-9d3b-1a9051a90500";

    private const string Cur = @"HKCU\Software\Microsoft\Windows\CurrentVersion";
    private const string Mm = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string DoPolicy = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization";

    private static string Dw(string key, string name, int v) => $"reg add \"{key}\" /v \"{name}\" /t REG_DWORD /d {v} /f";
    private static string Sz(string key, string name, string v) => $"reg add \"{key}\" /v \"{name}\" /t REG_SZ /d {v} /f";

    // Undo goes back to Windows' own default, not to what the user had before.
    // shortcut: no per-user snapshot of the previous plan/values, add one if people customize these a lot.
    private static readonly string[] ActivateBalanced = { $"powercfg /setactive {Balanced}" };

    private static readonly ProfileStep TelemetryTasks = new(
        "Tareas programadas de telemetría",
        "Desactiva las tareas que recogen datos de uso y compatibilidad en segundo plano.",
        new[] { TaskLine(false) }, new[] { TaskLine(true) });

    private static string TaskLine(bool enable) =>
        "foreach ($t in Get-ScheduledTask -TaskName 'Consolidator','UsbCeip','ProgramDataUpdater','Microsoft Compatibility Appraiser' -ErrorAction SilentlyContinue) " +
        $"{{ {(enable ? "Enable" : "Disable")}-ScheduledTask -InputObject $t -ErrorAction Stop | Out-Null }}";

    private static readonly ProfileStep DeliveryOptimization = new(
        "Optimización de entrega sin compartir con otros PCs",
        "Windows Update descarga solo de Microsoft y no sube partes de actualizaciones a otros equipos.",
        new[] { $"if (!(Test-Path '{DoPolicy}')) {{ New-Item -Path '{DoPolicy}' -Force | Out-Null }}; New-ItemProperty -Path '{DoPolicy}' -Name DODownloadMode -Value 0 -PropertyType DWord -Force | Out-Null" },
        new[] { $"if (Get-ItemProperty -Path '{DoPolicy}' -Name DODownloadMode -ErrorAction SilentlyContinue) {{ Remove-ItemProperty -Path '{DoPolicy}' -Name DODownloadMode }}" });

    public static readonly OptimizationProfile Gaming = new(
        "Gaming",
        "Máximo rendimiento para jugar: más prioridad a los juegos y menos procesos de fondo.",
        new[] { "DiagTrack", "DMWappushService", "MapsBroker", "lfsvc", "PrintNotify", "stisvc", "Fax", "RemoteRegistry", "RetailDemo", "WMPNetworkSvc" },
        new[]
        {
            new ProfileStep("Plan de energía: Máximo rendimiento",
                "Activa 'Máximo rendimiento'; si tu equipo no lo ofrece, usa 'Alto rendimiento'. Al revertir vuelve a 'Equilibrado'.",
                new[] { $"powercfg /setactive {Ultimate} 2>$null; if ($LASTEXITCODE -ne 0) {{ powercfg /duplicatescheme {Ultimate} {OwnPlan} 2>$null | Out-Null; powercfg /setactive {OwnPlan} 2>$null; if ($LASTEXITCODE -ne 0) {{ powercfg /setactive {HighPerf} }} }}" },
                ActivateBalanced),
            new ProfileStep("Sin grabación en segundo plano (Game DVR)",
                "Evita que Xbox Game Bar capture vídeo mientras juegas.",
                new[] { Dw(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0), Dw($@"{Cur}\GameDVR", "AppCaptureEnabled", 0) },
                new[] { Dw(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 1), Dw($@"{Cur}\GameDVR", "AppCaptureEnabled", 1) }),
            new ProfileStep("Prioridad multimedia para juegos (MMCSS)",
                "Da más CPU y GPU a los juegos frente a las tareas del sistema.",
                new[] { Dw(Mm, "SystemResponsiveness", 0), Dw($@"{Mm}\Tasks\Games", "GPU Priority", 8), Dw($@"{Mm}\Tasks\Games", "Priority", 6), Sz($@"{Mm}\Tasks\Games", "Scheduling Category", "High"), Sz($@"{Mm}\Tasks\Games", "SFIO Priority", "High") },
                new[] { Dw(Mm, "SystemResponsiveness", 20), Dw($@"{Mm}\Tasks\Games", "GPU Priority", 8), Dw($@"{Mm}\Tasks\Games", "Priority", 2), Sz($@"{Mm}\Tasks\Games", "Scheduling Category", "Medium"), Sz($@"{Mm}\Tasks\Games", "SFIO Priority", "Normal") }),
            new ProfileStep("Sin límite de energía en procesos (Power Throttling)",
                "Windows deja de reducir la velocidad de procesos que considera de fondo.",
                new[] { Dw(@"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1) },
                new[] { Dw(@"HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 0) }),
            new ProfileStep("Sin aceleración del ratón",
                "Puntería más precisa en shooters. Se nota al volver a iniciar sesión.",
                new[] { Sz(@"HKCU\Control Panel\Mouse", "MouseSpeed", "0"), Sz(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "0"), Sz(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "0") },
                new[] { Sz(@"HKCU\Control Panel\Mouse", "MouseSpeed", "1"), Sz(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "6"), Sz(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "10") }),
            new ProfileStep("Bloquear apps en segundo plano",
                "Las apps de la Tienda no corren cuando no las usas.",
                new[] { Dw($@"{Cur}\BackgroundAccessApplications", "GlobalUserDisabled", 1), Dw($@"{Cur}\Search", "BackgroundAppGlobalToggle", 0) },
                new[] { Dw($@"{Cur}\BackgroundAccessApplications", "GlobalUserDisabled", 0), Dw($@"{Cur}\Search", "BackgroundAppGlobalToggle", 1) }),
            new ProfileStep("Sin transparencias",
                "Quita el efecto de cristal de Windows y ahorra algo de GPU.",
                new[] { Dw($@"{Cur}\Themes\Personalize", "EnableTransparency", 0) },
                new[] { Dw($@"{Cur}\Themes\Personalize", "EnableTransparency", 1) }),
            TelemetryTasks,
            DeliveryOptimization,
        });

    public static readonly OptimizationProfile Work = new(
        "Trabajo",
        "Equipo tranquilo y sin distracciones, sin tocar impresión ni escritorio remoto.",
        new[] { "DiagTrack", "DMWappushService", "MapsBroker", "lfsvc", "Fax", "RemoteRegistry", "RetailDemo", "WMPNetworkSvc", "XblGameSave", "XblAuthManager", "XboxNetApiSvc", "PhoneSvc", "WalletService" },
        new[]
        {
            new ProfileStep("Plan de energía: Equilibrado",
                "Vuelve al plan estándar de Windows, silencioso y con buen consumo.",
                ActivateBalanced, Array.Empty<string>()),
            new ProfileStep("Sin consejos ni sugerencias de Windows",
                "Quita avisos, 'sugerencias' y apps promocionadas que interrumpen.",
                CdmLines(0), CdmLines(1)),
            new ProfileStep("Sin búsqueda web de Bing en Inicio",
                "El menú Inicio busca solo en tu equipo.",
                new[] { Dw($@"{Cur}\Search", "BingSearchEnabled", 0) },
                new[] { Dw($@"{Cur}\Search", "BingSearchEnabled", 1) }),
            new ProfileStep("Mostrar extensiones de archivo",
                "Ves si un archivo es .pdf o .exe de verdad. Reinicia el Explorador para verlo.",
                new[] { Dw($@"{Cur}\Explorer\Advanced", "HideFileExt", 0) },
                new[] { Dw($@"{Cur}\Explorer\Advanced", "HideFileExt", 1) }),
            new ProfileStep("Sin aviso de teclas especiales",
                "No sale el cuadro al pulsar Shift cinco veces.",
                new[] { Sz(@"HKCU\Control Panel\Accessibility\StickyKeys", "Flags", "506") },
                new[] { Sz(@"HKCU\Control Panel\Accessibility\StickyKeys", "Flags", "510") }),
            TelemetryTasks,
            DeliveryOptimization,
        });

    public static IReadOnlyList<OptimizationProfile> All { get; } = new[] { Gaming, Work };

    /// <summary>A step of any profile by its title, for the guided mode.</summary>
    public static ProfileStep Step(string title) => All.SelectMany(p => p.Steps).First(s => s.Title == title);

    private static string[] CdmLines(int v) =>
        new[] { "SubscribedContent-338389Enabled", "SubscribedContent-338388Enabled", "SubscribedContent-310093Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SoftLandingEnabled", "SystemPaneSuggestionsEnabled" }
            .Select(n => Dw($@"{Cur}\ContentDeliveryManager", n, v)).ToArray();
}
