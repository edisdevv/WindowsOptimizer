namespace WindowsOptimizer.App.Services;

using System.IO;
using System.Windows;
using Microsoft.Win32;
using Windows.UI.Notifications;

/// <summary>Windows notifications, for results that arrive while the user is doing something else.</summary>
public static class Toast
{
    /// <summary>Tests replace it.</summary>
    internal static Action<string, string> Sender { get; set; } = Send;

    public static void Show(string title, string text)
    {
        try { Sender(Lang.T(title), Lang.T(text)); }
        catch (Exception) { /* notifications are off or broken on this PC, and the page shows the result too */ }
    }

    private static void Send(string title, string text)
    {
        var icon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowsOptimizer", "logo.png");
        if (!File.Exists(icon))
        {
            using var logo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo.png")).Stream;
            using var file = File.Create(icon);
            logo.CopyTo(file);
        }
        // LagOS has no installer, so it tells Windows its name and icon here
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\LagOS"))
        {
            key.SetValue("DisplayName", "LagOS");
            key.SetValue("IconUri", icon);
        }

        var xml = ToastNotificationManager.GetTemplateContent(ToastTemplateType.ToastText02);
        var lines = xml.GetElementsByTagName("text");
        lines[0].InnerText = title;
        lines[1].InnerText = text;
        var toast = new ToastNotification(xml);
        toast.Activated += (_, _) => Application.Current?.Dispatcher.Invoke(() =>
        {
            if (Application.Current.MainWindow is not { } window) return;
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        });
        ToastNotificationManager.CreateToastNotifier("LagOS").Show(toast);
    }
}
