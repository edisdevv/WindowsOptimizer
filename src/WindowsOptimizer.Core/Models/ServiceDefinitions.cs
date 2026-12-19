namespace WindowsOptimizer.Core.Models;

public static class KnownServices
{
    public static readonly IReadOnlyList<ServiceDefinition> Definitions = new List<ServiceDefinition>
    {
        new(
            "XblGameSave",
            "Xbox Live Game Save",
            "Sincroniza los juegos guardados en la nube de Xbox Live. Si no usas juegos de Xbox, se puede desactivar.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas juegos de Xbox ni sincronización en la nube de juegos guardados."
        ),
        new(
            "XblAuthManager",
            "Xbox Live Auth Manager",
            "Administra la autenticación de Xbox Live. Necesario solo si usas servicios de Xbox.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas cuenta de Xbox ni servicios de Xbox Live."
        ),
        new(
            "XboxGipSvc",
            "Xbox Game Input",
            "Admite la entrada de controladores de Xbox. Solo necesario para gaming con mandos Xbox.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas mandos de Xbox en el PC."
        ),
        new(
            "XboxNetApiSvc",
            "Xbox Networking Service",
            "Proporciona compatibilidad de red para juegos de Xbox. Solo para funciones de red de Xbox.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas funciones de red de Xbox (Game Bar, Party Chat, etc.)."
        ),
        new(
            "Fax",
            "Fax",
            "Permite enviar y recibir faxes. Obsoleto en la mayoría de entornos modernos.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas funcionalidad de fax en el equipo."
        ),
        new(
            "RemoteRegistry",
            "Remote Registry",
            "Permite a usuarios remotos modificar el registro. Riesgo de seguridad si no se necesita.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No necesitas acceso remoto al registro de Windows."
        ),
        new(
            "MapsBroker",
            "Downloaded Maps Manager",
            "Administra mapas descargados para uso sin conexión. Poco usado en escritorio.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas mapas sin conexión de Windows Maps."
        ),
        new(
            "lfsvc",
            "Geolocation Service",
            "Proporciona ubicación geográfica a aplicaciones. Relacionado con mapas y clima.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas apps que requieran ubicación (Mapas, Clima, etc.)."
        ),
        new(
            "DiagTrack",
            "Connected User Experiences and Telemetry",
            "Recopila datos de diagnóstico y uso para Microsoft. Controlable vía configuración de privacidad.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "Prefieres limitar telemetría al mínimo (nivel Security/Basic)."
        ),
        new(
            "WMPNetworkSvc",
            "Windows Media Player Network Sharing Service",
            "Comparte bibliotecas de Windows Media Player en red. Innecesario si no usas WMP.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas Windows Media Player ni compartes medios en red."
        ),
        new(
            "PrintWorkflowUserSvc_",
            "Print Workflow User Service",
            "Admite flujos de trabajo de impresión modernos. Solo para impresoras compatibles.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas impresoras con flujos de trabajo modernos (IPP/USB moderno)."
        ),
        new(
            "RetailDemo",
            "Retail Demo Service",
            "Ejecuta modo demo en equipos de tienda. Innecesario en equipos personales.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "Equipo personal, no de demostración en tienda."
        ),
        new(
            "DMWappushService",
            "WAP Push Message Routing Service",
            "Enruta mensajes WAP Push. Heredado, usado por algunas apps móviles antiguas.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "No usas apps que requieran WAP Push (muy raro en escritorio)."
        ),
        new(
            "PimIndexMaintenanceService",
            "Contact Data Indexing Service",
            "Indexa contactos para búsqueda. Parte de la plataforma de contactos de Windows.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas la app Contactos ni búsqueda de contactos del sistema."
        ),
        new(
            "UserDataSvc_",
            "User Data Access Service",
            "Proporciona acceso a datos de usuario (contactos, calendario, email) a apps.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas apps UWP que accedan a contactos/calendario/email del sistema."
        ),
        new(
            "UnistoreSvc_",
            "Unistore Synchronization Service",
            "Sincroniza datos de apps UWP (contactos, calendario, email).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas apps UWP de Mail, Calendario, Contactos."
        ),
        new(
            "WpnUserService_",
            "Windows Push Notifications User Service",
            "Canal de notificaciones push para apps UWP. Necesario para notificaciones de apps Store.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No necesitas notificaciones push de apps de Microsoft Store."
        ),
        new(
            "SysMain",
            "SysMain (Superfetch)",
            "Precarga apps frecuentes en RAM. En SSD moderno, impacto mínimo o negativo.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "Tienes SSD NVMe/SATA y quieres reducir escrituras en disco."
        ),
        new(
            "HomeGroupListener",
            "HomeGroup Listener",
            "Escucha eventos de HomeGroup. HomeGroup eliminado en Windows 10 1803+.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "HomeGroup ya no existe en Windows 10/11 modernos."
        ),
        new(
            "HomeGroupProvider",
            "HomeGroup Provider",
            "Proporciona recursos de HomeGroup. Obsoleto.",
            ServiceOptimizationCategory.SafeToDisable,
            ServiceRecommendation.Disable,
            "HomeGroup ya no existe en Windows 10/11 modernos."
        ),
        new(
            "SensorService",
            "Sensor Monitoring Service",
            "Monitoriza sensores de hardware (luz, proximidad, orientación). Portátiles/tablets.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "Equipo de escritorio sin sensores de luz/proximidad/orientación."
        ),
        new(
            "Sense",
            "Windows Defender Advanced Threat Protection",
            "Parte de Microsoft Defender ATP. Necesario en Enterprise con ATP activado.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Parte de la protección avanzada de Defender. No desactivar en entornos gestionados."
        ),
        new(
            "WSearch",
            "Windows Search",
            "Indexa archivos para búsqueda rápida. Desactivar rompe búsqueda del Explorador/Inicio.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Esencial para búsqueda de Windows, Inicio, Explorador de archivos."
        ),
        new(
            "Themes",
            "Themes",
            "Administra temas visuales. Desactivar rompe personalización y modo oscuro.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para temas, modo oscuro, acentos de color, fondo de pantalla."
        ),
        new(
            "AudioSrv",
            "Windows Audio",
            "Servicio de audio principal. Imprescindible para sonido.",
            ServiceOptimizationCategory.Critical,
            ServiceRecommendation.KeepAsIs,
            "Crítico: sin audio no funciona sonido del sistema ni apps."
        ),
        new(
            "RpcSs",
            "Remote Procedure Call (RPC)",
            "Núcleo de comunicación entre procesos. El sistema no arranca sin él.",
            ServiceOptimizationCategory.Critical,
            ServiceRecommendation.KeepAsIs,
            "CRÍTICO: Windows no funciona sin RPC. Nunca modificar."
        ),
        new(
            "wuauserv",
            "Windows Update",
            "Gestiona actualizaciones de Windows. Desactivar impide actualizaciones de seguridad.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Importante para seguridad. Solo pausar temporalmente si es necesario."
        ),
        new(
            "WinDefend",
            "Windows Defender Antivirus Service",
            "Protección antivirus en tiempo real. Desactivar deja el sistema sin AV.",
            ServiceOptimizationCategory.Critical,
            ServiceRecommendation.KeepAsIs,
            "CRÍTICO: Protección antimalware en tiempo real. Nunca desactivar."
        ),
        new(
            "EventLog",
            "Windows Event Log",
            "Registra eventos del sistema y apps. Esencial para diagnóstico y seguridad.",
            ServiceOptimizationCategory.Critical,
            ServiceRecommendation.KeepAsIs,
            "CRÍTICO: Sin logs no hay auditoría, diagnóstico ni seguridad."
        ),
        new(
            "PlugPlay",
            "Plug and Play",
            "Gestiona detección y configuración de hardware. El sistema no funciona sin él.",
            ServiceOptimizationCategory.Critical,
            ServiceRecommendation.KeepAsIs,
            "CRÍTICO: Gestión de hardware, drivers, dispositivos USB, etc."
        ),
        new(
            "Dnscache",
            "DNS Client",
            "Cachea respuestas DNS. Desactivar ralentiza resolución de nombres.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Mejora rendimiento de red. Solo desactivar si usas DNS local propio."
        ),
        new(
            "Dhcp",
            "DHCP Client",
            "Obtiene dirección IP automáticamente. Necesario en redes DHCP.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Esencial para conectividad de red automática (IP, DNS, gateway)."
        ),
        new(
            "LanmanWorkstation",
            "Workstation",
            "Cliente de red SMB. Necesario para acceder a carpetas compartidas.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para acceder a recursos de red (NAS, servidores, compartidos)."
        ),
        new(
            "LanmanServer",
            "Server",
            "Servidor de archivos SMB. Necesario si compartes carpetas/impresoras.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No compartes carpetas ni impresoras en red local."
        ),
        new(
            "TermService",
            "Remote Desktop Services",
            "Permite conexiones de Escritorio Remoto (RDP).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas Escritorio Remoto (RDP) para conectar a este equipo."
        ),
        new(
            "UmRdpService",
            "Remote Desktop UserMode Port Redirector",
            "Redirección de puertos para RDP. Parte de Remote Desktop.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas Escritorio Remoto ni redirección de dispositivos por RDP."
        ),
        new(
            "SessionEnv",
            "Remote Desktop Configuration",
            "Configuración de sesiones de Escritorio Remoto.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas Escritorio Remoto en este equipo."
        ),
        new(
            "WbioSrvc",
            "Windows Biometric Service",
            "Soporte para lectores de huella/rostro (Windows Hello).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas Windows Hello (huella, reconocimiento facial, PIN biométrico)."
        ),
        new(
            "Wcmsvc",
            "Windows Connection Manager",
            "Gestiona conexiones de red (WiFi, Ethernet, VPN, datos móviles).",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Esencial para conectividad de red moderna (WiFi, VPN, Ethernet)."
        ),
        new(
            "WlanSvc",
            "WLAN AutoConfig",
            "Configuración automática de WiFi. Necesario para redes inalámbricas.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "CRÍTICO si usas WiFi. Solo desactivar en PC solo Ethernet sin WiFi."
        ),
        new(
            "WwanSvc",
            "WWAN AutoConfig",
            "Configuración automática de datos móviles (4G/5G).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No tienes módem 4G/5G ni usas datos móviles en este equipo."
        ),
        new(
            "BthAvctpSvc",
            "Bluetooth AVCTP Service",
            "Control remoto Bluetooth (play/pause/volumen en auriculares).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas auriculares Bluetooth con controles multimedia."
        ),
        new(
            "bthserv",
            "Bluetooth Support Service",
            "Soporte general de Bluetooth. Desactivar rompe todos los dispositivos BT.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas ningún dispositivo Bluetooth (ratón, teclado, auriculares, móvil)."
        ),
        new(
            "DevicesFlowUserSvc_",
            "Devices Flow User Service",
            "Sincronización de dispositivos y 'Continuar en el PC' (Your Phone).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas la app 'Tu Teléfono' / 'Phone Link' ni sincronización entre dispositivos."
        ),
        new(
            "ClipSVC",
            "Client License Service",
            "Licencias de apps de Microsoft Store. Necesario para apps UWP compradas.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para que funcionen apps de Microsoft Store con licencia."
        ),
        new(
            "AppXSvc",
            "AppX Deployment Service",
            "Despliegue de apps UWP/MSIX. Desactivar rompe instalación de apps Store.",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para instalar/actualizar apps de Microsoft Store."
        ),
        new(
            "StateRepository",
            "State Repository Service",
            "Almacena estado de apps UWP (tiles, notificaciones, configuración).",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para tiles dinámicos, notificaciones, estado de apps UWP."
        ),
        new(
            "TimeBrokerSvc",
            "Time Broker Service",
            "Gestiona permisos de apps en segundo plano (acceso a ubicación, micrófono, etc.).",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para modelo de permisos de privacidad de apps UWP."
        ),
        new(
            "CDPUserSvc_",
            "Connected Devices Platform User Service",
            "Plataforma de dispositivos conectados (Timeline, Near Share, Your Phone).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas Timeline, Compartir cerca (Nearby Share) ni Tu Teléfono."
        ),
        new(
            "PimIndexMaintenanceService_",
            "PIM Index Maintenance Service",
            "Mantenimiento de índice de información personal (contactos, citas).",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No usas apps de Contactos, Calendario, Mail del sistema."
        ),
        new(
            "WerSvc",
            "Windows Error Reporting Service",
            "Envía informes de errores a Microsoft. Útil para estabilidad del ecosistema.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "No quieres enviar informes de errores automáticamente a Microsoft."
        ),
        new(
            "wscsvc",
            "Windows Security Center",
            "Centro de seguridad (estado de AV, firewall, protección).",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Necesario para que Seguridad de Windows muestre estado correcto."
        ),
        new(
            "SecurityHealthService",
            "Windows Security Service",
            "Servicio de seguridad de Windows (protección, cuenta, red, apps).",
            ServiceOptimizationCategory.NotRecommended,
            ServiceRecommendation.KeepAsIs,
            "Núcleo de la app Seguridad de Windows. No desactivar."
        ),
        new(
            "SEMgrSvc",
            "Windows Security Center (Legacy)",
            "Versión legacy del centro de seguridad. Puede estar inactivo en Win11.",
            ServiceOptimizationCategory.Optional,
            ServiceRecommendation.SetToManual,
            "Servicio legacy, reemplazado por SecurityHealthService en Windows 11."
        ),
    };

    public static ServiceDefinition? GetDefinition(string serviceName)
    {
        return Definitions.FirstOrDefault(d => d.Name.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
    }
}

public record ServiceDefinition(
    string Name,
    string DisplayName,
    string Description,
    ServiceOptimizationCategory Category,
    ServiceRecommendation Recommendation,
    string RecommendationReason
);