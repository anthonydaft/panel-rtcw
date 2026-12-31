// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PanelCoop;

/// <summary>Un servidor del panel: cada perfil tiene el suyo, con su proceso, su terminal y lo que le quede pendiente.</summary>
public sealed class Puesto(Perfil perfil)
{
    public readonly Perfil Perfil = perfil;
    public readonly Servidor Servidor = new();
    public readonly ObservableCollection<Renglon> Renglones = [];
    public readonly List<DateTime> Caidas = [];
    public Aplica Pendiente = Aplica.EnVivo;
    public bool Ocupado;
    public List<string>? Captura;
    public Func<string, bool> Filtro = _ => false;
    public bool Activo => Servidor.Estado is Estado.Encendido or Estado.Iniciando;
}

/// <summary>Página "Servidores": un tablero por cada uno, de los tres juegos, que se actualiza solo.</summary>
public partial class Ventana
{
    readonly DispatcherTimer pulso = new() { Interval = TimeSpan.FromSeconds(2) };
    /// <summary>Lo que hay que refrescar mientras la página está a la vista. Se cambian los textos, no los botones: así no se pierde el foco.</summary>
    readonly List<Action> tarjetas = [];
    void PintarTablero() { foreach (var t in tarjetas) t(); }

    void PaginaServidores()
    {
        Pagina.Children.Add(Titulo("Servidores"));
        Pagina.Children.Add(Nota("Puedes tener varios encendidos a la vez, del mismo juego o de distintos. Cada perfil es un servidor: si dos coinciden en el puerto o en la carpeta, el panel le da otros al segundo."));
        var total = new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var parar = Boton("Detener todos", async () =>
        {
            var v = Activos.ToList(); var hay = v.Sum(p => p.Servidor.Jugadores.Count);
            if (Sino($"¿Detener los {v.Count} servidores?" + (hay == 0 ? "" : hay == 1 ? " Hay 1 jugador dentro." : $" Hay {hay} jugadores dentro."))) await Task.WhenAll(v.Select(p => Ocupar(p.Servidor.Detener, p)));
        });
        parar.Margin = new(12, 0, 0, 0); DockPanel.SetDock(parar, Dock.Right);
        Pagina.Children.Add(new DockPanel { Children = { parar, total } });
        tarjetas.Add(() =>
        {
            var v = Activos.ToList(); int n = v.Count, j = v.Sum(p => p.Servidor.Jugadores.Count);
            total.Text = (n == 0 ? "Ninguno encendido" : $"{(n == 1 ? "1 encendido" : $"{n} encendidos")}  ·  {(j == 1 ? "1 jugador" : $"{j} jugadores")}  ·  {Megas(v.Sum(p => p.Servidor.Memoria))} de memoria")
                + (MemoriaLibre() is > 0 and var libre ? $"  ·  a tu PC le quedan {libre / 1073741824.0:n1} GB libres" : "");
            parar.Visibility = n > 1 ? Visibility.Visible : Visibility.Collapsed;
        });
        foreach (var ed in Edicion.Todas)
        {
            var nuevo = Boton("Crear servidor", () => CrearServidor(ed)); nuevo.Margin = new(0, 18, 0, 4); nuevo.ToolTip = $"Nuevo servidor de {ed.Nombre}"; DockPanel.SetDock(nuevo, Dock.Right);
            AutomationProperties.SetName(nuevo, $"Crear servidor de {ed.Nombre}");
            Pagina.Children.Add(new DockPanel { LastChildFill = false, Children = { nuevo, Sub(ed.Nombre) } });
            foreach (var p in datos.Perfiles.Where(p => p.Ed == ed)) Pagina.Children.Add(Tarjeta(p));
        }
        PintarTablero();
    }

    void CrearServidor(Edicion ed)
    {
        if (Preguntar($"Nombre del nuevo servidor de {ed.Etiqueta}", "") is not { Length: > 0 } n) return;
        if (datos.Perfiles.Any(p => p.Nombre.Equals(n, StringComparison.OrdinalIgnoreCase))) { Avisar("Ya existe un perfil con ese nombre."); return; }
        var p = Lugares.Nuevo(n, ed, datos.Perfiles);
        datos.Perfiles.Add(p); VerServidor(p, "Partida");
        Escribir($"\"{n}\" creado en el puerto {p.Valor("net_port")}. Elige su mapa y sus opciones, y pulsa \"Iniciar servidor\".", "Acento");
    }

    Border Tarjeta(Perfil p)
    {
        var x = De(p); var s = x.Servidor; var ed = p.Ed;
        var foto = new Image { Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center };
        var luz = new Ellipse { Width = 10, Height = 10, Margin = new(0, 1, 8, 0), Stroke = R("Borde"), VerticalAlignment = VerticalAlignment.Center };
        var nombre = new TextBlock { Text = p.Nombre, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var estado = new TextBlock { Foreground = R("Suave"), Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(estado, Dock.Right);
        var mapa = new TextBlock { Foreground = R("Suave"), Margin = new(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        var gente = new TextBlock { Foreground = R("Verde"), Margin = new(0, 7, 0, 0), TextWrapping = TextWrapping.Wrap };
        TextBlock[] cifras = [.. Enumerable.Range(0, 5).Select(_ => new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold })];
        var datos_ = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(0, 9, 0, 0) };
        foreach (var (c, t) in cifras.Zip(["Jugadores", "Ping medio", "Encendido", "Memoria", "Puerto"])) datos_.Children.Add(new StackPanel { Children = { c, new TextBlock { Text = t, FontSize = 11.5, Foreground = R("Suave") } } });

        Button B(string t, Action a, bool principal = false) { var b = Boton(t, a, principal); b.Padding = new(10, 4, 10, 4); b.Margin = new(0, 0, 6, 6); AutomationProperties.SetName(b, $"{t}: {p.Nombre}"); return b; }
        var encender = B("Iniciar", () => _ = Alternar(x), true); encender.MinWidth = 84;
        var reiniciar = B("Reiniciar", () => _ = Reiniciar(x));
        var jugar = B("Entrar a jugar", () => { VerServidor(p); Jugar_Click(this, new()); });
        var botones = new WrapPanel { Margin = new(0, 10, 0, -6), Children = { encender, reiniciar, jugar, B("Mapa en vivo", () => VerServidor(p, "EnVivo")), B("Mapas", () => VerServidor(p, "Mapas")), B("Jugadores", () => VerServidor(p, "Jugadores")), B("Administrar", () => VerServidor(p, "Partida")) } };

        string pintado = "";
        async void Foto(string id)
        {
            var m = await MapaDe(p, id); var f = await Fotos.De(datos, ed, m);
            if (pintado != id) return;
            foto.Source = f; mapa.Text = $"{m.Nombre} ({m.Id})";
        }
        tarjetas.Add(() =>
        {
            var on = s.Estado == Estado.Encendido;
            (estado.Text, luz.Fill) = s.Estado switch { Estado.Encendido => ("Encendido", R("Verde")), Estado.Iniciando => ("Iniciando...", R("Acento")), Estado.Deteniendo => ("Deteniendo...", R("Acento")), _ => ($"Apagado  ·  puerto {p.Valor("net_port")}", R("Suave")) };
            var id = x.Activo ? s.Mapa : p.Mapa; foto.Opacity = on ? .95 : .4;
            if (id != pintado) { pintado = id; Foto(id); }
            datos_.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            var ping = s.Jugadores.Where(j => j.Ping is > 0 and < 999).Select(j => j.Ping).DefaultIfEmpty(0).Average();
            string[] v = [$"{s.Jugadores.Count} de {p.Valor(ed.Cupo)}", ping == 0 ? "—" : $"{ping:n0} ms", Rato(s.Desde), Megas(s.Memoria), s.Puerto.ToString()];
            for (int i = 0; i < v.Length; i++) cifras[i].Text = v[i];
            gente.Text = string.Join(", ", s.Jugadores.Take(12).Select(j => j.Nombre)) + (s.Jugadores.Count > 12 ? $" y {s.Jugadores.Count - 12} más" : "");
            gente.Visibility = gente.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            var t = x.Activo ? "Detener" : "Iniciar"; encender.Content = t; AutomationProperties.SetName(encender, $"{t}: {p.Nombre}");
            encender.IsEnabled = !x.Ocupado && s.Estado != Estado.Deteniendo; reiniciar.IsEnabled = jugar.IsEnabled = on && !x.Ocupado;
        });

        var cuerpo = new StackPanel { Margin = new(14, 9, 14, 10), Children = { new DockPanel { Children = { estado, new DockPanel { Children = { luz, nombre } } } }, mapa, datos_, gente, botones } };
        var g = new Grid { ColumnDefinitions = { new() { Width = new(176) }, new() } };
        // La foto llena el alto que pida el texto, sin agrandar la tarjeta.
        g.Children.Add(new Border { Background = R("Hueco"), BorderBrush = R("Borde"), BorderThickness = new(0, 0, 1, 0), Child = new Canvas { ClipToBounds = true } });
        ((Canvas)((Border)g.Children[0]).Child).Children.Add(foto);
        var hueco = (Canvas)((Border)g.Children[0]).Child; hueco.SizeChanged += (_, e) => { foto.Width = e.NewSize.Width; foto.Height = e.NewSize.Height; };
        Grid.SetColumn(cuerpo, 1); g.Children.Add(cuerpo);
        return new Border { Background = new SolidColorBrush(Color.FromArgb(200, 20, 19, 17)), BorderBrush = p == perfil ? R("Acento") : R("Borde"), BorderThickness = new(1), CornerRadius = new(3), Margin = new(0, 0, 0, 10), Child = g };
    }

    static string Megas(long b) => b > 1L << 30 ? $"{b / 1073741824.0:n1} GB" : $"{b / 1048576.0:n0} MB";
    public static string Rato(DateTime? desde) => desde is not { } d ? "—" : (DateTime.Now - d) switch
    {
        { TotalMinutes: < 1 } => "< 1 min", { TotalHours: < 1 } t => $"{t.Minutes} min",
        { TotalDays: < 1 } t => $"{t.Hours} h {t.Minutes:00} min", var t => $"{(int)t.TotalDays} d {t.Hours} h",
    };

    static long MemoriaLibre() { var m = new EstadoMemoria { Largo = 64 }; return GlobalMemoryStatusEx(ref m) ? (long)m.Libre : 0; }
    [StructLayout(LayoutKind.Sequential)] struct EstadoMemoria { public uint Largo, Carga; public ulong Total, Libre, A, B, C, D, E; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref EstadoMemoria m);
}
