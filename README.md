# LagOS

Aplicación de escritorio nativa para Windows 10 que permite optimizar el sistema mediante la administración de servicios innecesarios y la reducción de telemetría.

**Descarga:** [LagOS v1.5.0](https://github.com/edisdevv/WindowsOptimizer/releases/latest)

> **Estado del proyecto:** la v1.5.0 es la última versión. No habrá otra a no ser que llegue una propuesta por [Instagram](https://instagram.com/edisonlagoss) o un pull request.

## Características Principales

- **Dashboard**: Información del sistema y atajos de optimización (completa, servicios, privacidad)
- **Modo guiado**: 16 preguntas para preparar el equipo a tu gusto. Nada cambia hasta aceptar el resumen
- **Administrador de Servicios**: Visualiza, filtra y modifica servicios de Windows con categorización de seguridad
- **Privacidad y Telemetría**: Controla diagnósticos, ID de publicidad, sugerencias, permisos de apps y tareas de telemetría
- **Restauración**: «Deshacer todo» devuelve cada cambio a como estaba antes de LagOS. También copias de seguridad, puntos de restauración del sistema (con opción de volver a uno) e historial de cambios
- **Almacenamiento**: Desinstalador de programas, con el icono de cada uno, que borra también sus restos y muestra el espacio liberado, y limpieza de caché
- **Apps de la Tienda**: Quita las apps que Microsoft trae de fábrica y vuelve a instalarlas
- **Inicio de Windows**: Elige qué programas se abren al encender
- **Información**: CPU, GPU, RAM y disco en tiempo real
- **Perfiles**: Gaming y Trabajo. Desactivan servicios y aplican ajustes (plan de energía, prioridad de juegos, tareas de telemetría…). «Revertir» los devuelve a como estaban, y puedes ver los comandos
- **Ajustes avanzados**: 110 ajustes reversibles (IA y Widgets, debloat, telemetría, barra de tareas, Explorador, energía, rendimiento, red y DNS), con preajustes, buscador y los comandos a la vista
- **Herramientas**: Ajustes de Windows reversibles, reparaciones (SFC, DISM, red) y accesos a paneles clásicos
- **Programas**: Instalación de programas populares con winget
- **Programador**: Tareas automáticas (borrar caché, crear punto de restauración, reaplicar tus ajustes tras una actualización grande de Windows) cada día, cada lunes o domingo, o al iniciar sesión, con el Programador de tareas de Windows. También se pueden lanzar a mano con `LagOS.exe --auto cache`, `--auto restorepoint` o `--auto reapply`
- **Línea de comandos**: `LagOS.exe --apply C:\ajustes.json` (o `minimo`, `estandar`, `avanzado`) activa esos ajustes sin abrir la ventana. No pregunta nada, ni siquiera por los ajustes con aviso
- **Seguridad**: Detección de admin, confirmaciones, validación de servicios críticos, rollback automático
- **Aviso de versión nueva**: al abrir consulta GitHub y avisa si hay una más reciente. No envía datos del equipo
- **Actualizar programas**: lista lo que tiene versión nueva en winget y lo actualiza uno a uno o todo
- **Analizador de espacio**: carpetas y archivos grandes del disco de Windows
- **Limpieza con vista previa**: elige qué borrar viendo cuánto ocupa cada categoría
- **Salud de discos**: estado, temperatura, desgaste y horas, cuando el disco los informa
- **Drivers**: copia de seguridad y retirada de versiones antiguas con `pnputil`
- **Modo juego**: aplica el perfil Gaming al abrir un juego y lo revierte al cerrarlo, con LagOS abierto

## Capturas

**Dashboard**

![Dashboard](docs/screenshots/dashboard.png)

**Modo guiado**

![Modo guiado](docs/screenshots/modo-guiado.png)

**Perfiles**

![Perfiles](docs/screenshots/perfiles.png)

**Modo juego**

![Modo juego](docs/screenshots/modo-juego.png)

**Servicios**

![Servicios](docs/screenshots/servicios.png)

**Privacidad**

![Privacidad](docs/screenshots/privacidad.png)

**Restaurar**

![Restaurar](docs/screenshots/restaurar.png)

**Almacenamiento**

![Almacenamiento](docs/screenshots/almacenamiento.png)

**Analizador de espacio**

![Analizador de espacio](docs/screenshots/analizador.png)

**Limpieza**

![Limpieza](docs/screenshots/limpieza.png)

**Apps de la Tienda**

![Apps de la Tienda](docs/screenshots/apps-tienda.png)

**Inicio de Windows**

![Inicio de Windows](docs/screenshots/inicio.png)

**Información**

![Información](docs/screenshots/informacion.png)

**Salud de discos**

![Salud de discos](docs/screenshots/salud-discos.png)

**Ajustes avanzados**

![Ajustes avanzados](docs/screenshots/ajustes-avanzados.png)

**Herramientas**

![Herramientas](docs/screenshots/herramientas.png)

**Drivers**

![Drivers](docs/screenshots/drivers.png)

**Programas**

![Programas](docs/screenshots/programas.png)

**Programador**

![Programador](docs/screenshots/programador.png)

**Configuración**

![Configuración](docs/screenshots/configuracion.png)

## Avisos importantes

- **Windows SmartScreen:** el ejecutable no está firmado digitalmente, así que Windows puede mostrar "editor desconocido". Pulsa "Más información" → "Ejecutar de todas formas". Puedes compilarlo tú mismo desde el código fuente.
- **Compatibilidad:** compatible con Windows 10.
- **Pruebas:** las pruebas automáticas cubren los ajustes, el inicio, el modo guiado y la traducción; el resto se ha comprobado manualmente. Crea siempre un punto de restauración antes de aplicar cambios.

## Arquitectura

```
WindowsOptimizer/
├── src/
│   ├── WindowsOptimizer.Core/          # Biblioteca de lógica de negocio
│   │   ├── Models/                     # Modelos de datos (ServiceInfo, PrivacySetting, etc.)
│   │   ├── Services/                   # Implementaciones (ServiceManager, PrivacyManager, etc.)
│   │   ├── Infrastructure/             # Interfaces (IServiceManager, IPrivacyManager, etc.)
│   │   └── Extensions/                 # DI extensions
│   └── WindowsOptimizer.App/           # Aplicación WPF
│       ├── Views/                      # Vistas XAML (Dashboard, Services, Privacy, Restore, Settings)
│       ├── ViewModels/                 # ViewModels MVVM
│       ├── Styles/                     # Estilos (Brushes, Fonts, Controls, Animations)
│       ├── Converters/                 # Convertidores de binding
│       ├── Services/                   # Servicios de UI (Navigation, Dialog, Theme)
│       └── Assets/                     # Recursos (iconos, imágenes)
├── tests/
├── docs/
└── build/
```

## Tecnologías

- **.NET 8** (Windows) - Framework moderno, single-file deployment
- **WPF** - UI nativa madura, compatible con Windows 10
- **CommunityToolkit.Mvvm** - MVVM source generators
- **Microsoft.Extensions.DependencyInjection** - DI container
- **System.ServiceProcess.ServiceController** - Administración de servicios
- **System.Management (WMI)** - Información del sistema y restore points
- **Microsoft.Win32.Registry** - Acceso al registro de Windows

## Requisitos

- Windows 10 (1809 o superior), 64 bits
- La Release ya incluye .NET (no hace falta instalarlo). Para compilar desde el código: SDK de .NET 8
- Permisos de administrador para funciones de optimización

## Novedades de la v1.1.0

- **Perfiles** Gaming y Trabajo: servicios y ajustes con PowerShell y comandos CLI, con botón Revertir
- **Programador**: tareas automáticas de caché y punto de restauración con el Programador de tareas de Windows (`LagOS.exe --auto cache`)
- **Herramientas**: aviso de reinicio con botón "Reiniciar el equipo"
- El ejecutable ahora se llama `LagOS.exe`
- LagOS siempre se abre como administrador (Windows muestra el aviso de UAC al iniciarla)
- Corrección: servicios con la clave del registro protegida (por ejemplo TrkWks) ya se pueden desactivar y reactivar

## Novedades de la v1.2.0

- **Modo guiado**: 16 preguntas; nada cambia hasta aceptar el resumen, y al terminar ofrece reiniciar el equipo
- **Aplicar y reiniciar**: botón visible en toda la app que aplica lo marcado en Modo guiado, Servicios y Apps de la Tienda (preguntando antes) y después ofrece reiniciar el equipo
- **Apps de la Tienda**: quita las apps de fábrica y vuelve a instalarlas
- **Inicio de Windows**: activa o desactiva los programas que se abren al encender
- **Ajustes avanzados**: 110 ajustes de IA y Widgets, debloat de Edge/Brave/OneDrive, telemetría, barra de tareas e Inicio, apariencia, Explorador, sistema y energía (hibernación, suspensión, almacenamiento reservado, WPBT, copia del registro…), rendimiento y juegos, drivers, red, DNS y características de Windows. Al apagar un ajuste vuelve el valor anterior
- **Ajustes avanzados, buscador y archivo**: busca un ajuste por palabras, exporta los que tienes encendidos e impórtalos en otro equipo. Importar solo enciende ajustes y antes muestra la lista
- **Ajustes avanzados, preajustes**: Mínimo, Estándar y Avanzado activan varios ajustes a la vez, ninguno con aviso. Una casilla muestra los comandos de cada ajuste
- **DNS**: ocho servidores para elegir, con consultas cifradas en Windows 11. «Buscar el DNS más rápido» mide cuatro y te dice cuál responde antes
- **Línea de comandos**: `LagOS.exe --apply` activa los ajustes de un archivo o de un preajuste
- **Servicios**: 13 servicios más en el catálogo, entre ellos los de actualización de Edge
- **Configuración**: tema que sigue a Windows y tamaño de la interfaz (90 a 125 %)
- **Inglés**: la app sigue el idioma de Windows; se cambia en Configuración → Idioma
- **Herramientas**: limpieza de disco, restablecer Windows Update y AutoLogon
- **Programas**: catálogo ampliado a 169, con buscador
- Corrección: los puntos de restauración se crean aunque haya otro reciente o la protección del sistema esté apagada (LagOS la activa)
- Corrección: el plan de máximo rendimiento ya no se duplica cada vez que se aplica
- Corrección: al desinstalar ya no se borran carpetas compartidas con otros programas (Steam, Office, .minecraft)
- Corrección: limpiar la caché ya no sigue enlaces ni uniones de carpetas
- Corrección: apagar el ajuste del perfil de PowerShell conserva tus tildes y la codificación del archivo
- Corrección: los mensajes largos tienen barra de desplazamiento y los botones siempre se ven
- Corrección: los lectores de pantalla ya dicen el nombre de botones, interruptores y buscadores
- Corrección: las páginas se bloquean mientras trabajan y avisan si no logran cargar

## Novedades de la v1.3.0

- **Deshacer todo** (Restaurar): devuelve servicios, ajustes, perfiles, privacidad y programas de inicio a como estaban antes de LagOS. No recupera apps desinstaladas ni archivos borrados
- **Reaplicar tus ajustes** (Programador): después de una actualización grande de Windows, vuelve a aplicar lo que la actualización haya cambiado y te avisa. Respeta lo que hayas cambiado tú
- **Modo guiado**: una notificación de Windows avisa cuando termina
- **Nueva apariencia**: colores del logo en los temas oscuro y claro, y menú más compacto
- **Perfiles**: «Revertir» devuelve cada ajuste a como lo tenías, en vez de poner el valor de fábrica
- **DNS**: al apagar un servidor vuelve el DNS que tenías
- Al actualizar LagOS se conservan el tema, el idioma y el tamaño de la interfaz si dejas el nuevo `LagOS.exe` en la misma carpeta que el anterior

«Deshacer todo» no conoce algunos cambios hechos con la versión 1.2.0 o anteriores: los de Perfiles, Privacidad y Herramientas, y los ajustes que solo usan comandos.

## Novedades de la v1.4.0

- **Modo guiado**: las preguntas ya no salen vacías. Lo que ya está aplicado, desactivado o quitado del inicio se muestra en gris
- **Modo guiado**: si no se pueden leer las apps instaladas se muestra el error
- **Aviso al abrir LagOS**: un recuadro con botones para dar una estrella en GitHub y seguirme en Instagram. Se cierra solo a los 10 segundos

## Novedades de la v1.5.0

- **Iconos en Almacenamiento**: cada programa instalado muestra su logo
- **Analizador de espacio**: carpetas y archivos grandes del disco de Windows
- **Limpieza con vista previa**: eliges qué borrar viendo cuánto ocupa. Añade la caché de navegadores y las descargas de Windows Update, desmarcadas por defecto
- **Salud de discos**: estado, temperatura, desgaste y horas encendido
- **Drivers**: copia de seguridad y borrado de versiones antiguas
- **Modo juego automático**: aplica el perfil Gaming al abrir un juego y lo revierte al cerrarlo, con LagOS abierto
- **Actualizar programas**: lo que tiene versión nueva en winget, uno a uno o todo
- **Aviso de versión nueva**: al abrir, LagOS consulta GitHub y avisa si hay una más reciente
- **Barra lateral**: las funciones nuevas tienen su propia sección

## Compilación

```bash
# Restaurar paquetes
dotnet restore WindowsOptimizer.sln

# Compilar Debug
dotnet build WindowsOptimizer.sln --configuration Debug

# Compilar Release
dotnet build WindowsOptimizer.sln --configuration Release

# Publicar single-file
dotnet publish src/WindowsOptimizer.App/WindowsOptimizer.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
```

## Estructura de Datos

Los datos se almacenan en `%LOCALAPPDATA%\WindowsOptimizer\`:
- `Backups\` - Copias de seguridad JSON (servicios, privacidad, completas)
- `Logs\changelog.json` - Historial de cambios (máx 10,000 entradas)
- `disabled-services.json` y `tweak-originals.json` - Valores anteriores, para poder revertir. No los borres

## Seguridad

- ✅ Detección automática de permisos de administrador
- ✅ Solicitud de elevación UAC cuando es necesario
- ✅ Confirmación antes de cada modificación
- ✅ Backup automático de configuración original
- ✅ Lista de servicios críticos protegidos (RPC, Defender, Update, Audio, Red, etc.)
- ✅ Validación antes de modificar cualquier servicio
- ✅ Rollback completo desde copias de seguridad
- ✅ Sin telemetría propia. LagOS no se conecta a la red por su cuenta, solo cuando tú lo pides: "Buscar el DNS más rápido" (mide Cloudflare, Google, Quad9 y OpenDNS), instalar programas o apps, y las reparaciones o características que Windows descarga. Los únicos comandos externos son los de Herramientas (SFC, DISM, netsh, winget), que tú lanzas y ves en una consola, los de Perfiles (PowerShell, reg, powercfg), que puedes leer en la propia sección antes de aplicarlos, los de Ajustes avanzados, Modo guiado y Apps de la Tienda (PowerShell), que se ejecutan al cambiar un ajuste o quitar una app, y las tareas que tú programas en el Programador (carpeta LagOS del Programador de tareas de Windows)

## Categorías de Servicios

| Categoría | Descripción | Acción por defecto |
|-----------|-------------|-------------------|
| **Seguro** | Prescindibles (Xbox, Fax, RemoteRegistry, Mapas) | Desactivar |
| **Opcional** | Según uso (SysMain, Impresión, Bluetooth, etc.) | Manual |
| **No recomendado** | Importantes (Windows Search, Temas, Defender ATP) | Mantener |
| **Crítico** | Esenciales (RPC, Audio, Red, Defender, Update) | **Bloqueado** |

## Configuraciones de Privacidad

- Nivel de telemetría (Security/Basic/Enhanced/Full)
- Experiencias personalizadas
- ID de publicidad
- Sugerencias en Inicio/Configuración
- Historial de actividades (Timeline)
- Permisos de apps (Ubicación, Cámara, Micrófono, Contactos, Calendario, Email, SMS, Radios)
- Servicios de telemetría (DiagTrack, Wecsvc, Dmwappushsvc)
- Tareas programadas (CEIP, AIT, ProgramDataUpdater)
- SmartScreen

## Ideas sin hacer

- Exportar/importar perfiles
- Línea de comandos (CLI) completa (ya existen `LagOS.exe --auto cache|restorepoint|reapply` y `--apply <archivo|preajuste>`)

## Licencia

MIT License - Ver archivo LICENSE

## Contribuir

1. Fork del repositorio
2. Crear rama feature (`git checkout -b feature/nueva-funcionalidad`)
3. Commit cambios (`git commit -am 'Add: nueva funcionalidad'`)
4. Push a la rama (`git push origin feature/nueva-funcionalidad`)
5. Crear Pull Request

## Advertencia

> **Esta aplicación modifica configuraciones del sistema Windows. Úsala bajo tu propia responsabilidad. Siempre crea un punto de restauración antes de aplicar cambios. El autor no se hace responsable de daños al sistema, pérdida de datos o inestabilidad causados por el uso de esta herramienta.**