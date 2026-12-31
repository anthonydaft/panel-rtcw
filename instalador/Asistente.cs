// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

class Asistente : Window
{
    readonly bool quitar; readonly string desde;
    readonly StackPanel cuerpo = new StackPanel(); readonly TextBlock titulo = new TextBlock(), paso = new TextBlock();
    readonly Button atras, seguir, cancelar;
    int pagina; string carpeta; bool escritorio = true, abrir = true, borrarTodo, ocupado, hecho;
    ProgressBar barra; TextBlock detalle;

    static Brush R(string k) { return (Brush)Application.Current.Resources[k]; }
    static Style E(string k) { return (Style)Application.Current.Resources[k]; }

    /// <summary>Usa los mismos materiales y estilos que el panel, leídos de sus propios archivos.</summary>
    static void CargarTema()
    {
        Func<string, string> texto = n => { using (var r = new StreamReader(Motor.Recurso(n), Encoding.UTF8)) return r.ReadToEnd(); };
        var tema = texto("Tema.xaml"); var res = Application.Current.Resources;
        foreach (Match m in Regex.Matches(tema, "<ImageBrush x:Key=\"(\\w+)\" ImageSource=\"arte/(\\w+\\.jpg)\"[^>]*Viewport=\"0,0,(\\d+),\\d+\"/>"))
        {
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = Motor.Recurso(m.Groups[2].Value); b.EndInit(); b.Freeze();
            double t = double.Parse(m.Groups[3].Value); var p = new ImageBrush(b) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, t, t) }; p.Freeze(); res[m.Groups[1].Value] = p;
        }
        foreach (var x in new[] { texto("Emblema.xaml"), Regex.Replace(tema, "<ImageBrush [^>]*/>", "") }) res.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(x));
    }

    Asistente(bool quitar, string desde)
    {
        this.quitar = quitar; this.desde = desde; carpeta = quitar ? desde : Motor.CarpetaPorDefecto();
        Title = quitar ? "Quitar Panel RTCW" : "Instalar Panel RTCW"; Width = 780; Height = 590; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.SingleBorderWindow;
        Background = R("Fondo"); Foreground = R("Texto"); FontFamily = (FontFamily)Application.Current.Resources["Letra"]; FontSize = 13.5; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        using (var i = Motor.Recurso("lobo.ico")) Icon = BitmapFrame.Create(i, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 86, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false, ResizeBorderThickness = new Thickness(0) });

        var raiz = new Grid { Background = R("Muro") }; raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(86) }); raiz.RowDefinitions.Add(new RowDefinition()); raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cab = new Grid { Background = new LinearGradientBrush(Color.FromArgb(48, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90) };
        cab.Children.Add(new System.Windows.Shapes.Rectangle { Fill = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(140, 255, 138, 30), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }) { Center = new Point(.05, .5), GradientOrigin = new Point(.05, .5), RadiusX = .55, RadiusY = 1.9 } });
        var fila = new DockPanel { Margin = new Thickness(16, 0, 12, 0) };
        fila.Children.Add(new Image { Source = (ImageSource)Application.Current.Resources["Emblema"], Height = 70, Margin = new Thickness(0, 0, 14, 0) });
        var x1 = new Button { Content = "\uE8BB", Style = E("Marco"), Background = R("Pintura"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) }; AutomationProperties.SetName(x1, "Cerrar"); x1.Click += (s, e) => Close(); DockPanel.SetDock(x1, Dock.Right); fila.Children.Add(x1);
        titulo.FontFamily = (FontFamily)Application.Current.Resources["Titular"]; titulo.FontSize = 25; titulo.FontWeight = FontWeights.Bold; titulo.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xD2, 0xBC)); titulo.Text = (quitar ? "Quitar " : "") + "PANEL RTCW"; titulo.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 2, Opacity = 1 };
        paso.Foreground = R("Suave"); fila.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { titulo, paso } }); cab.Children.Add(fila); raiz.Children.Add(cab);

        var marco = new Border { Background = R("Hierro"), BorderBrush = R("Relieve"), BorderThickness = new Thickness(1), Padding = new Thickness(7), Margin = new Thickness(14, 10, 14, 8), Child = new Border { Background = R("Losa"), BorderBrush = R("Borde"), BorderThickness = new Thickness(1), Padding = new Thickness(26, 18, 26, 16), Child = cuerpo } }; Grid.SetRow(marco, 1); raiz.Children.Add(marco);
        var pie = new DockPanel { Margin = new Thickness(16, 2, 16, 14), LastChildFill = false }; Grid.SetRow(pie, 2);
        cancelar = Boton("Cancelar", "Boton", () => Close()); pie.Children.Add(cancelar);
        seguir = Boton("Siguiente", "Principal", Seguir); seguir.IsDefault = true; seguir.MinWidth = 130; seguir.Margin = new Thickness(0); DockPanel.SetDock(seguir, Dock.Right); pie.Children.Add(seguir);
        atras = Boton("Atrás", "Boton", () => { pagina--; Dibujar(); }); DockPanel.SetDock(atras, Dock.Right); pie.Children.Add(atras); raiz.Children.Add(pie);
        Content = raiz; Dibujar();
        Closing += (s, e) => { if (ocupado) e.Cancel = true; };
    }

    static Button Boton(string t, string estilo, Action a) { var b = new Button { Content = t, Style = E(estilo), MinWidth = 100 }; b.Click += (s, e) => a(); return b; }
    TextBlock Texto(string t, bool suave = false, double abajo = 12) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, abajo), LineHeight = 20 }; if (suave) x.Foreground = R("Suave"); cuerpo.Children.Add(x); return x; }
    void Grande(string t) { cuerpo.Children.Add(new TextBlock { Text = t, FontFamily = (FontFamily)Application.Current.Resources["Titular"], FontWeight = FontWeights.Bold, FontSize = 20, Foreground = R("Acento"), Margin = new Thickness(0, 0, 0, 10) }); }
    CheckBox Llave(string t, bool v, Action<bool> pon)
    {
        var c = new CheckBox { Style = E("Llave"), IsChecked = v }; AutomationProperties.SetName(c, t); c.Checked += (s, e) => pon(true); c.Unchecked += (s, e) => pon(false);
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6), Children = { c, new TextBlock { Text = t, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 } } }; cuerpo.Children.Add(p); return c;
    }

    void Dibujar()
    {
        cuerpo.Children.Clear(); atras.Visibility = !quitar && (pagina == 1 || pagina == 2) ? Visibility.Visible : Visibility.Collapsed; cancelar.Visibility = pagina < 3 ? Visibility.Visible : Visibility.Collapsed; seguir.IsEnabled = true;
        if (quitar) { DibujarQuitar(); return; }
        var ya = Motor.Instalado();
        paso.Text = pagina < 3 ? "Paso " + (pagina + 1) + " de 3  ·  versión " + Motor.Version : "Versión " + Motor.Version;
        switch (pagina)
        {
            case 0:
                Grande(ya != null ? "Actualizar el panel" : "Bienvenido");
                Texto(ya != null ? "Ya tienes la versión " + ya[1] + ". Se actualizará y tus perfiles se conservan." : "Este asistente instala el panel para administrar tus servidores de RealRTCW Coop y del multijugador de RTCW.");
                Texto("Lleva todo lo necesario: no descarga nada ni pide permisos de administrador.", true, 20);
                Grande("Tus juegos");
                Juego("RealRTCW", Motor.BuscarJuego("RealRTCW", @"coop\RTCWCoopDED.x64.exe")); Juego("Return to Castle Wolfenstein", Motor.BuscarJuego("Return To Castle Wolfenstein", @"Main\pak0.pk3"));
                Texto("El panel no incluye archivos de los juegos: usa los tuyos.", true, 0); seguir.Content = "Siguiente"; break;
            case 1:
                Grande("Licencia: GNU GPL versión 3");
                Texto("Es software libre, con la misma licencia que RealRTCW. Puedes usarlo, copiarlo, estudiarlo y modificarlo. Si compartes una versión tuya, debes compartir también su código con esta licencia. Se ofrece sin garantía.", false, 10);
                using (var r = new StreamReader(Motor.Recurso("LICENSE"), Encoding.UTF8))
                {
                    var t = new TextBox { Text = r.ReadToEnd(), IsReadOnly = true, Height = 232, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, VerticalContentAlignment = VerticalAlignment.Top }; AutomationProperties.SetName(t, "Texto de la licencia"); cuerpo.Children.Add(t);
                }
                Texto("El texto oficial está en inglés. Para usar el programa no hace falta aceptarla; para compartirlo o modificarlo, sí.", true, 0).Margin = new Thickness(0, 10, 0, 0); seguir.Content = "Siguiente"; break;
            case 2:
                Grande("Dónde instalarlo");
                var caja = new TextBox { Text = carpeta, Width = 500 }; AutomationProperties.SetName(caja, "Carpeta de instalación"); caja.TextChanged += (s, e) => carpeta = caja.Text;
                var ex = Boton("Examinar", "Boton", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Elige dónde instalar Panel RTCW" }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) caja.Text = Path.Combine(d.SelectedPath, Motor.Nombre); }); ex.Margin = new Thickness(10, 0, 0, 0); ex.IsEnabled = ya == null; caja.IsReadOnly = ya != null;
                cuerpo.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { caja, ex } });
                Texto("Ocupa " + Motor.Tamano() / 1048576 + " MB. Se instala solo para tu usuario de Windows.", true, 18);
                Llave("Crear un acceso directo en el escritorio", escritorio, v => escritorio = v); Texto("También aparecerá en el menú Inicio, y podrás quitarlo desde Configuración > Aplicaciones.", true, 0);
                seguir.Content = ya != null ? "Actualizar" : "Instalar"; break;
            case 3: Progreso("Instalando"); break;
            case 4:
                Grande("Listo"); Texto("Panel RTCW " + Motor.Version + " quedó instalado en:"); Texto(carpeta, true, 18);
                Llave("Abrir el panel ahora", abrir, v => abrir = v); Texto("Si usabas la versión suelta en la carpeta del juego, tus perfiles se traen solos la primera vez.", true, 0).Margin = new Thickness(0, 12, 0, 0); seguir.Content = "Terminar"; break;
        }
    }
    void Juego(string n, string ruta)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        p.Children.Add(new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, Fill = R(ruta != null ? "Verde" : "Rojo"), Stroke = R("Borde"), Margin = new Thickness(0, 4, 10, 0), VerticalAlignment = VerticalAlignment.Top });
        p.Children.Add(new StackPanel { Children = { new TextBlock { Text = n }, new TextBlock { Text = ruta ?? "No lo encontré en Steam. Puedes instalar igual y elegir su carpeta en Ajustes.", Foreground = R("Suave"), FontSize = 12 } } }); cuerpo.Children.Add(p);
    }
    void Progreso(string t)
    {
        Grande(t); barra = new ProgressBar { Height = 22, Maximum = 100, Background = R("Hueco"), Foreground = R("Acento"), BorderBrush = R("Hundido"), Margin = new Thickness(0, 10, 0, 10) }; AutomationProperties.SetName(barra, "Progreso"); cuerpo.Children.Add(barra); detalle = Texto("", true); seguir.IsEnabled = false; seguir.Content = "Siguiente";
    }
    void DibujarQuitar()
    {
        paso.Text = desde;
        if (pagina == 0)
        {
            Grande("¿Quitar Panel RTCW?"); Texto("Se borran el programa, sus accesos directos y los archivos temporales del servidor. Tus juegos, mapas y partidas no se tocan.", false, 18);
            Llave("Borrar también mis perfiles y ajustes del panel", borrarTodo, v => borrarTodo = v); Texto("Si lo dejas apagado, seguirán ahí por si lo vuelves a instalar.", true, 0); seguir.Content = "Quitar";
        }
        else if (pagina == 3) Progreso("Quitando"); else { Grande("Listo"); Texto("Panel RTCW se quitó de tu PC."); if (!borrarTodo) Texto("Tus perfiles siguen en " + Motor.Datos, true); seguir.Content = "Terminar"; }
    }

    async void Seguir()
    {
        if (pagina == 4) { hecho = true; if (!quitar && abrir) try { Process.Start(new ProcessStartInfo(Path.Combine(carpeta, Motor.Exe)) { WorkingDirectory = carpeta }); } catch (Exception e) { Avisar(e.Message); } Close(); return; }
        if (!quitar && pagina < 2) { pagina++; Dibujar(); return; }
        if (!quitar) try { carpeta = Motor.Validar(carpeta); } catch (Problema e) { Avisar(e.Message); return; }
        int volver = pagina; pagina = 3; Dibujar(); ocupado = true; string error = null; int ultimo = -1;
        Action<int, string> avance = (n, t) => { if (n == ultimo) return; ultimo = n; Dispatcher.BeginInvoke(new Action(() => { barra.Value = n; detalle.Text = t; })); };
        await Task.Run(() => { try { if (quitar) Motor.Quitar(desde, borrarTodo, avance); else Motor.Instalar(carpeta, escritorio, avance); } catch (Problema e) { error = e.Message; } catch (Exception e) { error = "Error inesperado: " + e.Message; } });
        ocupado = false; if (error != null) { Avisar(error); pagina = volver; } else pagina = 4;
        Dibujar();
    }
    void Avisar(string t) { MessageBox.Show(this, t, "Panel RTCW", MessageBoxButton.OK, MessageBoxImage.Warning); }

    [STAThread]
    static int Main(string[] args)
    {
        Func<string, string> valor = k => args.Where(a => a.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(k.Length + 1)).FirstOrDefault();
        Func<string, bool> hay = k => args.Any(a => a.Equals(k, StringComparison.OrdinalIgnoreCase));
        bool silencio = hay("/silencioso"); string aqui = System.Reflection.Assembly.GetExecutingAssembly().Location, desde = valor("/desde");
        try
        {
            if (Motor.EsInstalador)
            {
                if (silencio) { Motor.Instalar(valor("/carpeta") ?? Motor.CarpetaPorDefecto(), !hay("/sinescritorio"), (n, t) => { }); return 0; }
            }
            else if (desde == null)
            {
                // Un programa no puede borrarse a sí mismo mientras corre: sigue desde una copia temporal.
                var copia = Path.Combine(Path.GetTempPath(), "PanelRTCW-quitar-" + Guid.NewGuid().ToString("N") + ".exe"); File.Copy(aqui, copia);
                var p = Process.Start(new ProcessStartInfo(copia, "\"/desde=" + Path.GetDirectoryName(aqui) + "\" " + string.Join(" ", args)) { UseShellExecute = false }); return 0;
            }
            else if (silencio) { System.Threading.Thread.Sleep(800); Motor.Quitar(desde, hay("/todo"), (n, t) => { }); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }; CargarTema(); var v = new Asistente(!Motor.EsInstalador, desde); app.Run(v); return v.hecho ? 0 : 2;
        }
        catch (Problema e) { if (!silencio) MessageBox.Show(e.Message, "Panel RTCW"); else File.WriteAllText(Path.Combine(Path.GetTempPath(), "PanelRTCW-instalador.log"), e.Message, Encoding.UTF8); return 1; }
        catch (Exception e) { if (!silencio) MessageBox.Show(e.Message, "Panel RTCW"); else File.WriteAllText(Path.Combine(Path.GetTempPath(), "PanelRTCW-instalador.log"), e.ToString(), Encoding.UTF8); return 1; }
        finally { if (desde != null) try { Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + aqui + "\"") { CreateNoWindow = true, UseShellExecute = false }); } catch (Exception) { } }
    }


}
