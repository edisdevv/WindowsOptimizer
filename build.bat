@echo off
chcp 65001 >nul
title Windows Optimizer - Build Only

echo ========================================
echo  Windows Optimizer - Compilacion Release
echo ========================================
echo.

cd /d "%~dp0"

echo [1/2] Restaurando dependencias...
dotnet restore WindowsOptimizer.sln
if errorlevel 1 (
    echo ERROR: Fallo al restaurar dependencias
    pause
    exit /b 1
)

echo.
echo [2/2] Compilando en Release...
dotnet build WindowsOptimizer.sln -c Release --no-restore
if errorlevel 1 (
    echo ERROR: Fallo en la compilacion
    pause
    exit /b 1
)

echo.
echo ========================================
echo  COMPILACION EXITOSA
echo ========================================
echo.
echo El ejecutable esta en:
echo   src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\win-x64\WindowsOptimizer.exe
echo.
echo Para crear acceso directo en la carpeta del proyecto, ejecuta:
echo   powershell -ExecutionPolicy Bypass -File CreateShortcut.ps1
echo.
pause