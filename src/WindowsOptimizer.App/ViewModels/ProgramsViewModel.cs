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

    // Grouped by Category in the page; every id was checked against the winget index.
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
        new("Adobe Acrobat Reader", "Adobe.Acrobat.Reader.64-bit", "Lector de PDF de Adobe.", "Notas y productividad"),
        new("Foxit PDF Reader", "Foxit.FoxitReader", "Lector de PDF.", "Notas y productividad"),
        new("Sumatra PDF", "SumatraPDF.SumatraPDF", "Lector de PDF muy ligero.", "Notas y productividad"),
        new("PDFgear", "PDFgear.PDFgear", "Editor de PDF gratuito.", "Notas y productividad"),
        new("PDF24 Creator", "geeksoftwareGmbH.PDF24Creator", "Crea, une y convierte PDF.", "Notas y productividad"),
        new("PDFsam Basic", "PDFsam.PDFsam", "Divide y une PDF.", "Notas y productividad"),
        new("ONLYOFFICE", "ONLYOFFICE.DesktopEditors", "Suite de oficina compatible con Word y Excel.", "Notas y productividad"),
        new("Joplin", "Joplin.Joplin", "Notas libres con sincronización cifrada.", "Notas y productividad"),
        new("NAPS2", "Cyanfish.NAPS2", "Escanea documentos a PDF.", "Notas y productividad"),
        new("Okular", "KDE.Okular", "Lector de PDF y otros documentos.", "Notas y productividad"),
        new("Xournal++", "Xournal++.Xournal++", "Notas a mano y anotaciones en PDF.", "Notas y productividad"),
        new("Zotero", "DigitalScholar.Zotero", "Gestiona bibliografía y citas.", "Notas y productividad"),
        new("calibre", "calibre.calibre", "Biblioteca de libros electrónicos.", "Notas y productividad"),
        new("Bitwarden", "Bitwarden.Bitwarden", "Gestor de contraseñas de código abierto.", "Seguridad"),
        new("KeePassXC", "KeePassXCTeam.KeePassXC", "Gestor de contraseñas que guarda todo en un archivo local.", "Seguridad"),
        new("Proton Pass", "Proton.ProtonPass", "Gestor de contraseñas de Proton.", "Seguridad"),
        new("Proton Authenticator", "Proton.ProtonAuthenticator", "Códigos de verificación en dos pasos.", "Seguridad"),
        new("Ente Auth", "ente-io.auth-desktop", "Códigos de verificación con copia cifrada.", "Seguridad"),
        new("simplewall", "Henry++.simplewall", "Cortafuegos sencillo por programa.", "Seguridad"),

        new("PowerToys", "Microsoft.PowerToys", "Utilidades de Microsoft: atajos, reglas de ventanas, buscador y más.", "Utilidades"),
        new("Windows Terminal", "Microsoft.WindowsTerminal", "Terminal moderna con pestañas para PowerShell y CMD.", "Utilidades"),
        new("ShareX", "ShareX.ShareX", "Capturas de pantalla y grabación con muchas opciones.", "Utilidades"),
        new("Everything", "voidtools.Everything", "Búsqueda instantánea de archivos.", "Utilidades"),
        new("7-Zip", "7zip.7zip", "Compresor de archivos.", "Utilidades"),
        new("Rufus", "Rufus.Rufus", "Crea memorias USB de arranque para instalar sistemas.", "Utilidades"),
        new("qBittorrent", "qBittorrent.qBittorrent", "Cliente BitTorrent sin anuncios.", "Utilidades"),
        new("HWiNFO", "REALiX.HWiNFO", "Información y sensores detallados del hardware.", "Utilidades"),
        new("CPU-Z", "CPUID.CPU-Z", "Datos del procesador, la placa y la memoria.", "Utilidades"),
        new("1Password", "AgileBits.1Password", "Gestor de contraseñas de pago.", "Utilidades"),
        new("AnyDesk", "AnyDesk.AnyDesk", "Escritorio remoto ligero.", "Utilidades"),
        new("AutoHotkey", "AutoHotkey.AutoHotkey", "Atajos y automatización del teclado.", "Utilidades"),
        new("Bulk Crap Uninstaller", "Klocman.BulkCrapUninstaller", "Desinstala muchos programas a la vez.", "Utilidades"),
        new("CrystalDiskInfo", "CrystalDewWorld.CrystalDiskInfo", "Estado de salud de los discos.", "Utilidades"),
        new("CrystalDiskMark", "CrystalDewWorld.CrystalDiskMark", "Mide la velocidad de los discos.", "Utilidades"),
        new("Dropbox", "Dropbox.Dropbox", "Archivos en la nube.", "Utilidades"),
        new("Google Drive", "Google.GoogleDrive", "Archivos en la nube de Google.", "Utilidades"),
        new("Files", "FilesCommunity.Files", "Explorador de archivos moderno con pestañas.", "Utilidades"),
        new("f.lux", "flux.flux", "Ajusta el color de la pantalla por la noche.", "Utilidades"),
        new("MiniTool Partition Wizard", "MiniTool.PartitionWizard.Free", "Gestiona particiones del disco.", "Utilidades"),
        new("NanaZip", "M2Team.NanaZip", "7-Zip con menú de Windows 11.", "Utilidades"),
        new("OpenRGB", "OpenRGB.OpenRGB", "Controla las luces RGB de cualquier marca.", "Utilidades"),
        new("VirtualBox", "Oracle.VirtualBox", "Máquinas virtuales gratuitas.", "Utilidades"),
        new("Parsec", "Parsec.Parsec", "Escritorio remoto para jugar.", "Utilidades"),
        new("PeaZip", "Giorgiotani.Peazip", "Compresor de archivos libre.", "Utilidades"),
        new("Process Lasso", "BitSum.ProcessLasso", "Controla la prioridad de los procesos.", "Utilidades"),
        new("Proton Drive", "Proton.ProtonDrive", "Archivos cifrados en la nube.", "Utilidades"),
        new("Revo Uninstaller", "RevoUninstaller.RevoUninstaller", "Desinstala programas y sus restos.", "Utilidades"),
        new("Snappy Driver Installer Origin", "GlennDelahoy.SnappyDriverInstallerOrigin", "Busca e instala drivers.", "Utilidades"),
        new("SignalRGB", "WhirlwindFX.SignalRgb", "Sincroniza luces RGB.", "Utilidades"),
        new("StartAllBack", "StartIsBack.StartAllBack", "Barra y menú Inicio clásicos en Windows 11.", "Utilidades"),
        new("TeamViewer", "TeamViewer.TeamViewer", "Asistencia y escritorio remoto.", "Utilidades"),
        new("Total Commander", "Ghisler.TotalCommander", "Explorador de archivos de dos paneles.", "Utilidades"),
        new("TreeSize Free", "JAMSoftware.TreeSize.Free", "Muestra qué carpetas ocupan más.", "Utilidades"),
        new("TranslucentTB", "CharlesMilette.TranslucentTB", "Barra de tareas transparente.", "Utilidades"),
        new("UniGetUI", "Devolutions.UniGetUI", "Interfaz gráfica para winget y otros.", "Utilidades"),
        new("WinRAR", "RARLab.WinRAR", "Compresor de archivos RAR y ZIP.", "Utilidades"),
        new("WizTree", "AntibodySoftware.WizTree", "Analiza el espacio del disco en segundos.", "Utilidades"),
        new("LocalSend", "LocalSend.LocalSend", "Envía archivos entre equipos de tu red.", "Utilidades"),
        new("Ventoy", "Ventoy.Ventoy", "Un USB de arranque con varias ISO.", "Utilidades"),

        new("Display Driver Uninstaller", "Wagnardsoft.DisplayDriverUninstaller", "Borra por completo el driver gráfico.", "Diagnóstico y redes"),
        new("GPU-Z", "TechPowerUp.GPU-Z", "Datos de la tarjeta gráfica.", "Diagnóstico y redes"),
        new("HWMonitor", "CPUID.HWMonitor", "Temperaturas y voltajes.", "Diagnóstico y redes"),
        new("MSI Afterburner", "Guru3D.Afterburner", "Ajusta y vigila la tarjeta gráfica.", "Diagnóstico y redes"),
        new("Cinebench R23", "Maxon.CinebenchR23", "Prueba de rendimiento del procesador.", "Diagnóstico y redes"),
        new("System Informer", "WinsiderSS.SystemInformer", "Administrador de tareas avanzado.", "Diagnóstico y redes"),
        new("Process Explorer", "Microsoft.Sysinternals.ProcessExplorer", "Procesos en detalle, de Microsoft.", "Diagnóstico y redes"),
        new("Process Monitor", "Microsoft.Sysinternals.ProcessMonitor", "Registra la actividad de archivos y registro.", "Diagnóstico y redes"),
        new("Autoruns", "Microsoft.Sysinternals.Autoruns", "Todo lo que arranca con Windows.", "Diagnóstico y redes"),
        new("TCPView", "Microsoft.Sysinternals.TCPView", "Conexiones de red abiertas.", "Diagnóstico y redes"),
        new("Advanced IP Scanner", "Famatech.AdvancedIPScanner", "Busca los equipos de tu red.", "Diagnóstico y redes"),
        new("Nmap", "Insecure.Nmap", "Analiza redes y puertos.", "Diagnóstico y redes"),
        new("Wireshark", "WiresharkFoundation.Wireshark", "Captura y analiza tráfico de red.", "Diagnóstico y redes"),
        new("PuTTY", "PuTTY.PuTTY", "Cliente SSH y Telnet.", "Diagnóstico y redes"),
        new("WinSCP", "WinSCP.WinSCP", "Copia archivos por SFTP y FTP.", "Diagnóstico y redes"),

        new("Brave", "Brave.Brave", "Navegador rápido con bloqueo de anuncios.", "Navegadores"),
        new("Firefox", "Mozilla.Firefox", "Navegador de Mozilla.", "Navegadores"),
        new("Google Chrome", "Google.Chrome", "Navegador de Google.", "Navegadores"),
        new("Microsoft Edge", "Microsoft.Edge", "Navegador de Microsoft.", "Navegadores"),
        new("Firefox ESR", "Mozilla.Firefox.ESR", "Firefox con soporte largo.", "Navegadores"),
        new("LibreWolf", "LibreWolf.LibreWolf", "Firefox centrado en la privacidad.", "Navegadores"),
        new("Vivaldi", "Vivaldi.Vivaldi", "Navegador muy personalizable.", "Navegadores"),
        new("Tor Browser", "TorProject.TorBrowser", "Navegación anónima por la red Tor.", "Navegadores"),
        new("Zen Browser", "Zen-Team.Zen-Browser", "Basado en Firefox, con pestañas verticales.", "Navegadores"),
        new("Waterfox", "Waterfox.Waterfox", "Basado en Firefox, sin telemetría.", "Navegadores"),
        new("Ungoogled Chromium", "eloston.ungoogled-chromium", "Chromium sin servicios de Google.", "Navegadores"),

        new("Telegram", "Telegram.TelegramDesktop", "Mensajería rápida y multiplataforma.", "Comunicación"),
        new("Discord", "Discord.Discord", "Chat de voz y texto.", "Comunicación"),
        new("Zoom", "Zoom.Zoom", "Videollamadas y reuniones.", "Comunicación"),
        new("Signal", "OpenWhisperSystems.Signal", "Mensajería cifrada.", "Comunicación"),
        new("Slack", "SlackTechnologies.Slack", "Chat para equipos.", "Comunicación"),
        new("Microsoft Teams", "Microsoft.Teams", "Chat y reuniones de Microsoft.", "Comunicación"),
        new("TeamSpeak 3", "TeamSpeakSystems.TeamSpeakClient", "Chat de voz para juegos.", "Comunicación"),
        new("Thunderbird", "Mozilla.Thunderbird", "Correo, calendario y contactos.", "Comunicación"),
        new("Proton Mail", "Proton.ProtonMail", "Correo cifrado.", "Comunicación"),
        new("Element", "Element.Element", "Cliente de la red Matrix.", "Comunicación"),
        new("Vesktop", "Vencord.Vesktop", "Discord alternativo y ligero.", "Comunicación"),
        new("Viber", "Rakuten.Viber", "Mensajes y llamadas.", "Comunicación"),

        new("VLC", "VideoLAN.VLC", "Reproductor que abre casi todo.", "Multimedia"),
        new("Spotify", "Spotify.Spotify", "Música en streaming.", "Multimedia"),
        new("OBS Studio", "OBSProject.OBSStudio", "Grabación y transmisión.", "Multimedia"),
        new("GIMP", "GIMP.GIMP", "Editor de imágenes gratuito.", "Multimedia"),
        new("Audacity", "Audacity.Audacity", "Editor de audio.", "Multimedia"),
        new("Blender", "BlenderFoundation.Blender", "Modelado y animación 3D.", "Multimedia"),
        new("HandBrake", "HandBrake.HandBrake", "Convierte vídeo.", "Multimedia"),
        new("EarTrumpet", "File-New-Project.EarTrumpet", "Volumen por aplicación.", "Multimedia"),
        new("foobar2000", "PeterPawlowski.foobar2000", "Reproductor de música ligero.", "Multimedia"),
        new("AIMP", "AIMP.AIMP", "Reproductor de música.", "Multimedia"),
        new("ImageGlass", "DuongDieuPhap.ImageGlass", "Visor de imágenes.", "Multimedia"),
        new("IrfanView", "IrfanSkiljan.IrfanView", "Visor de imágenes clásico y rápido.", "Multimedia"),
        new("iTunes", "Apple.iTunes", "Música y copias del iPhone.", "Multimedia"),
        new("K-Lite Codec Pack", "CodecGuide.K-LiteCodecPack.Standard", "Códecs y reproductor clásico.", "Multimedia"),
        new("MPC-HC", "clsid2.mpc-hc", "Reproductor de vídeo ligero.", "Multimedia"),
        new("mpv", "shinchiro.mpv", "Reproductor de vídeo minimalista.", "Multimedia"),
        new("Paint.NET", "dotPDN.PaintDotNet", "Editor de imágenes sencillo.", "Multimedia"),
        new("Kodi", "XBMCFoundation.Kodi", "Centro multimedia para la tele.", "Multimedia"),
        new("Plex", "Plex.Plex", "Cliente de tu servidor Plex.", "Multimedia"),
        new("Jellyfin Server", "Jellyfin.Server", "Servidor multimedia libre.", "Multimedia"),

        new("Visual Studio Code", "Microsoft.VisualStudioCode", "Editor de código.", "Desarrollo"),
        new("Notepad++", "Notepad++.Notepad++", "Editor de texto avanzado.", "Desarrollo"),
        new("Git", "Git.Git", "Control de versiones.", "Desarrollo"),
        new("Python 3.12", "Python.Python.3.12", "Lenguaje de programación Python.", "Desarrollo"),
        new("Node.js (LTS)", "OpenJS.NodeJS.LTS", "Entorno de JavaScript, versión de soporte largo.", "Desarrollo"),
        new("PowerShell 7", "Microsoft.PowerShell", "La versión moderna de PowerShell.", "Desarrollo"),
        new("Docker Desktop", "Docker.DockerDesktop", "Contenedores.", "Desarrollo"),
        new("GitHub Desktop", "GitHub.GitHubDesktop", "Git con interfaz gráfica.", "Desarrollo"),
        new("GitHub CLI", "GitHub.cli", "GitHub desde la terminal.", "Desarrollo"),
        new("Claude Desktop", "Anthropic.Claude", "Asistente de IA de Anthropic.", "Desarrollo"),
        new("Claude Code", "Anthropic.ClaudeCode", "Agente de programación en la terminal.", "Desarrollo"),
        new("Cursor", "Anysphere.Cursor", "Editor de código con IA.", "Desarrollo"),
        new("Zed", "ZedIndustries.Zed", "Editor de código muy rápido.", "Desarrollo"),
        new("VSCodium", "VSCodium.VSCodium", "VS Code sin telemetría.", "Desarrollo"),
        new("Sublime Text", "SublimeHQ.SublimeText.4", "Editor de texto rápido.", "Desarrollo"),
        new("Neovim", "Neovim.Neovim", "Editor en la terminal.", "Desarrollo"),
        new("JetBrains Toolbox", "JetBrains.Toolbox", "Instala los IDE de JetBrains.", "Desarrollo"),
        new("Visual Studio 2022", "Microsoft.VisualStudio.2022.Community", "IDE de Microsoft, edición gratuita.", "Desarrollo"),
        new("Go", "GoLang.Go", "Lenguaje de programación Go.", "Desarrollo"),
        new("Rust", "Rustlang.Rust.MSVC", "Lenguaje de programación Rust.", "Desarrollo"),
        new("uv", "astral-sh.uv", "Gestor de Python y paquetes.", "Desarrollo"),
        new("pnpm", "pnpm.pnpm", "Gestor de paquetes de Node.js.", "Desarrollo"),
        new("Postman", "Postman.Postman", "Prueba APIs.", "Desarrollo"),
        new("Bruno", "Bruno.Bruno", "Prueba APIs, libre y local.", "Desarrollo"),
        new("Oh My Posh", "JanDeDobbeleer.OhMyPosh", "Temas para la terminal.", "Desarrollo"),
        new("Unity Hub", "Unity.UnityHub", "Motor de juegos Unity.", "Desarrollo"),
        new(".NET Desktop Runtime 8", "Microsoft.DotNet.DesktopRuntime.8", "Necesario para muchas apps.", "Desarrollo"),
        new("Visual C++ 2015-2022 (x64)", "Microsoft.VCRedist.2015+.x64", "Necesario para muchos juegos y apps.", "Desarrollo"),
        new("Visual C++ 2015-2022 (x86)", "Microsoft.VCRedist.2015+.x86", "Igual, para programas de 32 bits.", "Desarrollo"),

        new("Steam", "Valve.Steam", "Tienda y biblioteca de juegos.", "Juegos"),
        new("Epic Games Launcher", "EpicGames.EpicGamesLauncher", "Tienda de Epic Games.", "Juegos"),
        new("GOG Galaxy", "GOG.Galaxy", "Tienda de juegos sin DRM.", "Juegos"),
        new("EA App", "ElectronicArts.EADesktop", "Juegos de EA.", "Juegos"),
        new("Ubisoft Connect", "Ubisoft.Connect", "Juegos de Ubisoft.", "Juegos"),
        new("Battle.net", "Blizzard.BattleNet", "Juegos de Blizzard.", "Juegos"),
        new("Playnite", "Playnite.Playnite", "Une todas tus bibliotecas de juegos.", "Juegos"),
        new("Heroic Games Launcher", "HeroicGamesLauncher.HeroicGamesLauncher", "Lanzador libre para Epic y GOG.", "Juegos"),
        new("Prism Launcher", "PrismLauncher.PrismLauncher", "Lanzador de Minecraft con mods.", "Juegos"),
        new("Modrinth App", "Modrinth.ModrinthApp", "Mods de Minecraft.", "Juegos"),
        new("CurseForge", "Overwolf.CurseForge", "Mods de varios juegos.", "Juegos"),
        new("Roblox", "Roblox.Roblox", "Plataforma de juegos Roblox.", "Juegos"),
        new("GeForce NOW", "Nvidia.GeForceNow", "Juego en la nube de NVIDIA.", "Juegos"),
        new("Moonlight", "MoonlightGameStreamingProject.Moonlight", "Juega en remoto desde otro equipo.", "Juegos"),
        new("Sunshine", "LizardByte.Sunshine", "Servidor para Moonlight.", "Juegos"),
    };

    [ObservableProperty]
    private bool _hasWinget;

    [ObservableProperty]
    private string _searchText = "";

    partial void OnSearchTextChanged(string value) => Packages.Refresh();

    private bool Matches(Package p) => string.IsNullOrWhiteSpace(SearchText) ||
        $"{p.Name} {p.Description} {p.Category} {Lang.T(p.Description)} {Lang.T(p.Category)}".Contains(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase);

    public ProgramsViewModel(IDialogService dialog, ILogger<ProgramsViewModel> logger) : base(logger)
    {
        _dialog = dialog;
        _logger = logger;
        var view = new ListCollectionView(Catalog);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Package.Category)));
        view.Filter = o => Matches((Package)o);
        Packages = view;
    }

    public void Refresh() =>
        HasWinget = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Any(d => { try { return File.Exists(Path.Combine(d.Trim(), "winget.exe")); } catch { return false; } });

    [ObservableProperty]
    private IReadOnlyList<PackageUpdate> _updates = Array.Empty<PackageUpdate>();

    [ObservableProperty]
    private string _updatesText = "";

    [RelayCommand]
    private async Task CheckUpdatesAsync()
    {
        UpdatesText = "Buscando actualizaciones...";
        try
        {
            Updates = await Winget.UpdatesAsync();
            UpdatesText = Updates.Count == 0 ? "Todo está al día." : $"Actualizaciones disponibles: {Updates.Count}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "winget upgrade failed");
            UpdatesText = "";
            await _dialog.ShowErrorAsync("No se pudo buscar actualizaciones", ex.Message);
        }
    }

    [RelayCommand]
    private Task UpdateAsync(PackageUpdate? update) => update == null || !Winget.IsValidId(update.Id)
        ? Task.CompletedTask : RunInConsoleAsync($"upgrade -e --id {update.Id}", "No se pudo actualizar");

    [RelayCommand]
    private Task UpdateAllAsync() => RunInConsoleAsync("upgrade --all", "No se pudo actualizar");

    /// <summary>A console, so the progress and any question from the installer are visible.</summary>
    private async Task RunInConsoleAsync(string arguments, string failure)
    {
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c winget {arguments} --accept-package-agreements --accept-source-agreements & echo. & pause")
            { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "winget {Arguments} failed", arguments);
            await _dialog.ShowErrorAsync(failure, ex.Message);
        }
    }

    [RelayCommand]
    private async Task InstallAsync(Package? pkg)
    {
        if (pkg != null) await RunInConsoleAsync($"install -e --id {pkg.Id}", "No se pudo instalar");
    }
}
