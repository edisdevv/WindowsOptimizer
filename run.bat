@echo off
chcp 65001 >nul
title Windows Optimizer - Build & Run

echo ========================================
echo  Windows Optimizer - Compilador y Ejecutor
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
echo [3/3] Ejecutando Windows Optimizer...
echo.

:: Ejecutar directamente desde bin/Release
if exist "src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\win-x64\WindowsOptimizer.exe" (
    start "" "src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\win-x64\WindowsOptimizer.exe"
) else if exist "src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\WindowsOptimizer.exe" (
    start "" "src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\WindowsOptimizer.exe"
) else (
    echo No se encuentra el ejecutable. Intentando con dotnet run...
    dotnet run --project src\WindowsOptimizer.App\WindowsOptimizer.App.csproj -c Release --no-build
)

echo.
echo Windows Optimizer iniciado.
pause