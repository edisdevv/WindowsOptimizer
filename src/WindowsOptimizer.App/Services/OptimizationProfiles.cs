namespace WindowsOptimizer.App.Services;

using WindowsOptimizer.Core.Models;

public sealed record OptimizationProfile(string Name, string Tagline, string[] Services, SystemTweak[] Steps)
{
    public string ServicesText => string.Join(", ", Services.Select(s => KnownServices.GetDefinition(s)?.DisplayName ?? s));
}

public static class OptimizationProfiles
{
    private static SystemTweak[] Steps(params string[] ids) => ids.Select(SystemTweaks.Get).ToArray();

    public static readonly OptimizationProfile Gaming = new(
        "Gaming",
        "Máximo rendimiento para jugar: más prioridad a los juegos y menos procesos de fondo.",
        new[] { "DiagTrack", "DMWappushService", "MapsBroker", "lfsvc", "PrintNotify", "stisvc", "Fax", "RemoteRegistry", "RetailDemo", "WMPNetworkSvc" },
        Steps("maxplan", "gamedvr", "mmcss", "powerthrottling", "mouseaccel", "bgapps", "transparency", "telemetrytasks", "deliveryopt"));

    public static readonly OptimizationProfile Work = new(
        "Trabajo",
        "Equipo tranquilo y sin distracciones, sin tocar impresión ni escritorio remoto.",
        new[] { "DiagTrack", "DMWappushService", "MapsBroker", "lfsvc", "Fax", "RemoteRegistry", "RetailDemo", "WMPNetworkSvc", "XblGameSave", "XblAuthManager", "XboxNetApiSvc", "PhoneSvc", "WalletService" },
        Steps("plan-balanced", "tips", "bing", "fileext", "stickykeys", "telemetrytasks", "deliveryopt"));

    public static IReadOnlyList<OptimizationProfile> All { get; } = new[] { Gaming, Work };
}
