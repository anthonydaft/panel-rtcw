# SPDX-License-Identifier: GPL-3.0-or-later
# Prueba el instalador creado: instala en una carpeta temporal, actualiza y quita. No toca tus juegos.
param([switch]$ConApp)
$ini=(Get-ChildItem "$PSScriptRoot\salida\*.exe"|sort LastWriteTime|select -Last 1).FullName; $b=Join-Path $env:TEMP 'Prueba instalador ñ'; $dir="$b\Panel RTCW"; $datos="$env:LOCALAPPDATA\Panel RTCW"
$menu=[Environment]::GetFolderPath('Programs')+'\Panel RTCW.lnk'; $esc=[Environment]::GetFolderPath('DesktopDirectory')+'\Panel RTCW.lnk'; $reg='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PanelRTCW'; $log="$env:TEMP\PanelRTCW-instalador.log"
if((Test-Path $reg) -or (Test-Path $datos)){'Ya hay una instalación o datos reales de Panel RTCW: no se prueba para no tocarlos.';exit 1}
$script:mal=0; function Di($q,$ok,$d){if($ok){"  bien  $q"}else{$script:mal++;"  MAL   $q $d"}}
function Ini([string[]]$a){$p=Start-Process $ini -ArgumentList (@('/silencioso')+$a) -PassThru -Wait;$p.ExitCode}
function Quitar($extra){$q=(Get-ItemProperty $reg).QuietUninstallString;$e=$q.Substring(1,$q.IndexOf('"',1)-1);Start-Process $e -ArgumentList "/silencioso $extra";$t=Get-Date;while((Test-Path $reg) -and ((Get-Date)-$t).TotalSeconds -lt 20){Start-Sleep -m 300};Start-Sleep 1}
if(Test-Path $b){Remove-Item $b -Recurse -Force}; [void](New-Item -ItemType Directory $b); Set-Content "$b\ajeno.txt" 'no me borres'
$t=Get-Date; $c=Ini "/carpeta=`"$b`""; "instalado en $([math]::Round(((Get-Date)-$t).TotalSeconds,1)) s"
Di 'en una carpeta con otras cosas crea la suya' ($c -eq 0 -and (Test-Path "$dir\PanelRTCW.exe")) "codigo $c $(Get-Content $log -EA 0)"
Di 'pone licencia, avisos, manual y código fuente' (@('LICENSE.txt','AVISOS.txt','LEEME.txt','codigo-fuente.zip','Desinstalar.exe'|?{Test-Path "$dir\$_"}).Count -eq 5)
Di 'accesos directos en el menú Inicio y el escritorio' ((Test-Path $menu) -and (Test-Path $esc) -and (New-Object -ComObject WScript.Shell).CreateShortcut($menu).TargetPath -eq "$dir\PanelRTCW.exe")
Di 'aparece en Aplicaciones de Windows' ((Get-ItemProperty $reg).DisplayName -eq 'Panel RTCW' -and (Get-ItemProperty $reg).InstallLocation -eq $dir)
Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[IO.Compression.ZipFile]::OpenRead("$dir\codigo-fuente.zip"); $n=$z.Entries.FullName; $z.Dispose()
Di 'el código fuente está completo y sin datos personales' ((@('nucleo','juegos','agente','idiomas','windows','codigo','pruebas','instalador','daga','multi')|?{$x=$_;$n -match "[\\/]$x[\\/]"}).Count -eq 10 -and !($n -match 'perfiles\.json|errores\.log|\.exe$|servidor_mp|biblioteca'))
if($ConApp){
 $p=Start-Process "$dir\PanelRTCW.exe" -PassThru; $t=Get-Date; while($p.MainWindowHandle -eq [IntPtr]::Zero -and ((Get-Date)-$t).TotalSeconds -lt 30){Start-Sleep -m 300;$p.Refresh()}; "abre en $([math]::Round(((Get-Date)-$t).TotalSeconds,1)) s"; Start-Sleep 3
 Di 'el panel instalado abre' ($p.MainWindowTitle -eq 'Panel RTCW') $p.MainWindowTitle
 Di 'usa su propio .NET, no el del PC' (!(Get-Process -Id $p.Id -Module -EA 0|?{$_.FileName -like '*\dotnet\shared\*'}))
 $c=Ini "/carpeta=`"$dir`""; Di 'con el panel abierto no actualiza y lo explica' ($c -eq 1 -and (Get-Content $log -Raw) -match 'abierto')
 [void]$p.CloseMainWindow(); [void]$p.WaitForExit(6000)
 $j=Get-Content "$datos\perfiles.json" -Raw|ConvertFrom-Json; Di 'encuentra los juegos solo' ($j.CarpetaCoop -and $j.CarpetaRtcw -and $j.CarpetaMp) "$($j.CarpetaCoop)|$($j.CarpetaRtcw)"; "perfiles: $($j.Perfiles.Nombre -join ', ')"
 Di 'no escribe junto al programa' (!(Test-Path "$dir\perfiles.json"))
}
Set-Content "$dir\mio.txt" 'del usuario'; [void](New-Item -ItemType Directory -Force "$datos\biblioteca\x","$datos\servidor_mp_2\Main","$datos\servidor_mio"); if(!(Test-Path "$datos\perfiles.json")){Set-Content "$datos\perfiles.json" '{}'}
[void](New-Item -ItemType Directory "$b\fuera"); Set-Content "$b\fuera\valioso.txt" 'x'; cmd /c mklink /J "`"$datos\biblioteca\enlace`"" "`"$b\fuera`"" | Out-Null
$c=Ini @("/carpeta=`"$dir`"",'/sinescritorio'); Di 'actualiza encima y conserva perfiles' ($c -eq 0 -and (Test-Path "$datos\perfiles.json") -and !(Test-Path $esc))
foreach($m in @('C:\Windows\Panel','carpeta','\\servidor\x','C:\a<b','')){ $c=Ini "/carpeta=`"$m`""; if($m){Di "rechaza la carpeta $m" ($c -eq 1)} }
if((Get-ItemProperty $reg).InstallLocation -ne $dir){"aviso: la carpeta vacia cambio la instalacion a $((Get-ItemProperty $reg).InstallLocation)"}
$f=[IO.File]::Open("$dir\PanelRTCW.exe",'Open','Read','Read'); $e=(Get-ItemProperty $reg).QuietUninstallString; $e=$e.Substring(1,$e.IndexOf('"',1)-1); Start-Process $e -ArgumentList '/silencioso'; Start-Sleep 17
Di 'si el panel sigue en uso, no deja la desinstalación a medias' ((Test-Path "$dir\Desinstalar.exe") -and (Test-Path "$dir\LICENSE.txt") -and (Test-Path $reg)); $f.Close()
# Enemy Territory: el panel enlaza archivos del juego. Al quitarlo se van los enlaces, nunca los originales.
[IO.File]::WriteAllText("$b\pak0.pk3",'del juego'); (Get-Item "$b\pak0.pk3").IsReadOnly=$true; foreach($x in 'etlegacy\etlegacy-v2.86.2-x86\etmain','servidor_et\etmain'){[void](New-Item -ItemType Directory -Force "$datos\$x"); [void](New-Item -ItemType HardLink -Path "$datos\$x\pak0.pk3" -Target "$b\pak0.pk3")}
$job=Start-Job {param($x) $f=[IO.File]::Open($x,'Open','Read','Read'); Start-Sleep 5; $f.Close()} -ArgumentList "$dir\PanelRTCW.exe"; Start-Sleep 2
# Si empezaba con Windows, al quitarlo deja de hacerlo.
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' PanelRTCW 'prueba'
Quitar ''
Di 'ya no empieza con Windows' (!(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').PanelRTCW)
Di 'quita el programa, los accesos y el registro' (!(Test-Path "$dir\PanelRTCW.exe") -and !(Test-Path "$dir\Desinstalar.exe") -and !(Test-Path $menu) -and !(Test-Path $reg)) (Get-ChildItem $dir -EA 0).Name
Di 'no borra lo que no es suyo' ((Test-Path "$dir\mio.txt") -and (Test-Path "$b\ajeno.txt") -and (Test-Path "$b\fuera\valioso.txt"))
Di 'quita ET: Legacy sin borrar los archivos del juego' (!(Test-Path "$datos\etlegacy") -and !(Test-Path "$datos\servidor_et") -and (Get-Content "$b\pak0.pk3" -EA 0) -eq 'del juego'); if(Test-Path "$b\pak0.pk3"){(Get-Item "$b\pak0.pk3").IsReadOnly=$false}
Di 'conserva los perfiles y limpia lo temporal' ((Test-Path "$datos\perfiles.json") -and !(Test-Path "$datos\biblioteca") -and !(Test-Path "$datos\servidor_mp_2") -and (Test-Path "$datos\servidor_mio"))
Remove-Item "$dir\mio.txt"; [void](Ini @("/carpeta=`"$dir`"",'/sinescritorio','/idioma=en')); Di 'recuerda el idioma elegido para el panel' ((Get-Content "$dir\idioma.txt" -EA 0) -eq 'en'); Quitar '/todo'
Di 'con "borrar todo" no queda nada' (!(Test-Path $datos) -and !(Test-Path $dir)) (Get-ChildItem $dir,$datos -EA 0).Name
Start-Sleep 4; Di 'no deja restos temporales' (!(Get-ChildItem "$env:TEMP\PanelRTCW-quitar-*.exe" -EA 0))
Remove-Item $b -Recurse -Force; Remove-Item $log -EA 0; "fallos: $script:mal"
