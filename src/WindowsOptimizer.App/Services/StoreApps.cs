namespace WindowsOptimizer.App.Services;

/// <summary>StoreId is null when the app has no known page; the Store is then searched by name.</summary>
public sealed record StoreApp(string PackageId, string? StoreId, string Name, string Description, bool Recommended = false, string? Warning = null)
{
    public string StoreUri => StoreId != null
        ? $"ms-windows-store://pdp/?ProductId={StoreId}"
        : $"ms-windows-store://search/?query={Uri.EscapeDataString(Name)}";
}

public static class StoreApps
{
    private const string XboxWarning = "Muchos juegos de Xbox y Game Pass la necesitan para iniciar sesión.";

    public static IReadOnlyList<StoreApp> All { get; } = new StoreApp[]
    {
        // Recommended: apps almost nobody opens. Everyday tools are never preselected.
        new("Microsoft.Copilot", "9NHT9RB2F4HD", "Copilot", "El asistente de IA de Microsoft.", true),
        new("Microsoft.BingSearch", "9NZBF4GT040C", "Búsqueda de Bing", "Resultados web dentro de Windows.", true),
        new("Microsoft.BingNews", "9WZDNCRFHVFW", "Noticias", "Titulares de Microsoft.", true),
        new("Microsoft.StartExperiencesApp", "9PC1H9VN18CM", "Contenido de Widgets", "Alimenta el panel de Widgets.", true),
        new("MicrosoftWindows.Client.WebExperience", "9MSSGKG348SP", "Paquete de experiencia web", "El panel de Widgets de Windows 11."),
        new("Microsoft.WidgetsPlatformRuntime", "9N3RK8ZV2ZR8", "Motor de Widgets", "Permite que otras apps añadan Widgets."),
        new("Microsoft.WindowsFeedbackHub", "9NBLGGH4R32N", "Centro de opiniones", "Envía comentarios a Microsoft.", true),
        new("Microsoft.GetHelp", "9PKDZBMV1H3T", "Obtener ayuda", "Soporte de Microsoft.", true),
        new("Microsoft.Getstarted", null, "Sugerencias de Windows", "Consejos para empezar con Windows.", true),
        new("Microsoft.MicrosoftOfficeHub", "9WZDNCRD29V9", "Microsoft 365", "Portal de Office. No quita Word ni Excel.", true),
        new("Microsoft.MicrosoftSolitaireCollection", null, "Solitaire Collection", "Juegos de cartas con anuncios.", true),
        new("Microsoft.Windows.DevHome", "9N8MHTPHNGVV", "Dev Home", "Panel para desarrolladores, ya abandonado.", true),
        new("Microsoft.549981C3F5F10", null, "Cortana", "El asistente antiguo, ya sin servicio.", true),
        new("Microsoft.MixedReality.Portal", null, "Portal de realidad mixta", "Para visores de Windows, ya abandonado.", true),
        new("Microsoft.Microsoft3DViewer", null, "Visor 3D", "Abre modelos 3D.", true),
        new("Microsoft.Wallet", null, "Microsoft Pay", "Cartera de Microsoft, ya sin servicio.", true),
        new("Microsoft.People", null, "Contactos", "La agenda antigua de Windows 10.", true),
        new("Microsoft.SkypeApp", null, "Skype", "Skype, ya cerrado por Microsoft.", true),
        new("Clipchamp.Clipchamp", "9P1J8S7CCWWT", "Clipchamp", "Editor de vídeo."),
        new("Microsoft.OutlookForWindows", "9NRX63209R7B", "Outlook (nuevo)", "Correo y calendario."),
        new("microsoft.windowscommunicationsapps", null, "Correo y Calendario", "El correo antiguo de Windows 10."),
        new("MSTeams", "XP8BT8DW290MPQ", "Microsoft Teams", "Chat y reuniones."),
        new("Microsoft.Office.OneNote", null, "OneNote para Windows 10", "La versión antigua de OneNote."),
        new("Microsoft.Todos", "9NBLGGH5R558", "Microsoft To Do", "Listas de tareas."),
        new("Microsoft.PowerAutomateDesktop", "9NFTCH6J7FHV", "Power Automate", "Automatiza tareas."),
        new("MicrosoftCorporationII.QuickAssist", "9P7BP5VNWKX5", "Asistencia rápida", "Ayuda remota."),
        new("Microsoft.YourPhone", "9NMPJ99VJBWV", "Enlace Móvil", "Mensajes y llamadas del teléfono."),
        new("MicrosoftWindows.CrossDevice", "9NTXGKQ8P7N0", "Dispositivos móviles", "Conexión de fondo con el teléfono."),
        new("Microsoft.BingWeather", "9WZDNCRFJ3Q2", "El Tiempo", "Pronóstico del tiempo."),
        new("Microsoft.WindowsMaps", null, "Mapas", "Mapas de Windows."),
        new("Microsoft.MicrosoftStickyNotes", "9NBLGGH4QGHW", "Notas rápidas", "Notas en el escritorio.", Warning: "Sincroniza antes tus notas: las que no estén en tu cuenta se pierden."),
        new("Microsoft.WindowsSoundRecorder", "9WZDNCRFHWKN", "Grabadora de sonido", "Graba audio.", Warning: "Copia antes tus grabaciones."),
        new("Microsoft.WindowsAlarms", "9WZDNCRFJ3PR", "Reloj", "Alarmas y temporizador."),
        new("Microsoft.Paint", "9PCFS5B6T72H", "Paint", "Dibujo sencillo (Windows 11)."),
        new("Microsoft.MSPaint", null, "Paint 3D", "Dibujo en 3D, ya abandonado."),
        new("Microsoft.WindowsNotepad", "9MSMLRH6LZF3", "Bloc de notas", "Editor de texto (Windows 11)."),
        new("Microsoft.ScreenSketch", "9MZ95KL8MR0L", "Recortes", "Capturas de pantalla (Win+Shift+S)."),
        new("Microsoft.WindowsCalculator", "9WZDNCRFHVN5", "Calculadora", "La calculadora de Windows."),
        new("Microsoft.WindowsCamera", "9WZDNCRFJBBG", "Cámara", "Fotos y vídeo con la webcam."),
        new("Microsoft.Windows.Photos", "9WZDNCRFJBH4", "Fotos", "Visor de imágenes."),
        new("Microsoft.ZuneMusic", "9WZDNCRFJ3PT", "Reproductor multimedia", "Música y vídeo."),
        new("Microsoft.ZuneVideo", "9WZDNCRFJ3P2", "Películas y TV", "Reproductor de vídeo."),
        new("Microsoft.GamingApp", "9MV0B5HZVK9Z", "Xbox", "Biblioteca y Game Pass.", Warning: XboxWarning),
        new("Microsoft.XboxApp", null, "Compañero de la consola Xbox", "La app antigua de Xbox."),
        new("Microsoft.XboxGamingOverlay", "9NZKPSTSNW4P", "Xbox Game Bar", "Panel de juego (Win+G).", Warning: "Algunos juegos mostrarán un aviso «ms-gamingoverlay» al abrirse."),
        new("Microsoft.XboxIdentityProvider", "9WZDNCRD1HKW", "Identidad de Xbox", "Inicio de sesión de Xbox.", Warning: XboxWarning),
        new("Microsoft.Xbox.TCUI", null, "Interfaz de Xbox Live", "Ventanas de amigos e invitaciones.", Warning: XboxWarning),
        new("Microsoft.XboxSpeechToTextOverlay", null, "Subtítulos de chat de Xbox", "Convierte la voz del chat en texto."),
    };

    public static async Task<IReadOnlySet<string>> GetInstalledAsync()
    {
        var (ok, output) = await PowerShellRunner.RunAsync(new[] { "Get-AppxPackage | ForEach-Object { $_.Name }" });
        if (!ok) throw new InvalidOperationException(output); // an empty list would look like "nothing installed"
        return output.Split('\n').Select(l => l.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Removes the apps for this user and stops Windows from giving them to new users. Returns the ones that are still there.</summary>
    public static async Task<IReadOnlyList<StoreApp>> RemoveAsync(IReadOnlyList<StoreApp> apps)
    {
        await PowerShellRunner.RunAsync(RemovalScript(apps), 900);
        var left = await GetInstalledAsync();
        return apps.Where(a => left.Contains(a.PackageId)).ToList();
    }

    public static string[] RemovalScript(IEnumerable<StoreApp> apps) => new[]
    {
        $"$names = {string.Join(",", apps.Select(a => $"'{a.PackageId}'"))}",
        "foreach ($n in $names) { try { if ($n -match 'WebExperience|WidgetsPlatform') { Stop-Process -Name *Widget* -Force -ErrorAction SilentlyContinue }; Get-AppxPackage -Name $n | Remove-AppxPackage -ErrorAction Stop } catch { } }; $null = 0",
        "Get-AppxProvisionedPackage -Online | Where-Object { $names -contains $_.DisplayName } | Remove-AppxProvisionedPackage -Online | Out-Null",
    };
}
