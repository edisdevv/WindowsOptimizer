namespace WindowsOptimizer.App.Views;

using System.ComponentModel;
using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class GuidedView : UserControl
{
    public GuidedView()
    {
        InitializeComponent();
        // Each question starts at the top, even after scrolling down a long list
        DataContextChanged += (_, e) => { if (e.NewValue is GuidedViewModel vm) vm.PropertyChanged += OnChanged; };
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GuidedViewModel.Current) or nameof(GuidedViewModel.Stage)) Scroller.ScrollToTop();
    }
}
