// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PanelCoop;

/// <summary>Página "Mapa en vivo": dónde está cada jugador del servidor que se está viendo.</summary>
public partial class Ventana
{
    readonly DispatcherTimer ojeada = new() { Interval = TimeSpan.FromMilliseconds(100) };
    /// <summary>El puesto al que se le están pidiendo posiciones; null si nadie mira el mapa.</summary>
    Puesto? mirado;
    Radar? radar; string planoDe = ""; bool leyendo, verOtros = true, verNombres = true; StackPanel? listaVivos; string vivosPintados = ""; TextBlock? avisoMapa;

    // En el coop casi todo pasa bajo techo; los mapas de los otros dos son abiertos.
    bool pisoCoop = true, pisoOtros; bool PorPiso { get => Ed.PorRcon ? pisoOtros : pisoCoop; set { if (Ed.PorRcon) pisoOtros = value; else pisoCoop = value; } }

    /// <summary>Al salir de la página, o al pasar a otro servidor, el anterior deja de escribir.</summary>
    void SoltarMapa()
    {
        if (mirado == null || pagina == "EnVivo" && mirado == yo) return;
        mirado.Servidor.Mirar(false); mirado = null; ojeada.Stop(); radar = null; listaVivos = null; avisoMapa = null; planoDe = "";
    }

    void PaginaMapa()
    {
        var x = yo; Pagina.Children.Add(Titulo("Mapa en vivo"));
        radar ??= new Radar(); mirado = x; x.Servidor.Mirar(true); var r = radar;
        r.Ed = Ed; (r.PorPiso, r.Otros, r.Nombres) = (PorPiso, verOtros, verNombres);
        avisoMapa = Nota(""); avisoMapa.Margin = new(0, 0, 0, 8); Pagina.Children.Add(avisoMapa);

        CheckBox Llave(string t, bool v, Action<bool> f) { var c = new CheckBox { Style = E("Llave"), IsChecked = v, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 14, 0) }; AutomationProperties.SetName(c, t); AlCambiar(c, () => { f(c.IsChecked == true); r.InvalidateVisual(); }); return c; }
        TextBlock T(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 6, 0) };
        Button B(string t, string nombre, Action a) { var b = Boton(t, a); b.Padding = new(10, 4, 10, 4); b.Margin = new(6, 0, 0, 0); AutomationProperties.SetName(b, nombre); return b; }
        var vista = Segmentos([("g", "General"), ("p", "Por pisos")], PorPiso ? "p" : "g", v => { PorPiso = v == "p"; r.Vista(PorPiso); }); vista.HorizontalAlignment = HorizontalAlignment.Left; vista.Margin = new(0, 0, 14, 0);
        vista.ToolTip = "\"Por pisos\" quita los techos y muestra el nivel del jugador que sigues.";
        var botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { B("+", "Acercar", () => r.Acercar(1.4)), B("−", "Alejar", () => r.Acercar(1 / 1.4)), B("Ver todo", "Ver todo", r.VerTodo) } }; DockPanel.SetDock(botones, Dock.Right);
        Pagina.Children.Add(new DockPanel { Margin = new(0, 0, 0, 8), LastChildFill = false, Children = { botones, vista, T(Ed.PorRcon ? "Bots" : "Enemigos"), Llave(Ed.PorRcon ? "Ver bots" : "Ver enemigos", verOtros, v => r.Otros = verOtros = v), T("Nombres"), Llave("Ver nombres", verNombres, v => r.Nombres = verNombres = v) } });

        // El mapa ocupa lo que deja libre la ventana, para no tener que bajar.
        if (r.Parent is Border viejo) viejo.Child = null;
        var marco = new Border { BorderBrush = R("Borde"), BorderThickness = new(1), Child = r };
        void Medir() => marco.Height = Math.Max(300, Desplaza.ActualHeight - 172);
        Medir(); SizeChangedEventHandler cambia = (_, _) => Medir(); Desplaza.SizeChanged += cambia; marco.Unloaded += (_, _) => Desplaza.SizeChanged -= cambia;
        Pagina.Children.Add(marco);
        var pie = new WrapPanel { Margin = new(0, 7, 0, 0) };
        foreach (var (c, t) in Ed.PorRcon ? new[] { ("#5AAFFF", "Aliados"), ("#FF5640", "Eje"), ("#969187", "Caído") } : [("#6EFF82", "Jugadores"), ("#FF5640", "Enemigos"), ("#5AAFFF", "Aliados del mapa"), ("#969187", "Caído")])
            pie.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 16, 0), Children = { new Ellipse { Width = 9, Height = 9, Fill = (Brush)new BrushConverter().ConvertFromString(c)!, Margin = new(0, 1, 6, 0) }, new TextBlock { Text = t, Foreground = R("Suave"), FontSize = 12 } } });
        pie.Children.Add(new TextBlock { Text = "Rueda: acercar  ·  arrastrar: mover  ·  clic en un punto: seguirlo", Foreground = R("Suave"), FontSize = 12 });
        Pagina.Children.Add(pie);
        Pagina.Children.Add(Sub("Quién está")); Pagina.Children.Add(listaVivos = new StackPanel()); vivosPintados = "";
        Pagina.Children.Add(new Border { Height = 16 }); Opciones("EnVivo");
        Mirar(); ojeada.Start();
    }

    /// <summary>Una ojeada: lee las posiciones y, si el servidor cambió de mapa, busca su plano.</summary>
    async void Mirar()
    {
        if (leyendo || mirado is not { } x || radar is not { } r) return;
        leyendo = true;
        try
        {
            var s = x.Servidor; var on = s.Estado == Estado.Encendido; var ruta = s.ArchivoMapa;
            var e = on && s.ConMapa ? await Task.Run(() => EnVivo.LeerArchivo(ruta)) : null;
            // El archivo queda del mapa anterior mientras carga el nuevo: ese no vale.
            var id = x.Activo ? s.Mapa : x.Perfil.Mapa; if (e != null && e.Mapa != id) e = null;
            if (planoDe != id)
            {
                var m = await MapaDe(x.Perfil, id); var ed = x.Perfil.Ed; string c = ed.EsEt ? ed.Base(datos) : ed.Carpeta(datos), j = ed.Base(datos);
                var p = await Task.Run(() => Plano.Buscar(id, Lugares.CarpetasDeMapas(ed, m, c, j)));
                if (mirado != x || radar != r) return;
                BitmapSource? foto = null; if (p?.Foto is { } f) try { foto = Fotos.Tga(f, 0); foto.Freeze(); } catch (Exception ex) when (ex is NotSupportedException or IndexOutOfRangeException or ArgumentException) { }
                planoDe = id; r.Poner(p, foto); hayPlano = p != null; nombrePlano = m.Nombre;
            }
            if (mirado != x || radar != r) return;
            if (e != null || !on) r.Llega(e);
            string t = !hayPlano ? $"No encuentro el plano de {nombrePlano}." : !on ? $"{nombrePlano}. Enciende el servidor para ver a los jugadores."
                : !s.ConMapa ? x.Perfil.Ed.EsEt ? !x.Perfil.ConMapa ? "El mapa en vivo está apagado para este servidor: actívalo abajo y reinícialo." : "El servidor original de Steam no dice dónde está cada jugador. Elige ET: Legacy en Ajustes."
                    : !x.Perfil.ConMapa ? "El mapa en vivo está apagado para este servidor: actívalo abajo y reinícialo." : (x.Perfil.Ed.EsMp ? "Este mapa o tu versión del multijugador" : "Este mapa o tu versión del coop") + " trae otra lógica, que no dice dónde está cada jugador."
                : r.Escena is not { } q ? $"{nombrePlano}. Esperando posiciones..."
                : x.Perfil.Ed == Edicion.Coop && q.Puntos.Length == 0 ? $"{nombrePlano}. Todavía no hay nadie: los enemigos aparecen cuando entra el primer jugador."
                : $"{nombrePlano}  ·  {Cuantos(q.Puntos.Count(p => p.Persona && p.Equipo != 3), "jugador", "jugadores")}  ·  {(x.Perfil.Ed.PorRcon ? Cuantos(q.Puntos.Count(p => p.Tipo == 'B'), "bot", "bots") : Cuantos(q.Puntos.Count(p => p.Tipo == 'E' && p.Equipo == 1), "enemigo despierto", "enemigos despiertos"))}";
            if (avisoMapa != null && avisoMapa.Text != t) avisoMapa.Text = t;
            PintarVivos(r, on);
        }
        finally { leyendo = false; }
    }
    bool hayPlano; string nombrePlano = "";
    static string Cuantos(int n, string uno, string varios) => n == 1 ? "1 " + uno : $"{n} {varios}";

    void PintarVivos(Radar r, bool on)
    {
        if (listaVivos == null) return;
        var v = (r.Escena?.Puntos ?? []).Where(p => p.Tipo != 'E').OrderBy(p => !p.Persona).ThenBy(p => p.Num).ToList();
        var clave = on + "|" + r.Sigue + string.Join('|', v.Select(p => $"{p.Num}{p.Nombre}{p.Salud / 5}{p.Equipo}{p.Clase}"));
        if (clave == vivosPintados) return;
        // Con el ratón o el foco dentro no se rehace si solo cambió la salud: se perdería el clic.
        if (listaVivos.IsMouseOver && System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed) return;
        vivosPintados = clave; listaVivos.Children.Clear();
        if (v.Count == 0) listaVivos.Children.Add(Nota(on ? "Todavía no hay nadie." : "El servidor está apagado."));
        foreach (var p in v)
        {
            var b = Boton(p.Num == r.Sigue ? "Dejar de seguir" : "Seguir", () => { r.Seguir(p.Num == r.Sigue ? null : p.Num); vivosPintados = ""; Desplaza.ScrollToTop(); }); b.IsEnabled = p.Vivo; b.Margin = new(0);
            var f = Fila(p.Nombre, string.Join("  ·  ", new[] { p.Persona ? "" : "Bot", p.Equipo switch { 1 => "Eje", 2 when Ed.PorRcon => "Aliados", 3 => "Mirando", 0 => "Sin equipo", _ => "" }, EnVivo.Clase(p, Ed), p.Equipo is 1 or 2 ? p.Vivo ? $"salud {p.Salud}" : Ed.PorRcon ? "caído, espera para reaparecer" : "caído" : "" }.Where(x => x != "")), b);
            AutomationProperties.SetName(b, $"{b.Content}: {p.Nombre}"); listaVivos.Children.Add(f);
        }
    }
}
