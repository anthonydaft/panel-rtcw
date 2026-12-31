// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace PanelCoop;

/// <summary>Texto grabado en la piedra: sombra arriba, canto iluminado abajo.</summary>
public class Tallado : FrameworkElement
{
    public string Texto { get; set; } = "";
    public double Tamano { get; set; } = 26;
    public Brush Color { get; set; } = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xDC, 0xD2, 0xBC));
    static readonly Brush sombra = new SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 0, 0, 0)), canto = new SolidColorBrush(System.Windows.Media.Color.FromArgb(70, 255, 244, 220));
    FormattedText F(Brush b) => new(Texto.ToUpper(new CultureInfo("es")), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)Application.Current.FindResource("Titular"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Tamano, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected override Size MeasureOverride(Size s) { var f = F(Color); return new(f.WidthIncludingTrailingWhitespace + 2, f.Height + 2); }
    protected override void OnRender(DrawingContext d)
    {
        d.DrawText(F(canto), new(1, 2.4)); d.DrawText(F(sombra), new(0, 0)); d.DrawText(F(sombra), new(2, 0)); d.DrawText(F(Color), new(1, 1.2));
    }
    protected override AutomationPeer OnCreateAutomationPeer() { AutomationProperties.SetName(this, Texto); return new FrameworkElementAutomationPeer(this); }
}

/// <summary>Panel de losa con marco de hierro y remaches en las esquinas.</summary>
public class Marco : Decorator
{
    public Brush? Fondo { get; set; }
    static readonly Pen negro = new(new SolidColorBrush(Color.FromRgb(8, 8, 7)), 1);
    const double G = 9;
    protected override Size MeasureOverride(Size s) { Child?.Measure(new(Math.Max(0, s.Width - 2 * G), Math.Max(0, s.Height - 2 * G))); return Child == null ? new() : new(Child.DesiredSize.Width + 2 * G, Child.DesiredSize.Height + 2 * G); }
    protected override Size ArrangeOverride(Size s) { Child?.Arrange(new(G, G, Math.Max(0, s.Width - 2 * G), Math.Max(0, s.Height - 2 * G))); return s; }
    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 30 || h < 30) return;
        Brush B(string k) => (Brush)FindResource(k);
        d.DrawRectangle(B("Hierro"), negro, new(.5, .5, w - 1, h - 1));
        d.DrawRectangle(null, new Pen(B("Relieve"), 1), new(1.5, 1.5, w - 3, h - 3));
        d.DrawRectangle(Fondo ?? B("Losa"), negro, new(G - 1.5, G - 1.5, w - 2 * G + 3, h - 2 * G + 3));
        foreach (var x in new[] { G / 2 + .5, w - G / 2 - .5 }) foreach (var y in new[] { G / 2 + .5, h / 2, h - G / 2 - .5 }) d.DrawEllipse(B("Remache"), null, new(x, y), 2.8, 2.8);
    }
}

/// <summary>Fotos de los mapas, leídas de los .pk3 del propio usuario y en blanco y negro.</summary>
public static class Fotos
{
    static readonly ConcurrentDictionary<string, BitmapSource?> cache = new();
    static readonly SemaphoreSlim turno = new(1);     // una lectura a la vez: pensado para disco mecánico

    public static async Task<BitmapSource?> De(Datos d, Edicion ed, Mapa m)
    {
        var clave = m.Foto != "" ? m.Foto : m.Id;
        if (cache.TryGetValue(clave, out var ya)) return ya;
        if (m.Raiz != "" && m.Foto == "") return null;
        await turno.WaitAsync();
        try { if (!cache.ContainsKey(clave)) await Task.Run(() => { if (m.Foto != "") Suelta(m.Foto); else Cargar(d, ed, m.Mod); }); }
        finally { turno.Release(); }
        return cache.GetOrAdd(clave, _ => null);
    }

    static void Cargar(Datos d, Edicion ed, string mod)
    {
        IEnumerable<string> archivos = ed.EsEt ? [System.IO.Path.Combine(d.CarpetaEt, "etmain", "pak0.pk3")] : ed.PorRcon
            ? Enumerable.Range(0, 7).Select(i => $"mp_pakmaps{i}.pk3").Prepend("mp_pak0.pk3").Select(a => System.IO.Path.Combine(d.CarpetaRtcw, "Main", a))
            : (mod == "EE" ? new[] { @"EE\ee_assets_coop.pk3", @"EE\ee_assets.pk3" } : [@"coopmain\sp_pak_coop1.pk3"]).Select(a => System.IO.Path.Combine(d.CarpetaCoop, a));
        foreach (var a in archivos.Where(File.Exists))
            try
            {
                using var z = ZipFile.OpenRead(a);
                foreach (var m in ed.Mapas.Where(m => m.Mod == mod && !cache.ContainsKey(m.Id)))
                {
                    var e = z.GetEntry($"levelshots/ui_{m.Id}.jpg") ?? z.GetEntry($"levelshots/{m.Id}.jpg") ?? z.GetEntry($"levelshots/{m.Id}.tga");
                    if (e == null) continue;
                    cache[m.Id] = Abrir(e);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or FileFormatException or IndexOutOfRangeException or ArgumentException) { }
    }

    static void Suelta(string foto)
    {
        var p = foto.Split('|');
        try { using var z = ZipFile.OpenRead(p[0]); if (z.GetEntry(p[1]) is { Length: < 20_000_000 } e) cache[foto] = Abrir(e); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or FileFormatException or IndexOutOfRangeException or ArgumentException) { }
    }

    static BitmapSource Abrir(ZipArchiveEntry e)
    {
        using var s = e.Open(); var mem = new MemoryStream(); s.CopyTo(mem); mem.Position = 0;
        BitmapSource b;
        if (e.Name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) b = Tga(mem.ToArray());
        else { var j = new BitmapImage(); j.BeginInit(); j.CacheOption = BitmapCacheOption.OnLoad; j.DecodePixelWidth = 210; j.StreamSource = mem; j.EndInit(); b = j; }
        return Aclarar(new FormatConvertedBitmap(b, PixelFormats.Gray8, null, 0));
    }

    /// <summary>Sube el brillo de las fotos muy oscuras para que se distinga el mapa.</summary>
    static BitmapSource Aclarar(BitmapSource b)
    {
        int w = b.PixelWidth, h = b.PixelHeight; var px = new byte[w * h]; b.CopyPixels(px, w, 0);
        var g = Math.Clamp(105 / Math.Max(1, px.Average(x => (double)x)), 1, 2.4);
        for (int i = 0; i < px.Length; i++) px[i] = (byte)Math.Min(255, px[i] * g);
        var listo = BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, px, w); listo.Freeze();
        return listo;
    }

    /// <summary>TGA de color, normal o comprimido (RLE), de 24 o 32 bits: los que usa el juego.</summary>
    /// <param name="ancho">Ancho al que se reduce; 0 = el suyo.</param>
    public static BitmapSource Tga(byte[] d, int ancho = 210)
    {
        int tipo = d[2], w = d[12] | d[13] << 8, h = d[14] | d[15] << 8, bpp = d[16] / 8, p = 18 + d[0];
        if (tipo is not (2 or 10) || bpp is not (3 or 4)) throw new NotSupportedException();
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h;)
        {
            int n = 1; bool repite = false;
            if (tipo == 10) { repite = (d[p] & 0x80) != 0; n = (d[p++] & 0x7F) + 1; }
            for (int k = 0; k < n && i < w * h; k++, i++)
            {
                int fila = (d[17] & 0x20) != 0 ? i / w : h - 1 - i / w, o = (fila * w + i % w) * 4;
                px[o] = d[p]; px[o + 1] = d[p + 1]; px[o + 2] = d[p + 2]; px[o + 3] = 255;
                if (!repite) p += bpp;
            }
            if (repite) p += bpp;
        }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        return ancho == 0 ? b : new TransformedBitmap(b, new ScaleTransform((double)ancho / w, (double)ancho / w));
    }
}

public partial class Ventana
{
    /// <summary>Ventana de aviso con el mismo aspecto que el resto. Devuelve el texto escrito, "" si no había campo, o null si se canceló.</summary>
    string? Dialogo(string texto, string si, string? no, string? campo = null)
    {
        var v = new Window { Owner = IsLoaded ? this : null, Title = "Panel Coop", Width = 430, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = R("Fondo"), Foreground = R("Texto"), FontFamily = (FontFamily)FindResource("Letra"), FontSize = 13.5 };
        var caja = new TextBox { Text = campo ?? "", MaxLength = 120, Margin = new(0, 12, 0, 0), Visibility = campo == null ? Visibility.Collapsed : Visibility.Visible };
        AutomationProperties.SetName(caja, texto);
        var ok = new Button { Content = si, Style = E("Principal"), IsDefault = true, MinWidth = 96, Margin = new(0) };
        ok.Click += (_, _) => v.DialogResult = true;
        var pie = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        if (no != null) pie.Children.Add(new Button { Content = no, Style = E("Boton"), IsCancel = true, MinWidth = 96 });
        pie.Children.Add(ok);
        v.Content = new Marco { Child = new StackPanel { Margin = new(20, 18, 20, 18), Children = { new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, FontSize = 14.5 }, caja, pie } } };
        v.MouseLeftButtonDown += (_, _) => v.DragMove();
        v.Loaded += (_, _) => { if (campo != null) { caja.Focus(); caja.SelectAll(); } else ok.Focus(); };
        if (no == null) v.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) v.Close(); };
        return v.ShowDialog() == true ? caja.Text.Trim() : null;
    }
    void Avisar(string t) { Sonidos.Tocar(Son.Denegado); Dialogo(t, "Entendido", null); }
    bool Sino(string t) => Dialogo(t, "Sí", "No") != null;
    string? Preguntar(string titulo, string valor) => Dialogo(titulo, "Aceptar", "Cancelar", valor);

    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Cerrar_Click(object s, RoutedEventArgs e) => Close();
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        // Windows saca unos píxeles de la pantalla al maximizar una ventana sin marco.
        Raiz.Margin = WindowState == WindowState.Maximized ? new(7) : new(0);
        BtnMax.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    FrameworkElement TarjetaMapa(Mapa m, int n, bool elegido)
    {
        var foto = new Image { Stretch = Stretch.UniformToFill, Opacity = elegido ? .95 : .62, VerticalAlignment = VerticalAlignment.Center };
        _ = Poner();
        async Task Poner() => foto.Source = await Fotos.De(datos, Ed, m);
        var pie = new Border { VerticalAlignment = VerticalAlignment.Bottom, Padding = new(9, 5, 9, 6), Background = elegido ? R("LatonLiso") : new SolidColorBrush(Color.FromArgb(225, 14, 13, 12)),
            Child = new StackPanel { Children = {
                new TextBlock { Text = m.Nombre, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = R(elegido ? "Tinta" : "Texto") },
                new TextBlock { Text = m.Id, FontSize = 11.5, Foreground = R(elegido ? "Tinta" : "Suave") } } } };
        var num = new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = R(elegido ? "Pintura" : "Hierro"), BorderBrush = R("Borde"), BorderThickness = new(0, 0, 1, 1), Padding = new(7, 2, 7, 3),
            Child = new TextBlock { Text = n.ToString("00"), FontWeight = FontWeights.Bold, FontSize = 12.5 } };
        var b = new Button { Style = E("Boton"), Padding = new(0), Width = 186, Height = 122, Margin = new(0, 0, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Stretch, IsEnabled = !ocupado, ToolTip = m.Paquete == "" ? m.Nombre : $"{m.Nombre}\n{m.Paquete}",
            Content = new Grid { Height = 118, Margin = new(1), ClipToBounds = true, Children = { new Rectangle { Fill = R("Hueco") }, foto, pie, num } } };
        if (nuevos.Contains(Clave(Ed, m))) ((Grid)b.Content).Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Background = R("LatonLiso"), Padding = new(6, 2, 6, 3),
            Child = new TextBlock { Text = "NUEVO", FontWeight = FontWeights.Bold, FontSize = 10.5, Foreground = R("Tinta") } });
        AutomationProperties.SetName(b, m.Nombre);
        b.Click += (_, _) => { _ = ElegirMapa(m); };
        return b;
    }
}
