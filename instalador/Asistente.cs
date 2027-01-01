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

    readonly Button idioma, equis;
    /// <summary>Lo que se escribe una sola vez; el resto lo pone Dibujar.</summary>
    void Rotulos()
    {
        Title = quitar ? Motor.T("Quitar Panel RTCW", "Remove Panel RTCW") : Motor.T("Instalar Panel RTCW", "Install Panel RTCW"); titulo.Text = (quitar ? Motor.T("Quitar ", "Remove ") : "") + "PANEL RTCW";
        cancelar.Content = Motor.T("Cancelar", "Cancel"); atras.Content = Motor.T("Atrás", "Back"); idioma.Content = Motor.T("English", "Español"); AutomationProperties.SetName(equis, Motor.T("Cerrar", "Close"));
    }

    Asistente(bool quitar, string desde)
    {
        this.quitar = quitar; this.desde = desde; carpeta = quitar ? desde : Motor.CarpetaPorDefecto();
        Title = quitar ? Motor.T("Quitar Panel RTCW", "Remove Panel RTCW") : Motor.T("Instalar Panel RTCW", "Install Panel RTCW"); Width = 780; Height = 590; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.SingleBorderWindow;
        Background = R("Fondo"); Foreground = R("Texto"); FontFamily = (FontFamily)Application.Current.Resources["Letra"]; FontSize = 13.5; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        using (var i = Motor.Recurso("lobo.ico")) Icon = BitmapFrame.Create(i, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 86, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false, ResizeBorderThickness = new Thickness(0) });

        var raiz = new Grid { Background = R("Muro") }; raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(86) }); raiz.RowDefinitions.Add(new RowDefinition()); raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cab = new Grid { Background = new LinearGradientBrush(Color.FromArgb(48, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), 90) };
        cab.Children.Add(new System.Windows.Shapes.Rectangle { Fill = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(140, 255, 138, 30), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }) { Center = new Point(.05, .5), GradientOrigin = new Point(.05, .5), RadiusX = .55, RadiusY = 1.9 } });
        var fila = new DockPanel { Margin = new Thickness(16, 0, 12, 0) };
        fila.Children.Add(new Image { Source = (ImageSource)Application.Current.Resources["Emblema"], Height = 70, Margin = new Thickness(0, 0, 14, 0) });
        var x1 = new Button { Content = "\uE8BB", Style = E("Marco"), Background = R("Pintura"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) }; AutomationProperties.SetName(x1, Motor.T("Cerrar", "Close")); x1.Click += (s, e) => Close(); DockPanel.SetDock(x1, Dock.Right); fila.Children.Add(x1);
        titulo.FontFamily = (FontFamily)Application.Current.Resources["Titular"]; titulo.FontSize = 25; titulo.FontWeight = FontWeights.Bold; titulo.Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xD2, 0xBC)); titulo.Text = (quitar ? Motor.T("Quitar ", "Remove ") : "") + "PANEL RTCW"; titulo.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 2, Opacity = 1 };
        paso.Foreground = R("Suave"); fila.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { titulo, paso } }); cab.Children.Add(fila); raiz.Children.Add(cab);

        var marco = new Border { Background = R("Hierro"), BorderBrush = R("Relieve"), BorderThickness = new Thickness(1), Padding = new Thickness(7), Margin = new Thickness(14, 10, 14, 8), Child = new Border { Background = R("Losa"), BorderBrush = R("Borde"), BorderThickness = new Thickness(1), Padding = new Thickness(26, 18, 26, 16), Child = cuerpo } }; Grid.SetRow(marco, 1); raiz.Children.Add(marco);
        var pie = new DockPanel { Margin = new Thickness(16, 2, 16, 14), LastChildFill = false }; Grid.SetRow(pie, 2);
        cancelar = Boton(Motor.T("Cancelar", "Cancel"), "Boton", () => Close()); pie.Children.Add(cancelar);
        seguir = Boton(Motor.T("Siguiente", "Next"), "Principal", Seguir); seguir.IsDefault = true; seguir.MinWidth = 130; seguir.Margin = new Thickness(0); DockPanel.SetDock(seguir, Dock.Right); pie.Children.Add(seguir);
        atras = Boton(Motor.T("Atrás", "Back"), "Boton", () => { pagina--; Dibujar(); }); DockPanel.SetDock(atras, Dock.Right); pie.Children.Add(atras); raiz.Children.Add(pie);
        idioma = Boton("", "Boton", () => { Motor.Ingles = !Motor.Ingles; Rotulos(); Dibujar(); }); idioma.Margin = new Thickness(10, 0, 0, 0); pie.Children.Insert(1, idioma); equis = x1;
        Content = raiz; Rotulos(); Dibujar();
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
        cuerpo.Children.Clear(); atras.Visibility = !quitar && (pagina == 1 || pagina == 2) ? Visibility.Visible : Visibility.Collapsed; cancelar.Visibility = pagina < 3 ? Visibility.Visible : Visibility.Collapsed; seguir.IsEnabled = true; idioma.Visibility = pagina == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (quitar) { DibujarQuitar(); return; }
        var ya = Motor.Instalado();
        paso.Text = pagina < 3 ? Motor.T("Paso ", "Step ") + (pagina + 1) + Motor.T(" de 3  ·  versión ", " of 3  ·  version ") + Motor.Version : Motor.T("Versión ", "Version ") + Motor.Version;
        switch (pagina)
        {
            case 0:
                Grande(ya != null ? Motor.T("Actualizar el panel", "Update the panel") : Motor.T("Bienvenido", "Welcome"));
                Texto(ya != null ? Motor.T("Ya tienes la versión ", "You already have version ") + ya[1] + Motor.T(". Se actualizará y tus perfiles se conservan.", ". It will be updated and your profiles are kept.") : Motor.T("Este asistente instala el panel para administrar tus servidores de RealRTCW Coop, del multijugador de RTCW y de Enemy Territory.", "This wizard installs the panel to manage your RealRTCW Coop, RTCW multiplayer and Enemy Territory servers."));
                Texto(Motor.T("Lleva todo lo necesario: no descarga nada ni pide permisos de administrador.", "It includes everything it needs: it downloads nothing and does not ask for administrator rights."), true, 20);
                Grande(Motor.T("Tus juegos", "Your games"));
                Juego("RealRTCW", Motor.BuscarJuego("RealRTCW", @"coop\RTCWCoopDED.x64.exe")); Juego("Return to Castle Wolfenstein", Motor.BuscarJuego("Return To Castle Wolfenstein", @"Main\pak0.pk3"));
                Texto(Motor.T("El panel no incluye archivos de los juegos: usa los tuyos.", "The panel does not include game files: it uses yours."), true, 0); seguir.Content = Motor.T("Siguiente", "Next"); break;
            case 1:
                Grande(Motor.T("Licencia: GNU GPL versión 3", "License: GNU GPL version 3"));
                Texto(Motor.T("Es software libre, con la misma licencia que RealRTCW. Puedes usarlo, copiarlo, estudiarlo y modificarlo. Si compartes una versión tuya, debes compartir también su código con esta licencia. Se ofrece sin garantía.", "It is free software, under the same license as RealRTCW. You can use, copy, study and modify it. If you share your own version, you must also share its code under this license. It comes with no warranty."), false, 10);
                using (var r = new StreamReader(Motor.Recurso("LICENSE"), Encoding.UTF8))
                {
                    var t = new TextBox { Text = r.ReadToEnd(), IsReadOnly = true, Height = 232, FontFamily = new FontFamily("Consolas"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, VerticalContentAlignment = VerticalAlignment.Top }; AutomationProperties.SetName(t, Motor.T("Texto de la licencia", "License text")); cuerpo.Children.Add(t);
                }
                Texto(Motor.T("El texto oficial está en inglés. Para usar el programa no hace falta aceptarla; para compartirlo o modificarlo, sí.", "You do not need to accept it to use the program; you do to share or modify it."), true, 0).Margin = new Thickness(0, 10, 0, 0); seguir.Content = Motor.T("Siguiente", "Next"); break;
            case 2:
                Grande(Motor.T("Dónde instalarlo", "Where to install it"));
                var caja = new TextBox { Text = carpeta, Width = 500 }; AutomationProperties.SetName(caja, Motor.T("Carpeta de instalación", "Installation folder")); caja.TextChanged += (s, e) => carpeta = caja.Text;
                var ex = Boton(Motor.T("Examinar", "Browse"), "Boton", () => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = Motor.T("Elige dónde instalar Panel RTCW", "Choose where to install Panel RTCW") }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) caja.Text = Path.Combine(d.SelectedPath, Motor.Nombre); }); ex.Margin = new Thickness(10, 0, 0, 0); ex.IsEnabled = ya == null; caja.IsReadOnly = ya != null;
                cuerpo.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { caja, ex } });
                Texto(Motor.T("Ocupa ", "It takes ") + Motor.Tamano() / 1048576 + Motor.T(" MB. Se instala solo para tu usuario de Windows.", " MB. It is installed only for your Windows user."), true, 18);
                Llave(Motor.T("Crear un acceso directo en el escritorio", "Create a desktop shortcut"), escritorio, v => escritorio = v); Texto(Motor.T("También aparecerá en el menú Inicio, y podrás quitarlo desde Configuración > Aplicaciones.", "It will also appear in the Start menu, and you can remove it from Settings > Apps."), true, 0);
                seguir.Content = ya != null ? Motor.T("Actualizar", "Update") : Motor.T("Instalar", "Install"); break;
            case 3: Progreso(Motor.T("Instalando", "Installing")); break;
            case 4:
                Grande(Motor.T("Listo", "Done")); Texto("Panel RTCW " + Motor.Version + Motor.T(" quedó instalado en:", " was installed in:")); Texto(carpeta, true, 18);
                Llave(Motor.T("Abrir el panel ahora", "Open the panel now"), abrir, v => abrir = v); Texto(Motor.T("Si usabas la versión suelta en la carpeta del juego, tus perfiles se traen solos la primera vez.", "If you used the standalone version in the game folder, your profiles are brought over automatically the first time."), true, 0).Margin = new Thickness(0, 12, 0, 0); seguir.Content = Motor.T("Terminar", "Finish"); break;
        }
    }
    void Juego(string n, string ruta)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        p.Children.Add(new System.Windows.Shapes.Ellipse { Width = 11, Height = 11, Fill = R(ruta != null ? "Verde" : "Rojo"), Stroke = R("Borde"), Margin = new Thickness(0, 4, 10, 0), VerticalAlignment = VerticalAlignment.Top });
        p.Children.Add(new StackPanel { Children = { new TextBlock { Text = n }, new TextBlock { Text = ruta ?? Motor.T("No lo encontré en Steam. Puedes instalar igual y elegir su carpeta en Ajustes.", "I did not find it in Steam. You can install anyway and choose its folder in Settings."), Foreground = R("Suave"), FontSize = 12 } } }); cuerpo.Children.Add(p);
    }
    void Progreso(string t)
    {
        Grande(t); barra = new ProgressBar { Height = 22, Maximum = 100, Background = R("Hueco"), Foreground = R("Acento"), BorderBrush = R("Hundido"), Margin = new Thickness(0, 10, 0, 10) }; AutomationProperties.SetName(barra, Motor.T("Progreso", "Progress")); cuerpo.Children.Add(barra); detalle = Texto("", true); seguir.IsEnabled = false; seguir.Content = Motor.T("Siguiente", "Next");
    }
    void DibujarQuitar()
    {
        paso.Text = desde;
        if (pagina == 0)
        {
            Grande(Motor.T("¿Quitar Panel RTCW?", "Remove Panel RTCW?")); Texto(Motor.T("Se borran el programa, sus accesos directos y los archivos temporales del servidor. Tus juegos, mapas y partidas no se tocan.", "The program, its shortcuts and the temporary server files are deleted. Your games, maps and saves are not touched."), false, 18);
            Llave(Motor.T("Borrar también mis perfiles y ajustes del panel", "Also delete my panel profiles and settings"), borrarTodo, v => borrarTodo = v); Texto(Motor.T("Si lo dejas apagado, seguirán ahí por si lo vuelves a instalar.", "If you leave it off, they will stay there in case you install it again."), true, 0); seguir.Content = Motor.T("Quitar", "Remove");
        }
        else if (pagina == 3) Progreso(Motor.T("Quitando", "Removing")); else { Grande(Motor.T("Listo", "Done")); Texto(Motor.T("Panel RTCW se quitó de tu PC.", "Panel RTCW was removed from your PC.")); if (!borrarTodo) Texto(Motor.T("Tus perfiles siguen en ", "Your profiles are still in ") + Motor.Datos, true); seguir.Content = Motor.T("Terminar", "Finish"); }
    }

    async void Seguir()
    {
        if (pagina == 4) { hecho = true; if (!quitar && abrir) try { Process.Start(new ProcessStartInfo(Path.Combine(carpeta, Motor.Exe)) { WorkingDirectory = carpeta }); } catch (Exception e) { Avisar(e.Message); } Close(); return; }
        if (!quitar && pagina < 2) { pagina++; Dibujar(); return; }
        if (!quitar) try { carpeta = Motor.Validar(carpeta); } catch (Problema e) { Avisar(e.Message); return; }
        int volver = pagina; pagina = 3; Dibujar(); ocupado = true; string error = null; int ultimo = -1;
        Action<int, string> avance = (n, t) => { if (n == ultimo) return; ultimo = n; Dispatcher.BeginInvoke(new Action(() => { barra.Value = n; detalle.Text = t; })); };
        await Task.Run(() => { try { if (quitar) Motor.Quitar(desde, borrarTodo, avance); else Motor.Instalar(carpeta, escritorio, avance); } catch (Problema e) { error = e.Message; } catch (Exception e) { error = Motor.T("Error inesperado: ", "Unexpected error: ") + e.Message; } });
        ocupado = false; if (error != null) { Avisar(error); pagina = volver; } else pagina = 4;
        Dibujar();
    }
    void Avisar(string t) { MessageBox.Show(this, t, "Panel RTCW", MessageBoxButton.OK, MessageBoxImage.Warning); }

    [STAThread]
    static int Main(string[] args)
    {
        Func<string, string> valor = k => args.Where(a => a.StartsWith(k + "=", StringComparison.OrdinalIgnoreCase)).Select(a => a.Substring(k.Length + 1)).FirstOrDefault();
        Func<string, bool> hay = k => args.Any(a => a.Equals(k, StringComparison.OrdinalIgnoreCase));
        if (valor("/idioma") != null) Motor.Ingles = valor("/idioma") != "es";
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
                var p = Process.Start(new ProcessStartInfo(copia, "\"/desde=" + Path.GetDirectoryName(aqui) + "\" /idioma=" + (Motor.Ingles ? "en" : "es") + " " + string.Join(" ", args)) { UseShellExecute = false }); return 0;
            }
            else if (silencio) { System.Threading.Thread.Sleep(800); Motor.Quitar(desde, hay("/todo"), (n, t) => { }); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }; CargarTema(); var v = new Asistente(!Motor.EsInstalador, desde); app.Run(v); return v.hecho ? 0 : 2;
        }
        catch (Problema e) { if (!silencio) MessageBox.Show(e.Message, "Panel RTCW"); else File.WriteAllText(Path.Combine(Path.GetTempPath(), "PanelRTCW-instalador.log"), e.Message, Encoding.UTF8); return 1; }
        catch (Exception e) { if (!silencio) MessageBox.Show(e.Message, "Panel RTCW"); else File.WriteAllText(Path.Combine(Path.GetTempPath(), "PanelRTCW-instalador.log"), e.ToString(), Encoding.UTF8); return 1; }
        finally { if (desde != null) try { Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + aqui + "\"") { CreateNoWindow = true, UseShellExecute = false }); } catch (Exception) { } }
    }


}
