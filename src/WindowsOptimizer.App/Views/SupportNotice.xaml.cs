namespace WindowsOptimizer.App.Views;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WindowsOptimizer.App.ViewModels;

/// <summary>Shown when the app opens. It leaves by itself after ten seconds.</summary>
public partial class SupportNotice : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };

    public SupportNotice()
    {
        InitializeComponent();
        Loaded += (_, _) => _timer.Start();
        _timer.Tick += (_, _) =>
        {
            // Never vanish under the pointer, just before a click
            if (IsMouseOver) _timer.Interval = TimeSpan.FromSeconds(1);
            else Close();
        };
    }

    private void Close()
    {
        _timer.Stop();
        Visibility = Visibility.Collapsed;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Repository_Click(object sender, RoutedEventArgs e) => SettingsViewModel.OpenRepository();
    private void Instagram_Click(object sender, RoutedEventArgs e) => SettingsViewModel.OpenInstagram();
}
