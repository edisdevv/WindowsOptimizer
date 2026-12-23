namespace WindowsOptimizer.Core.Extensions;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Services;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWindowsOptimizerCore(this IServiceCollection services)
    {
        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        services.AddSingleton(_ => new ChangeJournal());
        services.AddSingleton(sp => new RegistryPath(journal: sp.GetRequiredService<ChangeJournal>()));
        services.AddSingleton<IAdminRightsChecker, AdminRightsChecker>();
        services.AddSingleton<ISystemInfoProvider, SystemInfoProvider>();
        services.AddSingleton<IServiceManager, ServiceManager>();
        services.AddSingleton<IPrivacyManager, PrivacyManager>();
        services.AddSingleton<IBackupManager, BackupManager>();
        services.AddSingleton<IRestorePointManager, RestorePointManager>();
        services.AddSingleton<IChangeLogManager, ChangeLogManager>();

        return services;
    }
}