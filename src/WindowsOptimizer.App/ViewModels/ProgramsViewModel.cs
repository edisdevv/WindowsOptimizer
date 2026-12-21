namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.IO;
using WindowsOptimizer.App.Services;

/// <summary>Installs popular programs through winget (Microsoft's package manager).</summary>
public partial class ProgramsViewModel : ViewModelBase
{
    private readonly IDialogService _dialog;
    private readonly ILogger<ProgramsViewModel> _logger;

    public record Package(string Name, string Id, string Description);

    public IReadOnlyList<Package> Packages { get; } = new Package[]
    {
        new("Brave", "Brave.Brave", "Navegador rápido con bloqueo de anuncios."),
        new("Firefox", "Mozilla.Firefox", "Navegador de Mozilla."),
        new("7-Zip", "7zip.7zip", "Compresor de archivos."),
        new("VLC", "VideoLAN.VLC", "Reproductor que abre casi todo."),
        new("Notepad++", "Notepad++.Notepad++", "Editor de texto avanzado."),
        new("Visual Studio Code", "Microsoft.VisualStudioCode", "Editor de código."),
        new("Git", "Git.Git", "Control de versiones."),
        new("Discord", "Discord.Discord", "Chat de voz y texto."),
        new("Steam", "Valve.Steam", "Tienda y biblioteca de juegos."),
        new("OBS Studio", "OBSProject.OBSStudio", "Grabación y transmisión."),
        new("Everything", "voidtools.Everything", "Búsqueda instantánea de archivos."),
    };

    [ObservableProperty]
    private bool _hasWinget;

    public ProgramsViewModel(IDialogService dialog, ILogger<ProgramsViewModel> logger) : base(logger)
    {
        _dialog = dialog;
        _logger = logger;
    }

    public void Refresh() =>
        HasWinget = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Any(d => { try { return File.Exists(Path.Combine(d.Trim(), "winget.exe")); } catch { return false; } });

    [RelayCommand]
    private async Task InstallAsync(Package? pkg)
    {
        if (pkg == null) return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c winget install -e --id {pkg.Id} --accept-package-agreements --accept-source-agreements & echo. & pause")
            { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "winget failed for {Id}", pkg.Id);
            await _dialog.ShowErrorAsync("No se pudo instalar", ex.Message);
        }
    }
}
