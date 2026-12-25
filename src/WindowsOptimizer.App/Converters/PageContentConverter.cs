namespace WindowsOptimizer.App.Converters;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Extensions.DependencyInjection;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.App.Views;

public class PageContentConverter : IValueConverter
{
    // One view and view model per page, so filters and searches survive navigation
    private readonly Dictionary<NavigationPage, UserControl> _views = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var page = value is NavigationPage p ? p : NavigationPage.Dashboard;

        if (!_views.TryGetValue(page, out var view))
        {
            var (newView, viewModelType) = page switch
            {
                NavigationPage.Guided => (new GuidedView(), typeof(GuidedViewModel)),
                NavigationPage.StoreApps => (new StoreAppsView(), typeof(StoreAppsViewModel)),
                NavigationPage.Startup => (new StartupView(), typeof(StartupViewModel)),
                NavigationPage.Tweaks => (new TweaksView(), typeof(TweaksViewModel)),
                NavigationPage.Profiles => (new ProfilesView(), typeof(ProfilesViewModel)),
                NavigationPage.Services => ((UserControl)new ServicesView(), typeof(ServicesViewModel)),
                NavigationPage.Privacy => (new PrivacyView(), typeof(PrivacyViewModel)),
                NavigationPage.Restore => (new RestoreView(), typeof(RestoreViewModel)),
                NavigationPage.Apps => (new AppsView(), typeof(AppsViewModel)),
                NavigationPage.Info => (new InfoView(), typeof(InfoViewModel)),
                NavigationPage.Tools => (new ToolsView(), typeof(ToolsViewModel)),
                NavigationPage.Scheduler => (new SchedulerView(), typeof(SchedulerViewModel)),
                NavigationPage.Programs => (new ProgramsView(), typeof(ProgramsViewModel)),
                NavigationPage.Settings => (new SettingsView(), typeof(SettingsViewModel)),
                NavigationPage.DiskAnalyzer => (new DiskAnalyzerView(), typeof(AppsViewModel)),
                NavigationPage.Cleanup => (new CleanupView(), typeof(AppsViewModel)),
                NavigationPage.DiskHealth => (new DiskHealthView(), typeof(InfoViewModel)),
                NavigationPage.Drivers => (new DriversView(), typeof(ToolsViewModel)),
                NavigationPage.GameMode => (new GameModeView(), typeof(ProfilesViewModel)),
                _ => (new DashboardView(), typeof(DashboardViewModel))
            };

            newView.DataContext = App.Services?.GetRequiredService(viewModelType);
            _views[page] = view = newView;
        }

        return view;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
