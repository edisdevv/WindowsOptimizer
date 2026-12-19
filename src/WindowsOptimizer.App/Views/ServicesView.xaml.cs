namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class ServicesView : UserControl
{
    public ServicesView()
    {
        InitializeComponent();
        Loaded += ServicesView_Loaded;
    }

    private async void ServicesView_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is ServicesViewModel vm)
        {
            await vm.LoadAsync();
        }
    }
}