namespace WindowsOptimizer.App;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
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
    private static Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        var settings = WindowsOptimizer.App.Properties.Settings.Default;
        if (settings.UpgradeNeeded) // each version keeps its own file: bring over theme, language and size
        {
            settings.Upgrade();
            settings.UpgradeNeeded = false;
            settings.Save();
        }
        Lang.Use(settings.Language);

        // "LagOS.exe --auto <job>": run a scheduled job with no window and no single-instance lock, then exit
        if (ArgumentAfter(e.Args, "--auto") is { } job)
        {
            _ = ExitWithAsync(ScheduledJobs.RunAsync(job));
            return;
        }
        // "LagOS.exe --apply <file.json or preset>": same, for the switches
        if (ArgumentAfter(e.Args, "--apply") is { } what)
        {
            _ = ExitWithAsync(ScheduledJobs.ApplyAsync(what));
            return;
        }

        if (!TryAcquireSingleInstance())
        {
            // Another instance is running: focus it and end this process
            ActivateExistingInstance();
            Shutdown();
            return;
        }

        // A failing button must report the error, never close the app
        DispatcherUnhandledException += OnUnhandledException;

        Lang.TranslateScreens();
        Lang.NameButtons();

        // Lists sit inside scrollable pages and would otherwise swallow the mouse wheel
        EventManager.RegisterClassHandler(typeof(ListView), UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(ForwardMouseWheel));

        _host = Host.CreateDefaultBuilder()
            .ConfigureServices((context, services) =>
            {
                services.AddWindowsOptimizerCore();

                services.AddSingleton<INavigationService, NavigationService>();
                services.AddSingleton<IDialogService, DialogService>();
                services.AddSingleton<IThemeService, ThemeService>();
                services.AddSingleton<IAdminRightsChecker, AdminRightsChecker>();

                services.AddSingleton<TweakEngine>();
                services.AddSingleton<AppliedChanges>();
                services.AddSingleton<StartupManager>();
                services.AddSingleton<GameMode>();

                services.AddTransient<MainViewModel>();
                services.AddTransient<DashboardViewModel>();
                // Singletons where ticks wait for a button: "Aplicar y reiniciar" must see the ones on the page.
                services.AddSingleton<GuidedViewModel>();
                services.AddSingleton<StoreAppsViewModel>();
                services.AddSingleton<ServicesViewModel>();
                services.AddTransient<ProfilesViewModel>();
                services.AddTransient<StartupViewModel>();
                services.AddTransient<TweaksViewModel>();
                services.AddTransient<PrivacyViewModel>();
                services.AddTransient<RestoreViewModel>();
                services.AddTransient<AppsViewModel>();
                services.AddTransient<InfoViewModel>();
                services.AddTransient<ToolsViewModel>();
                services.AddTransient<ProgramsViewModel>();
                services.AddTransient<SchedulerViewModel>();
                services.AddTransient<SettingsViewModel>();

                services.AddTransient<MainWindow>();
                services.AddTransient<DashboardView>();
                services.AddTransient<ProfilesView>();
                services.AddTransient<ServicesView>();
                services.AddTransient<PrivacyView>();
                services.AddTransient<RestoreView>();
                services.AddTransient<AppsView>();
                services.AddTransient<InfoView>();
                services.AddTransient<ToolsView>();
                services.AddTransient<ProgramsView>();
                services.AddTransient<SchedulerView>();
                services.AddTransient<SettingsView>();
            })
            .Build();

        Services = _host.Services;

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        if (settings.StartMinimized)
        {
            mainWindow.WindowState = WindowState.Minimized;
        }
        mainWindow.Show();
        _host.Services.GetRequiredService<GameMode>().Watch();

        base.OnStartup(e);
    }

    private static string? ArgumentAfter(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private async Task ExitWithAsync(Task<int> work) => Shutdown(await work);

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        ReleaseSingleInstance();
        base.OnExit(e);
    }

    /// <summary>Opens the app again, with the same rights, and closes this instance.</summary>
    public static void Restart()
    {
        ReleaseSingleInstance();
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
        Current.Shutdown();
    }

    /// <summary>Relaunches elevated and closes this instance. Stays open if UAC is cancelled.</summary>
    public static async Task RestartAsAdminAsync(IAdminRightsChecker adminChecker)
    {
        // The elevated copy starts while this one is still alive, so free the lock first
        ReleaseSingleInstance();

        if (await adminChecker.RequestAdminRightsAsync())
        {
            Current.Shutdown();
        }
        else
        {
            TryAcquireSingleInstance();
        }
    }

    private static bool TryAcquireSingleInstance()
    {
        try
        {
            var mutex = new Mutex(true, MutexName, out bool createdNew);
            if (createdNew)
            {
                _mutex = mutex;
                return true;
            }

            mutex.Dispose();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // Held by an elevated instance
            return false;
        }
    }

    private static void ReleaseSingleInstance()
    {
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _mutex = null;
    }

    private static void ActivateExistingInstance()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var proc in Process.GetProcessesByName(current.ProcessName))
        {
            if (proc.Id != current.Id && proc.MainWindowHandle != IntPtr.Zero)
            {
                ShowWindow(proc.MainWindowHandle, SW_RESTORE);
                SetForegroundWindow(proc.MainWindowHandle);
            }
        }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        Services?.GetService<ILogger<App>>()?.LogError(e.Exception, "Unhandled UI exception");
        MessageBox.Show(Lang.T($"No se pudo completar la acción:\n\n{e.Exception.Message}"), "LagOS",
            MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private static void ForwardMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var list = (ListView)sender;
        e.Handled = true;
        (list.Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = list
        });
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private const int SW_RESTORE = 9;
    private const string MutexName = "Global\\WindowsOptimizerApp";
}
