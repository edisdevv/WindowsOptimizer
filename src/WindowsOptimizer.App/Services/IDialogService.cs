namespace WindowsOptimizer.App.Services;

public interface IDialogService
{
    Task<bool> ShowConfirmationAsync(string title, string message, string confirmText = "Sí", string cancelText = "No");
    Task ShowInfoAsync(string title, string message);
    Task ShowErrorAsync(string title, string message);
    Task ShowWarningAsync(string title, string message);
    Task<string?> ShowInputAsync(string title, string message, string placeholder = "");
}