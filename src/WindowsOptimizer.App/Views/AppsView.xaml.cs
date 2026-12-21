namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class AppsView : UserControl
{
    private bool _loaded;

    public AppsView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (_loaded || DataContext is not AppsViewModel vm) return;
            _loaded = true; // list is kept between visits; "Actualizar" reloads it
            await vm.LoadAsync();
        };
    }
}
