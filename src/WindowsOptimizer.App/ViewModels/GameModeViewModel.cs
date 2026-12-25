namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WindowsOptimizer.App.Services;

/// <summary>The "game mode" card on the profiles page.</summary>
public partial class GameModeViewModel : ObservableObject
{
    private readonly GameMode _mode;

    public GameModeViewModel(GameMode mode)
    {
        _mode = mode;
        _mode.Changed += Refresh;
    }

    public bool Enabled
    {
        get => _mode.Enabled;
        set { _mode.SetEnabled(value); Refresh(); _ = _mode.TickAsync(); }
    }

    public string ToggleText => _mode.Enabled ? "Desactivar" : "Activar";
    public IReadOnlyList<string> Games => _mode.Games;
    public string Status => _mode.Active ? "Jugando: perfil Gaming aplicado." : _mode.Enabled ? "Esperando a que abras un juego." : "Apagado.";

    [RelayCommand]
    private void AddGame()
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Elige el .exe del juego"), Filter = "*.exe|*.exe" };
        if (picker.ShowDialog() != true) return;
        _mode.AddGame(picker.FileName);
        Refresh();
    }

    [RelayCommand]
    private void RemoveGame(string name)
    {
        _mode.RemoveGame(name);
        Refresh();
        _ = _mode.TickAsync();
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(Games));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(ToggleText));
    }
}
