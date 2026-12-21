namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using WindowsOptimizer.App.Services;

public enum ToolKind { AdminCommand, Launch, Winget }

/// <summary>One button: a command to run, a Windows panel to open or a winget package to install.</summary>
public sealed record ToolAction(string Title, string Description, string Target, ToolKind Kind, string Button, string? Warning = null);

/// <summary>A registry toggle that can be switched on and back off. Missing value counts as "off".</summary>
public sealed class TweakItem : ObservableObject
{
    public TweakItem(string title, string description, bool machine, string path, string name, object on, object off, string? note = null)
    {
        Title = title; Description = description; Machine = machine; Path = path; Name = name; On = on; Off = off; Note = note;
    }

    public string Title { get; }
    public string Description { get; }
    public bool Machine { get; }
    public string Path { get; }
    public string Name { get; }
    public object On { get; }
    public object Off { get; }
    public string? Note { get; }
    public bool IsOn { get; private set; }

    private RegistryKey Hive => Machine ? Registry.LocalMachine : Registry.CurrentUser;

    public void Refresh() => Show(Hive.OpenSubKey(Path)?.GetValue(Name)?.ToString() == On.ToString());

    /// <summary>Updates the switch even when the value did not change, so a failed click snaps back.</summary>
    public void Show(bool on) { IsOn = on; OnPropertyChanged(nameof(IsOn)); }

    public void Write(bool on)
    {
        var value = on ? On : Off;
        using var key = Hive.CreateSubKey(Path, true);
        key.SetValue(Name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
    }
}

public partial class ToolsViewModel : ViewModelBase
{
    private readonly IDialogService _dialog;
    private readonly ILogger<ToolsViewModel> _logger;

    private const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    public IReadOnlyList<TweakItem> Tweaks { get; } = new[]
    {
        new TweakItem("Mostrar extensiones de archivo", "Muestra .txt, .exe, .jpg… al final de los nombres.", false, Adv, "HideFileExt", 0, 1, "Reinicia el Explorador para verlo."),
        new TweakItem("Mostrar archivos ocultos", "Muestra las carpetas y archivos ocultos en el Explorador.", false, Adv, "Hidden", 1, 2, "Reinicia el Explorador para verlo."),
        new TweakItem("Quitar la búsqueda web de Bing en Inicio", "El menú Inicio busca solo en tu equipo.", false, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, 1),
        new TweakItem("Desactivar la grabación de Game DVR", "Evita la captura en segundo plano de Xbox Game Bar, que consume rendimiento en juegos.", false, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1),
        new TweakItem("Quitar sugerencias en Inicio", "Oculta apps sugeridas y anuncios del menú Inicio.", false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", 0, 1),
        new TweakItem("Quitar el aviso de teclas especiales", "No muestra el cuadro al pulsar Shift cinco veces.", false, @"Control Panel\Accessibility\StickyKeys", "Flags", "506", "510"),
        new TweakItem("Desactivar el inicio rápido", "Apaga de verdad el equipo en vez de hibernarlo; evita errores tras actualizar o con doble arranque.", true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1, "Requiere administrador."),
    };

    public IReadOnlyList<ToolAction> Repairs { get; } = new[]
    {
        new ToolAction("Reparar archivos del sistema (SFC)", "Busca y repara archivos de Windows dañados.", "sfc /scannow", ToolKind.AdminCommand, "Ejecutar", "Puede tardar varios minutos."),
        new ToolAction("Reparar la imagen de Windows (DISM)", "Repara el almacén de componentes. Ejecútalo antes de SFC si este falla.", "DISM /Online /Cleanup-Image /RestoreHealth", ToolKind.AdminCommand, "Ejecutar", "Puede tardar bastante y necesita Internet."),
        new ToolAction("Vaciar la caché DNS", "Soluciona sitios que no cargan por direcciones antiguas.", "ipconfig /flushdns", ToolKind.AdminCommand, "Ejecutar"),
        new ToolAction("Restablecer la red", "Reinicia Winsock y TCP/IP. Arregla problemas de conexión.", "netsh winsock reset & netsh int ip reset", ToolKind.AdminCommand, "Ejecutar", "Hay que reiniciar el equipo después y se pierde la configuración IP manual."),
        new ToolAction("Reiniciar el Explorador de Windows", "Aplica cambios del Explorador y arregla una barra de tareas congelada.", "taskkill /f /im explorer.exe & start explorer.exe", ToolKind.AdminCommand, "Reiniciar", "Se cerrarán las ventanas del Explorador."),
    };

    public IReadOnlyList<ToolAction> Panels { get; } = new[]
    {
        new ToolAction("Panel de control", "El panel de control clásico.", "control.exe", ToolKind.Launch, "Abrir"),
        new ToolAction("Conexiones de red", "Adaptadores de red clásicos.", "ncpa.cpl", ToolKind.Launch, "Abrir"),
        new ToolAction("Opciones de energía", "Planes de energía, incluido el de máximo rendimiento.", "powercfg.cpl", ToolKind.Launch, "Abrir"),
        new ToolAction("Sonido", "Dispositivos de reproducción y grabación.", "mmsys.cpl", ToolKind.Launch, "Abrir"),
        new ToolAction("Propiedades del sistema", "Variables de entorno, rendimiento, nombre del equipo.", "sysdm.cpl", ToolKind.Launch, "Abrir"),
        new ToolAction("Programas y características", "Lista clásica para desinstalar programas.", "appwiz.cpl", ToolKind.Launch, "Abrir"),
        new ToolAction("Administrador de dispositivos", "Drivers y hardware.", "devmgmt.msc", ToolKind.Launch, "Abrir"),
        new ToolAction("Administrador de tareas", "Procesos, inicio y rendimiento.", "taskmgr.exe", ToolKind.Launch, "Abrir"),
    };

    public IReadOnlyList<ToolAction> Installs { get; } = new[]
    {
        Pkg("Brave", "Brave.Brave", "Navegador rápido con bloqueo de anuncios."),
        Pkg("Firefox", "Mozilla.Firefox", "Navegador de Mozilla."),
        Pkg("7-Zip", "7zip.7zip", "Compresor de archivos."),
        Pkg("VLC", "VideoLAN.VLC", "Reproductor que abre casi todo."),
        Pkg("Notepad++", "Notepad++.Notepad++", "Editor de texto avanzado."),
        Pkg("Visual Studio Code", "Microsoft.VisualStudioCode", "Editor de código."),
        Pkg("Git", "Git.Git", "Control de versiones."),
        Pkg("Discord", "Discord.Discord", "Chat de voz y texto."),
        Pkg("Steam", "Valve.Steam", "Tienda y biblioteca de juegos."),
        Pkg("OBS Studio", "OBSProject.OBSStudio", "Grabación y transmisión."),
        Pkg("Everything", "voidtools.Everything", "Búsqueda instantánea de archivos."),
    };

    private static ToolAction Pkg(string name, string id, string desc) => new(name, desc, id, ToolKind.Winget, "Instalar");

    [ObservableProperty]
    private bool _hasWinget;

    public ToolsViewModel(IDialogService dialog, ILogger<ToolsViewModel> logger) : base(logger)
    {
        _dialog = dialog;
        _logger = logger;
    }

    /// <summary>Reads the real state of every switch and whether winget exists.</summary>
    public void Refresh()
    {
        foreach (var t in Tweaks)
        {
            try { t.Refresh(); } catch (Exception ex) { _logger.LogWarning(ex, "Cannot read {Tweak}", t.Title); }
        }
        HasWinget = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Any(d => { try { return File.Exists(Path.Combine(d.Trim(), "winget.exe")); } catch { return false; } });
    }

    [RelayCommand]
    private async Task ToggleTweakAsync(TweakItem? tweak)
    {
        if (tweak == null) return;
        var want = !tweak.IsOn; // the switch already flipped visually; IsOn still holds the old value
        try
        {
            tweak.Write(want);
            tweak.Show(want);
        }
        catch (Exception ex)
        {
            tweak.Show(tweak.IsOn);
            _logger.LogError(ex, "Tweak failed: {Tweak}", tweak.Title);
            await _dialog.ShowErrorAsync("No se pudo aplicar",
                tweak.Machine ? $"Este ajuste necesita ejecutar LagOS como administrador.\n\n{ex.Message}" : ex.Message);
        }
    }

    [RelayCommand]
    private async Task RunActionAsync(ToolAction? action)
    {
        if (action == null) return;
        try
        {
            switch (action.Kind)
            {
                case ToolKind.Launch:
                    Process.Start(new ProcessStartInfo(action.Target) { UseShellExecute = true });
                    break;

                case ToolKind.AdminCommand:
                    var ok = await _dialog.ShowConfirmationAsync(action.Title,
                        $"{action.Description}\n\nSe abrirá una ventana de consola con permisos de administrador." +
                        (action.Warning == null ? "" : $"\n\n{action.Warning}"), "Ejecutar", "Cancelar");
                    if (!ok) return;
                    Process.Start(new ProcessStartInfo("cmd.exe", $"/c {action.Target} & echo. & echo Listo. & pause")
                    { UseShellExecute = true, Verb = "runas" });
                    break;

                case ToolKind.Winget:
                    Process.Start(new ProcessStartInfo("cmd.exe",
                        $"/c winget install -e --id {action.Target} --accept-package-agreements --accept-source-agreements & echo. & pause")
                    { UseShellExecute = true });
                    break;
            }
        }
        catch (Win32Exception) { /* the user cancelled the UAC prompt */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tool failed: {Tool}", action.Title);
            await _dialog.ShowErrorAsync("No se pudo ejecutar", ex.Message);
        }
    }
}
