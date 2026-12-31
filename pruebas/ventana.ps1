# Prueba la ventana real de Panel RTCW: la abre, pulsa botones, mata procesos y daña archivos.
# Usa una copia aislada en la carpeta temporal; no toca tus perfiles ni tu configuración. Dura unos 3 minutos.
# Uso:  powershell -ExecutionPolicy Bypass -File ventana.ps1 [-Mono 30]     (segundos de pulsaciones al azar por juego)
param([int]$Mono=30)
if(Get-Process RTCWCoop*,ioWolf*,WolfMP,PanelCoop -EA 0){'Cierra los juegos y el panel antes de probar.';exit 1}
$coop=Split-Path (Split-Path $PSScriptRoot); $rtcw=Join-Path (Split-Path (Split-Path $coop)) 'Return To Castle Wolfenstein'
$S=Join-Path $env:TEMP 'PanelRTCWVentana'; $F="$S\falso"; if(Test-Path $S){Remove-Item $S -Recurse -Force}
function Enlaza($de,$a){[void](New-Item -ItemType Directory -Force $a);Get-ChildItem $de -File|?{$_.Extension -in '.exe','.dll','.pk3'}|%{[void](New-Item -ItemType HardLink -Path (Join-Path $a $_.Name) -Target $_.FullName)}}
Enlaza $coop $F; Enlaza "$coop\coopmain" "$F\coopmain"; $mp=Join-Path (Split-Path $coop) 'mp'; foreach($d in '','Main','omnibot'){Enlaza "$mp\$d" "$S\mp\$d"}; Copy-Item "$mp\omni-bot" "$S\mp" -Recurse
[void](New-Item -ItemType Directory "$F\PanelCoop"); Copy-Item "$coop\PanelCoop\PanelCoop.exe" "$F\PanelCoop"
Set-Content "$F\PanelCoop\perfiles.json" (@{CarpetaRtcw=$rtcw}|ConvertTo-Json)
$env:PANELCOOP_PRUEBA="$S\datos"
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing
Add-Type @'
using System;using System.Runtime.InteropServices;
public class W{[DllImport("user32")]public static extern bool PrintWindow(IntPtr h,IntPtr d,int f);[DllImport("user32")]public static extern bool GetWindowRect(IntPtr h,out R r);public struct R{public int L,T,Ri,B;}[DllImport("user32")]public static extern bool SetProcessDPIAware();}
'@
[void][W]::SetProcessDPIAware()
$env:PANELCOOP_PRUEBA="$S\cli6"
function Abre(){$script:p=Start-Process "$F\PanelCoop\PanelCoop.exe" -PassThru
$t=Get-Date; while($p.MainWindowHandle -eq 0 -and ((Get-Date)-$t).TotalSeconds -lt 15){Start-Sleep -m 200;$p.Refresh()}
Start-Sleep -m 900
$script:root=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)}
$A=[System.Windows.Automation.AutomationElement]; Abre
function Foto($n){$r=New-Object W+R;[void][W]::GetWindowRect($p.MainWindowHandle,[ref]$r);$b=New-Object Drawing.Bitmap ($r.Ri-$r.L),($r.B-$r.T),([Drawing.Imaging.PixelFormat]::Format24bppRgb);$g=[Drawing.Graphics]::FromImage($b);$h=$g.GetHdc();[void][W]::PrintWindow($p.MainWindowHandle,$h,2);$g.ReleaseHdc($h);$b.Save("$S\$n.png");$b.Dispose()}
function El($n,$c){$k=New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$n);$root.FindAll('Descendants',$k)|?{!$c -or $_.Current.ClassName -eq $c}|select -First 1}
function Pulsa($n){$e=El $n;if(!$e){"NO ENCUENTRO $n";return};$x=$null;if($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$x)){$x.Invoke()}elseif($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$x)){$x.Select()}elseif($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern,[ref]$x)){$x.Toggle()};Start-Sleep -m 350}
function Txt($n,$v){(El $n 'TextBox').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v);Start-Sleep -m 150}
function Estado($q,$seg){$t=Get-Date;while(((Get-Date)-$t).TotalSeconds -lt $seg){if(El $q){return "$q en $([int]((Get-Date)-$t).TotalSeconds)s"};Start-Sleep -m 200};"NO LLEGO: $q"}

function Vent($n){$k=New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty,$p.Id);foreach($w in $A::RootElement.FindAll('Children',$k)+$root.FindAll('Children',(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))){$e=$w.FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$n)))|?{$_.Current.ControlType.ProgrammaticName -match 'Button'}|select -First 1;if($e -and $w.Current.NativeWindowHandle -ne $p.MainWindowHandle){return @($w,$e)}}}
function Cmd($c){Txt 'Comando' $c; (@($root.FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,'Enviar')))|?{$_.Current.ClassName -eq 'Button'})|select -Last 1).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -m 1300}
function Log($q,$f,$seg){$t=Get-Date;while(((Get-Date)-$t).TotalSeconds -lt $seg){if((Test-Path $f) -and (Select-String -Quiet $q $f)){return "ok '$q' $([int]((Get-Date)-$t).TotalSeconds)s"};Start-Sleep -m 300};"FALTA '$q'"}
function Mide($q){$a=(Get-Process -Id $p.Id).TotalProcessorTime.TotalMilliseconds;Start-Sleep 5;$x=Get-Process -Id $p.Id;"$q : CPU $([math]::Round(($x.TotalProcessorTime.TotalMilliseconds-$a)/5000/8*100,2))% RAM $([int]($x.WorkingSet64/1MB)) MB hilos $($x.Threads.Count)"
 $x.Threads|sort {$_.TotalProcessorTime} -Desc|select -First 3|%{"   hilo $($_.Id) $([int]$_.TotalProcessorTime.TotalMilliseconds) ms"}}

function Dial(){$k=New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window);$t=Get-Date;while(((Get-Date)-$t).TotalSeconds -lt 3){foreach($w in @($A::RootElement.FindAll('Children',(New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty,$p.Id))))+@($root.FindAll('Children',$k))){if($w -and $w.Current.NativeWindowHandle -ne 0 -and $w.Current.NativeWindowHandle -ne [int]$p.MainWindowHandle -and $w.Current.Name -eq 'Panel Coop'){return $w}};Start-Sleep -m 150}}
function En($w,$n,$cl){$w.FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$n)))|?{$_.Current.ClassName -eq $cl}|select -First 1}
function FotoD($w,$n){$h=[IntPtr]$w.Current.NativeWindowHandle;$r=New-Object W+R;[void][W]::GetWindowRect($h,[ref]$r);$b=New-Object Drawing.Bitmap ($r.Ri-$r.L),($r.B-$r.T),([Drawing.Imaging.PixelFormat]::Format24bppRgb);$g=[Drawing.Graphics]::FromImage($b);$d=$g.GetHdc();[void][W]::PrintWindow($h,$d,2);$g.ReleaseHdc($d);$b.Save("$S\$n.png")}

$I=[System.Windows.Automation.InvokePattern]::Pattern; $ml="$F\PanelCoop\servidor_mp"
function Perfil($n){$c=El 'Perfil' 'ComboBox';$x=$c.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern);$x.Expand();Start-Sleep -m 300;($c.FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$n)))|select -First 1).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();$x.Collapse();Start-Sleep -m 300}
function Radio($n){$e=El $n 'RadioButton';if($e){$e.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select();Start-Sleep -m 700}else{"SIN RADIO $n"}}

function Serv(){@(Get-Process RTCWCoopDED*,ioWolfMP* -EA 0|?{$_.Path -like "$S*"})}
function Di($q,$b){"$(if($b){'  bien '}else{'  MAL  '}) $q"}
$err="$F\PanelCoop\errores.log"; if(Test-Path $err){Remove-Item $err}
# dos paneles
$q=Start-Process "$F\PanelCoop\PanelCoop.exe" -PassThru; Di 'el segundo panel se cierra solo' ($q.WaitForExit(6000)); Di 'y el primero sigue' (!$p.HasExited); if(!$q.HasExited){$q.Kill()}
# acentos en la clave y persistencia
Radio 'Multijugador'; Pulsa 'Contraseñas y acceso'; (El 'Contraseña para entrar' 'TextBox').SetFocus(); Txt 'Contraseña para entrar' 'camión"ñ'; Pulsa 'Red y rendimiento'; Txt 'Puerto' '27985'; Pulsa 'Contraseñas y acceso'
$v=(El 'Contraseña para entrar' 'TextBox').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; Di "la clave se muestra como la recibe el juego: $v" ($v -eq 'camionn')
Start-Sleep 1; [void]$p.CloseMainWindow(); [void]$p.WaitForExit(5000); Abre
$v=(El 'Multijugador' 'RadioButton').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected; Di 'al reabrir recuerda el juego' $v
Pulsa 'Red y rendimiento'; $v=(El 'Puerto' 'TextBox').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value; Di "y los ajustes: puerto $v" ($v -eq '27985')
# caidas
Pulsa 'Iniciar servidor'; [void](Estado 'Servidor encendido' 25); Start-Sleep 1
Serv|%{$_.Kill()}; Start-Sleep 1; $e=Estado 'Servidor encendido' 25; Start-Sleep 2; Di "si se cae, lo vuelve a abrir" ((Serv).Count -eq 1)
1..3|%{Serv|%{$_.Kill()};Start-Sleep -m 9500}; Di 'tras varias caidas seguidas deja de insistir' ((Serv).Count -eq 0)
# muerte del panel
Pulsa 'Iniciar servidor'; [void](Estado 'Servidor encendido' 25); Start-Sleep 1; $n=(Serv).Count; $p.Kill(); Start-Sleep 2; Di "si el panel muere, no queda servidor suelto ($n -> $((Serv).Count))" ($n -eq 1 -and (Serv).Count -eq 0)
Remove-Item "$F\PanelCoop\perfiles.json"; Set-Content "$F\PanelCoop\perfiles.json" (@{CarpetaRtcw=$rtcw}|ConvertTo-Json); Abre
Add-Type 'using System;using System.Runtime.InteropServices;public class M{[DllImport("user32")]public static extern bool MoveWindow(IntPtr h,int x,int y,int w,int t,bool r);[DllImport("user32")]public static extern int GetGuiResources(IntPtr p,int f);}'
$no='Cerrar ventana','Minimizar ventana','Maximizar ventana','Importar un .cfg','Carpeta coop','RTCW original','Cambiar','Elegir archivo','Entrar a jugar','Lista pública','Iniciar servidor','Detener servidor','Coop','Multijugador','Ventana original'
$rnd=New-Object Random 1943; $tot=0; $dial=0
$cB=New-Object System.Windows.Automation.OrCondition @((New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty,'Button')),(New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty,'RadioButton')),(New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty,'CheckBox')))
function Toca($e){$x=$null;try{if($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern,[ref]$x)){$x.Invoke()}elseif($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$x)){$x.Select()}elseif($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern,[ref]$x)){$x.Toggle()}}catch{}}
function Mono($seg){$t=Get-Date;while(((Get-Date)-$t).TotalSeconds -lt $seg -and !$p.HasExited){
 $w=$null;foreach($x in $root.FindAll('Children',(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))){if($x.Current.Name -like 'Panel*'){$w=$x}}
 $d=if($w){$script:dial++;$w}else{$root}
 $l=@($d.FindAll('Descendants',$cB)|?{$_.Current.IsEnabled -and $_.Current.Name -and $no -notcontains $_.Current.Name}); if($l.Count){Toca $l[$rnd.Next($l.Count)];$script:tot++}; Start-Sleep -m 60}}
foreach($j in 'Coop','Multijugador'){
 Radio $j; $w=Dial; if($w){Toca (En $w 'Sí' 'Button');Start-Sleep 4}
 Pulsa 'Contraseñas y acceso'; Pulsa 'Solo red local'; Pulsa 'Red y rendimiento'; Txt 'Puerto' '27985'; Pulsa 'Partida'; Pulsa 'Iniciar servidor'; [void](Estado 'Servidor encendido' 25)
 Mono $Mono; Di "mono en $j" (!$p.HasExited -and !(Test-Path $err))
 for($i=0;$i -lt 4;$i++){$w=$null;foreach($x in $root.FindAll('Children',(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Window)))){if($x.Current.Name -like 'Panel*'){$w=$x}};if($w){$b=En $w 'No' 'Button';if(!$b){$b=En $w 'Cancelar' 'Button'};if(!$b){$b=En $w 'Entendido' 'Button'};if($b){Toca $b;Start-Sleep -m 400}}}
}
"pulsaciones: $tot, en dialogos: $dial, objetos graficos: $([M]::GetGuiResources($p.Handle,0)), RAM $([int]((Get-Process -Id $p.Id).PrivateMemorySize64/1MB)) MB"
if(Test-Path $err){Get-Content $err|select -First 25}
$p.Refresh(); [void]$p.CloseMainWindow(); $w=Dial; Start-Sleep -m 500; if($w){Toca (En $w 'Sí' 'Button')}; Di 'cierra bien' ($p.WaitForExit(9000)); if(!$p.HasExited){$p.Kill()}; Start-Sleep 1; Di 'no quedan servidores' ((Serv).Count -eq 0)
# archivo dañado
Set-Content "$F\PanelCoop\perfiles.json" '{"Perfiles":[null,{"Nombre":null'; Abre; Di 'abre con perfiles.json dañado' ($p.MainWindowTitle -eq 'Panel RTCW')
Di 'sin errores anotados' (!(Test-Path $err)); if(Test-Path $err){Get-Content $err|select -First 12}
[void]$p.CloseMainWindow(); [void]$p.WaitForExit(5000); if(!$p.HasExited){$p.Kill()}

Remove-Item Env:PANELCOOP_PRUEBA; Start-Sleep 1; Remove-Item $S -Recurse -Force -EA 0
