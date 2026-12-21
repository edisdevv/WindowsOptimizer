namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class InfoView : UserControl
{
    public InfoView()
    {
        InitializeComponent();
        // Poll only while the page is on screen
        Loaded += (_, _) => (DataContext as InfoViewModel)?.Start();
        Unloaded += (_, _) => (DataContext as InfoViewModel)?.Stop();
    }
}
