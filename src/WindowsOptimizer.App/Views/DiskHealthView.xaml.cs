namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class DiskHealthView : UserControl
{
    public DiskHealthView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as InfoViewModel)?.LoadDisks();
    }
}
