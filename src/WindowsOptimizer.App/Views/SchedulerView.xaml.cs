namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class SchedulerView : UserControl
{
    public SchedulerView()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (DataContext is SchedulerViewModel vm) await vm.RefreshAsync(); }; // re-read real state on every visit
    }
}
