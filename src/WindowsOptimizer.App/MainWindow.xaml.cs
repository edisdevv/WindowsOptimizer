namespace WindowsOptimizer.App;

using System.Windows;
using WindowsOptimizer.App.ViewModels;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            await vm.InitializeAsync();
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Ensure theme is applied
        if (DataContext is MainViewModel mainVm)
        {
            // Theme is applied via ThemeService
        }
    }
}