namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class StoreAppsView : UserControl
{
    public StoreAppsView()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (DataContext is StoreAppsViewModel vm) await vm.RefreshAsync(); }; // re-read real state on every visit
    }
}
