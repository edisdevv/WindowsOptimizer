@echo off
chcp 65001 >nul
powershell -Command "Start-Process 'C:\Workspace\WindowsOptimizer\src\WindowsOptimizer.App\bin\Release\net8.0-windows10.0.18362\win-x64\WindowsOptimizer.exe' -Verb RunAs"
