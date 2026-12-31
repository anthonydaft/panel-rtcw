@echo off
rem  Vuelve a crear qagame_daga.dll. Necesita Visual Studio 2022 con C++.
rem  Con las mismas opciones que el archivo original (_ADMINS, MONEY, LOCALISATION, USE_IRC).
rem  Base: github.com/wolfetplayer/RealRTCW-Coop, commit 9bc5397. Los cambios estan marcados con "Panel RTCW".
call "%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul
cd /d "%~dp0fuente"
set T=%TEMP%\PanelRTCW-daga
if exist "%T%" rd /s /q "%T%"
md "%T%"
cl /nologo /c /MP4 /O2 /MT /fp:fast /W1 /DGAMEDLL /DQAGAME /DNDEBUG /D_ADMINS /DMONEY /DLOCALISATION /DUSE_IRC /D__WIN64__ /DPRODUCT_VERSION=\"1.0.3\" /D_CRT_SECURE_NO_WARNINGS /D_CRT_NONSTDC_NO_DEPRECATE /Fo"%T%\\" @..\fuentes.rsp >"%T%\salida.txt" 2>&1 || (findstr "error" "%T%\salida.txt" & exit /b 1)
link /nologo /DLL /OUT:"%~dp0qagame_daga.dll" /IMPLIB:"%T%\q.lib" "%T%\*.obj" >nul || exit /b 1
rd /s /q "%T%"
echo Listo: %~dp0qagame_daga.dll
