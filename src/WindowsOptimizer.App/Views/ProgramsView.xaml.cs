namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class ProgramsView : UserControl
{
    public ProgramsView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as ProgramsViewModel)?.Refresh();
    }
}
