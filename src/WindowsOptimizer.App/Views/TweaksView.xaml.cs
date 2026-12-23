namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class TweaksView : UserControl
{
    public TweaksView()
    {
        InitializeComponent();
        Loaded += async (_, _) => { if (DataContext is TweaksViewModel vm) await vm.RefreshAsync(); }; // re-read real state on every visit
    }
}
