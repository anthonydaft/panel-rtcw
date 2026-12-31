@echo off
rem  probar.bat          logica, menos de 1 segundo
rem  probar.bat --motor  con un servidor real aislado
rem  probar.bat --juego  con servidor y juego en ventana pequena
chcp 65001 >nul
cd /d "%~dp0"
set PANELCOOP_PRUEBA=%TEMP%\PanelCoopJuegoPrueba
dotnet build -c Release -v q --nologo || exit /b 1
bin\Release\net10.0-windows\pruebas.exe %* > resultado.txt
type resultado.txt
