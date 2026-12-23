namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class ServicesView : UserControl
{
    public ServicesView()
    {
        InitializeComponent();
        Loaded += ServicesView_Loaded;
        Loaded += (_, _) => (DataContext as ServicesViewModel)?.StartRam();
        Unloaded += (_, _) => (DataContext as ServicesViewModel)?.StopRam();
    }

    private async void ServicesView_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is ServicesViewModel vm)
        {
            if (vm.IsBusy) return; // the running operation reloads the list when it ends

            await vm.LoadAsync();
        }
    }
}