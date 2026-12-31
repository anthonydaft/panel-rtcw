@echo off
rem  Vuelve a crear qagame_multi.dll, la logica del multijugador de RTCW. Necesita Visual Studio 2022 con C++.
rem  Base: github.com/iortcw/iortcw, carpeta MP, commit 6cbc480 (1.51d, la version que trae RealRTCW).
rem  El unico cambio es el mapa en vivo, marcado con "Panel RTCW" en g_main.c y g_local.h.
call "%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars32.bat" >nul 2>nul
cd /d "%~dp0fuente"
set T=%TEMP%\PanelRTCW-multi
if exist "%T%" rd /s /q "%T%"
md "%T%"
cl /nologo /c /MP4 /O2 /MT /fp:fast /W1 /DGAMEDLL /DQAGAME /DNDEBUG /DPRODUCT_VERSION=\"1.51d-MP\" /D_CRT_SECURE_NO_WARNINGS /D_CRT_NONSTDC_NO_DEPRECATE /Fo"%T%\\" @..\fuentes.rsp >"%T%\salida.txt" 2>&1 || (findstr "error" "%T%\salida.txt" & exit /b 1)
link /nologo /DLL /OUT:"%~dp0qagame_multi.dll" /IMPLIB:"%T%\q.lib" "%T%\*.obj" >nul || exit /b 1
rd /s /q "%T%"
echo Listo: %~dp0qagame_multi.dll
