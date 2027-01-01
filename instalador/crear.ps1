# SPDX-License-Identifier: GPL-3.0-or-later
# Crea PanelRTCW-Instalador-2.7.0.exe. Necesita el SDK de .NET 10; el instalador se compila con el csc.exe de Windows.
$ErrorActionPreference='Stop'; $raiz=Split-Path $PSScriptRoot; $v='2.7.0'; $t=Join-Path $env:TEMP 'PanelRTCW-crear'
if(Test-Path $t){Remove-Item $t -Recurse -Force}; $carga=New-Item -ItemType Directory "$t\carga"
'1/4 Compilando el panel con .NET incluido...'
dotnet publish "$raiz\codigo\PanelCoop.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$t\pub" -v q --nologo; if($LASTEXITCODE){throw 'No se pudo compilar el panel.'}
Copy-Item "$t\pub\PanelRTCW.exe" $carga
'2/4 Reuniendo licencia, avisos y código fuente...'
Copy-Item "$raiz\LICENSE" "$carga\LICENSE.txt"; Copy-Item "$raiz\README.md" "$carga\LEEME.txt"
$net=Split-Path (Get-Command dotnet).Source
"Panel RTCW incluye Microsoft .NET, ASP.NET Core y Windows Desktop Runtime. Sus licencias y avisos:`r`n`r`n"+(Get-Content "$net\LICENSE.txt" -Raw)+"`r`n`r`n"+(Get-Content "$net\ThirdPartyNotices.txt" -Raw) | Out-File "$carga\AVISOS.txt" -Encoding utf8
"`r`n`r`nLa lógica del coop (qagame_daga.dll) y la del multijugador (qagame_multi.dll), que van dentro del panel, derivan de RealRTCW, RealRTCW-Coop e iortcw. Copyright (C) id Software LLC, ZeniMax Media y colaboradores. Licencia y terminos adicionales:`r`n`r`n"+(Get-Content "$raiz\daga\COPYING.txt" -Raw) | Out-File "$carga\AVISOS.txt" -Encoding utf8 -Append
$f=New-Item -ItemType Directory "$t\fuente\PanelRTCW-$v"
foreach($d in 'nucleo','juegos','agente','idiomas','windows','codigo','pruebas','instalador','daga','multi'){robocopy "$raiz\$d" "$f\$d" /E /XD bin obj salida __pycache__ /XF resultado.txt /NFL /NDL /NJH /NJS /NP | Out-Null; if($LASTEXITCODE -ge 8){throw "No se pudo copiar $d"}}
Copy-Item "$raiz\LICENSE","$raiz\README.md" $f; Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$t\fuente","$carga\codigo-fuente.zip")
'3/4 Compilando el desinstalador...'
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $arte="$raiz\codigo\arte"
$com=@('/nologo','/target:winexe','/platform:anycpu','/optimize+','/utf8output',"/win32icon:$arte\lobo.ico","/win32manifest:$PSScriptRoot\app.manifest","/lib:$fw,$fw\WPF",'/r:PresentationFramework.dll','/r:PresentationCore.dll','/r:WindowsBase.dll','/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/r:UIAutomationTypes.dll',"/res:$raiz\codigo\Tema.xaml,Tema.xaml","/res:$raiz\codigo\Emblema.xaml,Emblema.xaml","/res:$arte\lobo.ico,lobo.ico")
foreach($j in 'muro','losa','hierro','rojo','laton'){$com+="/res:$arte\$j.jpg,$j.jpg"}
$src="$PSScriptRoot\Motor.cs","$PSScriptRoot\Asistente.cs"
& "$fw\csc.exe" @com "/out:$carga\Desinstalar.exe" @src; if($LASTEXITCODE){throw 'No se pudo compilar el desinstalador.'}
'4/4 Creando el instalador...'
[IO.Compression.ZipFile]::CreateFromDirectory($carga,"$t\carga.zip"); $sal=New-Item -ItemType Directory -Force "$PSScriptRoot\salida"; $exe="$sal\PanelRTCW-Instalador-$v.exe"
& "$fw\csc.exe" @com "/res:$t\carga.zip,carga.zip" "/res:$raiz\LICENSE,LICENSE" "/out:$exe" @src; if($LASTEXITCODE){throw 'No se pudo compilar el instalador.'}
Remove-Item $t -Recurse -Force; "Listo: $exe ($([int]((Get-Item $exe).Length/1MB)) MB)"; "SHA-256: $((Get-FileHash $exe).Hash)"
