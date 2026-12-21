namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using WindowsOptimizer.App.Services;

/// <summary>Installs popular programs through winget (Microsoft's package manager).</summary>
public partial class ProgramsViewModel : ViewModelBase
{
    private readonly IDialogService _dialog;
    private readonly ILogger<ProgramsViewModel> _logger;

    public record Package(string Name, string Id, string Description, string Category);

    // Grouped by Category in the page; every id was checked with `winget show --id <id> -e`.
    public ICollectionView Packages { get; }

    private static readonly Package[] Catalog =
    {
        new("Proton VPN", "Proton.ProtonVPN", "VPN gratuita y sin límite de datos, de los creadores de Proton Mail.", "VPN"),
        new("WireGuard", "WireGuard.WireGuard", "Cliente del protocolo VPN WireGuard, rápido y ligero.", "VPN"),
        new("Mullvad VPN", "MullvadVPN.MullvadVPN", "VPN centrada en la privacidad, sin registros.", "VPN"),
        new("Tailscale", "Tailscale.Tailscale", "Red privada entre tus dispositivos, fácil de configurar.", "VPN"),
        new("Cloudflare WARP", "Cloudflare.Warp", "DNS rápido y cifrado de Cloudflare para todo el equipo.", "VPN"),

        new("Obsidian", "Obsidian.Obsidian", "Notas en Markdown enlazadas entre sí, guardadas en tu equipo.", "Notas y productividad"),
        new("Notion", "Notion.Notion", "Notas, tareas y bases de datos en un solo espacio.", "Notas y productividad"),
        new("LibreOffice", "TheDocumentFoundation.LibreOffice", "Suite de oficina gratuita: textos, hojas de cálculo y presentaciones.", "Notas y productividad"),
        new("Bitwarden", "Bitwarden.Bitwarden", "Gestor de contraseñas de código abierto.", "Seguridad"),
        new("KeePassXC", "KeePassXCTeam.KeePassXC", "Gestor de contraseñas que guarda todo en un archivo local.", "Seguridad"),

        new("PowerToys", "Microsoft.PowerToys", "Utilidades de Microsoft: atajos, reglas de ventanas, buscador y más.", "Utilidades"),
        new("Windows Terminal", "Microsoft.WindowsTerminal", "Terminal moderna con pestañas para PowerShell y CMD.", "Utilidades"),
        new("ShareX", "ShareX.ShareX", "Capturas de pantalla y grabación con muchas opciones.", "Utilidades"),
        new("Everything", "voidtools.Everything", "Búsqueda instantánea de archivos.", "Utilidades"),
        new("7-Zip", "7zip.7zip", "Compresor de archivos.", "Utilidades"),
        new("Rufus", "Rufus.Rufus", "Crea memorias USB de arranque para instalar sistemas.", "Utilidades"),
        new("qBittorrent", "qBittorrent.qBittorrent", "Cliente BitTorrent sin anuncios.", "Utilidades"),
        new("HWiNFO", "REALiX.HWiNFO", "Información y sensores detallados del hardware.", "Utilidades"),
        new("CPU-Z", "CPUID.CPU-Z", "Datos del procesador, la placa y la memoria.", "Utilidades"),

        new("Brave", "Brave.Brave", "Navegador rápido con bloqueo de anuncios.", "Navegadores"),
        new("Firefox", "Mozilla.Firefox", "Navegador de Mozilla.", "Navegadores"),
        new("Google Chrome", "Google.Chrome", "Navegador de Google.", "Navegadores"),

        new("Telegram", "Telegram.TelegramDesktop", "Mensajería rápida y multiplataforma.", "Comunicación"),
        new("Discord", "Discord.Discord", "Chat de voz y texto.", "Comunicación"),
        new("Zoom", "Zoom.Zoom", "Videollamadas y reuniones.", "Comunicación"),

        new("VLC", "VideoLAN.VLC", "Reproductor que abre casi todo.", "Multimedia"),
        new("Spotify", "Spotify.Spotify", "Música en streaming.", "Multimedia"),
        new("OBS Studio", "OBSProject.OBSStudio", "Grabación y transmisión.", "Multimedia"),
        new("GIMP", "GIMP.GIMP", "Editor de imágenes gratuito.", "Multimedia"),
        new("Audacity", "Audacity.Audacity", "Editor de audio.", "Multimedia"),

        new("Visual Studio Code", "Microsoft.VisualStudioCode", "Editor de código.", "Desarrollo"),
        new("Notepad++", "Notepad++.Notepad++", "Editor de texto avanzado.", "Desarrollo"),
        new("Git", "Git.Git", "Control de versiones.", "Desarrollo"),
        new("Python 3.12", "Python.Python.3.12", "Lenguaje de programación Python.", "Desarrollo"),
        new("Node.js (LTS)", "OpenJS.NodeJS.LTS", "Entorno de JavaScript, versión de soporte largo.", "Desarrollo"),

        new("Steam", "Valve.Steam", "Tienda y biblioteca de juegos.", "Juegos"),
    };

    [ObservableProperty]
    private bool _hasWinget;

    public ProgramsViewModel(IDialogService dialog, ILogger<ProgramsViewModel> logger) : base(logger)
    {
        _dialog = dialog;
        _logger = logger;
        var view = new ListCollectionView(Catalog);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Package.Category)));
        Packages = view;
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
