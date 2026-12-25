namespace WindowsOptimizer.App.ViewModels;

using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Diagnostics;
using WindowsOptimizer.App.Services;
using WindowsOptimizer.Core.Infrastructure;
using WindowsOptimizer.Core.Models;

public enum ToolKind { AdminCommand, Launch }

/// <summary>One button: a command to run, a Windows panel to open or a winget package to install.</summary>
public sealed record ToolAction(string Title, string Description, string Target, ToolKind Kind, string Button, string? Warning = null);

public partial class ToolsViewModel : ViewModelBase
{
    private readonly TweakEngine _engine;
    private readonly IChangeLogManager _changeLog;
    private readonly IDialogService _dialog;
    private readonly ILogger<ToolsViewModel> _logger;

    // Picks the cleanup categories one by one (profile 64), so the Recycle Bin and Downloads are never included.
    private const string DiskCleanup =
        "(for %k in (\"Temporary Files\" \"Temporary Setup Files\" \"Update Cleanup\" \"Delivery Optimization Files\" \"Thumbnail Cache\" \"D3D Shader Cache\" \"Internet Cache Files\" \"Windows Error Reporting Files\" \"Device Driver Packages\") do " +
        "@reg query \"" + VolumeCaches + "\\%~k\" >nul 2>&1 && reg add \"" + VolumeCaches + "\\%~k\" /v StateFlags0064 /t REG_DWORD /d 2 /f >nul) & " +
        "cleanmgr /sagerun:64 & DISM /Online /Cleanup-Image /StartComponentCleanup";
    private const string VolumeCaches = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches";

    // Windows rebuilds both folders. The previous copy is kept as .old until the next reset.
    private const string UpdateReset =
        "net stop wuauserv & net stop bits & net stop cryptsvc & " +
        "rd /s /q %windir%\\SoftwareDistribution.old 2>nul & ren %windir%\\SoftwareDistribution SoftwareDistribution.old & " +
        "rd /s /q %windir%\\System32\\catroot2.old 2>nul & ren %windir%\\System32\\catroot2 catroot2.old & " +
        "net start cryptsvc & net start bits & net start wuauserv";

    // Windows hides the checkbox while "passwordless sign-in" is on, hence the registry value.
    private const string AutoLogon =
        @"reg add ""HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device"" /v DevicePasswordLessBuildVersion /t REG_DWORD /d 0 /f & start netplwiz";

    public IReadOnlyList<TweakRow> Tweaks { get; } = new[] { "fileext", "hidden", "bing", "gamedvr", "tips", "stickykeys", "faststart" }
        .Select(id => new TweakRow(SystemTweaks.Get(id), null)).ToList();

    public IReadOnlyList<ToolAction> Repairs { get; } = new[]
    {
        new ToolAction("Reparar archivos del sistema (SFC)", "Busca y repara archivos de Windows dañados.", "sfc /scannow", ToolKind.AdminCommand, "Ejecutar", "Puede tardar varios minutos."),
        new ToolAction("Reparar la imagen de Windows (DISM)", "Repara el almacén de componentes. Ejecútalo antes de SFC si este falla.", "DISM /Online /Cleanup-Image /RestoreHealth", ToolKind.AdminCommand, "Ejecutar", "Puede tardar bastante y necesita Internet."),
        new ToolAction("Vaciar la caché DNS", "Soluciona sitios que no cargan por direcciones antiguas.", "ipconfig /flushdns", ToolKind.AdminCommand, "Ejecutar"),
        new ToolAction("Restablecer la red", "Reinicia Winsock y TCP/IP. Arregla problemas de conexión.", "netsh winsock reset & netsh int ip reset", ToolKind.AdminCommand, "Ejecutar", "Hay que reiniciar el equipo después y se pierde la configuración IP manual."),
        new ToolAction("Limpieza de disco", "Borra restos de actualizaciones, cachés e informes de error con las herramientas de Windows.", DiskCleanup, ToolKind.AdminCommand, "Limpiar", "Puede tardar varios minutos. No toca la Papelera ni Descargas."),
        new ToolAction("Restablecer Windows Update", "Arregla actualizaciones que fallan una y otra vez.", UpdateReset, ToolKind.AdminCommand, "Ejecutar", "Se borra el historial de actualizaciones que muestra Windows; las instaladas se quedan."),
        new ToolAction("Iniciar sesión sin contraseña (AutoLogon)", "Abre el panel de Windows donde se desmarca «Los usuarios deben escribir su nombre y contraseña».", AutoLogon, ToolKind.AdminCommand, "Abrir", "Cualquiera que encienda el equipo entrará en tu cuenta."),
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

    public ToolsViewModel(TweakEngine engine, IChangeLogManager changeLog, IDialogService dialog, ILogger<ToolsViewModel> logger) : base(logger)
    {
        _engine = engine;
        _changeLog = changeLog;
        _dialog = dialog;
        _logger = logger;
    }

    /// <summary>Reads the real state of every switch.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var states = await _engine.ReadAsync(Tweaks.Select(r => r.Tweak));
            foreach (var row in Tweaks) row.Show(states[row.Tweak.Id] == TweakState.On);
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Cannot read tweaks"); }
    }

    [RelayCommand]
    private async Task ToggleTweakAsync(TweakRow? row)
    {
        if (row == null) return;
        var want = !row.IsOn; // the switch already flipped visually; IsOn still holds the old value
        var (ok, message) = await _engine.SetAsync(row.Tweak, want);
        row.Show(ok ? want : row.IsOn);
        await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, row.Title, "Tweak", want ? "Activado" : "Revertido", ok, message);
        if (!ok) await _dialog.ShowErrorAsync("No se pudo aplicar", message);
    }

    [RelayCommand]
    private async Task RestartPcAsync()
    {
        await WaitForOperationsAsync();
        var ok = await _dialog.ShowConfirmationAsync("Reiniciar el equipo",
            "Windows se reiniciará en unos segundos para aplicar los cambios.\n\nGuarda tu trabajo y cierra tus programas antes de continuar.", "Reiniciar ahora", "Cancelar");
        if (!ok) return;
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Restart failed");
            await _dialog.ShowErrorAsync("No se pudo reiniciar", ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportDriversAsync()
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Elige dónde guardar la copia de los drivers") };
        if (picker.ShowDialog() != true) return;
        var folder = System.IO.Path.Combine(picker.FolderName, "Drivers-LagOS");

        SetBusy(true, "Copiando los drivers. Puede tardar varios minutos...");
        try
        {
            await Drivers.ExportAsync(folder);
            await _dialog.ShowInfoAsync("Copia terminada", $"Drivers guardados en: {folder}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Driver export failed");
            await _dialog.ShowErrorAsync("No se pudieron copiar los drivers", ex.Message);
        }
        finally { SetBusy(false); }
    }

    [RelayCommand]
    private async Task CleanDriversAsync()
    {
        SetBusy(true, "Buscando drivers antiguos...");
        try
        {
            var old = Drivers.Old(await Drivers.ReadAsync());
            if (old.Count == 0)
            {
                await _dialog.ShowInfoAsync("Nada que quitar", "No hay versiones antiguas de drivers.");
                return;
            }
            var names = string.Join("\n", old.Select(d => $"• {d.Provider} {d.Class} {d.Version} ({d.Date})"));
            if (!await _dialog.ShowConfirmationAsync("Quitar drivers antiguos",
                    $"Se quitarán estas versiones antiguas. Haz antes una copia con «Copiar mis drivers».\n\n{names}", "Quitar", "Cancelar")) return;

            var done = await Drivers.DeleteAsync(old);
            await ChangeSafety.LogAsync(_changeLog, ChangeType.SystemTweakChanged, "Drivers antiguos", "Drivers", $"Quitados: {done} de {old.Count}", done == old.Count, "Windows conservó los que están en uso");
            await _dialog.ShowInfoAsync("Listo", $"Quitados: {done} de {old.Count}. Windows conserva los que están en uso.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Driver clean-up failed");
            await _dialog.ShowErrorAsync("No se pudieron revisar los drivers", ex.Message);
        }
        finally { SetBusy(false); }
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
