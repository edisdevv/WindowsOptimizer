namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class RestoreView : UserControl
{
    public RestoreView()
    {
        InitializeComponent();
        Loaded += RestoreView_Loaded;
    }

    private async void RestoreView_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is RestoreViewModel vm)
        {
            await vm.LoadAsync();
        }
    }
}