namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

public abstract partial class ViewModelBase : ObservableObject
{
    protected readonly ILogger Logger;

    protected ViewModelBase(ILogger logger)
    {
        Logger = logger;
    }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    /// <summary>Operations in progress in any page, on screen or not.</summary>
    internal static int Operations;

    partial void OnIsBusyChanged(bool value)
    {
        if (value) Interlocked.Increment(ref Operations);
        else Interlocked.Decrement(ref Operations);
    }

    /// <summary>So a restart never cuts something in half.</summary>
    protected static async Task WaitForOperationsAsync()
    {
        while (Volatile.Read(ref Operations) > 0) await Task.Delay(100);
    }

    protected void SetBusy(bool busy, string? message = null)
    {
        IsBusy = busy;
        StatusMessage = message;
    }
}
