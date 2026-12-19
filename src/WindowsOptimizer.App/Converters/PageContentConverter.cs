namespace WindowsOptimizer.App.Converters;

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.App.ViewModels;
using WindowsOptimizer.App.Views;

public class PageContentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is NavigationPage page)
        {
            var services = App.Services;
            if (services == null) return new Views.DashboardView();
            
            return page switch
            {
                NavigationPage.Dashboard => new Views.DashboardView { DataContext = services.GetService(typeof(ViewModels.DashboardViewModel)) },
                NavigationPage.Services => new Views.ServicesView { DataContext = services.GetService(typeof(ViewModels.ServicesViewModel)) },
                NavigationPage.Privacy => new Views.PrivacyView { DataContext = services.GetService(typeof(ViewModels.PrivacyViewModel)) },
                NavigationPage.Restore => new Views.RestoreView { DataContext = services.GetService(typeof(ViewModels.RestoreViewModel)) },
                NavigationPage.Settings => new Views.SettingsView { DataContext = services.GetService(typeof(ViewModels.SettingsViewModel)) },
                _ => new Views.DashboardView { DataContext = services.GetService(typeof(ViewModels.DashboardViewModel)) }
            };
        }
        return new Views.DashboardView();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}