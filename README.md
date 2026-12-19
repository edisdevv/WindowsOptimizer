# Windows Optimizer

Aplicación de escritorio nativa para Windows 10/11 que permite optimizar el sistema mediante la administración de servicios innecesarios y la reducción de telemetría.

## Características Principales

- **Dashboard**: Información del sistema, estado de optimización y acciones rápidas
- **Administrador de Servicios**: Visualiza, filtra y modifica servicios de Windows con categorización de seguridad
- **Privacidad y Telemetría**: Controla diagnósticos, ID de publicidad, sugerencias, permisos de apps y tareas de telemetría
- **Restauración**: Copias de seguridad, puntos de restauración del sistema e historial de cambios
- **Seguridad**: Detección de admin, confirmaciones, validación de servicios críticos, rollback automático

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
│       ├── Styles/                     # Estilos Fluent Design (Colors, Brushes, Fonts, Controls, Animations)
│       ├── Converters/                 # Convertidores de binding
│       ├── Services/                   # Servicios de UI (Navigation, Dialog, Theme)
│       └── Assets/                     # Recursos (iconos, imágenes)
├── tests/
├── docs/
└── build/
```

## Tecnologías

- **.NET 8** (Windows) - Framework moderno, single-file deployment
- **WPF** - UI nativa madura, compatible Win10/Win11
- **CommunityToolkit.Mvvm** - MVVM source generators
- **Microsoft.Extensions.DependencyInjection** - DI container
- **System.ServiceProcess.ServiceController** - Administración de servicios
- **System.Management (WMI)** - Información del sistema y restore points
- **Microsoft.Win32.Registry** - Acceso al registro de Windows

## Requisitos

- Windows 10 (1809+) o Windows 11
- .NET 8 Runtime (o self-contained)
- Permisos de administrador para funciones de optimización

## Compilación

```bash
# Restaurar paquetes
dotnet restore WindowsOptimizer.sln

# Compilar Debug
dotnet build WindowsOptimizer.sln --configuration Debug

# Compilar Release
dotnet build WindowsOptimizer.sln --configuration Release

# Publicar single-file
dotnet publish src/WindowsOptimizer.App/WindowsOptimizer.App.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

## Estructura de Datos

Los datos se almacenan en `%LOCALAPPDATA%\WindowsOptimizer\`:
- `Backups\` - Copias de seguridad JSON (servicios, privacidad, completas)
- `Logs\changelog.json` - Historial de cambios (máx 10,000 entradas)

## Seguridad

- ✅ Detección automática de permisos de administrador
- ✅ Solicitud de elevación UAC cuando es necesario
- ✅ Confirmación antes de cada modificación
- ✅ Backup automático de configuración original
- ✅ Lista de servicios críticos protegidos (RPC, Defender, Update, Audio, Red, etc.)
- ✅ Validación antes de modificar cualquier servicio
- ✅ Rollback completo desde copias de seguridad
- ✅ No scripts externos, no comandos arbitrarios, no telemetría propia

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

## Roadmap MVP → v1.0

### MVP (Actual)
- [x] Detección Windows 10/11
- [x] Dashboard básico
- [x] Listado y administración de servicios
- [x] Configuraciones de privacidad/telemetría
- [x] Backup/restore de cambios
- [x] Puntos de restauración
- [x] Historial de cambios

### Próximas versiones
- [ ] Desinstalador de apps preinstaladas (bloatware)
- [ ] Optimizador de inicio (Task Manager startup)
- [ ] Limpieza de disco avanzada
- [ ] Perfiles de optimización (Gaming, Trabajo, Mínimo)
- [ ] Programador de tareas automático
- [ ] Exportar/importar perfiles
- [ ] Línea de comandos (CLI)
- [ ] Tests unitarios e integración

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