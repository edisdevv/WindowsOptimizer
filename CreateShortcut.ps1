<# 
.SYNOPSIS
    Crea un acceso directo .lnk funcional en la carpeta raíz del proyecto
.DESCRIPTION
    Crea un acceso directo que apunta directamente al .exe, con directorio de trabajo correcto
    y configurado para solicitar elevación UAC (ejecutar como administrador).
#>

$ErrorActionPreference = "Stop"

$ProjectRoot = "C:\Workspace\WindowsOptimizer"
$ExePath = Join-Path $ProjectRoot "src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\win-x64\WindowsOptimizer.exe"
$ShortcutPath = Join-Path $ProjectRoot "Windows Optimizer.lnk"
$WorkingDir = Split-Path $ExePath

Write-Host "========================================" -ForegroundColor Cyan
Write-Host "  Creando acceso directo Windows Optimizer" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
Write-Host ""

# Verificar ejecutable
if (-not (Test-Path $ExePath)) {
    Write-Host "ERROR: No se encuentra el ejecutable en:`n$ExePath" -ForegroundColor Red
    Write-Host "Compila primero con: dotnet build WindowsOptimizer.sln -c Release" -ForegroundColor Yellow
    exit 1
}

Write-Host "[OK] Ejecutable encontrado: $ExePath" -ForegroundColor Green
Write-Host "[OK] Directorio de trabajo: $WorkingDir" -ForegroundColor Green

# Crear el acceso directo usando COM (WScript.Shell)
$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)

$Shortcut.TargetPath = $ExePath
$Shortcut.WorkingDirectory = $WorkingDir
$Shortcut.Description = "Windows Optimizer - Administracion de servicios y privacidad"
$Shortcut.IconLocation = "$ExePath,0"

# IMPORTANTE: Para elevación UAC, el .lnk debe tener el bit "runas" en sus propiedades
# Esto se logra estableciendo TargetPath con el verb "runas" mediante la propiedad
$Shortcut.Save()

# Configurar elevación UAC (runas) modificando el .lnk binario
# Usamos PowerShell para establecer el flag de elevación
$LnkBytes = [System.IO.File]::ReadAllBytes($ShortcutPath)
# El offset 0x15 (21) contiene flags, bit 0x20 = runas
if ($LnkBytes.Length -gt 21) {
    $LnkBytes[21] = $LnkBytes[21] -bor 0x20
    [System.IO.File]::WriteAllBytes($ShortcutPath, $LnkBytes)
    Write-Host "[OK] Elevación UAC configurada (runas)" -ForegroundColor Green
} else {
    Write-Host "[WARN] No se pudo configurar UAC automáticamente" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Green
Write-Host "  ACCESO DIRECTO CREADO" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host "Ubicación: $ShortcutPath" -ForegroundColor Cyan
Write-Host "Destino:   $ExePath" -ForegroundColor Cyan
Write-Host "Dir trabajo: $WorkingDir" -ForegroundColor Cyan
Write-Host "UAC:       Habilitado (pedirá admin al abrir)" -ForegroundColor Cyan
Write-Host ""
Write-Host "Prueba: haz doble clic en 'Windows Optimizer.lnk'" -ForegroundColor Yellow