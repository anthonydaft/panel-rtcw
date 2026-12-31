// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PanelCoop;

public record Renglon(string Texto, Brush Color);

public partial class Ventana : Window
{
    readonly Datos datos = Datos.Cargar();
    readonly Servidor servidor = new();
    readonly ObservableCollection<Renglon> renglones = [];
    readonly List<string> historial = [];
    readonly List<DateTime> caidas = [];
    readonly DispatcherTimer guardar = new() { Interval = TimeSpan.FromMilliseconds(500) };
    List<Mapa> mapas = [];
    Edicion Ed => perfil.Ed;
    bool Mio => servidor.Estado == Estado.Apagado || servidor.Ed == Ed;
    List<string>? captura;
    Func<string, bool> filtroCaptura = _ => false;
    Perfil perfil;
    Aplica pendiente = Aplica.EnVivo;
    string pagina = "Partida";
    int posHistorial;
    bool cargando, ocupado, cerrando, seguir = true;
    double fuego;
    StackPanel? listaJugadores;

    Brush R(string k) => (Brush)FindResource(k);
    Style E(string k) => (Style)FindResource(k);
    bool Activo => servidor.Estado is Estado.Encendido or Estado.Iniciando;
    Mapa MapaElegido => mapas.FirstOrDefault(m => m.Id == perfil.Mapa) ?? new Mapa(perfil.Mapa, perfil.Mapa, "");

    static readonly Dictionary<string, string> Iconos = new() { ["Partida"] = "\uE7C1", ["Mapas"] = "\uE707", ["Reglas"] = "\uE82D", ["Trucos"] = "\uE945", ["Acceso"] = "\uE72E", ["Red"] = "\uE968", ["Jugadores"] = "\uE716", ["Contenido"] = "\uE7B8", ["Bots"] = "\uE99A", ["MiJuego"] = "\uE7FC", ["Avanzado"] = "\uE721", ["Ajustes"] = "\uE713" };

    static readonly HashSet<string> deVolver = ["No", "Cancelar", "Quitar", "Quitar todos", "Eliminar", "Expulsar", "Banear", "Detener servidor", "Salir del servidor", "Parar demo", "Limpiar"];

    /// <summary>Un solo enganche para todos los botones, presentes y futuros, con ratón o teclado.</summary>
    static void SonidoAlPulsar(object s, RoutedEventArgs e)
    {
        // Con el ratón suena al presionar, sin esperar a que se dibuje la página; el clic queda para el teclado.
        if (e.RoutedEvent == ButtonBase.ClickEvent && s == yaSono) { yaSono = null; return; }
        yaSono = e.RoutedEvent == ButtonBase.ClickEvent ? null : s;
        if (s is RepeatButton) return;      // las flechas y el fondo de las barras de desplazamiento
        Sonidos.Tocar(s is ButtonBase { Content: string t } b && (deVolver.Contains(t) || AutomationProperties.GetName(b) is "Cerrar ventana" or "Minimizar ventana") ? Son.Volver : Son.Aceptar);
    }
    static object? yaSono;
    static bool sonidoEncima;
    static Point ultimoPunto = new(-1, -1);

    /// <summary>Suena al entrar en un control solo si se movió el ratón, no si el control se movió bajo él (al desplazar o cambiar de página).</summary>
    static void SonidoEncima(object s, MouseEventArgs e)
    {
        if (!sonidoEncima || s is RepeatButton or DataGridColumnHeader || GetWindow((DependencyObject)s) is not { } v) return;
        var p = v.PointToScreen(e.GetPosition(v));
        if (p == ultimoPunto) return;
        ultimoPunto = p;
        Sonidos.Tocar(Son.Encima);
    }
    Task PrepararSonidos() => Sonidos.Preparar(datos.CarpetaCoop, datos.CarpetaRtcw, datos.Sonido, datos.NivelVolumen);

    public Ventana()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Encajar();
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler(SonidoAlPulsar), true);
        EventManager.RegisterClassHandler(typeof(ButtonBase), PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(SonidoAlPulsar), true);
        foreach (var t in new[] { typeof(ButtonBase), typeof(TextBox), typeof(ComboBox), typeof(ComboBoxItem), typeof(DataGridRow) })
            EventManager.RegisterClassHandler(t, MouseEnterEvent, new MouseEventHandler(SonidoEncima), true);
        sonidoEncima = datos.SonidoEncima;
        _ = PrepararSonidos();
        perfil = datos.Perfiles.FirstOrDefault(p => p.Nombre == datos.Actual && p.Edicion == datos.Edicion) ?? datos.Perfiles.First(p => p.Edicion == datos.Edicion);
        Terminal.ItemsSource = renglones;
        foreach (var e in Edicion.Todas)
        {
            var b = new RadioButton { Content = e.PorRcon ? "Multijugador" : "Coop", ToolTip = e.Nombre, GroupName = "edicion", Style = E("Segmento"), IsChecked = e == Ed };
            b.Checked += async (_, _) => await CambiarEdicion(e);
            Ediciones.Children.Add(b);
        }
        PrepararEdicion();
        foreach (var (t, c) in new[] { ("Estado", "status"), ("Reiniciar mapa", "map_restart 0"), ("Información", "serverinfo") })
        {
            var b = Boton(t, () => Ordenar(c)); b.Padding = new(9, 5, 9, 5); Rapidos.Children.Add(b);
        }
        siguiente = Boton("Siguiente mapa", () => Ordenar("vstr nextmap")); siguiente.Padding = new(9, 5, 9, 5); siguiente.Visibility = Ed.PorRcon ? Visibility.Visible : Visibility.Collapsed; Rapidos.Children.Add(siguiente);
        servidor.Linea += l => Dispatcher.BeginInvoke(() => LlegoLinea(l));
        servidor.Cambio += () => Dispatcher.BeginInvoke(PintarEstado);
        servidor.Caida += c => Dispatcher.BeginInvoke(() => SeCayo(c));
        AllowDrop = true;
        reposo.Tick += (_, _) => { reposo.Stop(); busqueda = BuscarContenido(); };
        guardar.Tick += (_, _) => { guardar.Stop(); Persistir(); };
        PintarEstado(); Dibujar();
        Escribir("Terminal lista. Inicia el servidor y escribe aquí cualquier comando, igual que en la ventana del .bat.", "Suave");
    }

    /// <summary>La ventana nace con un tamaño fijo; aquí se recorta a lo que deja libre la pantalla donde aparece.</summary>
    void Encajar()
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).Handle; var m = new MonitorInfo { Largo = Marshal.SizeOf<MonitorInfo>() };
        var u = SystemParameters.WorkArea; var util = new Pantalla.Hueco(u.X, u.Y, u.Width, u.Height);
        if (GetMonitorInfo(MonitorFromWindow(h, 2), ref m) && PresentationSource.FromVisual(this)?.CompositionTarget is { } ct)
        {
            var a = ct.TransformFromDevice.Transform(new Point(m.UtilX, m.UtilY)); var b = ct.TransformFromDevice.Transform(new Point(m.UtilX2, m.UtilY2));
            util = new(a.X, a.Y, b.X - a.X, b.Y - a.Y);
        }
        util = Pantalla.Leer(Environment.GetEnvironmentVariable("PANELRTCW_PANTALLA"), util.X, util.Y) ?? util;
        var (v, minAncho, minAlto) = Pantalla.Encajar(util, Width, Height, MinWidth, MinHeight);
        (MinWidth, MinHeight) = (minAncho, minAlto); (Width, Height, Left, Top) = (v.Ancho, v.Alto, v.X, v.Y);
    }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Largo, X, Y, X2, Y2, UtilX, UtilY, UtilX2, UtilY2, Marcas; }
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint marcas);
    [DllImport("user32", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo i);

    Button? siguiente;

    /// <summary>Rehace el menú, los perfiles y los mapas para el juego elegido.</summary>
    void PrepararEdicion()
    {
        Juego.Ed = Ed; datos.Edicion = Ed.Id; mapas = [.. Ed.Mapas];
        valoresSrv.Clear(); valoresJuego.Clear();
        Nav.Children.Clear();
        if (!Ed.Paginas.Contains(pagina)) pagina = "Partida";
        foreach (var n in Ed.Paginas)
        {
            var b = new RadioButton { Content = n switch { "Acceso" => "Contraseñas y acceso", "Avanzado" => "Todos los comandos", "MiJuego" => "Mi juego", "Red" => "Red y rendimiento", _ => n }, Tag = Iconos[n], Style = E("Nav"), GroupName = "nav", IsChecked = n == pagina };
            b.Checked += (_, _) => { pagina = n; Desplaza.ScrollToTop(); Dibujar(); };
            Nav.Children.Add(b);
        }
        if (siguiente != null) siguiente.Visibility = Ed.PorRcon ? Visibility.Visible : Visibility.Collapsed;
        BtnConsola.Visibility = Ed.PorRcon ? Visibility.Collapsed : Visibility.Visible;
        LlenarPerfiles();
        VigilarContenido();
    }

    async Task CambiarEdicion(Edicion nueva)
    {
        await Dispatcher.Yield();      // deja terminar el clic antes de abrir un aviso
        if (nueva == Ed) return;
        if (ocupado || (Activo && !Sino($"El servidor de {Ed.Nombre} está encendido. ¿Detenerlo y pasar a {nueva.Nombre}?")))
        { ((RadioButton)Ediciones.Children[Array.IndexOf(Edicion.Todas, Ed)]).IsChecked = true; return; }
        if (Activo) await Ocupar(servidor.Detener);
        datos.UltimoPerfil[Ed.Id] = perfil.Nombre;
        perfil = datos.Perfiles.FirstOrDefault(p => p.Edicion == nueva.Id && p.Nombre == datos.UltimoPerfil.GetValueOrDefault(nueva.Id)) ?? datos.Perfiles.First(p => p.Edicion == nueva.Id);
        AlServidor.IsChecked = true;
        PrepararEdicion(); Guardar(); Dibujar(); PintarEstado();
        Escribir($"Ahora manejas {Ed.Nombre}.", "Acento");
    }

    // ---------- estado y arranque ----------

    void PintarEstado()
    {
        var (t, c) = servidor.Estado switch
        {
            Estado.Encendido => ("Servidor encendido", "Verde"), Estado.Iniciando => ("Iniciando...", "Acento"),
            Estado.Deteniendo => ("Deteniendo...", "Acento"), _ => ("Servidor apagado", "Suave"),
        };
        TxtEstado.Text = t; Luz.Fill = R(c);
        // La antorcha del dintel se enciende con el servidor. Una sola transición: no gasta nada después.
        var brasa = servidor.Estado is Estado.Encendido ? 1.0 : servidor.Estado == Estado.Iniciando ? .45 : 0;
        if (brasa != fuego) { fuego = brasa; Antorcha.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(brasa, TimeSpan.FromMilliseconds(700))); }
        var id = Activo ? servidor.Mapa : perfil.Mapa;
        var nombre = mapas.FirstOrDefault(m => m.Id == id)?.Nombre ?? id;
        TxtDetalle.Text = servidor.Estado == Estado.Encendido
            ? $"{nombre} ({id})  ·  {servidor.Jugadores.Count} de {perfil.Valor(Ed.Cupo)} jugadores  ·  puerto {perfil.Valor("net_port")}"
            : $"Mapa elegido: {nombre} ({id})";
        BtnEncender.Content = Activo ? "Detener servidor" : "Iniciar servidor";
        
        BtnEncender.IsEnabled = !ocupado && servidor.Estado != Estado.Deteniendo;
        BtnReiniciar.IsEnabled = Rapidos.IsEnabled = BtnConsola.IsEnabled = servidor.Estado == Estado.Encendido && !ocupado;
        if (!Activo) pendiente = Aplica.EnVivo;
        PintarAviso();
        PintarJugadores();
    }

    void PintarAviso()
    {
        string? texto = null, boton = null;
        if (Ed.Carpeta(datos) == "" || datos.CarpetaRtcw == "") (texto, boton) = ("Falta indicar dónde está el juego.", "Abrir Ajustes");
        else if (servidor.Estado == Estado.Encendido && pendiente != Aplica.EnVivo)
            (texto, boton) = pendiente == Aplica.ReiniciarMapa
                ? ("Hay cambios que se aplican al reiniciar el mapa. Se pierde el avance en ese mapa.", "Reiniciar mapa")
                : ("Hay cambios que se aplican al reiniciar el servidor. Los jugadores tendrán que volver a entrar.", "Reiniciar servidor");
        else if (perfil.Valor("dedicated") == "2" && perfil.Trucos && perfil.Valor("g_password") == "")
            (texto, boton) = ("El servidor saldrá en la lista pública con trucos y sin contraseña: cualquiera podrá entrar y usarlos.", "Revisar acceso");
        else if (sinVer > 0 && pagina != "Mapas") (texto, boton) = (sinVer == 1 ? "Hay 1 mapa nuevo." : $"Hay {sinVer} mapas nuevos.", "Ver mapas");
        Aviso.Visibility = texto == null ? Visibility.Collapsed : Visibility.Visible;
        TxtAviso.Text = texto; BtnAviso.Content = boton;
    }

    async void Aviso_Click(object s, RoutedEventArgs e)
    {
        switch (BtnAviso.Content)
        {
            case "Reiniciar mapa": pendiente = Aplica.EnVivo; Ordenar("map_restart 0"); PintarAviso(); break;
            case "Reiniciar servidor": await Reiniciar(); break;
            case "Revisar acceso": Ir("Acceso"); break;
            case "Ver mapas": grupoMapas = mapas.Where(m => nuevos.Contains(Clave(Ed, m))).Select(GrupoDe).LastOrDefault() ?? ""; sinVer = 0; PintarAviso(); Ir("Mapas"); break;
            default: Ir("Ajustes"); break;
        }
    }

    void Ir(string p) => ((RadioButton)Nav.Children[Array.IndexOf(Ed.Paginas, p)]).IsChecked = true;

    async Task Ocupar(Func<Task> f)
    {
        if (ocupado) return;
        ocupado = true; PintarEstado();
        try { await f(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        { var t = Rutas.Explicar(ex); Escribir(t, "Rojo"); Avisar(t); }
        finally { ocupado = false; PintarEstado(); }
    }

    async Task Arrancar()
    {
        if (cerrando) return;
        await busqueda;      // un mapa añadido necesita saber de dónde sale
        Persistir(); pendiente = Aplica.EnVivo;
        Escribir($"Iniciando {MapaElegido.Nombre} ({MapaElegido.Id})...", "Acento");
        var antes = servidor.Biblioteca + servidor.Mod;
        var (ed, carpeta, rtcw) = (Ed, Ed.Carpeta(datos), datos.CarpetaRtcw);
        await servidor.Iniciar(carpeta, rtcw, perfil, MapaElegido);
        var (faltas, ajenos) = await Task.Run(() => Contenido.Faltas(ed, carpeta, rtcw));
        foreach (var f in ajenos) Escribir(f, "Suave");
        foreach (var f in faltas) Escribir(f, "Rojo");
        if (faltas.Count > 0) Escribir("El servidor encendió, pero algún mapa puede fallar. En Steam: clic derecho en el juego > Propiedades > Archivos instalados > Verificar.", "Rojo");
        if (perfil.ConDaga && !servidor.ConDaga) Escribir("Este mapa o tu versión del coop trae otra lógica: los cuchillos se lanzan como en el coop, con " + datos.TeclaCuchillo + ".", "Acento");
        if (antes != servidor.Biblioteca + servidor.Mod && Juego.Abierto) Escribir("Este mapa usa otro contenido: cierra tu juego y pulsa \"Entrar a jugar\" para verlo.", "Acento");
    }
    Task Reiniciar() => Ocupar(async () => { await servidor.Detener(); await Arrancar(); });
    async void Encender_Click(object s, RoutedEventArgs e) => await Ocupar(Activo ? servidor.Detener : Arrancar);
    async void Reiniciar_Click(object s, RoutedEventArgs e) => await Reiniciar();

    async void SeCayo(int codigo)
    {
        Escribir($"El servidor se cerró solo (código {codigo}).", "Rojo");
        caidas.RemoveAll(c => c < DateTime.Now.AddMinutes(-1));
        caidas.Add(DateTime.Now);
        if (!perfil.Relanzar || cerrando) return;
        if (caidas.Count > 3) { Escribir("Se cayó varias veces seguidas, así que no lo vuelvo a abrir. Prueba con otro mapa u opciones.", "Rojo"); return; }
        var ultimo = mapas.FirstOrDefault(m => m.Id == servidor.Mapa);
        if (ultimo != null) perfil.Mapa = ultimo.Id;
        await Ocupar(Arrancar);
    }

    async Task ElegirMapa(Mapa m)
    {
        perfil.Mapa = m.Id; Guardar();
        if (pagina == "Mapas") Dibujar();
        PintarEstado();
        if (servidor.Estado != Estado.Encendido) return;
        await Ocupar(async () =>
        {
            Escribir($"Cambiando a {m.Nombre} ({m.Id})...", "Acento");
            if (pendiente != Aplica.ReiniciarServidor && await servidor.CambiarMapaEnVivo(m, perfil)) { pendiente = Aplica.EnVivo; return; }
            await servidor.Detener(); await Arrancar();
        });
        if (pagina == "Mapas") Dibujar();
    }

    void Jugar_Click(object s, RoutedEventArgs e)
    {
        var clasico = Ed.PorRcon && datos.ClienteClasico;
        var carpeta = clasico ? datos.CarpetaRtcw : Ed.Carpeta(datos);
        var exe = Path.Combine(carpeta, clasico ? "WolfMP.exe" : Ed.ExeCliente);
        if (!File.Exists(exe)) { Avisar($"No encuentro {Path.GetFileName(exe)}. Revisa Ajustes."); return; }
        if (servidor.Estado != Estado.Encendido) { Avisar("Primero inicia el servidor."); return; }
        if (Juego.Abierto) { Avisar("El juego ya está abierto. Ciérralo o usa el comando reconnect."); return; }
        try { PrepararJuego(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Avisar(Rutas.Explicar(ex)); return; }
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = carpeta };
        void Set(string k, string v) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(k); psi.ArgumentList.Add(v); }
        if (!clasico) Set("fs_steampath", Servidor.Ruta(datos.CarpetaRtcw, carpeta));
        // Abrirlo ya con el mod evita que el juego se reinicie al entrar y pierda las teclas y la contraseña.
        if (servidor.Mod != "") Set("fs_game", servidor.Mod);
        if (servidor.Biblioteca != "") Set("fs_basepath", Servidor.Ruta(servidor.Biblioteca, carpeta));
        if (!clasico) Set("logfile", "2");
        if (Juego.Prueba != null) { Set("fs_homepath", Juego.Prueba); Set("r_fullscreen", "0"); Set("r_mode", "3"); Set("s_initsound", "0"); Set("in_nograb", "1"); }
        if (perfil.Valor("g_password") is { Length: > 0 } clave) Set("password", Perfil.Limpiar(clave));
        var red = Catalogo.RedCliente.First(r => r.Id == perfil.RedCliente).Args;
        for (int i = 0; i < red.Length; i += 2) Set(red[i], red[i + 1]);
        // Los gráficos se leen antes que el .cfg, así que van también aquí. El motor admite 32 órdenes.
        foreach (var (k, v) in datos.AjustesDe(Ed).Where(x => Ed.Entradas.Any(e => !e.Servidor && e.Reinicia && e.Nombre.Equals(x.Key, StringComparison.OrdinalIgnoreCase))).Take(18)) Set(k, Perfil.Limpiar(v));
        if (!clasico) { psi.ArgumentList.Add("+exec"); psi.ArgumentList.Add(Juego.Config); }
        psi.ArgumentList.Add("+connect"); psi.ArgumentList.Add("127.0.0.1:" + perfil.Valor("net_port"));
        try { Process.Start(psi); Escribir("Abriendo el juego y entrando a tu servidor...", "Acento"); }
        catch (Win32Exception ex) { Avisar(ex.Message); }
    }

    // ---------- terminal ----------

    void Escribir(string t, string color)
    {
        renglones.Add(new(t, R(color)));
        if (renglones.Count > 3000) renglones.RemoveAt(0);
    }
    /// <summary>Sigue la última línea, salvo que el usuario haya subido a leer.</summary>
    void Terminal_Mueve(object s, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer sv) return;
        if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) seguir = sv.VerticalOffset >= sv.ScrollableHeight - 5;
        else if (seguir && sv.VerticalOffset < sv.ScrollableHeight - 1) sv.ScrollToEnd();
    }

    void LlegoLinea(string l)
    {
        if (captura != null && filtroCaptura(l)) { captura.Add(l); return; }
        if (l.Trim() == "") return;
        if (l.StartsWith("Loading: maps/") && l.EndsWith(".ents") || l.StartsWith("InitGame:")) _ = ReponerGravedad();
        if (ChkRuido.IsChecked == true && Regex.IsMatch(l, @"^(\*{10}|Resolving |master\.\S+ resolved|Sending heartbeat|Hitch warning|WARNING: main/|is not correct|legitimate RTCW|ClientUserinfoChanged|ClientConnect:|ClientBegin:|Rcon from 127|execing panel_|GL_EXT|Item: |IP6?: |C:\\.*\.pk3 )")) return;
        Escribir(l, Regex.IsMatch(l, "error|can't find|couldn't load|signal 11|bad ", RegexOptions.IgnoreCase) ? "Rojo"
            : Regex.IsMatch(l, @"^(broadcast|say|Server:|Kill:)|entered the game|connected", RegexOptions.IgnoreCase) ? "Verde" : "Texto");
    }

    /// <summary>Cada mapa vuelve a poner la gravedad en 800 al cargar, así que se reenvía la del perfil.</summary>
    async Task ReponerGravedad()
    {
        await Task.Delay(2500);
        if (Activo && perfil.Valor("g_gravity") is var g && g != "800") servidor.Enviar($"set g_gravity \"{Perfil.Limpiar(g)}\"");
    }

    async void Ordenar(string orden)
    {
        orden = orden.Trim().TrimStart('/', '\\');
        if (orden == "") return;
        // Los trucos solo existen en el juego de cada jugador: van allí aunque se escriban para el servidor.
        if (Regex.IsMatch(orden, @"^(god|noclip|notarget|nofatigue|give)\b", RegexOptions.IgnoreCase)) { await AlJuegoVa(orden); return; }
        if (servidor.Estado != Estado.Encendido) { Escribir("El servidor está apagado: inícialo para enviar comandos.", "Rojo"); return; }
        Escribir("> " + orden, "Acento");
        var m = Regex.Match(orden, @"^(coopdevmap|coopmap|devmap|spdevmap|spmap|map)\s+(\w+)$", RegexOptions.IgnoreCase);
        if (m.Success && mapas.FirstOrDefault(x => x.Id.Equals(m.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) is { } mapa) { await ElegirMapa(mapa); return; }
        if (Regex.IsMatch(orden, @"^(quit|killserver)$", RegexOptions.IgnoreCase)) { await Ocupar(servidor.Detener); return; }
        m = Regex.Match(orden, @"^(?:set[aus]?\s+)?(\w+)\s+""?([^""]*)""?$", RegexOptions.IgnoreCase);
        if (m.Success && Ed.Opciones.FirstOrDefault(o => o.Cvar.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) is { } op)
        {
            // Escribió una opción a mano: se envía ya limpia y el panel la refleja.
            perfil[op] = m.Groups[2].Value; servidor.Enviar($"set {op.Cvar} \"{Perfil.Limpiar(perfil[op])}\""); Pendiente(op.Aplica); Guardar(); Dibujar(); PintarEstado();
        }
        else servidor.Enviar(SinAcentos(orden));
    }
    static string SinAcentos(string s) => string.Join('"', s.Split('"').Select(Perfil.Limpiar));

    void Enviar_Click(object s, RoutedEventArgs e)
    {
        var t = TxtOrden.Text;
        if (t.Trim() == "") return;
        historial.Add(t); posHistorial = historial.Count; TxtOrden.Clear();
        if (AlJuego.IsChecked == true) _ = AlJuegoVa(t); else Ordenar(t);
    }
    void Orden_Tecla(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Enviar_Click(s, e); e.Handled = true; }
        else if (e.Key is Key.Up or Key.Down && historial.Count > 0)
        {
            posHistorial = Math.Clamp(posHistorial + (e.Key == Key.Up ? -1 : 1), 0, historial.Count);
            TxtOrden.Text = posHistorial < historial.Count ? historial[posHistorial] : "";
            TxtOrden.CaretIndex = TxtOrden.Text.Length; e.Handled = true;
        }
    }
    void Terminal_Tecla(object s, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control) return;
        var sel = Terminal.SelectedItems.Cast<Renglon>().ToHashSet(ReferenceEqualityComparer.Instance);
        Copiar(string.Join("\r\n", renglones.Where(sel.Contains).Select(r => r.Texto)));
    }
    void Limpiar_Click(object s, RoutedEventArgs e) => renglones.Clear();
    void Consola_Click(object s, RoutedEventArgs e) => servidor.MostrarConsola();
    static void Copiar(string t) { try { if (t != "") Clipboard.SetText(t); } catch (System.Runtime.InteropServices.COMException) { } }

    // ---------- cambios de opciones ----------

    void Pendiente(Aplica a) { if (servidor.Estado == Estado.Encendido && a > pendiente) pendiente = a; }

    void Cambiar(Opcion o, string valor)
    {
        if (cargando) return;
        if (Ed.Ajustar(o.Cvar, valor) is var justo && justo != valor) { valor = justo; Dispatcher.BeginInvoke(Dibujar); }
        if (perfil[o] == valor) return;
        perfil[o] = valor; Guardar();
        if (servidor.Estado == Estado.Encendido)
        {
            if (o.Aplica != Aplica.ReiniciarServidor)
            {
                var c = Multijugador.Orden(o.Cvar, Perfil.Limpiar(valor)) ?? $"set {o.Cvar} \"{Perfil.Limpiar(valor)}\"";
                Escribir("> " + (o.Tipo == Tipo.Clave ? $"set {o.Cvar} \"***\"" : c), "Acento");
                servidor.Enviar(c);
            }
            Pendiente(o.Aplica);
        }
        if (o.Cvar is "g_throwKnives" or "g_throwableKnives" or Daga.Opcion)
        {
            if (servidor.Estado == Estado.Encendido && perfil.ConDaga != servidor.ConDaga) Pendiente(Aplica.ReiniciarServidor);
            if (Juego.Abierto) PonerTeclasCuchillo();
            if (pagina == "Reglas") Dibujar();
        }
        PintarEstado();
    }

    void Guardar() { guardar.Stop(); guardar.Start(); }
    void Persistir()
    {
        try { datos.Actual = perfil.Nombre; if (cerrando) DarPorVistos(); datos.Guardar(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Escribir("No pude guardar los perfiles. " + Rutas.Explicar(ex), "Rojo"); }
    }

    // ---------- perfiles ----------

    void LlenarPerfiles()
    {
        cargando = true;
        CmbPerfil.ItemsSource = datos.Perfiles.Where(p => p.Edicion == Ed.Id).Select(p => p.Nombre).ToList();
        CmbPerfil.SelectedItem = perfil.Nombre;
        cargando = false;
    }
    void Perfil_Cambio(object s, SelectionChangedEventArgs e)
    {
        if (cargando || CmbPerfil.SelectedItem is not string n) return;
        perfil = datos.Perfiles.First(p => p.Nombre == n);
        Pendiente(Aplica.ReiniciarServidor);
        Guardar(); Dibujar(); PintarEstado();
    }
    void PerfilNuevo_Click(object s, RoutedEventArgs e)
    {
        if (Preguntar("Nombre del nuevo perfil", "") is not { Length: > 0 } n) return;
        if (datos.Perfiles.Any(p => p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) { Avisar("Ya existe un perfil con ese nombre."); return; }
        perfil = perfil.Copia(n); datos.Perfiles.Add(perfil);
        Guardar(); LlenarPerfiles(); Dibujar();
    }
    // ---------- páginas ----------

    Button Boton(string t, Action a, bool principal = false)
    {
        var b = new Button { Content = t, Style = E(principal ? "Principal" : "Boton") };
        b.Click += (_, _) => a();
        return b;
    }
    FrameworkElement Titulo(string t) => new StackPanel { Margin = new(0, 0, 0, 10), Children = {
        new Tallado { Texto = t, Tamano = 25, HorizontalAlignment = HorizontalAlignment.Left },
        new Border { Height = 5, Margin = new(0, 5, 0, 0), Background = R("Pintura"), BorderBrush = R("Borde"), BorderThickness = new(1) } } };
    TextBlock Nota(string t) => new() { Text = t, Foreground = R("Suave"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 14) };
    FrameworkElement Sub(string t) => new Tallado { Texto = t, Tamano = 16, Color = R("Acento"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 22, 0, 6) };

    Border Fila(string nombre, string ayuda, FrameworkElement control)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto, MaxWidth = 440 });
        var izq = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 20, 0), Children = { new TextBlock { Text = nombre, FontSize = 14, TextWrapping = TextWrapping.Wrap } } };
        if (ayuda != "") izq.Children.Add(new TextBlock { Text = ayuda, Foreground = R("Suave"), TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        control.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName((control as Panel)?.Children.OfType<TextBox>().FirstOrDefault() ?? control, nombre);
        Grid.SetColumn(control, 1); g.Children.Add(izq); g.Children.Add(control);
        // Surco tallado: línea oscura con su canto iluminado debajo.
        return new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 244, 220)), BorderThickness = new(0, 0, 0, 1),
            Child = new Border { Child = g, BorderBrush = R("Borde"), BorderThickness = new(0, 0, 0, 1), Padding = new(0, 9, 0, 9) } };
    }

    FrameworkElement Segmentos((string Valor, string Texto)[] lista, string actual, Action<string> cambia)
    {
        var w = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var grupo = Guid.NewGuid().ToString();
        if (lista.All(x => x.Valor != actual)) lista = [.. lista, (actual, actual)];
        foreach (var (v, t) in lista)
        {
            var b = new RadioButton { Content = t, GroupName = grupo, IsChecked = v == actual, Style = E("Segmento") };
            b.Checked += (_, _) => cambia(v);
            w.Children.Add(b);
        }
        return w;
    }

    FrameworkElement Caja(string valor, double ancho, bool numero, Action<string> cambia)
    {
        var c = new TextBox { Text = valor, Width = ancho, MaxLength = 120 };
        void Aplicar()
        {
            if (numero && !Regex.IsMatch(c.Text.Trim(), @"^-?\d{1,6}(\.\d+)?$")) { c.Text = valor; return; }
            // Lo que se ve es lo que recibe el juego, que no admite acentos, comillas ni % ; \\ $.
            valor = numero ? c.Text.Trim() : Perfil.Valido(c.Text);
            if (c.Text != valor) c.Text = valor;
            cambia(valor);
        }
        c.LostKeyboardFocus += (_, _) => Aplicar();
        c.KeyDown += (_, e) => { if (e.Key == Key.Enter) Aplicar(); };
        return c;
    }

    FrameworkElement Control(Opcion o)
    {
        var v = perfil[o];
        switch (o.Tipo)
        {
            case Tipo.Interruptor:
                var k = new CheckBox { Style = E("Llave"), IsChecked = v != "0", HorizontalAlignment = HorizontalAlignment.Right };
                AlCambiar(k, () => Cambiar(o, k.IsChecked == true ? "1" : "0"));
                return k;
            // Los modos que traiga el contenido añadido se suman a los de serie.
            case Tipo.Lista: return Segmentos(o.Cvar != "g_gametype" ? o.Lista! : [.. o.Lista!, .. paquetes.SelectMany(p => p.Modos).Where(m => o.Lista!.All(l => l.Valor != m.Valor)).DistinctBy(m => m.Valor)], v, x => Cambiar(o, x));
            case Tipo.Numero: return Caja(v, 110, true, x => Cambiar(o, x));
            case Tipo.Clave:
                var caja = Caja(v, 190, false, x => Cambiar(o, x));
                return new StackPanel { Orientation = Orientation.Horizontal, Children = { caja,
                    new Border { Width = 8 },
                    Boton("Generar", () => { Cambiar(o, RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 10)); Dibujar(); }),
                    Boton("Quitar", () => { Cambiar(o, o.Defecto); Dibujar(); }) } };
            default: return Caja(v, 320, false, x => Cambiar(o, x));
        }
    }

    static void AlCambiar(CheckBox c, Action a) { c.Checked += (_, _) => a(); c.Unchecked += (_, _) => a(); }

    void PonerTeclasCuchillo()
    {
        var o = string.Join("; ", datos.TeclasCuchillo(perfil, Juego.Teclas().GetValueOrDefault(Daga.Boton)).Select(x => $"bind {x.Tecla} \"{x.Orden}\""));
        if (o != "") _ = AlJuegoVa(o);
    }

    Border FilaTeclaCuchillo()
    {
        var t = datos.TeclaCuchillo;
        var otro = Juego.Teclas().GetValueOrDefault(t);
        var b = BotonTecla(t, q =>
        {
            if (perfil.Teclas.ContainsValue(q) || datos.TeclasDe(Ed).ContainsKey(q)) { Avisar($"{q} ya la usas para otra cosa en el panel."); return; }
            datos.TeclaCuchillo = q; Guardar(); Dibujar();
            if (Juego.Abierto) PonerTeclasCuchillo();
        });
        bool daga = perfil.ConDaga;
        var copiar = Boton("Copiar para un amigo", () => Copiar(daga ? $"bind {Daga.Boton} \"{Daga.Bind(null)}\"" : $"bind {t} \"{Catalogo.Lanzar}\"")); copiar.Margin = new(8, 0, 0, 0);
        if (daga) return Fila("Botón derecho del ratón y otra tecla", $"Saca el cuchillo (tecla 1) y pulsa el botón derecho o {t}. Se asignan al entrar a jugar; tus amigos deben pegar una vez la orden en su consola."
            + (otro != null && otro is not (Daga.Lanzar or Catalogo.Lanzar) ? $" Ojo: {t} ya hace \"{otro}\" en tu juego y se reemplazará." : ""), new StackPanel { Orientation = Orientation.Horizontal, Children = { b, copiar } });
        return Fila("Tecla para lanzar el cuchillo", "El juego no trae ninguna. Saca el cuchillo (tecla 1) y púlsala; con otra arma en la mano, la suelta al suelo. Cada jugador necesita la suya."
            + (otro != null && otro != Catalogo.Lanzar ? $" Ojo: {t} ya hace \"{otro}\" en tu juego y se reemplazará." : ""), new StackPanel { Orientation = Orientation.Horizontal, Children = { b, copiar } });
    }

    void Opciones(string seccion)
    {
        foreach (var o in Ed.Opciones.Where(o => o.Seccion == seccion))
        {
            var cuando = o.Aplica switch { Aplica.ReiniciarMapa => "Se aplica al reiniciar el mapa.", Aplica.ReiniciarServidor => "Se aplica al reiniciar el servidor.", _ => "" };
            var fila = Fila(o.Nombre, string.Join(" ", new[] { o.Ayuda, Activo ? cuando : "" }.Where(x => x != "")), Control(o));
            fila.ToolTip = o.Cvar == Catalogo.Trucos ? $"{Ed.OrdenMapa(true)} / {Ed.OrdenMapa(false)}" : o.Cvar[0] == '@' ? null : o.Cvar;
            Pagina.Children.Add(fila);
            if (o.Cvar is Daga.Opcion or "g_throwableKnives") Pagina.Children.Add(FilaTeclaCuchillo());
        }
    }

    void Dibujar()
    {
        cargando = true;
        Pagina.Children.Clear(); listaJugadores = null;
        switch (pagina)
        {
            case "Partida": Pagina.Children.Add(Titulo("Partida")); Opciones("Partida"); Compartir(); break;
            case "Mapas": PaginaMapas(); break;
            case "Contenido": PaginaContenido(); break;
            case "Reglas": Pagina.Children.Add(Titulo("Reglas")); Opciones("Reglas"); break;
            case "Bots":
                Pagina.Children.Add(Titulo("Bots"));
                Pagina.Children.Add(Nota("Los bots y las opciones de esta página usan el mod Omni-bot que trae RealRTCW. Con los bots apagados no tienen efecto."));
                Opciones("Bots"); break;
            case "Trucos": PaginaTrucos(); break;
            case "Acceso": Pagina.Children.Add(Titulo("Contraseñas y acceso")); Pagina.Children.Add(Nota("Con el servidor encendido, las contraseñas cambian al instante. Se guardan como texto normal en tu PC, igual que en el .cfg.")); Opciones("Acceso"); break;
            case "Red": Pagina.Children.Add(Titulo("Red y rendimiento")); Opciones("Red"); break;
            case "Jugadores": PaginaJugadores(); break;
            case "MiJuego": PaginaJuego(); break;
            case "Avanzado": PaginaAvanzado(); break;
            case "Ajustes": PaginaAjustes(); break;
        }
        cargando = false;
    }

    void Compartir()
    {
        Pagina.Children.Add(Sub("Para que entren tus amigos"));
        Pagina.Children.Add(Nota("En el juego abren la consola y pegan esta línea. Las direcciones de aquí son de tu red o VPN; por internet usa la de tu túnel o router."));
        var clave = perfil.Valor("g_password");
        string Linea(string dir) => (clave == "" ? "" : $"password \"{Perfil.Limpiar(clave)}\"; ") + "connect " + dir;
        Pagina.Children.Add(Fila("Dirección pública", "Opcional. Por ejemplo, la de tu túnel, con su puerto.", new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Caja(perfil.DireccionPublica, 220, false, x => { if (perfil.DireccionPublica == x) return; perfil.DireccionPublica = x; Guardar(); }),
            new Border { Width = 8 }, Boton("Copiar", () => { if (perfil.DireccionPublica != "") Copiar(Linea(perfil.DireccionPublica)); }) } }));
        foreach (var (ip, red) in Direcciones())
        {
            var dir = $"{ip}:{perfil.Valor("net_port")}";
            Pagina.Children.Add(Fila(dir, red, Boton("Copiar", () => Copiar(Linea(dir)))));
        }
    }

    static IEnumerable<(string, string)> Direcciones() =>
        from n in NetworkInterface.GetAllNetworkInterfaces()
        where n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
        from a in n.GetIPProperties().UnicastAddresses
        where a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254")
        select (a.Address.ToString(), n.Name);

    void PaginaTrucos()
    {
        Pagina.Children.Add(Titulo("Trucos"));
        Opciones("Trucos");
        Pagina.Children.Add(Sub("Activar ahora en mi juego"));
        Pagina.Children.Add(Nota("Funciona estando dentro de la partida, si abriste el juego con \"Entrar a jugar\"."));
        Pagina.Children.Add(Botonera([.. Catalogo.Teclas.Select(t => (t.Nombre, t.Cmd)), ("Correr sin cansarse", "nofatigue"), ("Blindaje", "give armor")]));
        Pagina.Children.Add(Sub("Teclas para tus trucos"));
        Pagina.Children.Add(Nota("Con \"Entrar a jugar\" quedan asignados a estas teclas: pulsa la tecla para activar y otra vez para quitar."));
        var on = new CheckBox { Style = E("Llave"), IsChecked = perfil.AsignarTeclas };
        AlCambiar(on, () => { perfil.AsignarTeclas = on.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila("Asignar las teclas al entrar a jugar", "Quedan guardadas en la configuración de tu juego.", on));
        var usadas = Juego.Teclas();
        foreach (var (cmd, nombre, _) in Catalogo.Teclas)
        {
            var t = perfil.Teclas.GetValueOrDefault(cmd, "");
            var ayuda = cmd + (usadas.TryGetValue(t, out var otro) && otro != cmd ? $"  ·  Ojo: {t} ya hace \"{otro}\" en tu juego y se reemplazará" : "");
            var b = BotonTecla(t, q =>
            {
                if (perfil.Teclas.Any(x => x.Key != cmd && x.Value == q) || q == datos.TeclaCuchillo) { Avisar($"{q} ya la usas para otra cosa en el panel."); return; }
                perfil.Teclas[cmd] = q; Guardar(); Dibujar();
                if (perfil.AsignarTeclas && Juego.Abierto) _ = AlJuegoVa($"bind {q} \"{cmd}\"");
            });
            Pagina.Children.Add(Fila(nombre, ayuda, b));
        }
        Pagina.Children.Add(new Border { Height = 12 });
        var copia = Boton("Copiar teclas para un amigo", () => Copiar($"set cuchillos \"{Catalogo.OrdenCuchillos}\"; " + string.Join("; ", perfil.Teclas.Select(t => $"bind {t.Value} \"{t.Key}\""))));
        copia.HorizontalAlignment = HorizontalAlignment.Left;
        Pagina.Children.Add(copia);
    }

    void PaginaJugadores()
    {
        Pagina.Children.Add(Titulo("Jugadores"));
        var msj = new TextBox { Width = 320, MaxLength = 120 };
        void Decir() { if (msj.Text.Trim() != "") { Ordenar("say " + msj.Text); msj.Clear(); } }
        msj.KeyDown += (_, e) => { if (e.Key == Key.Enter) Decir(); };
        Pagina.Children.Add(Fila("Mensaje para todos", "", new StackPanel { Orientation = Orientation.Horizontal, Children = { msj, new Border { Width = 8 }, Boton("Enviar", Decir) } }));
        Pagina.Children.Add(Sub("Conectados"));
        Pagina.Children.Add(listaJugadores = new StackPanel());
        PintarJugadores();
        Pagina.Children.Add(Sub("Baneos"));
        FrameworkElement Con(string boton, Action<string> f)
        {
            var c = new TextBox { Width = 190, MaxLength = 45 };
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { c, new Border { Width = 8 }, Boton(boton, () => { if (Regex.IsMatch(c.Text.Trim(), @"^[\w.:/]+$")) { f(c.Text.Trim()); c.Clear(); } }) } };
        }
        Pagina.Children.Add(Fila("Banear una IP", "Por ejemplo 200.10.20.30, o 200.10.20.0/24 para un grupo.", Con("Banear", x => Ordenar("banaddr " + x))));
        Pagina.Children.Add(Fila("Quitar un baneo", "Escribe la IP o el número que aparece al ver los baneos.", Con("Quitar", x => Ordenar("bandel " + x))));
        Pagina.Children.Add(Fila("Lista de baneos", "Se muestra en la terminal.", new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton("Ver baneos", () => Ordenar("listbans")), Boton("Quitar todos", () => { if (Confirma("flushbans")) Ordenar("flushbans"); }) } }));
    }

    string? pintados;
    void PintarJugadores()
    {
        if (listaJugadores == null) return;
        var clave = Activo + string.Join('|', servidor.Jugadores);
        if (listaJugadores.Children.Count > 0 && clave == pintados) return;   // no robar el foco sin motivo
        pintados = clave;
        listaJugadores.Children.Clear();
        if (servidor.Jugadores.Count == 0) listaJugadores.Children.Add(Nota(Activo ? "Todavía no hay nadie." : "El servidor está apagado."));
        foreach (var j in servidor.Jugadores)
            listaJugadores.Children.Add(Fila(j.Nombre, $"Ping {j.Ping}  ·  {j.Puntos} puntos", Acciones(j, Boton("Expulsar", () =>
            {
                if (Sino($"¿Expulsar a {j.Nombre}? Podrá volver a entrar.")) Ordenar($"kick \"{j.Nombre}\"");
            }))));
    }

    void PaginaAjustes()
    {
        Pagina.Children.Add(Titulo("Ajustes"));
        FrameworkElement Carpeta(Func<string, bool> vale, string falta, Action<string> pon) => Boton("Cambiar", () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog();
            if (d.ShowDialog(this) != true) return;
            if (!vale(d.FolderName)) { Avisar(falta); return; }
            pon(d.FolderName); Guardar(); Dibujar(); PintarEstado();
        });
        Pagina.Children.Add(Fila("Carpeta coop", datos.CarpetaCoop == "" ? "Sin encontrar" : datos.CarpetaCoop, Carpeta(Datos.EsCoop, "Ahí no está RTCWCoopDED.x64.exe.", x => { datos.CarpetaCoop = x; VigilarContenido(); })));
        Pagina.Children.Add(Fila("RTCW original", datos.CarpetaRtcw == "" ? "Sin encontrar" : datos.CarpetaRtcw, Carpeta(Datos.EsRtcw, "Ahí no está Main\\pak0.pk3.", x => datos.CarpetaRtcw = x)));
        Pagina.Children.Add(Fila("Multijugador", datos.CarpetaMp == "" ? "Sin encontrar" : datos.CarpetaMp, Carpeta(Edicion.Mp.Valida, "Ahí no está ioWolfMP.x86.exe.", x => datos.CarpetaMp = x)));
        if (Ed.PorRcon) Pagina.Children.Add(Fila("Con qué juego entras", "El clásico es el WolfMP.exe original: entra al servidor, pero no recibe órdenes ni teclas del panel.", Segmentos([("0", "Moderno"), ("1", "Clásico")], datos.ClienteClasico ? "1" : "0", x => { datos.ClienteClasico = x == "1"; Guardar(); })));
        var rel = new CheckBox { Style = E("Llave"), IsChecked = perfil.Relanzar };
        AlCambiar(rel, () => { perfil.Relanzar = rel.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila("Volver a abrir el servidor si se cae", "Hasta 3 veces por minuto, en el mismo mapa.", rel));
        Pagina.Children.Add(Fila("Conexión de tu juego", "Ajusta rate, snaps y cl_maxpackets al entrar a jugar.", Segmentos([.. Catalogo.RedCliente.Select(r => (r.Id, r.Texto))], perfil.RedCliente, x => { perfil.RedCliente = x; Guardar(); })));
        Pagina.Children.Add(Sub("Acerca de"));
        Pagina.Children.Add(Fila($"Panel RTCW {Rutas.Version}", "Software libre bajo la licencia GNU GPL versión 3 o posterior. Puedes usarlo, estudiarlo, modificarlo y compartirlo. Se ofrece sin ninguna garantía. No está hecho ni respaldado por los autores de los juegos.", new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton("Ver licencia", () => AbrirDocumento("LICENSE.txt")), Boton("Código fuente", () => AbrirDocumento("codigo-fuente.zip")) } }));
        async void Oir() { Guardar(); await PrepararSonidos(); Sonidos.Tocar(Son.Aceptar); }
        Pagina.Children.Add(Sub("Sonido del panel"));
        Pagina.Children.Add(Fila("Sonido de los botones", "Se leen de tu propio juego.", Segmentos([("real", "RealRTCW"), ("clasico", "RTCW original"), ("no", "Sin sonido")], datos.Sonido, x => { datos.Sonido = x; Oir(); })));
        var enc = new CheckBox { Style = E("Llave"), IsChecked = datos.SonidoEncima };
        AlCambiar(enc, () => { sonidoEncima = datos.SonidoEncima = enc.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila("Sonar también al pasar por encima", "Botones, casillas y listas, más bajo que al pulsar.", enc));
        Pagina.Children.Add(Fila("Volumen", "", Segmentos([("0.25", "Bajo"), ("0.5", "Medio"), ("0.9", "Alto")], datos.Volumen, x => { datos.Volumen = x; Oir(); })));
        Pagina.Children.Add(Sub("Este perfil"));
        Pagina.Children.Add(Fila(perfil.Nombre, "", new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton("Cambiar nombre", () =>
            {
                if (Preguntar("Nuevo nombre", perfil.Nombre) is not { Length: > 0 } n) return;
                if (datos.Perfiles.Any(p => p != perfil && p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) { Avisar("Ya existe un perfil con ese nombre."); return; }
                perfil.Nombre = n; Guardar(); LlenarPerfiles(); Dibujar();
            }),
            Boton("Eliminar", () =>
            {
                if (datos.Perfiles.Count(p => p.Edicion == Ed.Id) < 2) { Avisar("Es el único perfil que queda."); return; }
                if (!Sino($"¿Eliminar el perfil \"{perfil.Nombre}\"? No se puede deshacer.")) return;
                var ed = Ed.Id; datos.Perfiles.Remove(perfil); perfil = datos.Perfiles.First(p => p.Edicion == ed); Pendiente(Aplica.ReiniciarServidor); Guardar(); LlenarPerfiles(); Dibujar(); PintarEstado();
            }) } }));
        Pagina.Children.Add(Fila("Importar un .cfg", "Lee tus opciones y crea un perfil. No modifica el archivo.", Boton("Elegir archivo", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Configuración (*.cfg)|*.cfg", InitialDirectory = Path.Combine(Ed.Carpeta(datos), Ed.Principal) };
            if (d.ShowDialog(this) != true) return;
            var n = Path.GetFileNameWithoutExtension(d.FileName); var b = n; int i = 2;
            while (datos.Perfiles.Any(p => p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) n = $"{b} {i++}";
            perfil = Perfil.Importar(File.ReadAllText(d.FileName), n, Ed.Id); datos.Perfiles.Add(perfil);
            Pendiente(Aplica.ReiniciarServidor); Guardar(); LlenarPerfiles(); Dibujar(); PintarEstado();
        })));
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (cerrando) return;
        if (Activo)
        {
            e.Cancel = true;
            if (!Sino("El servidor está encendido. ¿Detenerlo y cerrar?")) return;
            cerrando = true;
            await servidor.Detener();
            Persistir(); servidor.Dispose();
            Close();
            return;
        }
        Keyboard.ClearFocus();
        cerrando = true; Persistir(); servidor.Dispose();
    }
}
