@echo off
chcp 65001 >nul
title Windows Optimizer - Publicar Single-File

echo ========================================
echo  Windows Optimizer - Publicar Standalone
echo ========================================
echo.

cd /d "%~dp0"

echo [1/3] Restaurando dependencias...
dotnet restore WindowsOptimizer.sln
if errorlevel 1 (
    echo ERROR: Fallo al restaurar dependencias
    pause
    exit /b 1
)

echo.
echo [2/3] Compilando en Release...
dotnet build WindowsOptimizer.sln -c Release --no-restore
if errorlevel 1 (
    echo ERROR: Fallo en la compilacion
    pause
    exit /b 1
)

echo.
echo [3/3] Publicando single-file...
dotnet publish src\WindowsOptimizer.App\WindowsOptimizer.App.csproj ^
  -c Release -r win-x64 ^
  --self-contained false ^
  -p:PublishSingleFile=true ^
  -p:PublishReadyToRun=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o .\publish

if errorlevel 1 (
    echo ERROR: Fallo en la publicacion
    pause
    exit /b 1
)

echo.
echo ========================================
echo  PUBLICACION EXITOSA
echo ========================================
echo.
echo Ejecutable standalone en:
echo   .\publish\WindowsOptimizer.exe
echo.
echo Este archivo es portable y no requiere .NET instalado.
echo Puedes copiarlo a cualquier equipo Windows 10/11 x64.
echo.
pause