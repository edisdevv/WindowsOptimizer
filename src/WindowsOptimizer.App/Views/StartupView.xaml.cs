namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class StartupView : UserControl
{
    public StartupView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as StartupViewModel)?.Refresh(); // re-read real state on every visit
    }
}
