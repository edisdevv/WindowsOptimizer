namespace WindowsOptimizer.App.Services;

using System.Globalization;

/// <summary>Every switch. "Ajustes avanzados" shows All; the profiles, the guided mode and "Herramientas" pick from here by Id.</summary>
public static class SystemTweaks
{
    public const string AI = "IA y Widgets";
    public const string Debloat = "Debloat";
    public const string Explorer = "Explorador";
    public const string System = "Sistema y energía";
    public const string Taskbar = "Barra de tareas e Inicio";
    public const string Look = "Apariencia";
    public const string Performance = "Rendimiento y juegos";
    public const string Drivers = "Drivers";
    public const string Telemetry = "Telemetría";
    public const string Network = "Red";
    public const string Dns = "Red: servidor DNS";
    public const string Features = "Características de Windows";
    public const string Extras = "Extras";

    /// <summary>DNS servers that filter nothing: the only ones "the fastest DNS" may choose.</summary>
    public static readonly IReadOnlyDictionary<string, string> NeutralDns = new Dictionary<string, string>
    {
        ["dns-cloudflare"] = "1.1.1.1", ["dns-google"] = "8.8.8.8", ["dns-quad9"] = "9.9.9.9", ["dns-opendns"] = "208.67.222.222",
    };

    /// <summary>Fills $features with name -> state. Check expressions that use it run in their own process.</summary>
    public const string FeaturesPrelude =
        "$features = @{}; try { Get-WindowsOptionalFeature -Online -ErrorAction Stop | ForEach-Object { $features[$_.FeatureName] = \"$($_.State)\" } } catch { $features = $null }" + Ok;

    /// <summary>Every scheduled task, read once: asking for them one by one takes about half a second each.</summary>
    public const string TasksPrelude = "$tasks = @(Get-ScheduledTask -ErrorAction SilentlyContinue)" + Ok;

    /// <summary>Adapters that really are connected to a network.</summary>
    private const string ActiveAdapters = "Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway -and $_.NetAdapter.Status -eq 'Up' }";

    public const string NetworkPrelude =
        "$dns = @(try { " + ActiveAdapters + " | ForEach-Object { (Get-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -AddressFamily IPv4).ServerAddresses -join ',' } } catch { })" + Ok;

    private const string Cur = @"HKCU\Software\Microsoft\Windows\CurrentVersion";
    private const string CurAdv = Cur + @"\Explorer\Advanced";
    private const string Mm = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    private const string Policies = @"HKLM\SOFTWARE\Policies\Microsoft";
    private const string Edge = Policies + @"\Edge";
    private const string Brave = @"HKLM\SOFTWARE\Policies\BraveSoftware\Brave";
    private const string Control = @"HKLM\SYSTEM\CurrentControlSet\Control";
    private const string Drv = @"HKLM\SYSTEM\CurrentControlSet\Services";
    private const string UpdateUx = @"HKLM\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string PowerSchemes = "HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power\\User\\PowerSchemes";

    private const string Reboot = "Hay que reiniciar el equipo.";
    private const string RestartExplorer = "Reinicia el Explorador (Herramientas) para verlo.";
    private const int Win11 = 22000, Win11_23H2 = 22631, Win11_24H2 = 26100;

    // A silenced lookup that finds nothing leaves "$?" false, which PowerShellRunner reads as a failure; an assignment resets it.
    private const string Ok = "; $null = 0";

    private static RegValue[] Dwords(string key, params (string Name, int On)[] values) =>
        values.Select(v => new RegValue(key, v.Name, v.On)).ToArray();

    private static SystemTweak Driver(string name, string title, string description, int start, string? warning = null) =>
        new($"drv-{name.ToLowerInvariant()}", Drivers, title, description)
        {
            Registry = new[] { new RegValue($@"{Drv}\{name}", "Start", 4, start) },
            RequiresKey = $@"{Drv}\{name}",
            Note = Reboot,
            Warning = warning,
        };

    // The DNS each adapter had by hand ('' = automatic), so turning the switch off can put it back.
    private const string DnsBefore = "HKCU:\\Software\\LagOS\\Dns";
    private const string Interfaces = "HKLM:\\SYSTEM\\CurrentControlSet\\Services\\$f\\Parameters\\Interfaces\\$g";

    private static SystemTweak DnsServer(string id, string name, string description, string v4, string v6, string doh)
    {
        var all = string.Join(",", $"{v4},{v6}".Split(',').Select(a => $"'{a}'"));
        return new($"dns-{id}", Dns, name, description)
        {
            Slot = "dns",
            Note = $"{v4.Replace(",", " · ")}. Al apagarlo vuelve el DNS que tenías. En Windows 11 las consultas van cifradas (DoH) si la red lo permite.",
            Apply = new[]
            {
                $"$a = @({ActiveAdapters}); if ($a.Count -eq 0) {{ throw 'No hay ninguna conexión de red activa.' }}",
                // Windows 11 only: encrypts the queries to these addresses, and goes back to plain DNS if the network blocks it.
                $"if (Get-Command Add-DnsClientDohServerAddress -ErrorAction SilentlyContinue) {{ foreach ($ip in {all}) {{ $d = @{{ ServerAddress = $ip; DohTemplate = '{doh}'; AllowFallbackToUdp = $true; AutoUpgrade = $true }}; try {{ Add-DnsClientDohServerAddress @d -ErrorAction Stop }} catch {{ try {{ Set-DnsClientDohServerAddress @d -ErrorAction Stop }} catch {{ }} }} }} }}" + Ok,
                $"$k = '{DnsBefore}'; if (-not (Test-Path $k)) {{ New-Item $k -Force | Out-Null }}; $old = Get-ItemProperty $k",
                $"foreach ($g in $a.NetAdapter.InterfaceGuid) {{ foreach ($f in 'Tcpip','Tcpip6') {{ if ($null -eq $old.\"$f$g\") {{ Set-ItemProperty $k \"$f$g\" ([string](Get-ItemProperty \"{Interfaces}\" -ErrorAction SilentlyContinue).NameServer) }} }} }}" + Ok,
                $"$a | ForEach-Object {{ Set-DnsClientServerAddress -InterfaceIndex $_.InterfaceIndex -ServerAddresses {all} }}",
                "Clear-DnsClientCache",
            },
            Undo = new[]
            {
                $"$k = '{DnsBefore}'; $old = Get-ItemProperty $k -ErrorAction SilentlyContinue; $a = @({ActiveAdapters})",
                "foreach ($i in $a) { $g = $i.NetAdapter.InterfaceGuid; $ips = -split \"$($old.\"Tcpip$g\") $($old.\"Tcpip6$g\")\".Replace(',', ' '); Set-DnsClientServerAddress -InterfaceIndex $i.InterfaceIndex -ResetServerAddresses; if ($ips) { Set-DnsClientServerAddress -InterfaceIndex $i.InterfaceIndex -ServerAddresses $ips } }",
                // Adapters without connection now (Wi-Fi while on cable): Windows reads this value the next time they connect.
                $"foreach ($n in @($old.PSObject.Properties.Name) -like 'Tcpip*') {{ $f, $g = $n -split '(?={{)'; if ($a.NetAdapter.InterfaceGuid -notcontains $g -and (Test-Path \"{Interfaces}\")) {{ Set-ItemProperty \"{Interfaces}\" NameServer $old.$n }} }}",
                "if (Test-Path $k) { Remove-Item $k }",
                $"if (Get-Command Set-DnsClientDohServerAddress -ErrorAction SilentlyContinue) {{ foreach ($ip in {all}) {{ try {{ Set-DnsClientDohServerAddress -ServerAddress $ip -AutoUpgrade $false -ErrorAction Stop }} catch {{ }} }} }}" + Ok,
                "Clear-DnsClientCache",
            },
            Check = $"$dns.Count -gt 0 -and @($dns | Where-Object {{ $_ -ne '{v4}' }}).Count -eq 0",
        };
    }

    /// <summary>The first feature decides the state; all are enabled, only <paramref name="disable"/> (default: all) are disabled.</summary>
    private static SystemTweak Feature(string id, string title, string description, string[] names, string[]? disable = null, string? note = null) =>
        new($"feat-{id}", Features, title, description)
        {
            Note = note ?? "Puede tardar varios minutos y pedir reiniciar.",
            Apply = names.Select(n => $"Enable-WindowsOptionalFeature -Online -FeatureName '{n}' -All -NoRestart -WarningAction SilentlyContinue | Out-Null").ToArray(),
            Undo = (disable ?? names).Select(n => $"Disable-WindowsOptionalFeature -Online -FeatureName '{n}' -NoRestart -WarningAction SilentlyContinue | Out-Null").ToArray(),
            Check = $"if (-not $features.ContainsKey('{names[0]}')) {{ 'NA' }} else {{ $features['{names[0]}'] -like 'Enable*' }}",
        };

    private static SystemTweak TelemetryTask(string id, string title, string description, string path, string name)
    {
        var find = $"Get-ScheduledTask -TaskPath '{path}' -TaskName '{name}' -ErrorAction SilentlyContinue";
        return new($"task-{id}", Telemetry, title, description)
        {
            Apply = new[] { $"{find} | Disable-ScheduledTask | Out-Null" + Ok },
            Undo = new[] { $"{find} | Enable-ScheduledTask | Out-Null" + Ok },
            Check = $"$x = @($tasks | Where-Object {{ $_.TaskPath -eq '{path}' -and $_.TaskName -like '{name}' }}); if ($x.Count -eq 0) {{ 'NA' }} else {{ @($x | Where-Object {{ $_.State -ne 'Disabled' }}).Count -eq 0 }}",
        };
    }

    // Nobody may add files to the folder, so an installer cannot put itself back. Reading and permissions stay as they were.
    private static string LockFolder(string path) =>
        $"$p = \"{path}\"; if (-not (Test-Path $p)) {{ New-Item -ItemType Directory $p | Out-Null }}; icacls $p /deny '*S-1-1-0:(WD,AD)' | Out-Null; if ($LASTEXITCODE -ne 0) {{ throw 'No se pudo bloquear la carpeta.' }}";
    private static string UnlockFolder(string path) =>
        $"$p = \"{path}\"; if (Test-Path $p) {{ icacls $p /remove:d '*S-1-1-0' | Out-Null; if ($LASTEXITCODE -ne 0) {{ throw 'No se pudo desbloquear la carpeta.' }}; if (-not (Get-ChildItem $p -Force)) {{ Remove-Item $p }} }}" + Ok;
    private static string HasDeny(string path) => $"(Get-Acl \"{path}\").Access.AccessControlType -contains 'Deny'";

    private const string RazerFolder = "$env:SystemRoot\\Installer\\Razer";
    private const string LogiFolder = "$env:ProgramFiles\\LogiDownloadAssistant";
    private const string StoreDb = "$env:LOCALAPPDATA\\Packages\\Microsoft.WindowsStore_8wekyb3d8bbwe\\LocalState\\store.db";

    // Latin-1 maps every byte to itself, so whatever encoding the file has survives the rewrite.
    // A byte order mark wins over it, and $e then keeps that encoding so the write puts the mark back.
    private const string ReadText = "$e = [Text.Encoding]::GetEncoding(28591); $t = ''; if (Test-Path $f) { $r = New-Object IO.StreamReader($f, $e, $true); try { $t = $r.ReadToEnd(); $e = $r.CurrentEncoding } finally { $r.Close() } }";
    private const string HostsFile = "$f = \"$env:SystemRoot\\System32\\drivers\\etc\\hosts\"; " + ReadText;
    private const string HostsBlock = "# >>> LagOS >>>`r`n0.0.0.0 cc-api-data.adobe.io`r`n0.0.0.0 sstats.adobe.com`r`n0.0.0.0 stats.adobe.com`r`n# <<< LagOS <<<`r`n";

    // Reads the plugged-in (AC) value of a power setting: always the second to last hex number, in any language.
    private static string PowerAc(string setting) =>
        $"[Convert]::ToInt32(@([regex]::Matches((powercfg /qh SCHEME_CURRENT {setting}) -join ' ', '0x[0-9a-fA-F]{{8}}'))[-2].Value, 16)";
    private const string UsbSuspend = "2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    private const string PcieAspm = "501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5";

    private static string SavePower(string name, string setting) =>
        $"if (-not (Test-Path HKCU:\\Software\\LagOS)) {{ New-Item HKCU:\\Software\\LagOS | Out-Null }}; $v = {PowerAc(setting)}; if ($LASTEXITCODE -eq 0 -and $null -eq (Get-ItemProperty HKCU:\\Software\\LagOS).{name}) {{ Set-ItemProperty HKCU:\\Software\\LagOS {name} $v }}; powercfg /setacvalueindex SCHEME_CURRENT {setting} 0";
    private static string RestorePower(string name, string setting) =>
        $"$v = (Get-ItemProperty HKCU:\\Software\\LagOS -ErrorAction SilentlyContinue).{name}; if ($null -eq $v) {{ $v = 1 }}; powercfg /setacvalueindex SCHEME_CURRENT {setting} $v; if ($LASTEXITCODE -ne 0) {{ exit 1 }}; Remove-ItemProperty HKCU:\\Software\\LagOS {name} -ErrorAction SilentlyContinue" + Ok;

    // For values that only a cmdlet or a tool can change: keeps the first one seen, so turning the switch off can put it back.
    private static string Remember(string name, string value) =>
        $"if (-not (Test-Path HKCU:\\Software\\LagOS)) {{ New-Item HKCU:\\Software\\LagOS | Out-Null }}; if ($null -eq (Get-ItemProperty HKCU:\\Software\\LagOS).{name}) {{ Set-ItemProperty HKCU:\\Software\\LagOS {name} ({value}) }}";
    private static string Recall(string name, string fallback) =>
        $"$v = (Get-ItemProperty HKCU:\\Software\\LagOS -ErrorAction SilentlyContinue).{name}; if ($null -eq $v) {{ $v = '{fallback}' }}";
    // A line of its own: PowerShellRunner stops at the first failing one, so the saved value survives a failed undo.
    private static string Forget(string name) => $"Remove-ItemProperty HKCU:\\Software\\LagOS {name} -ErrorAction SilentlyContinue" + Ok;

    private const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    private const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    private const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    // The copy of "Ultimate" always gets this GUID, so applying it again reuses it instead of piling up plans.
    private const string OwnPlan = "1a905a7c-5e0f-4f0e-9d3b-1a9051a90500";
    private static readonly string RememberPlan = Remember("PlanBefore", $"(Get-ItemProperty '{PowerSchemes}').ActivePowerScheme");
    // powercfg writes to stderr when a plan is missing, and "Stop" would turn that into a failure.
    private const string NoStop = "$ErrorActionPreference = 'Continue'; ";
    private static readonly string[] RestorePlan =
    {
        NoStop + Recall("PlanBefore", Balanced) + $"; powercfg /setactive $v 2>$null; if ($LASTEXITCODE -ne 0) {{ powercfg /setactive {Balanced} }}",
        Forget("PlanBefore"),
    };

    private const string TelemetryTasks = "Consolidator,UsbCeip,ProgramDataUpdater,Microsoft Compatibility Appraiser";

    private const string RegistryBackupTask = "-TaskPath '\\LagOS\\' -TaskName 'registrybackup'";

    private static string GameMode(int value) =>
        $"if (-not (Test-Path HKCU:\\Software\\Microsoft\\GameBar)) {{ New-Item HKCU:\\Software\\Microsoft\\GameBar | Out-Null }}; 'AllowAutoGameMode','AutoGameModeEnabled' | ForEach-Object {{ Set-ItemProperty HKCU:\\Software\\Microsoft\\GameBar $_ {value} -Type DWord }}";

    private const string ClassicMenuKey = @"HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
    private const string EdgeExe = "\"${env:ProgramFiles(x86)}\\Microsoft\\Edge\\Application\\msedge.exe\"";
    private const string Winget = "--accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null";

    // Our lines live between two marks, so removing them never touches what the user wrote in the profile.
    private const string ProfileFile = "$f = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell\\Microsoft.PowerShell_profile.ps1'";
    private const string ProfileBlock =
        "# >>> LagOS >>>\n" +
        "Set-PSReadLineOption -PredictionSource History -PredictionViewStyle ListView -ErrorAction SilentlyContinue\n" +
        "function which($name) { (Get-Command $name).Source }\n" +
        "function touch($file) { if (Test-Path $file) { (Get-Item $file).LastWriteTime = Get-Date } else { New-Item -ItemType File $file | Out-Null } }\n" +
        "function admin { Start-Process pwsh -Verb RunAs -WorkingDirectory $PWD }\n" +
        "# <<< LagOS <<<";

    public static IReadOnlyList<SystemTweak> All { get; } = new SystemTweak[]
    {
        // ---- IA y Widgets
        new("widgets", AI, "Quitar los Widgets", "Desactiva el panel de Widgets de la barra de tareas y sus procesos.")
        { Registry = Dwords($@"{Policies}\Dsh", ("AllowNewsAndInterests", 0)), MinBuild = Win11, Note = Reboot },
        new("news", AI, "Quitar Noticias e intereses", "Quita el tiempo y las noticias de la barra de tareas de Windows 10.")
        { Registry = Dwords($@"{Policies}\Windows\Windows Feeds", ("EnableFeeds", 0)), MaxBuild = Win11 - 1, Note = Reboot },
        new("copilot", AI, "Desactivar Windows Copilot", "Bloquea Copilot en Windows y quita su botón. La app Copilot se quita en «Apps de la Tienda».")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                new RegValue($@"{Policies}\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                new RegValue(CurAdv, "ShowCopilotButton", 0),
            },
            Note = "Se nota al volver a iniciar sesión.",
        },
        new("recall", AI, "Desactivar Recall y Click to Do", "Windows no guarda ni analiza capturas de tu pantalla con IA.")
        { Registry = Dwords($@"{Policies}\Windows\WindowsAI", ("DisableAIDataAnalysis", 1), ("AllowRecallEnablement", 0), ("DisableClickToDo", 1)), MinBuild = Win11_24H2, Note = Reboot },
        new("appsai", AI, "Quitar la IA de Paint y Bloc de notas", "Desactiva Cocreator, el relleno generativo y la reescritura con IA.")
        {
            Registry = Dwords(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", ("DisableCocreator", 1), ("DisableGenerativeFill", 1), ("DisableImageCreator", 1))
                .Concat(Dwords(@"HKLM\SOFTWARE\Policies\WindowsNotepad", ("DisableAIFeatures", 1))).ToArray(),
            MinBuild = Win11,
        },
        new("edgeai", AI, "Quitar Copilot de Edge", "Quita la barra lateral, el chat en la pestaña nueva y la redacción con IA de Microsoft Edge.")
        {
            Registry = Dwords(Edge, ("HubsSidebarEnabled", 0), ("CopilotPageContext", 0), ("Microsoft365CopilotChatIconEnabled", 0),
                ("NewTabPageBingChatEnabled", 0), ("ComposeInlineEnabled", 0), ("GenAILocalFoundationalModelSettings", 1)),
            Note = "Reinicia Edge para verlo.",
        },
        new("searchweb", AI, "Búsqueda de Windows sin web", "La búsqueda deja de mostrar sugerencias y resultados de Internet.")
        { Registry = Dwords(@"HKCU\Software\Policies\Microsoft\Windows\Explorer", ("DisableSearchBoxSuggestions", 1)), Note = RestartExplorer },
        new("highlights", AI, "Quitar lo destacado de la búsqueda", "Quita los dibujos y noticias del día del cuadro de búsqueda.")
        { Registry = Dwords($@"{Policies}\Windows\Windows Search", ("EnableDynamicContentInWSB", 0)), Note = RestartExplorer },

        new("aifabric", AI, "Desactivar el servicio de IA de Windows", "Apaga WSAIFabricSvc, que ejecuta modelos de IA en segundo plano.")
        {
            Registry = new[] { new RegValue($@"{Drv}\WSAIFabricSvc", "Start", 4, 3) },
            RequiresKey = $@"{Drv}\WSAIFabricSvc", Note = Reboot,
        },
        new("recallfeature", AI, "Quitar el componente Recall", "Desinstala Recall de Windows.")
        {
            Apply = new[] { "Disable-WindowsOptionalFeature -Online -FeatureName Recall -NoRestart -WarningAction SilentlyContinue | Out-Null" },
            Undo = new[] { "Enable-WindowsOptionalFeature -Online -FeatureName Recall -NoRestart -WarningAction SilentlyContinue | Out-Null" },
            Check = "if (-not $features.ContainsKey('Recall')) { 'NA' } else { $features['Recall'] -notlike 'Enable*' }",
            MinBuild = Win11_24H2, Note = "Puede tardar varios minutos y pedir reiniciar.",
        },

        // ---- Debloat
        new("consumer", Debloat, "Sin apps promocionadas", "Windows deja de instalar por su cuenta juegos y apps patrocinadas.")
        { Registry = Dwords($@"{Policies}\Windows\CloudContent", ("DisableWindowsConsumerFeatures", 1)) },
        new("edgedebloat", Debloat, "Limpiar Microsoft Edge", "Quita compras, recompensas, colecciones, recomendaciones y envío de datos de Edge. Tampoco vuelve a poner su icono en el escritorio.")
        {
            Registry = Dwords(Edge, ("PersonalizationReportingEnabled", 0), ("ShowRecommendationsEnabled", 0), ("HideFirstRunExperience", 1),
                ("UserFeedbackAllowed", 0), ("ConfigureDoNotTrack", 1), ("AlternateErrorPagesEnabled", 0), ("EdgeCollectionsEnabled", 0),
                ("EdgeShoppingAssistantEnabled", 0), ("MicrosoftEdgeInsiderPromotionEnabled", 0), ("ShowMicrosoftRewards", 0), ("WebWidgetAllowed", 0),
                ("DiagnosticData", 0), ("EdgeAssetDeliveryServiceEnabled", 0), ("WalletDonationEnabled", 0), ("DefaultBrowserSettingsCampaignEnabled", 0))
                .Append(new RegValue($@"{Policies}\EdgeUpdate", "CreateDesktopShortcutDefault", 0)).ToArray(),
            Note = "Edge mostrará «Administrado por tu organización».",
        },
        new("edgebg", Debloat, "Edge sin procesos de fondo", "Edge no se precarga al iniciar Windows ni sigue abierto al cerrarlo.")
        { Registry = Dwords(Edge, ("BackgroundModeEnabled", 0), ("StartupBoostEnabled", 0)) },
        new("bravedebloat", Debloat, "Limpiar Brave", "Quita Rewards, Wallet, VPN, Leo (IA), News, Talk, las ventanas con Tor y las estadísticas de Brave.")
        {
            Registry = Dwords(Brave, ("BraveRewardsDisabled", 1), ("BraveWalletDisabled", 1), ("BraveVPNDisabled", 1), ("BraveAIChatEnabled", 0),
                ("BraveNewsDisabled", 1), ("BraveTalkDisabled", 1), ("BraveStatsPingEnabled", 0), ("BraveP3AEnabled", 0), ("MetricsReportingEnabled", 0),
                ("TorDisabled", 1), ("UrlKeyedAnonymizedDataCollectionEnabled", 0), ("SafeBrowsingExtendedReportingEnabled", 0)),
            Note = "Brave mostrará «Administrado por tu organización».",
        },
        new("removeedge", Debloat, "Quitar Microsoft Edge", "Desinstala el navegador Edge. WebView2, que usan otras apps, se queda.")
        {
            Apply = new[]
            {
                "$s = Get-Item \"${env:ProgramFiles(x86)}\\Microsoft\\Edge\\Application\\*\\Installer\\setup.exe\" | Select-Object -Last 1; if (-not $s) { throw 'No se encontró el desinstalador de Edge.' }",
                // Edge's own installer refuses to uninstall unless this legacy file exists.
                "$old = \"$env:SystemRoot\\SystemApps\\Microsoft.MicrosoftEdge_8wekyb3d8bbwe\\MicrosoftEdge.exe\"; if (-not (Test-Path $old)) { New-Item $old -Force | Out-Null }",
                "Start-Process $s.FullName '--uninstall --system-level --force-uninstall' -Wait",
            },
            Undo = new[] { $"winget install -e --id Microsoft.Edge --source winget {Winget}" },
            Check = $"-not (Test-Path {EdgeExe})",
            Warning = "Ten otro navegador instalado antes de seguir. Una actualización de Windows puede volver a instalar Edge. Al apagar este ajuste se reinstala con winget.",
        },
        new("removeonedrive", Debloat, "Quitar OneDrive", "Desinstala OneDrive. No borra tus archivos.")
        {
            Apply = new[]
            {
                "$s = 'System32','SysWOW64' | ForEach-Object { \"$env:SystemRoot\\$_\\OneDriveSetup.exe\" } | Where-Object { Test-Path $_ } | Select-Object -First 1; if (-not $s) { throw 'No se encontró OneDriveSetup.exe.' }",
                "Stop-Process -Name OneDrive -Force -ErrorAction SilentlyContinue; Start-Process $s '/uninstall' -Wait",
            },
            Undo = new[] { $"winget install -e --id Microsoft.OneDrive --source winget {Winget}" },
            Check = "-not ((Test-Path \"$env:LOCALAPPDATA\\Microsoft\\OneDrive\\OneDrive.exe\") -or (Test-Path \"$env:ProgramFiles\\Microsoft OneDrive\\OneDrive.exe\"))",
            Warning = "Los archivos que solo están en la nube dejarán de verse en este equipo: seguirán en onedrive.com. Si necesitas alguno sin conexión, descárgalo antes. Al apagar este ajuste se reinstala con winget.",
        },

        new("classicoutlook", Debloat, "Volver al Outlook clásico", "Office abre el Outlook de siempre y no te pasa al nuevo.")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Software\Microsoft\Office\16.0\Outlook\Preferences", "UseNewOutlook", 0),
                new RegValue(@"HKCU\Software\Microsoft\Office\16.0\Outlook\Options\General", "HideNewOutlookToggle", 1),
                new RegValue(@"HKCU\Software\Policies\Microsoft\Office\16.0\Outlook\Options\General", "DoNewOutlookAutoMigration", 0),
                new RegValue(@"HKCU\Software\Policies\Microsoft\Office\16.0\Outlook\Preferences", "NewOutlookMigrationUserSetting", 0),
            },
            Note = "Necesita el Outlook clásico instalado con Office.",
        },
        new("devicemetadata", Debloat, "Sin apps que acompañan a dispositivos", "Windows no descarga la app del fabricante al conectar un monitor, ratón o impresora.")
        { Registry = Dwords($@"{Policies}\Windows\Device Metadata", ("PreventDeviceMetadataFromNetwork", 1)) },
        new("razer", Debloat, "Bloquear el instalador de Razer", "Evita que Razer Synapse se instale solo al conectar un dispositivo Razer.")
        {
            Registry = Dwords(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", ("DisableCoInstallers", 1)),
            Apply = new[] { LockFolder(RazerFolder) },
            Undo = new[] { UnlockFolder(RazerFolder) },
            Check = HasDeny(RazerFolder),
            Note = "También impide que otros fabricantes instalen programas junto con su driver. Los dispositivos siguen funcionando.",
        },
        new("logitech", Debloat, "Bloquear Logi Download Assistant", "Quita el asistente de descargas de Logitech e impide que Windows Update lo reinstale.")
        {
            Apply = new[]
            {
                "Stop-Process -Name logi_download_assistant -Force -ErrorAction SilentlyContinue" + Ok,
                $"$p = \"{LogiFolder}\"; if (Test-Path $p) {{ Get-ChildItem $p -Force | Remove-Item -Recurse -Force }}" + Ok,
                LockFolder(LogiFolder),
            },
            Undo = new[] { UnlockFolder(LogiFolder) },
            Check = HasDeny(LogiFolder),
            Note = "Ratones y teclados siguen funcionando. No afecta a Logitech G HUB ni a Options.",
        },
        new("adobe", Debloat, "Bloquear la telemetría de Adobe", "Los programas de Adobe no pueden enviar datos de uso. No toca la activación.")
        {
            Apply = new[]
            {
                HostsFile,
                $"if (-not $t.Contains('# >>> LagOS >>>')) {{ if ($t -and -not $t.EndsWith(\"`n\")) {{ $t += \"`r`n\" }}; [IO.File]::WriteAllText($f, $t + \"{HostsBlock}\", $e) }}",
                "Clear-DnsClientCache",
            },
            Undo = new[] { HostsFile, "[IO.File]::WriteAllText($f, ($t -replace '(?s)# >>> LagOS >>>.*?# <<< LagOS <<<\\r?\\n?', ''), $e)", "Clear-DnsClientCache" },
            Check = HostsFile + "; $t.Contains('# >>> LagOS >>>')",
            Note = "Añade 3 direcciones al archivo hosts. Lo que ya tengas en él no se toca.",
        },

        // ---- Telemetría
        TelemetryTask("kernelceip", "KernelCeipTask", "Datos del núcleo de Windows para el programa de mejora (CEIP).", @"\Microsoft\Windows\Customer Experience Improvement Program\", "KernelCeipTask"),
        TelemetryTask("appraiserexp", "Compatibility Appraiser Exp", "Analiza tus programas para saber si puedes actualizar Windows.", @"\Microsoft\Windows\Application Experience\", "Microsoft Compatibility Appraiser Exp"),
        TelemetryTask("medialibrary", "UpdateLibrary", "Actualiza la biblioteca compartida del Reproductor de Windows Media.", @"\Microsoft\Windows\Windows Media Sharing\", "UpdateLibrary"),
        TelemetryTask("usagedata", "UsageDataReporting", "Informa a Microsoft de las funciones experimentales que usas.", @"\Microsoft\Windows\Flighting\FeatureConfig\", "UsageDataReporting"),
        TelemetryTask("sustainability", "SustainabilityTelemetry", "Envía datos de consumo de energía.", @"\Microsoft\Windows\Sustainability\", "SustainabilityTelemetry"),
        TelemetryTask("firefox", "Agente de navegador de Firefox", "Informa a Mozilla de cuál es tu navegador predeterminado.", @"\Mozilla\", "Firefox Default Browser Agent*"),
        new("diagdata", Telemetry, "Datos de diagnóstico al mínimo", "Windows solo envía los datos obligatorios. También vale para Windows Home.")
        // Home and Pro treat 0 as 1 ("required data only").
        { Registry = Dwords(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", ("AllowTelemetry", 0)) },
        new("onlinespeech", Telemetry, "Sin reconocimiento de voz en línea", "Windows no envía lo que dictas a los servidores de Microsoft.")
        {
            Registry = Dwords(@"HKCU\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", ("HasAccepted", 0)),
            Note = "El dictado (Windows + H) puede dejar de funcionar.",
        },
        new("typingdata", Telemetry, "Windows no aprende de lo que escribes", "No guarda ni envía tus palabras, tu letra ni los nombres de tus contactos.")
        {
            Registry = Dwords(@"HKCU\Software\Microsoft\Input\TIPC", ("Enabled", 0))
                .Concat(Dwords(@"HKCU\Software\Microsoft\InputPersonalization", ("RestrictImplicitInkCollection", 1), ("RestrictImplicitTextCollection", 1)))
                .Concat(Dwords(@"HKCU\Software\Microsoft\InputPersonalization\TrainedDataStore", ("HarvestContacts", 0)))
                .Concat(Dwords(@"HKCU\Software\Microsoft\Personalization\Settings", ("AcceptedPrivacyPolicy", 0))).ToArray(),
        },
        new("trackprogs", Telemetry, "Inicio no registra lo que abres", "Windows deja de anotar los programas que usas.")
        { Registry = Dwords(CurAdv, ("Start_TrackProgs", 0)), Note = "Inicio y la búsqueda dejan de mostrar los programas más usados." },
        new("feedback", Telemetry, "Windows no pide tu opinión", "Quita los avisos que piden comentarios sobre Windows.")
        { Registry = Dwords(@"HKCU\Software\Microsoft\Siuf\Rules", ("NumberOfSIUFInPeriod", 0)) },
        new("pstelemetry", Telemetry, "PowerShell 7 sin telemetría", "PowerShell 7 deja de enviar datos de uso a Microsoft.")
        { Registry = new[] { new RegValue($@"{Control}\Session Manager\Environment", "POWERSHELL_TELEMETRY_OPTOUT", "1") }, Note = Reboot },
        new("location", Telemetry, "Ubicación apagada en todo el equipo", "Ningún programa puede saber dónde estás. Tampoco se actualizan los mapas sin conexión.")
        {
            Registry = new[]
            {
                new RegValue(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value", "Deny", "Allow"),
                new RegValue(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 0, 1),
                new RegValue(@"HKLM\SYSTEM\Maps", "AutoUpdateEnabled", 0, 1),
            },
            Warning = "«Encontrar mi dispositivo» y la zona horaria automática dejarán de funcionar.",
        },
        new("defendersamples", Telemetry, "Defender sin envío de muestras", "El antivirus no manda archivos sospechosos a Microsoft.")
        {
            RequiresKey = @"HKLM\SOFTWARE\Microsoft\Windows Defender\Spynet",
            Apply = new[] { Remember("SamplesBefore", "(Get-MpPreference).SubmitSamplesConsent"), "Set-MpPreference -SubmitSamplesConsent 2" },
            Undo = new[] { Recall("SamplesBefore", "1"), "Set-MpPreference -SubmitSamplesConsent $v", Forget("SamplesBefore") },
            Check = "(Get-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows Defender\\Spynet').SubmitSamplesConsent -eq 2",
            Warning = "Defender tardará más en reconocer amenazas nuevas.",
        },

        // ---- Barra de tareas e Inicio
        new("taskbarleft", Taskbar, "Iconos a la izquierda", "Pone Inicio y los iconos a la izquierda, como en Windows 10.")
        { Registry = new[] { new RegValue(CurAdv, "TaskbarAl", 0) }, MinBuild = Win11 },
        new("nosearchbox", Taskbar, "Ocultar la búsqueda", "Quita la búsqueda de la barra. Sigue funcionando al escribir en Inicio.")
        { Registry = Dwords(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Search", ("SearchboxTaskbarMode", 0)), Note = RestartExplorer },
        new("notaskview", Taskbar, "Ocultar la Vista de tareas", "Quita su botón de la barra. Windows + Tab sigue funcionando.")
        { Registry = Dwords(CurAdv, ("ShowTaskViewButton", 0)), Note = RestartExplorer },
        new("batterypercent", Taskbar, "Porcentaje de batería", "Muestra el porcentaje junto al icono de la batería.")
        { Registry = Dwords(CurAdv, ("IsBatteryPercentageEnabled", 1)), MinBuild = Win11_24H2, Note = "Solo en portátiles, con una versión reciente de Windows 11." },
        new("norecommended", Taskbar, "Quitar «Recomendado» de Inicio", "Quita la sección de archivos y apps recomendados del menú Inicio.")
        {
            Registry = new[]
            {
                new RegValue(@"HKLM\SOFTWARE\Microsoft\PolicyManager\current\device\Start", "HideRecommendedSection", 1),
                new RegValue(@"HKLM\SOFTWARE\Microsoft\PolicyManager\current\device\Education", "IsEducationEnvironment", 1),
                new RegValue($@"{Policies}\Windows\Explorer", "HideRecommendedSection", 1),
            },
            MinBuild = Win11, Note = RestartExplorer + " También quita Contenido destacado de la pantalla de bloqueo.",
        },
        new("nostoresearch", Taskbar, "Inicio sin resultados de Microsoft Store", "La búsqueda de Inicio deja de recomendar apps de la Tienda.")
        {
            // Only reading and writing data is denied: Windows and Undo can still see and change the permissions.
            Apply = new[] { $"icacls \"{StoreDb}\" /deny '*S-1-1-0:(RD,WD)' | Out-Null; if ($LASTEXITCODE -ne 0) {{ throw 'No se pudo bloquear la lista de la Tienda.' }}" },
            Undo = new[] { $"icacls \"{StoreDb}\" /remove:d '*S-1-1-0' | Out-Null; if ($LASTEXITCODE -ne 0) {{ throw 'No se pudo desbloquear la lista de la Tienda.' }}" },
            Check = $"if (-not (Test-Path \"{StoreDb}\")) {{ 'NA' }} else {{ {HasDeny(StoreDb)} }}",
            MinBuild = Win11, Note = RestartExplorer,
        },
        new("startwebview", Taskbar, "Búsqueda de Inicio sin WebView2", "La búsqueda deja de tener abiertos procesos de WebView2 y gasta menos memoria.")
        {
            Registry = Dwords($@"{Control}\FeatureManagement\Overrides\8\1694661260", ("EnabledState", 1), ("EnabledStateOptions", 0), ("Variant", 0), ("VariantPayload", 0), ("VariantPayloadKind", 0)),
            MinBuild = Win11, Note = "Hay que reiniciar el equipo. También vuelve al diseño anterior de la búsqueda. En las versiones más nuevas de Windows puede no tener efecto.",
        },
        new("oldstart", Taskbar, "Menú Inicio anterior", "Vuelve al diseño de Inicio previo al de Windows 11 25H2.")
        {
            Registry = Dwords($@"{Control}\FeatureManagement\Overrides\8\3036241548", ("EnabledState", 1)),
            MinBuild = Win11_24H2, Note = "Hay que reiniciar el equipo. En las versiones más nuevas de Windows ya no tiene efecto.",
        },
        new("nonotifications", Taskbar, "Desactivar las notificaciones", "Windows y las apps dejan de mostrar avisos.")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Software\Policies\Microsoft\Windows\Explorer", "DisableNotificationCenter", 1),
                new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0),
            },
            Note = "Se nota al volver a iniciar sesión.", Warning = "Tampoco verás el calendario de la barra ni los avisos de seguridad.",
        },

        // ---- Apariencia
        new("darktheme", Look, "Tema oscuro de Windows", "Oscurece Windows y las apps compatibles. El tema de LagOS se cambia en el menú lateral.")
        { Registry = new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }.Select(n => new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", n, 0, 1)).ToArray(), Note = RestartExplorer },
        new("scrollbars", Look, "Barras de desplazamiento siempre visibles", "Las apps de Windows dejan de esconderlas.")
        { Registry = Dwords(@"HKCU\Control Panel\Accessibility", ("DynamicScrollbars", 0)), Note = "Se nota al volver a abrir cada app." },
        new("nosnap", Look, "Sin acoplar ventanas (Snap)", "Las ventanas no cambian de tamaño al llevarlas a un borde.")
        { Registry = new[] { new RegValue(@"HKCU\Control Panel\Desktop", "WindowArrangementActive", "0", "1") }, Note = "Se nota al volver a iniciar sesión." },
        new("nologinblur", Look, "Inicio de sesión sin desenfoque", "La foto de fondo se ve nítida al escribir la contraseña.")
        { Registry = Dwords($@"{Policies}\Windows\System", ("DisableAcrylicBackgroundOnLogon", 1)) },
        new("nolockscreen", Look, "Sin pantalla de bloqueo", "Pasa directamente a la contraseña o el PIN.")
        { Registry = Dwords($@"{Policies}\Windows\Personalization", ("NoLockScreen", 1)), Note = "Microsoft solo lo garantiza en Enterprise y Education; en otras ediciones puede no tener efecto." },
        new("nosettingshome", Look, "Ocultar «Inicio» de Configuración", "Configuración se abre en Sistema, sin sugerencias ni anuncios.")
        { Registry = new[] { new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "SettingsPageVisibility", "hide:home") }, MinBuild = Win11_23H2 },

        // ---- Explorador
        new("classicmenu", Explorer, "Menú contextual clásico", "El clic derecho muestra el menú completo, sin «Mostrar más opciones».")
        {
            Apply = new[] { $"New-Item -Path '{ClassicMenuKey}\\InprocServer32' -Value '' -Force | Out-Null" },
            Undo = new[] { $"if (Test-Path '{ClassicMenuKey}') {{ Remove-Item '{ClassicMenuKey}' -Recurse }}" },
            Check = $"Test-Path '{ClassicMenuKey}\\InprocServer32'",
            MinBuild = Win11, Note = RestartExplorer,
        },
        new("endtask", Explorer, "«Finalizar tarea» en la barra", "Añade «Finalizar tarea» al clic derecho de los programas de la barra de tareas.")
        { Registry = Dwords($@"{CurAdv}\TaskbarDeveloperSettings", ("TaskbarEndTask", 1)), MinBuild = Win11_23H2 },
        new("homegallery", Explorer, "Ocultar Inicio y Galería", "Los quita del panel lateral del Explorador, que se abrirá en «Este equipo».")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}", "System.IsPinnedToNameSpaceTree", 0),
                new RegValue(@"HKCU\Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "System.IsPinnedToNameSpaceTree", 0),
                new RegValue(CurAdv, "LaunchTo", 1),
            },
            MinBuild = Win11, Note = RestartExplorer,
        },
        new("longpaths", Explorer, "Permitir rutas largas", "Los programas compatibles pueden usar rutas de más de 260 caracteres.")
        { Registry = Dwords($@"{Control}\FileSystem", ("LongPathsEnabled", 1)), Note = Reboot },
        new("folderdiscovery", Explorer, "Sin detección automática de carpetas", "El Explorador no cambia la vista según el contenido; las carpetas grandes abren antes.")
        { Registry = new[] { new RegValue(@"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", "NotSpecified") }, Note = "Se nota al volver a iniciar sesión." },

        // ---- Sistema
        new("pauseupdates", System, "Pausar Windows Update hasta 2099", "Detiene las actualizaciones de Windows hasta que apagues este ajuste.")
        {
            Registry = new[] { "PauseUpdatesStartTime", "PauseFeatureUpdatesStartTime", "PauseQualityUpdatesStartTime" }.Select(n => new RegValue(UpdateUx, n, "2024-01-01T00:00:00Z"))
                .Concat(new[] { "PauseUpdatesExpiryTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesEndTime" }.Select(n => new RegValue(UpdateUx, n, "2099-12-31T00:00:00Z"))).ToArray(),
            Warning = "Tu equipo dejará de recibir parches de seguridad mientras esté activo.",
        },
        new("bitlocker", System, "Desactivar BitLocker", "Evita el cifrado automático y descifra el disco de Windows si está cifrado.")
        {
            Registry = Dwords($@"{Control}\BitLocker", ("PreventDeviceEncryption", 1)),
            Apply = new[]
            {
                "$v = Get-CimInstance -Namespace root/cimv2/Security/MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume -Filter \"DriveLetter='$env:SystemDrive'\" -ErrorAction SilentlyContinue; if ($v -and (Invoke-CimMethod $v GetConversionStatus).ConversionStatus -ne 0) { manage-bde -off $env:SystemDrive | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'No se pudo iniciar el descifrado.' } }" + Ok,
            },
            Note = "Apagarlo permite de nuevo el cifrado, pero no vuelve a cifrar el disco.",
            Warning = "Si te roban el equipo, podrán leer tus archivos. El descifrado sigue en segundo plano: no apagues a la fuerza mientras dura.",
        },
        new("hvci", System, "Desactivar Integridad de memoria", "Apaga el aislamiento del núcleo (HVCI). Puede subir los FPS en CPU antiguas.")
        {
            Registry = Dwords($@"{Control}\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", ("Enabled", 0)),
            Note = Reboot, Warning = "Baja la seguridad: un driver malicioso podrá tomar el control del sistema con más facilidad. Algunos juegos con antitrampas la exigen.",
        },
        new("mitigations", System, "Desactivar mitigaciones de CPU", "Quita las protecciones Spectre y Meltdown. Puede dar algo de rendimiento en CPU antiguas.")
        {
            Registry = Dwords($@"{Control}\Session Manager\Memory Management", ("FeatureSettingsOverride", 3), ("FeatureSettingsOverrideMask", 3)),
            Note = Reboot, Warning = "Baja la seguridad: un programa o una web maliciosa podría leer contraseñas de la memoria. En CPU modernas casi no se gana nada.",
        },
        new("ucpd", System, "Desactivar UCPD", "Apaga el driver que impide a otros programas cambiar el navegador predeterminado y los Widgets.")
        {
            Registry = new[] { new RegValue($@"{Drv}\UCPD", "Start", 4, 1) },
            RequiresKey = $@"{Drv}\UCPD",
            Apply = new[] { "Get-ScheduledTask -TaskName 'UCPD velocity' -ErrorAction SilentlyContinue | Disable-ScheduledTask | Out-Null" + Ok },
            Undo = new[] { "Get-ScheduledTask -TaskName 'UCPD velocity' -ErrorAction SilentlyContinue | Enable-ScheduledTask | Out-Null" + Ok },
            Note = Reboot,
        },
        new("f8", System, "Recuperación con F8", "Vuelve el menú clásico de arranque: pulsa F8 al encender para entrar en modo seguro.")
        {
            Apply = new[] { "bcdedit /set '{default}' bootmenupolicy legacy | Out-Null" },
            Undo = new[] { "bcdedit /set '{default}' bootmenupolicy standard | Out-Null" },
            Check = "(bcdedit /enum '{default}' | Out-String) -match 'bootmenupolicy\\s+Legacy'",
        },
        new("ntp", System, "Hora desde pool.ntp.org", "Sincroniza el reloj con la red pública NTP en vez de con Microsoft.")
        {
            Registry = new[] { new RegValue($@"{Drv}\W32Time\Parameters", "NtpServer", "pool.ntp.org,0x9", "time.windows.com,0x9") },
            Apply = new[] { "Restart-Service w32time" },
            Undo = new[] { "Restart-Service w32time" },
        },
        new("hibernation", System, "Desactivar la hibernación", "Borra hiberfil.sys y libera varios GB del disco de Windows.")
        {
            Apply = new[] { "powercfg /hibernate off" },
            Undo = new[] { "powercfg /hibernate on" },
            Check = "(Get-ItemProperty HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power).HibernateEnabled -eq 0",
            Warning = "También apaga el inicio rápido. En un portátil, si la batería se agota se perderá lo que no hayas guardado.",
        },
        new("s3sleep", System, "Usar la suspensión S3", "Cambia la suspensión moderna (S0) por la clásica, que gasta menos batería.")
        {
            Registry = Dwords($@"{Control}\Power", ("PlatformAoAcOverride", 0)),
            ModernStandby = true, Note = Reboot,
            Warning = "Muchos portátiles modernos no admiten S3. Si después de reiniciar no aparece «Suspender», apaga este ajuste y reinicia otra vez.",
        },
        new("s0network", System, "Sin red durante la suspensión S0", "El equipo se desconecta de la red al suspenderse. Gasta menos batería.")
        {
            // Machine-wide power policy: the same values as "Allow network connectivity during connected-standby".
            Registry = Dwords($@"{Policies}\Power\PowerSettings\f15576e8-98b7-4186-b944-eafa664402d9", ("ACSettingIndex", 0), ("DCSettingIndex", 0)),
            ModernStandby = true, Note = "Hay que reiniciar el equipo. No llegarán mensajes ni descargas mientras esté suspendido.",
        },
        new("reservedstorage", System, "Desactivar el almacenamiento reservado", "Libera los 7 GB o más que Windows aparta para sus actualizaciones.")
        {
            Apply = new[] { "Set-WindowsReservedStorageState -State Disabled | Out-Null" },
            Undo = new[] { "Set-WindowsReservedStorageState -State Enabled | Out-Null" },
            Check = "if (-not (Get-Command Set-WindowsReservedStorageState -ErrorAction SilentlyContinue)) { 'NA' } else { (Get-WindowsReservedStorageState -ErrorAction Stop).ReservedStorageState -eq 'Disabled' }",
            Note = "Falla si hay una actualización a medias. Deja espacio libre: sin él, las actualizaciones grandes pueden fallar.",
        },
        new("wsearch", System, "Desactivar la indexación de búsqueda", "Windows deja de leer tus archivos en segundo plano. Baja el uso de disco y memoria.")
        {
            RequiresKey = $@"{Drv}\WSearch",
            Apply = new[] { "Stop-Service WSearch -Force", "Set-Service WSearch -StartupType Disabled" },
            Undo = new[] { "sc.exe config WSearch start= delayed-auto | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'No se pudo reactivar el servicio.' }", "Start-Service WSearch" },
            Check = "(Get-Service WSearch).StartType -eq 'Disabled'",
            Warning = "Buscar en Inicio, en el Explorador y en Outlook será más lento, y no encontrará texto dentro de los archivos.",
        },
        new("storagesense", System, "Desactivar el Sensor de almacenamiento", "Windows deja de borrar temporales y vaciar la papelera por su cuenta.")
        { Registry = Dwords(@"HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", ("01", 0)) },
        new("wpbt", System, "Desactivar WPBT", "Impide que el fabricante instale programas desde la BIOS al arrancar.")
        {
            Registry = Dwords($@"{Control}\Session Manager", ("DisableWpbtExecution", 1)),
            Note = "Hay que reiniciar el equipo. No quita lo que ya se instaló. Puede anular el antirrobo del fabricante.",
        },
        new("utc", System, "Reloj del equipo en UTC", "Corrige la hora al alternar entre Windows y Linux en el mismo equipo.")
        {
            Registry = Dwords($@"{Control}\TimeZoneInformation", ("RealTimeIsUniversal", 1)),
            Note = "Hay que reiniciar el equipo. La hora puede verse mal hasta que se sincronice por Internet.",
        },
        new("registrybackup", System, "Copia diaria del registro", @"Guarda cada día una copia en C:\Windows\System32\config\RegBack. Windows dejó de hacerlo en 2018.")
        {
            Registry = Dwords($@"{Control}\Session Manager\Configuration Manager", ("EnablePeriodicBackup", 1)),
            Apply = new[]
            {
                // Windows keeps its own backup task, but without a daily trigger.
                "$a = New-ScheduledTaskAction -Execute \"$env:SystemRoot\\System32\\schtasks.exe\" -Argument '/run /i /tn \"\\Microsoft\\Windows\\Registry\\RegIdleBackup\"'",
                "$s = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries",
                $"Register-ScheduledTask {RegistryBackupTask} -Action $a -Trigger (New-ScheduledTaskTrigger -Daily -At '00:30') -Settings $s -Principal (New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest) -Force | Out-Null",
            },
            Undo = new[] { $"if (Get-ScheduledTask {RegistryBackupTask} -ErrorAction SilentlyContinue) {{ Unregister-ScheduledTask {RegistryBackupTask} -Confirm:$false }}" + Ok },
            Check = "[bool]($tasks | Where-Object { $_.TaskPath -eq '\\LagOS\\' -and $_.TaskName -eq 'registrybackup' })",
            Note = "Hay que reiniciar el equipo. Se hace a las 00:30, o al encender si estaba apagado. Solo guarda la última copia.",
        },
        new("numlock", System, "Bloq Num al iniciar", "El teclado numérico queda activo desde la pantalla de inicio de sesión.")
        {
            Registry = new[]
            {
                new RegValue(@"HKU\.DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", "2147483650", "2147483648"),
                new RegValue(@"HKCU\Control Panel\Keyboard", "InitialKeyboardIndicators", "2", "0"),
            },
            Note = "Se nota al reiniciar. En algunos equipos también hay que activarlo en la BIOS.",
        },
        new("bsod", System, "Pantallazo azul detallado", "Muestra los códigos técnicos del error y quita la carita triste.")
        { Registry = Dwords($@"{Control}\CrashControl", ("DisplayParameters", 1), ("DisableEmoticon", 1)), Note = Reboot },
        new("verboselogon", System, "Inicio de sesión detallado", "Muestra lo que hace Windows al encender, apagar e iniciar sesión.")
        { Registry = Dwords(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", ("VerboseStatus", 1)) },
        new("rdpwarning", System, "Quitar el aviso de archivos RDP sin firmar", "Los archivos de Escritorio remoto se abren sin las advertencias nuevas de Windows.")
        {
            Registry = new[]
            {
                new RegValue($@"{Policies}\Windows NT\Terminal Services\Client", "RedirectionWarningDialogVersion", 1),
                new RegValue(@"HKCU\Software\Microsoft\Terminal Server Client", "RdpLaunchConsentAccepted", 1),
            },
            Warning = "Baja la seguridad: ese aviso protege de archivos .rdp falsos que llegan por correo y dan acceso a tus discos y al portapapeles. Actívalo solo si abres archivos de confianza a diario.",
        },

        // ---- Rendimiento
        new("visualfx", Performance, "Efectos visuales al mínimo", "Quita animaciones y sombras de Windows. Mantiene el texto suavizado.")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3, 0),
                new RegValue(@"HKCU\Control Panel\Desktop", "UserPreferencesMask", new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0, 0, 0 }, new byte[] { 0x9E, 0x1E, 0x07, 0x80, 0x12, 0, 0, 0 }),
                new RegValue(@"HKCU\Control Panel\Desktop", "DragFullWindows", "0", "1"),
                new RegValue(@"HKCU\Control Panel\Desktop", "MenuShowDelay", "200", "400"),
                new RegValue(@"HKCU\Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1"),
                new RegValue(CurAdv, "ListviewAlphaSelect", 0, 1),
                new RegValue(CurAdv, "ListviewShadow", 0, 1),
                new RegValue(CurAdv, "TaskbarAnimations", 0, 1),
                new RegValue(@"HKCU\Software\Microsoft\Windows\DWM", "EnableAeroPeek", 0, 1),
            },
            Note = "Se nota al volver a iniciar sesión.",
        },
        new("devicepower", Performance, "Sin ahorro de energía en USB y PCIe", "Con el equipo enchufado, los USB y las tarjetas PCIe no se duermen. Evita cortes y retrasos.")
        {
            Apply = new[] { SavePower("UsbSuspendAc", UsbSuspend), SavePower("PcieAspmAc", PcieAspm), "powercfg /setactive SCHEME_CURRENT" },
            Undo = new[] { RestorePower("UsbSuspendAc", UsbSuspend), RestorePower("PcieAspmAc", PcieAspm), "powercfg /setactive SCHEME_CURRENT" },
            Check = $"({PowerAc(UsbSuspend)}) -eq 0 -and ({PowerAc(PcieAspm)}) -eq 0",
            Note = "Vale para el plan de energía activo. Con batería no cambia nada.",
        },

        new("svchost", Performance, "Agrupar los servicios de Windows", "Los servicios comparten procesos svchost.exe en vez de tener uno cada uno. Ahorra algo de memoria.")
        {
            // Windows splits them when the RAM in KB is above this value.
            Registry = new[] { new RegValue(Control, "SvcHostSplitThresholdInKB", int.MaxValue, 3670016) },
            Note = Reboot + " Si un servicio falla, puede arrastrar a los de su grupo.",
        },
        new("powerthrottling", Performance, "Sin Power Throttling", "Windows deja de frenar los programas que considera de fondo.")
        { Registry = Dwords($@"{Control}\Power\PowerThrottling", ("PowerThrottlingOff", 1)), Note = Reboot + " En un portátil gasta más batería." },
        new("maxplan", Performance, "Plan de energía de máximo rendimiento", "El procesador no baja de velocidad para ahorrar energía.")
        {
            Slot = "plan",
            Apply = new[]
            {
                RememberPlan,
                NoStop + $"powercfg /setactive {Ultimate} 2>$null; if ($LASTEXITCODE -ne 0) {{ powercfg /duplicatescheme {Ultimate} {OwnPlan} 2>$null | Out-Null; powercfg /setactive {OwnPlan} 2>$null; if ($LASTEXITCODE -ne 0) {{ powercfg /setactive {HighPerf} }} }}",
            },
            Undo = RestorePlan,
            // Copies of a plan get a new GUID but keep this name, in any language.
            Check = $"$s = '{PowerSchemes}'; (Get-ItemProperty \"$s\\$((Get-ItemProperty $s).ActivePowerScheme)\").FriendlyName -match ',(Ultimate|High) Performance$'",
            Note = "Para equipos de sobremesa: en un portátil gasta más batería y calienta más.",
        },

        new("gamemode", Performance, "Modo de juego", "Windows da prioridad al juego y retrasa las actualizaciones mientras juegas.")
        {
            // Windows treats a missing value as on, so "off" has to be written.
            Apply = new[] { GameMode(1) },
            Undo = new[] { GameMode(0) },
            Check = "(Get-ItemProperty HKCU:\\Software\\Microsoft\\GameBar -ErrorAction SilentlyContinue).AutoGameModeEnabled -ne 0",
            Note = "Windows lo trae activado.",
        },
        new("mpo", Performance, "Desactivar MPO (Multiplane Overlay)", "Puede quitar parpadeos, tirones y pantallas negras con algunas gráficas.")
        { Registry = Dwords(@"HKLM\SOFTWARE\Microsoft\Windows\Dwm", ("OverlayTestMode", 5)), Note = Reboot + " Si no tienes esos fallos, déjalo apagado: puede bajar el rendimiento en ventana." },
        new("mpofull", Performance, "Desactivar MPO en el driver", "Bloquea MPO también en el driver gráfico. Úsalo solo si el ajuste anterior no basta.")
        { Registry = Dwords($@"{Control}\GraphicsDrivers", ("DisableOverlays", 1)), Note = Reboot },
        new("netthrottling", Performance, "Red sin límite multimedia", "Windows no frena la red mientras suena audio o vídeo (NetworkThrottlingIndex).")
        { Registry = new[] { new RegValue(Mm, "NetworkThrottlingIndex", -1, 10) }, Note = Reboot + " La mejora no está garantizada." },

        // ---- Drivers
        Driver("Telemetry", "Intel Telemetry", "Telemetría de hardware de Intel.", 0),
        Driver("PEAUTH", "PEAUTH", "Protección de contenido con copyright (DRM).", 2, "Netflix, Prime Video y otras apps con DRM pueden dejar de reproducir o bajar de calidad."),
        Driver("tcpipreg", "TCP/IP Registry Compatibility", "Compatibilidad con programas de red antiguos.", 2),
        Driver("IntelPMT", "Intel Platform Monitoring", "Monitorización interna de plataformas Intel.", 3),
        Driver("AppLockerFltr", "AppLocker Filter", "Filtro de AppLocker, usado en empresas.", 3, "No lo apagues en un equipo de trabajo que use AppLocker."),
        Driver("GpuEnergyDrv", "GPU Energy", "Mide el consumo de la tarjeta gráfica para el Administrador de tareas.", 1),
        Driver("IObitUnlocker", "IObit Unlocker", "Driver que deja IObit Unlocker; tiene fallos de seguridad conocidos.", 3),

        // ---- Red. The two IPv6 switches share one value: turning one on turns the other off.
        new("preferipv4", Network, "Preferir IPv4", "Usa IPv4 antes que IPv6, sin apagar IPv6. Ayuda si tu red tiene un IPv6 lento.")
        { Registry = Dwords($@"{Drv}\Tcpip6\Parameters", ("DisabledComponents", 32)), Note = Reboot },
        new("ipv6", Network, "Desactivar IPv6", "Windows usa solo IPv4.")
        {
            Registry = Dwords($@"{Drv}\Tcpip6\Parameters", ("DisabledComponents", 255)),
            Note = Reboot, Warning = "Microsoft no lo recomienda: algunas redes y funciones de Windows necesitan IPv6. Úsalo solo si te da problemas.",
        },
        new("teredo", Network, "Desactivar Teredo", "Apaga el túnel de IPv6 sobre IPv4, que casi nadie necesita.")
        {
            Apply = new[] { "Set-NetTeredoConfiguration -Type Disabled" },
            Undo = new[] { "Set-NetTeredoConfiguration -Type Default" },
            Check = "(Get-NetTeredoConfiguration).Type -eq 'Disabled'",
            Warning = "El chat de voz y el multijugador de Xbox en PC pueden necesitarlo.",
        },

        // ---- DNS
        DnsServer("cloudflare", "Cloudflare", "Rápido y sin registros permanentes.", "1.1.1.1,1.0.0.1", "2606:4700:4700::1111,2606:4700:4700::1001", "https://cloudflare-dns.com/dns-query"),
        DnsServer("cloudflare-malware", "Cloudflare (bloquea malware)", "Como el anterior, y bloquea sitios maliciosos.", "1.1.1.2,1.0.0.2", "2606:4700:4700::1112,2606:4700:4700::1002", "https://security.cloudflare-dns.com/dns-query"),
        DnsServer("cloudflare-family", "Cloudflare (familia)", "Bloquea malware y contenido para adultos.", "1.1.1.3,1.0.0.3", "2606:4700:4700::1113,2606:4700:4700::1003", "https://family.cloudflare-dns.com/dns-query"),
        DnsServer("google", "Google", "Muy estable y disponible en todo el mundo.", "8.8.8.8,8.8.4.4", "2001:4860:4860::8888,2001:4860:4860::8844", "https://dns.google/dns-query"),
        DnsServer("quad9", "Quad9", "Sin ánimo de lucro; bloquea sitios maliciosos.", "9.9.9.9,149.112.112.112", "2620:fe::fe,2620:fe::9", "https://dns.quad9.net/dns-query"),
        DnsServer("adguard", "AdGuard", "Bloquea anuncios y rastreadores en todo el equipo.", "94.140.14.14,94.140.15.15", "2a10:50c0::ad1:ff,2a10:50c0::ad2:ff", "https://dns.adguard-dns.com/dns-query"),
        DnsServer("adguard-family", "AdGuard (familia)", "Como el anterior, y bloquea contenido para adultos.", "94.140.14.15,94.140.15.16", "2a10:50c0::bad1:ff,2a10:50c0::bad2:ff", "https://family.adguard-dns.com/dns-query"),
        DnsServer("opendns", "OpenDNS", "El DNS público de Cisco.", "208.67.222.222,208.67.220.220", "2620:119:35::35,2620:119:53::53", "https://doh.opendns.com/dns-query"),

        // ---- Características de Windows
        Feature("netfx3", ".NET Framework 3.5 (incluye 2.0 y 3.0)", "Para programas y juegos antiguos. La versión 4 ya viene con Windows.", new[] { "NetFx3" }),
        Feature("hyperv", "Hyper-V", "Máquinas virtuales de Microsoft.", new[] { "Microsoft-Hyper-V-All" }, note: "No existe en Windows Home."),
        Feature("wsl", "Subsistema de Windows para Linux (WSL)", "Ejecuta Linux dentro de Windows.", new[] { "Microsoft-Windows-Subsystem-Linux", "VirtualMachinePlatform" }, new[] { "Microsoft-Windows-Subsystem-Linux" },
            "Después de reiniciar, abre una consola y escribe: wsl --install"),
        Feature("sandbox", "Windows Sandbox", "Un Windows desechable para probar programas sin riesgo.", new[] { "Containers-DisposableClientVM" }, note: "No existe en Windows Home."),
        Feature("nfs", "Cliente NFS", "Conecta con carpetas de red de Linux y servidores NAS.", new[] { "ServicesForNFS-ClientOnly", "ClientForNFS-Infrastructure", "NFS-Administration" }, new[] { "ServicesForNFS-ClientOnly" }, "No existe en Windows Home."),
        Feature("legacymedia", "Medios heredados (DirectPlay)", "Para juegos antiguos y el Reproductor de Windows Media clásico.", new[] { "DirectPlay", "WindowsMediaPlayer" }, new[] { "DirectPlay" }),

        // ---- Extras
        new("openssh", Extras, "Servidor OpenSSH", "Permite entrar a este equipo por SSH desde otro.")
        {
            Apply = new[]
            {
                "Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null",
                "Set-Service sshd -StartupType Automatic; Start-Service sshd",
                "if (-not (Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue)) { New-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -DisplayName 'OpenSSH Server (sshd)' -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow -Profile Private | Out-Null }",
            },
            Undo = new[]
            {
                "Stop-Service sshd -Force; Remove-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null",
                "if (Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue) { Remove-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' }",
            },
            Check = "[bool](Get-Service sshd -ErrorAction SilentlyContinue)",
            Warning = "Abre el puerto 22 en redes privadas: cualquiera de tu red con un usuario y contraseña de este equipo podrá entrar. Usa una contraseña fuerte.",
        },
        new("psprofile", Extras, "Perfil de PowerShell 7", "Añade sugerencias del historial y los comandos which, touch y admin. Instala PowerShell 7 si falta.")
        {
            Apply = new[]
            {
                $"if (-not (Test-Path \"$env:ProgramFiles\\PowerShell\\7\\pwsh.exe\") -and -not (Get-Command pwsh -ErrorAction SilentlyContinue)) {{ winget install -e --id Microsoft.PowerShell --source winget {Winget} }}",
                ProfileFile + "; New-Item -ItemType Directory -Force (Split-Path $f) | Out-Null; " + ReadText,
                "$block = @'\n" + ProfileBlock + "\n'@\nif (-not $t.Contains('# >>> LagOS >>>')) { if ($t -and -not $t.EndsWith(\"`n\")) { $t += \"`r`n\" }; [IO.File]::WriteAllText($f, $t + $block + \"`r`n\", $e) }",
            },
            Undo = new[] { ProfileFile + "; " + ReadText + "; if ($t.Contains('# >>> LagOS >>>')) { [IO.File]::WriteAllText($f, ($t -replace '(?s)# >>> LagOS >>>.*?# <<< LagOS <<<\\r?\\n?', ''), $e) }" },
            Check = ProfileFile + "; " + ReadText + "; $t.Contains('# >>> LagOS >>>')",
            Note = "Lo que ya tengas en tu perfil no se toca.",
        },
    };

    /// <summary>Not listed in "Ajustes avanzados": they belong to the profiles, the guided mode and "Herramientas".</summary>
    public static IReadOnlyList<SystemTweak> Basic { get; } = new SystemTweak[]
    {
        new("gamedvr", Performance, "Sin grabación en segundo plano (Game DVR)", "Evita que Xbox Game Bar capture vídeo mientras juegas.")
        { Registry = new[] { new RegValue(@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0, 1), new RegValue($@"{Cur}\GameDVR", "AppCaptureEnabled", 0, 1) } },
        new("mmcss", Performance, "Prioridad multimedia para juegos (MMCSS)", "Da más CPU y GPU a los juegos frente a las tareas del sistema.")
        {
            Registry = new[]
            {
                new RegValue(Mm, "SystemResponsiveness", 0, 20),
                new RegValue($@"{Mm}\Tasks\Games", "GPU Priority", 8, 8),
                new RegValue($@"{Mm}\Tasks\Games", "Priority", 6, 2),
                new RegValue($@"{Mm}\Tasks\Games", "Scheduling Category", "High", "Medium"),
                new RegValue($@"{Mm}\Tasks\Games", "SFIO Priority", "High", "Normal"),
            },
        },
        new("mouseaccel", Performance, "Sin aceleración del ratón", "Puntería más precisa en shooters. Se nota al volver a iniciar sesión.")
        {
            Registry = new[]
            {
                new RegValue(@"HKCU\Control Panel\Mouse", "MouseSpeed", "0", "1"),
                new RegValue(@"HKCU\Control Panel\Mouse", "MouseThreshold1", "0", "6"),
                new RegValue(@"HKCU\Control Panel\Mouse", "MouseThreshold2", "0", "10"),
            },
        },
        new("bgapps", Performance, "Bloquear apps en segundo plano", "Las apps de la Tienda no corren cuando no las usas.")
        { Registry = new[] { new RegValue($@"{Cur}\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0), new RegValue($@"{Cur}\Search", "BackgroundAppGlobalToggle", 0, 1) } },
        new("transparency", Look, "Sin transparencias", "Quita el efecto de cristal de Windows y ahorra algo de GPU.")
        { Registry = new[] { new RegValue($@"{Cur}\Themes\Personalize", "EnableTransparency", 0, 1) } },
        new("telemetrytasks", Telemetry, "Tareas programadas de telemetría", "Desactiva las tareas que recogen datos de uso y compatibilidad en segundo plano.")
        {
            Apply = new[]
            {
                $"$x = @(Get-ScheduledTask -TaskName '{TelemetryTasks}'.Split(',') -ErrorAction SilentlyContinue | Where-Object {{ $_.State -ne 'Disabled' }})" + Ok,
                Remember("TasksBefore", "$x.TaskName -join ','"),
                "$x | Disable-ScheduledTask | Out-Null",
            },
            Undo = new[]
            {
                Recall("TasksBefore", TelemetryTasks),
                "Get-ScheduledTask -TaskName $v.Split(',') -ErrorAction SilentlyContinue | Enable-ScheduledTask | Out-Null" + Ok,
                Forget("TasksBefore"),
            },
            Check = $"$x = @($tasks | Where-Object {{ '{TelemetryTasks}'.Split(',') -contains $_.TaskName }}); if ($x.Count -eq 0) {{ 'NA' }} else {{ @($x | Where-Object {{ $_.State -ne 'Disabled' }}).Count -eq 0 }}",
        },
        new("deliveryopt", Network, "Optimización de entrega sin compartir con otros PCs", "Windows Update descarga solo de Microsoft y no sube partes de actualizaciones a otros equipos.")
        { Registry = Dwords($@"{Policies}\Windows\DeliveryOptimization", ("DODownloadMode", 0)) },
        new("plan-balanced", Performance, "Plan de energía: Equilibrado", "Vuelve al plan estándar de Windows, silencioso y con buen consumo.")
        {
            Slot = "plan",
            Apply = new[] { RememberPlan, $"powercfg /setactive {Balanced}" },
            Undo = RestorePlan,
            Check = $"(Get-ItemProperty '{PowerSchemes}').ActivePowerScheme -eq '{Balanced}'",
        },
        new("tips", Debloat, "Sin consejos ni sugerencias de Windows", "Quita avisos, 'sugerencias' y apps promocionadas que interrumpen.")
        {
            Registry = new[] { "SubscribedContent-338389Enabled", "SubscribedContent-338388Enabled", "SubscribedContent-310093Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SoftLandingEnabled", "SystemPaneSuggestionsEnabled" }
                .Select(n => new RegValue($@"{Cur}\ContentDeliveryManager", n, 0, 1)).ToArray(),
        },
        new("bing", Taskbar, "Sin búsqueda web de Bing en Inicio", "El menú Inicio busca solo en tu equipo.")
        { Registry = new[] { new RegValue($@"{Cur}\Search", "BingSearchEnabled", 0, 1) } },
        new("fileext", Explorer, "Mostrar extensiones de archivo", "Ves si un archivo es .pdf o .exe de verdad. Reinicia el Explorador para verlo.")
        { Registry = new[] { new RegValue(CurAdv, "HideFileExt", 0, 1) } },
        new("hidden", Explorer, "Mostrar archivos ocultos", "Muestra las carpetas y archivos ocultos en el Explorador.")
        { Registry = new[] { new RegValue(CurAdv, "Hidden", 1, 2) }, Note = "Reinicia el Explorador para verlo." },
        new("stickykeys", Look, "Sin aviso de teclas especiales", "No sale el cuadro al pulsar Shift cinco veces.")
        { Registry = new[] { new RegValue(@"HKCU\Control Panel\Accessibility\StickyKeys", "Flags", "506", "510") } },
        new("faststart", System, "Desactivar el inicio rápido", "Apaga de verdad el equipo en vez de hibernarlo; evita errores tras actualizar o con doble arranque.")
        { Registry = new[] { new RegValue($@"{Control}\Session Manager\Power", "HiberbootEnabled", 0, 1) } },
    };

    public static IReadOnlyList<SystemTweak> Every { get; } = All.Concat(Basic).ToList();

    /// <summary>Ready-made selections. Only switches without a warning, so one click never does something risky.</summary>
    public static IReadOnlyDictionary<string, string[]> Presets { get; } = BuildPresets();

    private static Dictionary<string, string[]> BuildPresets()
    {
        var minimum = new[] { "consumer", "devicemetadata", "wpbt", "svchost", "diagdata", "typingdata", "feedback", "pstelemetry", "task-kernelceip", "task-appraiserexp", "task-usagedata", "task-sustainability" };
        var standard = minimum.Concat(new[] { "trackprogs", "edgebg", "searchweb", "highlights", "folderdiscovery", "endtask" }).ToArray();
        var advanced = standard.Concat(new[] { "widgets", "news", "copilot", "recall", "appsai", "edgeai", "aifabric", "nostoresearch", "oldstart", "startwebview", "classicmenu" }).ToArray();
        return new() { ["Mínimo"] = minimum, ["Estándar"] = standard, ["Avanzado"] = advanced };
    }

    /// <summary>The preset with that name, in any case and with or without accents: it is also typed in a console.</summary>
    public static string[]? Preset(string name) => Presets.FirstOrDefault(p =>
        string.Compare(p.Key, name, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0).Value;

    public static SystemTweak Get(string id) => Every.First(t => t.Id == id);
}
