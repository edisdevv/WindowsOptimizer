namespace WindowsOptimizer.App.Services;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Extensions.Logging;

public sealed class DialogService : IDialogService
{
    private readonly ILogger<DialogService> _logger;

    public DialogService(ILogger<DialogService> logger)
    {
        _logger = logger;
    }

    public Task<bool> ShowConfirmationAsync(string title, string message, string confirmText = "Sí", string cancelText = "No")
    {
        var tcs = new TaskCompletionSource<bool>();
        
        Application.Current.Dispatcher.Invoke(() =>
        {
            var result = MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
            tcs.SetResult(result == MessageBoxResult.Yes);
        });
        
        return tcs.Task;
    }

    public Task ShowInfoAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<object?>();
        
        Application.Current.Dispatcher.Invoke(() =>
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
            tcs.SetResult(null);
        });
        
        return tcs.Task;
    }

    public Task ShowErrorAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<object?>();
        
        Application.Current.Dispatcher.Invoke(() =>
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            tcs.SetResult(null);
        });
        
        return tcs.Task;
    }

    public Task ShowWarningAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource<object?>();
        
        Application.Current.Dispatcher.Invoke(() =>
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            tcs.SetResult(null);
        });
        
        return tcs.Task;
    }

    public Task<string?> ShowInputAsync(string title, string message, string placeholder = "")
    {
        var tcs = new TaskCompletionSource<string?>();
        
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new InputDialog(title, message, placeholder)
            {
                Owner = Application.Current.MainWindow
            };
            
            if (dialog.ShowDialog() == true)
            {
                tcs.SetResult(dialog.ResponseText);
            }
            else
            {
                tcs.SetResult(null);
            }
        });
        
        return tcs.Task;
    }
}

internal sealed class InputDialog : Window
{
    public string ResponseText { get; private set; } = "";

    public InputDialog(string title, string message, string placeholder)
    {
        Title = title;
        Width = 400;
        Height = 200;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.SingleBorderWindow;
        
        var panel = new StackPanel { Margin = new Thickness(20) };
        
        var txtMessage = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 15)
        };
        
        var txtInput = new TextBox
        {
            Name = "InputBox",
            Height = 35,
            Margin = new Thickness(0, 0, 0, 15),
            Padding = new Thickness(10, 5, 10, 5)
        };
        
        if (!string.IsNullOrEmpty(placeholder))
        {
            txtInput.Tag = placeholder;
        }
        
        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        
        var btnOk = new Button { Content = "Aceptar", Width = 90, Height = 35, Margin = new Thickness(0, 0, 10, 0), IsDefault = true };
        var btnCancel = new Button { Content = "Cancelar", Width = 90, Height = 35, IsCancel = true };
        
        btnOk.Click += (s, e) => { ResponseText = txtInput.Text; DialogResult = true; };
        btnCancel.Click += (s, e) => DialogResult = false;
        
        btnPanel.Children.Add(btnOk);
        btnPanel.Children.Add(btnCancel);
        
        panel.Children.Add(txtMessage);
        panel.Children.Add(txtInput);
        panel.Children.Add(btnPanel);
        
        Content = panel;
        Loaded += (s, e) => txtInput.Focus();
    }
}