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

    protected void SetBusy(bool busy, string? message = null)
    {
        IsBusy = busy;
        StatusMessage = message;
    }
}
