namespace WindowsOptimizer.App.Views;

using System.Windows.Controls;
using WindowsOptimizer.App.ViewModels;

public partial class PrivacyView : UserControl
{
    public PrivacyView()
    {
        InitializeComponent();
        Loaded += PrivacyView_Loaded;
    }

    private async void PrivacyView_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is PrivacyViewModel vm)
        {
            await vm.LoadAsync();
        }
    }
}