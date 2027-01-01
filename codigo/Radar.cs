// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PanelCoop;

/// <summary>El plano con los jugadores encima. Rueda = acercar, arrastrar = mover, clic en un punto = seguirlo.</summary>
public sealed class Radar : FrameworkElement
{
    Plano? plano; BitmapSource? foto;
    BitmapSource? dibujo; Zona zonaDibujo; double escalaDibujo; double? corteDibujo; bool dibujando;
    Escena? antes, ahora; DateTime llego, visto;
    double cx, cy, escala; bool ajustado = true, arrastra; Point desde, raton = new(-1, -1);
    readonly DispatcherTimer fotograma = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };

    public bool PorPiso, Nombres = true, Otros = true;
    /// <summary>Número del jugador que se sigue; null = nadie.</summary>
    public int? Sigue { get; private set; }
    /// <summary>Cambió a quién se sigue o el acercamiento.</summary>
    public event Action? Cambio;

    static Brush B(byte r, byte g, byte b, byte a = 255) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    static Brush Halo(Color c) { var x = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(210, c.R, c.G, c.B), 0), new(Color.FromArgb(90, c.R, c.G, c.B), .45), new(Color.FromArgb(0, c.R, c.G, c.B), 1) } }; x.Freeze(); return x; }
    static readonly Color verde = Color.FromRgb(110, 255, 130), rojo = Color.FromRgb(255, 86, 64), azul = Color.FromRgb(90, 175, 255), gris = Color.FromRgb(150, 145, 135);
    static readonly Dictionary<Color, (Brush Punto, Brush Halo)> tintas = new[] { verde, rojo, azul, gris }.ToDictionary(c => c, c => (B(c.R, c.G, c.B), Halo(c)));
    static readonly Pen filo = Fijo(new Pen(B(10, 9, 8, 220), 1.2)), aro = Fijo(new Pen(Brushes.White, 1.6)), cruz = Fijo(new Pen(B(150, 145, 135, 200), 2));
    static readonly Brush fondo = B(14, 13, 12), sombra = B(0, 0, 0, 190), claro = B(234, 227, 210);
    static Pen Fijo(Pen p) { p.Freeze(); return p; }

    public Radar()
    {
        ClipToBounds = true; Focusable = true; Cursor = Cursors.Hand; FocusVisualStyle = null;
        AutomationProperties.SetName(this, Tr("Mapa en vivo"));
        fotograma.Tick += (_, _) => { if (ahora != null || arrastra) InvalidateVisual(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) fotograma.Start(); else fotograma.Stop(); };
        SizeChanged += (_, _) => { if (ajustado) Encajar(); InvalidateVisual(); };
    }
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    public void Poner(Plano? p, BitmapSource? imagen)
    {
        plano = p; foto = imagen; dibujo = null; antes = ahora = null; Sigue = null; ajustado = true;
        Encajar(); Cambio?.Invoke();
    }
    public void Llega(Escena? e)
    {
        if (e != null && ahora != null && e.Hora == ahora.Hora) return;
        antes = ahora; ahora = e; llego = DateTime.UtcNow;
        // Al reiniciarse la partida hay un instante sin nadie: se espera un poco antes de soltar a quien se sigue.
        if (Sigue is not { } n || e == null || e.Puntos.Any(p => p.Num == n)) visto = llego; else if ((llego - visto).TotalSeconds > 3) { Sigue = null; Cambio?.Invoke(); }
        InvalidateVisual();
    }
    public Escena? Escena => ahora;

    bool ConFoto => foto != null && !PorPiso;
    Zona Entera => ConFoto ? plano!.ZonaFoto : plano?.Todo ?? new(0, 0, 1, 1);
    void Encajar()
    {
        if (ActualWidth < 10 || ActualHeight < 10) return;
        var z = Entera; escala = Math.Min(ActualWidth / z.Ancho, ActualHeight / z.Alto); (cx, cy) = ((z.X0 + z.X1) / 2, (z.Y0 + z.Y1) / 2);
    }
    public void VerTodo() { Sigue = null; ajustado = true; Encajar(); InvalidateVisual(); Cambio?.Invoke(); }
    public void Vista(bool porPiso) { PorPiso = porPiso; dibujo = null; if (ajustado) Encajar(); InvalidateVisual(); }
    public void Seguir(int? n)
    {
        Sigue = n; if (n != null) { if (ajustado) escala *= 2.6; ajustado = false; }
        InvalidateVisual(); Cambio?.Invoke();
    }
    public void Acercar(double f, Point? en = null)
    {
        var p = Sigue == null && en is { } q ? q : new Point(ActualWidth / 2, ActualHeight / 2); var m = Mundo(p);
        var z = Entera; var min = Math.Min(ActualWidth / z.Ancho, ActualHeight / z.Alto);
        var nueva = Math.Clamp(escala * f, min, Math.Max(min, 1.2));
        ajustado = nueva == min && Sigue == null; escala = nueva;
        if (ajustado) Encajar(); else (cx, cy) = (m.X - (p.X - ActualWidth / 2) / escala, m.Y + (p.Y - ActualHeight / 2) / escala);
        InvalidateVisual();
    }

    Point Pantalla(double x, double y) => new((x - cx) * escala + ActualWidth / 2, (cy - y) * escala + ActualHeight / 2);
    Point Mundo(Point p) => new(cx + (p.X - ActualWidth / 2) / escala, cy - (p.Y - ActualHeight / 2) / escala);

    /// <summary>Entre una lectura y la siguiente, el punto se desliza en lugar de saltar.</summary>
    IEnumerable<(Punto P, double X, double Y, double Z, double Giro)> Situados()
    {
        if (ahora == null) yield break;
        var f = Math.Clamp((DateTime.UtcNow - llego).TotalMilliseconds / 220, 0, 1);
        foreach (var p in ahora.Puntos)
        {
            var a = antes?.Mapa == ahora.Mapa ? antes.Puntos.FirstOrDefault(q => q.Num == p.Num && q.Tipo == p.Tipo) : null;
            if (a == null || Math.Abs(a.X - p.X) + Math.Abs(a.Y - p.Y) > 500) { yield return (p, p.X, p.Y, p.Z, p.Giro); continue; }
            var g = ((p.Giro - a.Giro) % 360 + 540) % 360 - 180;
            yield return (p, a.X + (p.X - a.X) * f, a.Y + (p.Y - a.Y) * f, p.Z, a.Giro + g * f);
        }
    }
    Color ColorDe(Punto p) => !p.Vivo ? gris : p.Equipo == 1 ? rojo : p.Persona && p.Clase < 0 ? verde : azul;
    public Brush Tinta(Punto p) => tintas[ColorDe(p)].Punto;
    bool Se_ve(Punto p) => p.Equipo is 1 or 2 && (Otros || p.Persona);

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(fondo, null, new(0, 0, ActualWidth, ActualHeight));
        if (plano == null || escala <= 0) return;
        var s = Situados().Where(x => Se_ve(x.P)).ToList();
        if (Sigue is { } n && s.FirstOrDefault(x => x.P.Num == n) is { P: not null } yo) (cx, cy) = (yo.X, yo.Y);
        Rect En(Zona z) { var a = Pantalla(z.X0, z.Y1); return new(a.X, a.Y, z.Ancho * escala, z.Alto * escala); }
        double? nivel = null;
        if (ConFoto) d.DrawImage(foto, En(plano.ZonaFoto));
        else
        {
            // El piso es el de quien se sigue o, si no, el de la primera persona viva.
            var guia = s.FirstOrDefault(x => x.P.Num == Sigue); if (guia.P == null) guia = s.FirstOrDefault(x => x.P is { Persona: true, Vivo: true });
            if (PorPiso && guia.P != null) nivel = guia.Z;
            Redibujar(nivel + 60);
            if (dibujo != null) d.DrawImage(dibujo, En(zonaDibujo));
        }
        // Primero lo que importa menos: las personas quedan encima.
        (Punto P, Point En)? cerca = null; double mejor = 14;
        var dib = s.OrderBy(x => x.P.Persona ? 2 : x.P.Vivo ? 1 : 0).Select(x => (x.P, En: Pantalla(x.X, x.Y), x.Giro, Lejos: nivel is { } v && Math.Abs(x.Z - v) > 130)).ToList();
        foreach (var (p, en, giro, lejos) in dib)
        {
            if (en.X < -30 || en.Y < -30 || en.X > ActualWidth + 30 || en.Y > ActualHeight + 30) continue;
            // Quien está en otro piso se ve apagado.
            d.PushOpacity(lejos ? .4 : 1); Pintar(); d.Pop();
            void Pintar()
            {
            if ((en - raton).Length < mejor) { mejor = (en - raton).Length; cerca = (p, en); }
            var t = tintas[ColorDe(p)]; double r = p.Persona ? 5.5 : 3.8;
            if (!p.Vivo) { double q = p.Persona ? 4 : 3; d.DrawLine(cruz, en + new Vector(-q, -q), en + new Vector(q, q)); d.DrawLine(cruz, en + new Vector(q, -q), en + new Vector(-q, q)); return; }
            d.DrawEllipse(t.Halo, null, en, r * (p.Persona ? 3.6 : 2.6), r * (p.Persona ? 3.6 : 2.6));
            // Hacia dónde mira.
            var a = giro * Math.PI / 180; Vector v = new(Math.Cos(a), -Math.Sin(a)), o = new(-v.Y, v.X); var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(en + v * (r + 7), true, true); c.LineTo(en + v * (r * .4) + o * r * .95, false, false); c.LineTo(en + v * (r * .4) - o * r * .95, false, false); }
            g.Freeze(); d.DrawGeometry(t.Punto, filo, g); d.DrawEllipse(t.Punto, p.Num == Sigue ? aro : filo, en, r, r);
            }
        }
        if (Nombres) foreach (var (p, en, _, _) in dib.Where(x => x.P.Persona)) Letrero(d, p.Nombre, en);
        if (cerca is { } q && !(Nombres && q.P.Persona && q.P.Clase < 0)) Letrero(d, Ficha(q.P), q.En);
    }
    public Edicion Ed = Edicion.Primera;
    string Ficha(Punto p) => string.Join("  ·  ", new[] { p.Nombre != "" ? p.Nombre : p.Equipo == 1 ? Tr("Enemigo") : Tr("Aliado"), Ed.Clase(p), p.Vivo ? Tr($"salud {p.Salud}") : Tr("caído") }.Where(x => x != ""));

    void Letrero(DrawingContext d, string t, Point en)
    {
        var f = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, letra, 12, claro, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var p = new Point(Math.Clamp(en.X - f.Width / 2, 4, Math.Max(4, ActualWidth - f.Width - 4)), en.Y - 30 < 2 ? en.Y + 14 : en.Y - 30);
        d.DrawRoundedRectangle(sombra, null, new(p.X - 4, p.Y - 1, f.Width + 8, f.Height + 2), 2, 2); d.DrawText(f, p);
    }
    static readonly Typeface letra = new("Bahnschrift, Segoe UI");

    /// <summary>Dibuja de más por los lados: así, al moverse, no hace falta repetirlo en cada fotograma.</summary>
    async void Redibujar(double? corte)
    {
        var a = Mundo(new(0, ActualHeight)); var b = Mundo(new(ActualWidth, 0));
        bool sirve = dibujo != null && escalaDibujo == escala && a.X >= zonaDibujo.X0 && a.Y >= zonaDibujo.Y0 && b.X <= zonaDibujo.X1 && b.Y <= zonaDibujo.Y1
            && (corte == null) == (corteDibujo == null) && (corte == null || Math.Abs(corte.Value - corteDibujo!.Value) < 24);
        if (sirve || dibujando || plano is not { } p) return;
        dibujando = true;
        double mx = (b.X - a.X) * .3, my = (b.Y - a.Y) * .3, e = escala; var z = new Zona(a.X - mx, a.Y - my, b.X + mx, b.Y + my); var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w = Math.Clamp((int)(z.Ancho * e * dpi), 8, 5000), h = Math.Clamp((int)(z.Alto * e * dpi), 8, 5000);
        var img = await Task.Run(() => { var x = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p.Dibujar(z, w, h, corte), w * 4); x.Freeze(); return x; });
        dibujando = false; if (p != plano) { InvalidateVisual(); return; }
        (dibujo, zonaDibujo, escalaDibujo, corteDibujo) = (img, z, e, corte); InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e) { Acercar(e.Delta > 0 ? 1.25 : .8, e.GetPosition(this)); e.Handled = true; }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { desde = raton = e.GetPosition(this); arrastra = false; CaptureMouse(); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        raton = e.GetPosition(this);
        if (!IsMouseCaptured) return;
        if (!arrastra && (raton - desde).Length < 5) return;
        if (!arrastra) { arrastra = true; if (Sigue != null) { Sigue = null; Cambio?.Invoke(); } }
        ajustado = false; cx -= (raton.X - desde.X) / escala; cy += (raton.Y - desde.Y) / escala; desde = raton; InvalidateVisual();
    }
    protected override void OnMouseLeave(MouseEventArgs e) => raton = new(-1, -1);
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture(); if (arrastra) { arrastra = false; return; }
        var t = Situados().Where(x => Se_ve(x.P) && x.P.Vivo).Select(x => (x.P.Num, D: (Pantalla(x.X, x.Y) - raton).Length, x.P.Persona)).Where(x => x.D < 16).OrderByDescending(x => x.Persona).ThenBy(x => x.D).ToList();
        if (t.Count > 0) Seguir(t[0].Num == Sigue ? null : t[0].Num);
    }
}
