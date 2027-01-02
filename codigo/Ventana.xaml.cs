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
    Datos datos = Datos.Cargar();
    readonly ClienteAgente agente = new(Programa.AbrirAgente);
    /// <summary>Un puesto por perfil usado; todos pueden estar encendidos a la vez. "yo" es el que se ve en la ventana.</summary>
    readonly Dictionary<Perfil, Puesto> puestos = [];
    Puesto yo = null!;
    ServidorRemoto servidor => yo.Servidor;
    ObservableCollection<Renglon> renglones => yo.Renglones;
    readonly List<string> historial = [];
    readonly DispatcherTimer guardar = new() { Interval = TimeSpan.FromMilliseconds(500) };
    List<Mapa> mapas = [];
    Edicion Ed => perfil.Ed;
    Perfil perfil { get => yo.Perfil; set => Elegir(value); }
    Aplica pendiente { get => yo.Pendiente; set => yo.Pendiente = value; }
    bool ocupado => yo.Ocupado;
    string pagina = "Partida";
    int posHistorial;
    bool cargando, cerrando, seguir = true;
    double fuego;
    StackPanel? listaJugadores;

    Brush R(string k) => (Brush)FindResource(k);
    Style E(string k) => (Style)FindResource(k);
    bool Activo => yo.Activo;
    Mapa MapaElegido => mapas.FirstOrDefault(m => m.Id == perfil.Mapa) ?? new Mapa(perfil.Mapa, perfil.Mapa, "");

    /// <summary>El puesto de un perfil; se crea la primera vez que hace falta.</summary>
    Puesto De(Perfil p)
    {
        if (puestos.TryGetValue(p, out var ya)) return ya;
        var n = puestos[p] = new Puesto(p, agente.De(p.Id)); var s = n.Servidor;
        void Linea(string l, string? color) => Dispatcher.BeginInvoke(() => { if (color == null) LlegoLinea(n, l); else Escribir(l, color, n); });
        void Cambio() => Dispatcher.BeginInvoke(() => { if (!n.Activo) n.Pendiente = Aplica.EnVivo; PintarEstado(); });
        s.Linea += Linea; s.Cambio += Cambio; n.Soltar = () => { s.Linea -= Linea; s.Cambio -= Cambio; };
        Escribir(Bienvenida, "Suave", n);
        return n;
    }
    static string Bienvenida => Tr("Terminal lista. Inicia el servidor y escribe aquí cualquier comando, igual que en la ventana del .bat.");
    void Elegir(Perfil p)
    {
        var antes = yo; yo = De(p);
        if (antes == yo) return;
        valoresSrv.Clear(); seguir = true; Terminal.ItemsSource = yo.Renglones;
        if (yo.Renglones.Count > 0) Terminal.ScrollIntoView(yo.Renglones[^1]);
    }
    IEnumerable<Puesto> Activos => puestos.Values.Where(p => p.Servidor.Estado != Estado.Apagado);

    static readonly Dictionary<string, string> Iconos = new() { ["Servidores"] = "\uE80A", ["EnVivo"] = "\uE81D", ["Automatico"] = "\uE823", ["Movil"] = "\uE8EA", ["Partida"] = "\uE7C1", ["Mapas"] = "\uE707", ["Reglas"] = "\uE82D", ["Trucos"] = "\uE945", ["Acceso"] = "\uE72E", ["Red"] = "\uE968", ["Jugadores"] = "\uE716", ["Contenido"] = "\uE7B8", ["Bots"] = "\uE99A", ["MiJuego"] = "\uE7FC", ["Avanzado"] = "\uE721", ["Ajustes"] = "\uE713" };

    static readonly HashSet<string> deVolver = ["No", "Cancelar", "Quitar", "Quitar todos", "Eliminar", "Expulsar", "Banear", "Detener servidor", "Salir del servidor", "Parar demo", "Limpiar"];

    /// <summary>Un solo enganche para todos los botones, presentes y futuros, con ratón o teclado.</summary>
    static void SonidoAlPulsar(object s, RoutedEventArgs e)
    {
        // Con el ratón suena al presionar, sin esperar a que se dibuje la página; el clic queda para el teclado.
        if (e.RoutedEvent == ButtonBase.ClickEvent && s == yaSono) { yaSono = null; return; }
        yaSono = e.RoutedEvent == ButtonBase.ClickEvent ? null : s;
        if (s is RepeatButton) return;      // las flechas y el fondo de las barras de desplazamiento
        Sonidos.Tocar(s is ButtonBase { Content: string t } b && (deVolver.Any(v => Tr(v) == t) || b.Tag as string == "volver") ? Son.Volver : Son.Aceptar);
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
    Task PrepararSonidos() => Sonidos.Preparar(datos);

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
        foreach (var e in Edicion.Todas)
        {
            var b = new RadioButton { Content = e.Etiqueta, ToolTip = e.Nombre, GroupName = "edicion", Style = E("Segmento"), IsChecked = e == Ed };
            b.Checked += async (_, _) => await CambiarEdicion(e);
            Ediciones.Children.Add(b);
        }
        PrepararEdicion(); PonerRapidos();
        pulso.Tick += (_, _) => PintarTablero(); pulso.Start(); ojeada.Tick += (_, _) => Mirar();
        AllowDrop = true;
        reposo.Tick += (_, _) => { reposo.Stop(); busqueda = BuscarContenido(); };
        guardar.Tick += (_, _) => { guardar.Stop(); Persistir(); };
        PintarEstado(); Dibujar(); EscucharAgente();
        // El PC se apaga: no es momento de preguntar. El agente termina bien los servidores.
        Application.Current.SessionEnding += (_, _) => { if (cerrando) return; cerrando = true; Terminar(); };
        try { Respaldos.Hoy(datos); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Escribir(Tr("No pude hacer la copia de seguridad de hoy. ") + Rutas.Explicar(ex), "Rojo"); }
        if (datos.Aviso != "") { Escribir(datos.Aviso, "Rojo"); ContentRendered += (_, _) => Avisar(datos.Aviso); }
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
    void PonerRapidos()
    {
        Rapidos.Children.Clear();
        foreach (var (t, c) in new[] { (Tr("Estado"), "status"), (Tr("Reiniciar mapa"), "map_restart 0"), (Tr("Información"), "serverinfo") })
        {
            var b = Boton(t, () => Ordenar(c)); b.Padding = new(9, 5, 9, 5); Rapidos.Children.Add(b);
        }
        siguiente = Boton(Tr("Siguiente mapa"), () => { if (Ed.OrdenSiguiente is { } orden) Ordenar(orden); else _ = ElegirMapa(Ed.Mapas[(Array.FindIndex(Ed.Mapas, m => m.Id == servidor.Mapa) + 1) % Ed.Mapas.Length]); }); siguiente.Padding = new(9, 5, 9, 5); siguiente.Visibility = Ed.ConSiguiente ? Visibility.Visible : Visibility.Collapsed; Rapidos.Children.Add(siguiente);
    }

    /// <summary>Todo lo que se ve pasa al otro idioma sin cerrar nada; los servidores siguen como estaban.</summary>
    void CambiarIdioma(string id)
    {
        var antes = Bienvenida; datos.Idioma = id; Idioma.Poner(id); Textos.Avisar(); agente.Soltar("idioma", new { id });
        // Lo ya escrito en la terminal es historia y se queda como estaba; solo se renueva el saludo.
        foreach (var r in puestos.Values.Select(p => p.Renglones)) if (r.Count > 0 && r[0].Texto == antes) r[0] = r[0] with { Texto = Bienvenida };
        foreach (var (b, e) in Ediciones.Children.Cast<RadioButton>().Zip(Edicion.Todas)) { b.Content = e.Etiqueta; b.ToolTip = e.Nombre; }
        PonerRapidos(); PrepararEdicion(); Guardar(); Dibujar(); PintarEstado();
    }

    /// <summary>Rehace el menú, los perfiles y los mapas para el juego elegido.</summary>
    void PrepararEdicion()
    {
        Juego.Preparar(Ed, datos); datos.Edicion = Ed.Id; mapas = [.. Ed.Mapas];
        valoresSrv.Clear(); valoresJuego.Clear();
        Nav.Children.Clear();
        if (!Ed.Paginas.Contains(pagina)) pagina = "Partida";
        foreach (var n in Ed.Paginas)
        {
            var b = new RadioButton { Content = Tr(n switch { "Acceso" => "Contraseñas y acceso", "Avanzado" => "Todos los comandos", "MiJuego" => "Mi juego", "EnVivo" => "Mapa en vivo", "Automatico" => "Automático", "Movil" => "Móvil", "Red" => "Red y rendimiento", _ => n }), Tag = Iconos[n], Style = E("Nav"), GroupName = "nav", IsChecked = n == pagina };
            b.Checked += (_, _) => { pagina = n; Desplaza.ScrollToTop(); Dibujar(); };
            Nav.Children.Add(b);
        }
        if (siguiente != null) siguiente.Visibility = Ed.ConSiguiente ? Visibility.Visible : Visibility.Collapsed;
        BtnConsola.Visibility = Ed.PorRcon ? Visibility.Collapsed : Visibility.Visible;
        LlenarPerfiles();
        VigilarContenido();
    }

    async Task CambiarEdicion(Edicion nueva)
    {
        await Dispatcher.Yield();      // deja terminar el clic antes de abrir un aviso
        if (nueva == Ed) return;
        VerServidor(datos.Perfiles.FirstOrDefault(p => p.Edicion == nueva.Id && p.Nombre == datos.UltimoPerfil.GetValueOrDefault(nueva.Id)) ?? datos.Perfiles.First(p => p.Edicion == nueva.Id));
        if (Activos.Any(p => p.Perfil.Ed != Ed)) Escribir(Tr($"Ahora manejas {Ed.Nombre}. Lo que dejaste encendido sigue funcionando: míralo en Servidores."), "Acento"); else Escribir(Tr($"Ahora manejas {Ed.Nombre}."), "Acento");
    }

    /// <summary>Pasa la ventana a otro servidor, del juego que sea, sin tocar los que estén encendidos.</summary>
    void VerServidor(Perfil p, string? pagina_ = null)
    {
        var antes = Ed;
        if (p != perfil) { datos.UltimoPerfil[Ed.Id] = perfil.Nombre; perfil = p; }
        datos.UltimoPerfil[Ed.Id] = p.Nombre;
        if (pagina_ != null) pagina = pagina_;
        if (antes != Ed)
        {
            AlServidor.IsChecked = true;
            ((RadioButton)Ediciones.Children[Array.IndexOf(Edicion.Todas, Ed)]).IsChecked = true;
            PrepararEdicion();
        }
        else { LlenarPerfiles(); Ir(pagina); }
        Desplaza.ScrollToTop(); Guardar(); Dibujar(); PintarEstado();
    }

    // ---------- estado y arranque ----------

    void PintarEstado()
    {
        var (t, c) = servidor.Estado switch
        {
            Estado.Encendido => (Tr("Servidor encendido"), "Verde"), Estado.Iniciando => (Tr("Iniciando..."), "Acento"),
            Estado.Deteniendo => (Tr("Deteniendo..."), "Acento"), _ => (Tr("Servidor apagado"), "Suave"),
        };
        var demas = Activos.Count(p => p != yo && p.Activo);
        TxtEstado.Text = t; Luz.Fill = R(c); TxtMas.Text = demas == 0 ? "" : demas == 1 ? Tr("·  y otro más encendido") : Tr($"·  y otros {demas} encendidos");
        // La antorcha del dintel se enciende con el servidor. Una sola transición: no gasta nada después.
        var brasa = servidor.Estado is Estado.Encendido ? 1.0 : servidor.Estado == Estado.Iniciando ? .45 : 0;
        if (brasa != fuego) { fuego = brasa; Antorcha.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(brasa, TimeSpan.FromMilliseconds(700))); }
        var id = Activo ? servidor.Mapa : perfil.Mapa;
        var nombre = mapas.FirstOrDefault(m => m.Id == id)?.Nombre ?? id;
        TxtDetalle.Text = servidor.Estado == Estado.Encendido
            ? Tr($"{nombre} ({id})  ·  {servidor.Jugadores.Count} de {perfil.Valor(Ed.Cupo)} jugadores  ·  puerto {servidor.Puerto}")
            : Tr($"Mapa elegido: {nombre} ({id})");
        BtnEncender.Content = Activo ? Tr("Detener servidor") : Tr("Iniciar servidor");
        
        BtnEncender.IsEnabled = !ocupado && servidor.Estado != Estado.Deteniendo;
        BtnReiniciar.IsEnabled = Rapidos.IsEnabled = BtnConsola.IsEnabled = servidor.Estado == Estado.Encendido && !ocupado;
        PintarAviso();
        PintarJugadores();
        PintarTablero();
    }

    void PintarAviso()
    {
        string? texto = null, boton = null;
        if (Ed.Carpeta(datos) == "" || Ed.Base(datos) == "") (texto, boton) = (Tr("Falta indicar dónde está el juego."), Luego("Abrir Ajustes"));
        else if (servidor.Estado == Estado.Encendido && pendiente != Aplica.EnVivo)
            (texto, boton) = pendiente == Aplica.ReiniciarMapa
                ? (Tr("Hay cambios que se aplican al reiniciar el mapa. Se pierde el avance en ese mapa."), Luego("Reiniciar mapa"))
                : (Tr("Hay cambios que se aplican al reiniciar el servidor. Los jugadores tendrán que volver a entrar."), Luego("Reiniciar servidor"));
        else if (perfil.Valor("dedicated") == "2" && perfil.Trucos && perfil.Valor("g_password") == "")
            (texto, boton) = (Tr("El servidor saldrá en la lista pública con trucos y sin contraseña: cualquiera podrá entrar y usarlos."), Luego("Revisar acceso"));
        else if (!Activo && Ed.AvisoAntesDeEncender(datos, perfil) is { } antes) (texto, boton) = antes;
        else if (sinVer > 0 && pagina != "Mapas") (texto, boton) = (sinVer == 1 ? Tr("Hay 1 mapa nuevo.") : Tr($"Hay {sinVer} mapas nuevos."), Luego("Ver mapas"));
        Aviso.Visibility = texto == null ? Visibility.Collapsed : Visibility.Visible;
        TxtAviso.Text = texto; BtnAviso.Tag = boton; BtnAviso.Content = boton == null ? null : Tr(boton);
    }

    async void Aviso_Click(object s, RoutedEventArgs e)
    {
        switch (BtnAviso.Tag)
        {
            case "Reiniciar mapa": pendiente = Aplica.EnVivo; Ordenar("map_restart 0"); PintarAviso(); break;
            case "Reiniciar servidor": await Reiniciar(yo); break;
            case "Revisar acceso": Ir("Acceso"); break;
            case "Ver mapas": grupoMapas = mapas.Where(m => nuevos.Contains(Clave(Ed, m))).Select(GrupoDe).LastOrDefault() ?? ""; sinVer = 0; PintarAviso(); Ir("Mapas"); break;
            case string t when Ed.Componente(datos) is { } c && c.Boton == t: await Bajar(Ed, c); break;
            default: Ir("Ajustes"); break;
        }
    }

    void Ir(string p) => ((RadioButton)Nav.Children[Array.IndexOf(Ed.Paginas, p)]).IsChecked = true;

    // Lo que sigue dura: recibe su puesto, porque mientras tanto la ventana puede pasar a otro servidor.
    async Task Ocupar(Func<Task> f, Puesto? de = null)
    {
        var x = de ?? yo;
        if (x.Ocupado) return;
        x.Pedido = true; PintarEstado();
        try { await f(); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        { var t = Rutas.Explicar(ex); Escribir(t, "Rojo", x); Avisar(x == yo ? t : $"{x.Perfil.Nombre} ({x.Perfil.Ed.Etiqueta}):\n{t}"); }
        finally { x.Pedido = false; PintarEstado(); }
    }

    /// <summary>El mapa de un perfil, también si es de otro juego que el que se ve ahora.</summary>
    async Task<Mapa> MapaDe(Perfil p, string id)
    {
        if (p.Ed == Ed) await busqueda;      // un mapa añadido necesita saber de dónde sale
        if (p.Ed == Ed && mapas.FirstOrDefault(m => m.Id == id) is { } a) return a;
        if (p.Ed.Mapas.FirstOrDefault(m => m.Id == id) is { } b) return b;
        var ed = p.Ed;
        return (await Task.Run(() => Contenido.Buscar(datos, ed))).Mapas.FirstOrDefault(m => m.Id == id) ?? new Mapa(id, id, "");
    }

    /// <summary>Encender lo hace el agente, que lee perfiles.json: antes hay que guardar lo que se acabe de cambiar.</summary>
    async Task Arrancar(Puesto x, bool reiniciar = false)
    {
        if (cerrando) return;
        Persistir(); x.Pendiente = Aplica.EnVivo; var s = x.Servidor; var antes = s.Biblioteca + s.Mod;
        await (reiniciar ? s.Reiniciar() : s.Encender());
        if (mirado == x) s.Mirar(true);
        if (antes != s.Biblioteca + s.Mod && Juego.Abierto) Escribir(Tr("Este mapa usa otro contenido: cierra tu juego y pulsa \"Entrar a jugar\" para verlo."), "Acento", x);
    }
    Task Reiniciar(Puesto x) => Ocupar(() => Arrancar(x, true), x);
    Task Alternar(Puesto x) => Ocupar(x.Activo ? x.Servidor.Detener : () => Arrancar(x), x);
    async void Encender_Click(object s, RoutedEventArgs e) => await Alternar(yo);
    async void Reiniciar_Click(object s, RoutedEventArgs e) => await Reiniciar(yo);

    async Task ElegirMapa(Mapa m)
    {
        var x = yo; var (perfil, servidor) = (x.Perfil, x.Servidor);
        perfil.Mapa = m.Id; Guardar();
        if (pagina == "Mapas") Dibujar();
        PintarEstado();
        if (servidor.Estado != Estado.Encendido) return;
        await Ocupar(async () =>
        {
            Persistir(); var antes = servidor.Biblioteca + servidor.Mod;
            await servidor.CambiarMapa(m.Id, x.Pendiente == Aplica.ReiniciarServidor); x.Pendiente = Aplica.EnVivo;
            if (mirado == x) servidor.Mirar(true);
            if (antes != servidor.Biblioteca + servidor.Mod && Juego.Abierto) Escribir(Tr("Este mapa usa otro contenido: cierra tu juego y pulsa \"Entrar a jugar\" para verlo."), "Acento", x);
        }, x);
        if (pagina == "Mapas") Dibujar();
    }

    void Jugar_Click(object s, RoutedEventArgs e)
    {
        var l = Ed.Lanzar(datos, servidor);
        if (l.Falta != null) { Avisar(l.Falta); return; }
        var carpeta = l.Carpeta; var exe = Path.Combine(carpeta, l.Exe);
        if (!File.Exists(exe)) { Avisar(Tr($"No encuentro {Path.GetFileName(exe)}. Revisa Ajustes.")); return; }
        if (servidor.Estado != Estado.Encendido) { Avisar(Tr("Primero inicia el servidor.")); return; }
        if (Juego.Abierto) { Avisar(Tr("El juego ya está abierto. Ciérralo o usa el comando reconnect.")); return; }
        try { PrepararJuego(); Juego.OlvidarCierre(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Avisar(Rutas.Explicar(ex)); return; }
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = carpeta };
        void Set(string k, string v) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(k); psi.ArgumentList.Add(v); }
        foreach (var (k, v) in l.Variables ?? []) Set(k, v);
        // Abrirlo ya con el mod evita que el juego se reinicie al entrar y pierda las teclas y la contraseña.
        if (servidor.Mod != "") Set("fs_game", servidor.Mod);
        if (servidor.Biblioteca != "") Set("fs_basepath", Servidor.Ruta(servidor.Biblioteca, carpeta));
        if (l.Obedece) Set("logfile", "2");
        if (Juego.Prueba != null) { Set("fs_homepath", Juego.Prueba); Set("r_fullscreen", "0"); Set("r_mode", "3"); Set("s_volume", "0"); Set("s_musicvolume", "0"); Set("in_nograb", "1"); }
        if (l.Obedece && Ed.BibliotecaDeSonido is { } son) Set("s_alDriver", son);
        if (perfil.Valor("g_password") is { Length: > 0 } clave) Set("password", Perfil.Limpiar(clave));
        var red = Comunes.RedCliente.First(r => r.Id == perfil.RedCliente).Args;
        for (int i = 0; i < red.Length; i += 2) Set(red[i], red[i + 1]);
        // Los gráficos se leen antes que el .cfg, así que van también aquí. El motor admite 32 órdenes.
        foreach (var (k, v) in datos.AjustesDe(Ed).Where(x => Ed.Entradas.Any(e => !e.Servidor && e.Reinicia && e.Nombre.Equals(x.Key, StringComparison.OrdinalIgnoreCase))).Take(18)) Set(k, Perfil.Limpiar(v));
        if (l.Obedece) { psi.ArgumentList.Add("+exec"); psi.ArgumentList.Add(Juego.Config); }
        psi.ArgumentList.Add("+connect"); psi.ArgumentList.Add("127.0.0.1:" + servidor.Puerto);
        try { if (Process.Start(psi) is { } pj) VigilarJuego(pj, yo); Escribir(Tr("Abriendo el juego y entrando a tu servidor...") + l.Aviso, "Acento"); }
        catch (Win32Exception ex) { Avisar(ex.Message); }
    }

    /// <summary>Si el juego se cierra solo al abrirse, se dice: antes parecía que el botón no hacía nada.</summary>
    async void VigilarJuego(Process p, Puesto x)
    {
        using (p)
        {
            using var t = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await p.WaitForExitAsync(t.Token); } catch (OperationCanceledException) { return; }
            if (p.ExitCode == 0 || cerrando) return;
            var log = (Directory.Exists(Juego.Documentos) ? Directory.GetFiles(Juego.Documentos, x.Perfil.Ed.Registro, SearchOption.AllDirectories) : []).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            Escribir(Tr($"El juego se cerró solo al abrirse (código {p.ExitCode:X}). Vuelve a pulsar \"Entrar a jugar\"; si se repite, su registro dice en qué paso se quedó") + (log == null ? "." : ": " + log), "Rojo", x);
            Avisar(Tr("El juego se cerró solo al abrirse. Los detalles están en la terminal."));
        }
    }

    // ---------- terminal ----------

    void Escribir(string t, string color, Puesto? de = null)
    {
        var renglones = (de ?? yo).Renglones;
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

    void LlegoLinea(Puesto x, string l)
    {
        if (x.Captura != null && x.Filtro(l)) { x.Captura.Add(l); return; }
        Pintar(x, l);
    }
    void Pintar(Puesto x, string l)
    {
        if (l.Trim() == "") return;
        if (ChkRuido.IsChecked == true && Regex.IsMatch(l, @"^(\*{10}|Userinfo: |Writing session file |voice: |Medic_Revive: |Item: |Resolving |master\.\S+ resolved|Sending heartbeat|Hitch warning|WARNING: main/|is not correct|legitimate RTCW|ClientUserinfoChanged|ClientConnect:|ClientBegin:|Rcon from 127|execing panel_|(set )?g_panelMap|GL_EXT|Item: |IP6?: |C:\\.*\.pk3 )")) return;
        Escribir(l, Regex.IsMatch(l, "error|can't find|couldn't load|signal 11|bad ", RegexOptions.IgnoreCase) ? "Rojo"
            : Regex.IsMatch(l, @"^(broadcast|say|Server:|Kill:)|entered the game|connected", RegexOptions.IgnoreCase) ? "Verde" : "Texto", x);
    }

    async void Ordenar(string orden)
    {
        orden = orden.Trim().TrimStart('/', '\\');
        if (orden == "") return;
        // Los trucos solo existen en el juego de cada jugador: van allí aunque se escriban para el servidor.
        if (Regex.IsMatch(orden, @"^(god|noclip|notarget|nofatigue|give)\b", RegexOptions.IgnoreCase))
        {
            await AlJuegoVa(orden); return;
        }
        if (servidor.Estado != Estado.Encendido) { Escribir(Tr("El servidor está apagado: inícialo para enviar comandos."), "Rojo"); return; }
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

    /// <summary>La persona volvió a poner, o quitó a propósito, una contraseña que no se pudo leer.</summary>
    void Repuesta(Opcion o) { if (perfil.Perdidas.RemoveWhere(k => k.Equals(o.Cvar, StringComparison.OrdinalIgnoreCase)) > 0) Guardar(); }

    void Cambiar(Opcion o, string valor)
    {
        if (cargando) return;
        if (valor != "") Repuesta(o);
        if (Ed.Ajustar(o.Cvar, valor) is var justo && justo != valor) { valor = justo; Dispatcher.BeginInvoke(Dibujar); }
        if (perfil[o] == valor) return;
        perfil[o] = valor; Guardar();
        var efecto = Ed.AlCambiar(o, perfil, servidor);
        if (servidor.Estado == Estado.Encendido)
        {
            // Algunas opciones no son variables del motor sino del panel: van con su propio nombre.
            if (efecto.DelPanel)
            {
                if (efecto.YaVale) Escribir($"> {o.Nombre}: {(valor == "1" ? Tr("sí") : Tr("no"))}", "Acento"); else if (efecto.Reiniciar) Pendiente(Aplica.ReiniciarServidor);
            }
            else if (o.Aplica != Aplica.ReiniciarServidor)
            {
                var c = Ed.Orden(o.Cvar, Perfil.Limpiar(valor)) ?? $"set {o.Cvar} \"{Perfil.Limpiar(valor)}\"";
                Escribir("> " + (o.Tipo == Tipo.Clave ? $"set {o.Cvar} \"***\"" : c), "Acento");
                servidor.Enviar(c);
            }
            Pendiente(o.Aplica);
        }
        _ = Despues(yo, efecto);
        PintarEstado();
    }

    /// <summary>Lo que arrastra un cambio: poner al día el servidor encendido y las teclas del juego.</summary>
    async Task Despues(Puesto x, Efecto efecto)
    {
        if (efecto.Aplicar && x.Servidor.Estado == Estado.Encendido) { Persistir(); try { await x.Servidor.Aplicar(); } catch (InvalidOperationException ex) { Escribir(ex.Message, "Rojo", x); } }
        if (!efecto.Teclas || x != yo) return;
        if (servidor.Estado == Estado.Encendido && Ed.Desfasado(perfil, servidor)) { Pendiente(Aplica.ReiniciarServidor); PintarEstado(); }
        if (Juego.Abierto) PonerTeclasPropias();
        if (pagina == "Reglas") Dibujar();
    }

    void Guardar() { guardar.Stop(); guardar.Start(); }
    void Persistir()
    {
        try { datos.Actual = perfil.Nombre; if (cerrando) DarPorVistos(); datos.Guardar(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Escribir(Tr("No pude guardar los perfiles. ") + Rutas.Explicar(ex), "Rojo"); }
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
        VerServidor(datos.Perfiles.First(p => p.Nombre == n));
    }
    void PerfilNuevo_Click(object s, RoutedEventArgs e)
    {
        if (Preguntar(Tr("Nombre del nuevo perfil"), "") is not { Length: > 0 } n) return;
        if (datos.Perfiles.Any(p => p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) { Avisar(Tr("Ya existe un perfil con ese nombre.")); return; }
        var nuevo = perfil.Copia(n); datos.Perfiles.Add(nuevo); VerServidor(nuevo);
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
        // Sin tope, una fila con muchos botones se corta en vez de pasar a otra línea.
        if (control is WrapPanel) control.MaxWidth = 440;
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
                    Boton(Tr("Generar"), () => { Cambiar(o, RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 10)); Dibujar(); }),
                    Boton(Tr("Quitar"), () => { Repuesta(o); Cambiar(o, o.Defecto); Dibujar(); }) } };
            default: return Caja(v, 320, false, x => Cambiar(o, x));
        }
    }

    static void AlCambiar(CheckBox c, Action a) { c.Checked += (_, _) => a(); c.Unchecked += (_, _) => a(); }

    void PonerTeclasPropias() { if (Ed.TeclasEnMarcha(datos, perfil) is { Length: > 0 } o) _ = AlJuegoVa(o); }

    /// <summary>Una tecla para algo que el juego no trae asignado.</summary>
    Border FilaTecla(TeclaPropia t)
    {
        var b = BotonTecla(t.Tecla, q =>
        {
            if (perfil.Teclas.ContainsValue(q) || datos.TeclasDe(Ed).ContainsKey(q)) { Avisar(Tr($"{q} ya la usas para otra cosa en el panel.")); return; }
            t.Poner(q); Guardar(); Dibujar();
            if (Juego.Abierto) PonerTeclasPropias();
        });
        var copiar = Boton(Tr("Copiar para un amigo"), () => Copiar(t.Copiar)); copiar.Margin = new(8, 0, 0, 0);
        return Fila(t.Nombre, t.Ayuda, new StackPanel { Orientation = Orientation.Horizontal, Children = { b, copiar } });
    }

    void Opciones(string seccion)
    {
        foreach (var o in Ed.Opciones.Where(o => o.Seccion == seccion))
        {
            var cuando = o.Aplica switch { Aplica.ReiniciarMapa => Tr("Se aplica al reiniciar el mapa."), Aplica.ReiniciarServidor => Tr("Se aplica al reiniciar el servidor."), _ => "" };
            var fila = Fila(o.Nombre, string.Join(" ", new[] { o.Ayuda, Activo ? cuando : "" }.Where(x => x != "")), Control(o));
            fila.ToolTip = o.Cvar == Comunes.Trucos ? $"{Ed.OrdenMapa(true)} / {Ed.OrdenMapa(false)}" : o.Cvar[0] == '@' ? null : o.Cvar;
            Pagina.Children.Add(fila);
            if (o.Cvar == Ed.OpcionPuertoWeb && Ed.ConWeb(perfil)) Pagina.Children.Add(FilaDireccionWeb());
            if (Ed.TeclaTras(o.Cvar, datos, perfil) is { } t) Pagina.Children.Add(FilaTecla(t));
        }
    }

    void Dibujar()
    {
        cargando = true;
        Pagina.Children.Clear(); listaJugadores = null; tarjetas.Clear(); SoltarMapa();
        switch (pagina)
        {
            case "Servidores": PaginaServidores(); break;
            case "EnVivo": PaginaMapa(); break;
            case "Automatico": PaginaAutomatico(); break;
            case "Movil": PaginaMovil(); break;
            case "Partida": Pagina.Children.Add(Titulo(Tr("Partida"))); Opciones("Partida"); Compartir(); break;
            case "Mapas": PaginaMapas(); break;
            case "Contenido": PaginaContenido(); break;
            case "Reglas": Pagina.Children.Add(Titulo(Tr("Reglas"))); Opciones("Reglas"); break;
            case "Bots":
                Pagina.Children.Add(Titulo(Tr("Bots")));
                Pagina.Children.Add(Nota(Ed.NotaBots));
                if (Ed.Componente(datos) is { Instalado: false } c) Pagina.Children.Add(FilaComponente(Ed, c));
                Opciones("Bots"); break;
            case "Trucos": PaginaTrucos(); break;
            case "Acceso": Pagina.Children.Add(Titulo(Tr("Contraseñas y acceso"))); Pagina.Children.Add(Nota(Tr("Con el servidor encendido, las contraseñas cambian al instante. El panel las guarda cifradas con tu usuario de Windows. El juego solo sabe leerlas como texto, así que están en su .cfg mientras el servidor está encendido."))); Opciones("Acceso"); break;
            case "Red": Pagina.Children.Add(Titulo(Tr("Red y rendimiento"))); Opciones("Red"); break;
            case "Jugadores": PaginaJugadores(); break;
            case "MiJuego": PaginaJuego(); break;
            case "Avanzado": PaginaAvanzado(); break;
            case "Ajustes": PaginaAjustes(); break;
        }
        cargando = false;
    }

    void Compartir()
    {
        Pagina.Children.Add(Sub(Tr("Para que entren tus amigos")));
        Pagina.Children.Add(Nota(Tr("En el juego abren la consola y pegan esta línea. Las direcciones de aquí son de tu red o VPN; por internet usa la de tu túnel o router.")));
        var clave = perfil.Valor("g_password");
        string Linea(string dir) => (clave == "" ? "" : $"password \"{Perfil.Limpiar(clave)}\"; ") + "connect " + dir;
        Pagina.Children.Add(Fila(Tr("Dirección pública"), Tr("Opcional. Por ejemplo, la de tu túnel, con su puerto."), new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Caja(perfil.DireccionPublica, 220, false, x => { if (perfil.DireccionPublica == x) return; perfil.DireccionPublica = x; Guardar(); }),
            new Border { Width = 8 }, Boton(Tr("Copiar"), () => { if (perfil.DireccionPublica != "") Copiar(Linea(perfil.DireccionPublica)); }) } }));
        foreach (var (ip, red) in Red.Direcciones())
        {
            var dir = $"{ip}:{perfil.Valor("net_port")}";
            Pagina.Children.Add(Fila(dir, red, Boton(Tr("Copiar"), () => Copiar(Linea(dir)))));
        }
    }

    string Anfitrion() => Red.Anfitrion(perfil);
    string Publica() => Red.Publica(perfil);

    /// <summary>El juego solo admite una dirección de descarga para todos, así que se elige la de quienes vayan a entrar.</summary>
    Border FilaDireccionWeb()
    {
        (string, string)[] lista = [.. (Publica() is { Length: > 0 } p ? new[] { (p, Tr("Pública")) } : []), .. Red.Direcciones().Select(d => (d.Item1, d.Item1))]; var usa = Anfitrion();
        var red = Red.Direcciones().FirstOrDefault(d => d.Item1 == usa).Item2;
        return Fila(Tr("Por dónde bajan tus amigos"), Tr($"Ahora: {usa}{(red == null ? "" : $" ({red})")}. Usa la de la red o VPN que compartan. Para internet, escribe tu dirección pública en Partida."), Segmentos(lista, usa, x => { perfil.DireccionWeb = x; Pendiente(Aplica.ReiniciarServidor); Guardar(); PintarEstado(); Dispatcher.BeginInvoke(Dibujar); }));
    }

    /// <summary>Algo que le falta a un juego y que se baja solo si la persona lo pide.</summary>
    Border FilaComponente(Edicion ed, Componente c) => Fila(c.Nombre, c.Ayuda, Boton(Tr(c.Boton), () => _ = Bajar(ed, c), true));

    async Task Bajar(Edicion ed, Componente c)
    {
        if (Activos.Any(p => p.Perfil.Ed == ed)) { Avisar(Tr($"Detén primero los servidores de {ed.Nombre}.")); return; }
        if (!Sino(c.Pregunta)) return;
        await Ocupar(async () =>
        {
            Escribir(Tr($"Descargando {c.Nombre}..."), "Acento"); int dicho = 0;
            await c.Descargar(p => { if (p / 25 > dicho) { dicho = p / 25; Dispatcher.BeginInvoke(() => Escribir(Tr($"{c.Nombre}: {p} %"), "Suave")); } });
            c.Usar(); Juego.Preparar(Ed, datos); Guardar();
            Escribir(c.Listo, "Verde");
        });
        Dibujar();
    }

    void PaginaTrucos()
    {
        Pagina.Children.Add(Titulo(Tr("Trucos")));
        Opciones("Trucos");
        Pagina.Children.Add(Sub(Tr("Activar ahora en mi juego")));
        Pagina.Children.Add(Nota(Tr("Funciona estando dentro de la partida, si abriste el juego con \"Entrar a jugar\".")));
        Pagina.Children.Add(Botonera([.. Ed.Trucos.Select(t => (t.Nombre, t.Cmd)), .. Ed.MasTrucos]));
        Pagina.Children.Add(Sub(Tr("Teclas para tus trucos")));
        Pagina.Children.Add(Nota(Tr("Con \"Entrar a jugar\" quedan asignados a estas teclas: pulsa la tecla para activar y otra vez para quitar.")));
        var on = new CheckBox { Style = E("Llave"), IsChecked = perfil.AsignarTeclas };
        AlCambiar(on, () => { perfil.AsignarTeclas = on.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila(Tr("Asignar las teclas al entrar a jugar"), Tr("Quedan guardadas en la configuración de tu juego."), on));
        var usadas = Juego.Teclas();
        foreach (var (cmd, nombre, _) in Ed.Trucos)
        {
            var t = perfil.Teclas.GetValueOrDefault(cmd, "");
            var ayuda = cmd + (usadas.TryGetValue(t, out var otro) && otro != cmd ? Tr($"  ·  Ojo: {t} ya hace \"{otro}\" en tu juego y se reemplazará") : "");
            var b = BotonTecla(t, q =>
            {
                if (perfil.Teclas.Any(x => x.Key != cmd && x.Value == q) || Ed.TeclaOcupada(datos, q)) { Avisar(Tr($"{q} ya la usas para otra cosa en el panel.")); return; }
                perfil.Teclas[cmd] = q; Guardar(); Dibujar();
                if (perfil.AsignarTeclas && Juego.Abierto) _ = AlJuegoVa($"bind {q} \"{cmd}\"");
            });
            Pagina.Children.Add(Fila(nombre, ayuda, b));
        }
        Pagina.Children.Add(new Border { Height = 12 });
        var copia = Boton(Tr("Copiar teclas para un amigo"), () => Copiar(Ed.AntesDeTeclas + string.Join("; ", perfil.Teclas.Select(t => $"bind {t.Value} \"{t.Key}\""))));
        copia.HorizontalAlignment = HorizontalAlignment.Left;
        Pagina.Children.Add(copia);
    }

    void PaginaJugadores()
    {
        Pagina.Children.Add(Titulo(Tr("Jugadores")));
        var msj = new TextBox { Width = 320, MaxLength = 120 };
        void Decir() { if (msj.Text.Trim() != "") { Ordenar("say " + msj.Text); msj.Clear(); } }
        msj.KeyDown += (_, e) => { if (e.Key == Key.Enter) Decir(); };
        Pagina.Children.Add(Fila(Tr("Mensaje para todos"), "", new StackPanel { Orientation = Orientation.Horizontal, Children = { msj, new Border { Width = 8 }, Boton(Tr("Enviar"), Decir) } }));
        Pagina.Children.Add(Sub(Tr("Conectados")));
        Pagina.Children.Add(listaJugadores = new StackPanel());
        PintarJugadores();
        Pagina.Children.Add(Sub(Tr("Baneos")));
        FrameworkElement Con(string boton, Action<string> f)
        {
            var c = new TextBox { Width = 190, MaxLength = 45 };
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { c, new Border { Width = 8 }, Boton(boton, () => { if (Regex.IsMatch(c.Text.Trim(), @"^[\w.:/]+$")) { f(c.Text.Trim()); c.Clear(); } }) } };
        }
        var ban = Ed.Banear;
        Pagina.Children.Add(Fila(Tr("Banear una IP"), ban.Ayuda, Con(Tr("Banear"), x => Ordenar(ban.Ip + x))));
        Pagina.Children.Add(Fila(Tr("Quitar un baneo"), ban.AyudaQuitar, Con(Tr("Quitar"), x => Ordenar(ban.Quitar + x))));
        Pagina.Children.Add(Fila(Tr("Lista de baneos"), Tr("Se muestra en la terminal."), new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton(Tr("Ver baneos"), () => Ordenar(ban.Ver)), Boton(Tr("Quitar todos"), () => { if (ban.Delicado ? Confirma(ban.Vaciar) : Sino(Tr("¿Quitar todos los baneos?"))) Ordenar(ban.Vaciar); }) } }));
    }

    string? pintados;
    void PintarJugadores()
    {
        if (listaJugadores == null) return;
        var clave = Activo + string.Join('|', servidor.Jugadores);
        if (listaJugadores.Children.Count > 0 && clave == pintados) return;   // no robar el foco sin motivo
        pintados = clave;
        listaJugadores.Children.Clear();
        if (servidor.Jugadores.Count == 0) listaJugadores.Children.Add(Nota(Activo ? Tr("Todavía no hay nadie.") : Tr("El servidor está apagado.")));
        foreach (var j in servidor.Jugadores)
            listaJugadores.Children.Add(Fila(j.Nombre, Tr($"Ping {j.Ping}  ·  {j.Puntos} puntos"), Acciones(j, Boton(Tr("Expulsar"), () =>
            {
                if (Sino(Tr($"¿Expulsar a {j.Nombre}? Podrá volver a entrar."))) Ordenar($"kick \"{j.Nombre}\"");
            }))));
    }

    void PaginaAjustes()
    {
        Pagina.Children.Add(Titulo(Tr("Ajustes")));
        Pagina.Children.Add(Fila("Idioma / Language", "", Segmentos([.. Idioma.Todos], Idioma.Actual, x => Dispatcher.BeginInvoke(() => CambiarIdioma(x)))));
        FrameworkElement Carpeta(Func<string, bool> vale, string falta, Action<string> pon) => Boton(Tr("Cambiar"), () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog();
            if (d.ShowDialog(this) != true) return;
            if (!vale(d.FolderName)) { Avisar(falta); return; }
            pon(d.FolderName); Juego.Preparar(Ed, datos); Guardar(); Dibujar(); PintarEstado();
        });
        foreach (var ed in Edicion.Todas)
        {
            foreach (var c in ed.Carpetas(datos))
                Pagina.Children.Add(Fila(c.Nombre, datos.Dato(c.Clave) is { Length: > 0 } hay ? hay : Tr(c.SinEncontrar), Carpeta(c.Vale, c.Falta, x => { datos.Poner(c.Clave, x); if (c.Vigila) VigilarContenido(); })));
            if (ed.Componente(datos) is { Instalado: false } falta) Pagina.Children.Add(FilaComponente(ed, falta));
        }
        foreach (var e in Ed.Elecciones(datos)) Pagina.Children.Add(FilaEleccion(e));
        var rel = new CheckBox { Style = E("Llave"), IsChecked = perfil.Relanzar };
        AlCambiar(rel, () => { perfil.Relanzar = rel.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila(Tr("Volver a abrir el servidor si se cae"), Tr("Hasta 3 veces por minuto, en el mismo mapa."), rel));
        Pagina.Children.Add(Fila(Tr("Conexión de tu juego"), Tr("Ajusta rate, snaps y cl_maxpackets al entrar a jugar."), Segmentos([.. Comunes.RedCliente.Select(r => (r.Id, Tr(r.Texto)))], perfil.RedCliente, x => { perfil.RedCliente = x; Guardar(); })));
        Pagina.Children.Add(Sub(Tr("Acerca de")));
        Pagina.Children.Add(Fila($"Panel RTCW {Rutas.Version}", Tr("Software libre bajo la licencia GNU GPL versión 3 o posterior. Puedes usarlo, estudiarlo, modificarlo y compartirlo. Se ofrece sin ninguna garantía. No está hecho ni respaldado por los autores de los juegos."), new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton(Tr("Ver licencia"), () => AbrirDocumento("LICENSE.txt")), Boton(Tr("Código fuente"), () => AbrirDocumento("codigo-fuente.zip")) } }));
        async void Oir() { Guardar(); await PrepararSonidos(); Sonidos.Tocar(Son.Aceptar); }
        Pagina.Children.Add(Sub(Tr("Sonido del panel")));
        Pagina.Children.Add(Fila(Tr("Sonido de los botones"), Tr("Se leen de tu propio juego."), Segmentos([.. Sonidos.Fuentes.Select(f => (f.Id, Tr(f.Texto)))], datos.Sonido, x => { datos.Sonido = x; Oir(); })));
        var enc = new CheckBox { Style = E("Llave"), IsChecked = datos.SonidoEncima };
        AlCambiar(enc, () => { sonidoEncima = datos.SonidoEncima = enc.IsChecked == true; Guardar(); });
        Pagina.Children.Add(Fila(Tr("Sonar también al pasar por encima"), Tr("Botones, casillas y listas, más bajo que al pulsar."), enc));
        Pagina.Children.Add(Fila(Tr("Volumen"), "", Segmentos([("0.25", Tr("Bajo")), ("0.5", Tr("Medio")), ("0.9", Tr("Alto##volumen"))], datos.Volumen, x => { datos.Volumen = x; Oir(); })));
        PaginaRespaldos();
        Pagina.Children.Add(Sub(Tr("Este perfil")));
        Pagina.Children.Add(Fila(perfil.Nombre, "", new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton(Tr("Cambiar nombre"), () =>
            {
                if (Preguntar(Tr("Nuevo nombre"), perfil.Nombre) is not { Length: > 0 } n) return;
                if (datos.Perfiles.Any(p => p != perfil && p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) { Avisar(Tr("Ya existe un perfil con ese nombre.")); return; }
                perfil.Nombre = n; Guardar(); LlenarPerfiles(); Dibujar();
            }),
            Boton(Tr("Eliminar"), () =>
            {
                if (datos.Perfiles.Count(p => p.Edicion == Ed.Id) < 2) { Avisar(Tr("Es el único perfil que queda.")); return; }
                if (Activo || ocupado || servidor.Estado != Estado.Apagado) { Avisar(Tr("Su servidor está encendido. Detenlo primero.")); return; }
                if (!Sino(Tr($"¿Eliminar el perfil \"{perfil.Nombre}\"? No se puede deshacer."))) return;
                var fuera = yo; var ed = Ed; datos.Perfiles.Remove(fuera.Perfil); VerServidor(datos.Perfiles.First(p => p.Ed == ed));
                puestos.Remove(fuera.Perfil); fuera.Soltar(); datos.Tareas.RemoveAll(t => t.Perfil == fuera.Perfil.Id); Lugares.Borrar(fuera.Perfil, ed.Carpeta(datos));
            }) } }));
        Pagina.Children.Add(Fila(Tr("Compartir este perfil"), Tr("Guarda sus reglas, mapa y teclas en un archivo. No lleva contraseñas ni direcciones."), Boton(Tr("Exportar"), ExportarPerfil)));
        Pagina.Children.Add(Fila(Tr("Usar un perfil de otra persona"), Tr("Crea un servidor nuevo a partir de su archivo. Solo entra lo que el panel conoce."), Boton(Tr("Importar"), ImportarPerfil)));
        Pagina.Children.Add(Fila(Tr("Importar un .cfg"), Tr("Lee tus opciones y crea un perfil. No modifica el archivo."), Boton(Tr("Elegir archivo"), () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = Tr("Configuración (*.cfg)|*.cfg"), InitialDirectory = Path.Combine(Ed.Carpeta(datos), Ed.Principal) };
            if (d.ShowDialog(this) != true) return;
            var n = Path.GetFileNameWithoutExtension(d.FileName); var b = n; int i = 2;
            while (datos.Perfiles.Any(p => p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) n = $"{b} {i++}";
            try { var nuevo = Perfil.Importar(File.ReadAllText(d.FileName), n, Ed.Id); datos.Perfiles.Add(nuevo); VerServidor(nuevo); }
            catch (Exception ex) when (DeArchivo(ex)) { Avisar(Rutas.Explicar(ex)); }
        })));
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (cerrando) return;
        var vivos = Activos.ToList(); bool apagar = false;
        if (vivos.Count > 0)
        {
            e.Cancel = true;
            // Si el agente va dentro de esta ventana, al cerrarla se apaga todo: no se puede ofrecer otra cosa.
            if (agente.Dentro) { if (!Sino(vivos.Count == 1 ? Tr("El servidor está encendido. ¿Detenerlo y cerrar?") : Tr($"Hay {vivos.Count} servidores encendidos. ¿Detenerlos y cerrar?"))) return; apagar = true; }
            else if (datos.AlCerrar == "preguntar")
            {
                var (si, no, otro) = (Tr("Dejar encendido"), Tr("Cancelar"), Tr("Detener y cerrar"));
                if (Dialogo(vivos.Count == 1 ? Tr("El servidor está encendido. Puede seguir sin esta ventana: lo verás en el lobo que está junto al reloj.") : Tr($"Hay {vivos.Count} servidores encendidos. Pueden seguir sin esta ventana: los verás en el lobo que está junto al reloj."), si, no, null, otro) is not { } r) return;
                apagar = r == otro;
            }
            else apagar = datos.AlCerrar == "apagar";
            cerrando = true; pulso.Stop(); ojeada.Stop();
            if (!apagar) { Terminar(); e.Cancel = false; return; }
            try { await Task.WhenAll(vivos.Select(p => p.Servidor.Detener())); } catch (InvalidOperationException ex) { cerrando = false; pulso.Start(); Avisar(ex.Message); return; }
            Terminar(); Close(); return;
        }
        cerrando = true; pulso.Stop(); ojeada.Stop(); Terminar();
    }
    void Terminar() { Keyboard.ClearFocus(); Persistir(); foreach (var p in puestos.Values) p.Soltar(); agente.Dispose(); }
}
