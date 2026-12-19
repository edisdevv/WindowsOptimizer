namespace WindowsOptimizer.App;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Windows;
using WindowsOptimizer.Core.Extensions;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.Views;

public partial class App : Application
{
    private IHost? _host;
    public static IServiceProvider? Services { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        _host = Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddWindowsOptimizerCore();
                
                services.AddSingleton<INavigationService, NavigationService>();
                services.AddSingleton<IDialogService, DialogService>();
                services.AddSingleton<IThemeService, ThemeService>();
                services.AddSingleton<IAdminRightsChecker, AdminRightsChecker>();
                
                services.AddTransient<MainViewModel>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<ServicesViewModel>();
                services.AddTransient<PrivacyViewModel>();
                services.AddTransient<RestoreViewModel>();
                services.AddTransient<SettingsViewModel>();
                
                services.AddTransient<MainWindow>();
                services.AddTransient<DashboardView>();
                services.AddTransient<ServicesView>();
                services.AddTransient<PrivacyView>();
                services.AddTransient<RestoreView>();
                services.AddTransient<SettingsView>();
            })
            .Build();

        Services = _host.Services;
        
        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        mainWindow.Show();
        
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}