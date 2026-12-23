namespace WindowsOptimizer.App.Services;

using System.Windows;
using System.Windows.Controls;

/// <summary>
/// Dialogs drawn by the app (instead of MessageBox) so they follow the theme
/// and show the confirm/cancel texts requested by the caller.
/// </summary>
public sealed class DialogService : IDialogService
{
    public Task<bool> ShowConfirmationAsync(string title, string message, string confirmText = "Sí", string cancelText = "No")
        => Task.FromResult(new ThemedDialog(title, message, confirmText, cancelText).ShowDialog() == true);

    public Task ShowInfoAsync(string title, string message) => ShowMessage(title, message);

    public Task ShowErrorAsync(string title, string message) => ShowMessage(title, message);

    public Task ShowWarningAsync(string title, string message) => ShowMessage(title, message);

    public Task<string?> ShowInputAsync(string title, string message, string placeholder = "")
    {
        var dialog = new ThemedDialog(title, message, "Aceptar", "Cancelar", placeholder);
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.ResponseText : null);
    }

    private static Task ShowMessage(string title, string message)
    {
        new ThemedDialog(title, message, "Aceptar", null).ShowDialog();
        return Task.CompletedTask;
    }
}

internal sealed class ThemedDialog : Window
{
    private readonly TextBox? _input;

    public string ResponseText => _input?.Text ?? "";

    public ThemedDialog(string title, string message, string confirmText, string? cancelText, string? inputText = null)
    {
        Title = Lang.T(title);
        var scale = Properties.Settings.Default.Scale / 100.0;
        Width = 460 * scale;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;

        var owner = Application.Current.MainWindow;
        if (owner != null && owner != this && owner.IsVisible)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        SetResourceReference(BackgroundProperty, "BackgroundSecondary");
        SetResourceReference(ForegroundProperty, "ForegroundPrimary");
        SetResourceReference(FontFamilyProperty, "FontFamilyDefault");
        FontSize = 14;

        var panel = new StackPanel { Margin = new Thickness(24) };
        // Long lists scroll, so the buttons stay on screen; the negative margin puts the bar in the panel margin
        var scroll = new ScrollViewer
        {
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            MaxHeight = SystemParameters.WorkArea.Height / scale - 240,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 16, 0),
            Margin = new Thickness(0, 0, -16, 20)
        };
        scroll.SetResourceReference(StyleProperty, "ModernScrollViewerStyle");
        panel.Children.Add(scroll);

        if (inputText != null)
        {
            _input = new TextBox { Text = inputText, Margin = new Thickness(0, 0, 0, 20) };
            _input.SetResourceReference(StyleProperty, "ModernTextBoxStyle");
            panel.Children.Add(_input);
            Loaded += (_, _) => { _input.Focus(); _input.SelectAll(); };
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

        var confirm = new Button { Content = confirmText, MinWidth = 100, IsDefault = true };
        confirm.SetResourceReference(StyleProperty, "PrimaryButtonStyle");
        confirm.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(confirm);

        if (cancelText != null)
        {
            var cancel = new Button { Content = cancelText, MinWidth = 100, IsCancel = true, Margin = new Thickness(12, 0, 0, 0) };
            cancel.SetResourceReference(StyleProperty, "SecondaryButtonStyle");
            cancel.Click += (_, _) => DialogResult = false;
            buttons.Children.Add(cancel);
        }
        else
        {
            confirm.IsCancel = true;
        }

        panel.Children.Add(buttons);
        panel.SetResourceReference(LayoutTransformProperty, "UiScale");
        Content = panel;
    }
}
