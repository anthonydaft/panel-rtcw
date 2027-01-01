// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PanelCoop;

/// <summary>Página "Móvil": enciende la web del agente, da permiso a los teléfonos y se lo quita.</summary>
public partial class Ventana
{
    WebVista web = new(false, PanelCoop.Web.PuertoDeSerie, "", [], []); string papelMovil = "operador", direccionMovil = ""; (CodigoWeb De, DateTime Hasta)? codigoMovil; TextBlock? cuentaMovil;

    /// <summary>Pregunta al agente cómo está la página. Si no hay agente, es que está apagada.</summary>
    async void PedirWeb()
    {
        try
        {
            if (!await agente.Intentar()) return;
            var v = await agente.Pedir<WebVista>("web"); if (v == null) return; var igual = JsonSerializer.Serialize(v) == JsonSerializer.Serialize(web);
            if (v.Dispositivos.Length > web.Dispositivos.Length) codigoMovil = null;      // el código ya se usó
            web = v; if (!igual && pagina == "Movil") Dibujar();
        }
        catch (InvalidOperationException) { }
    }
    Task PonerWeb(bool si, string puerto = "") => Ocupar(async () =>
    {
        web = await agente.Pedir<WebVista>("web.poner", new { activa = si, puerto }) ?? web; codigoMovil = null;
        _ = Dispatcher.BeginInvoke(Dibujar); if (web.Fallo != "") Avisar(web.Fallo);
    });

    void PaginaMovil()
    {
        Pagina.Children.Add(Titulo(Tr("Móvil"))); PedirWeb();
        Pagina.Children.Add(Nota(Tr("Mira y maneja tus servidores desde el navegador del teléfono, sin instalar nada. Funciona en tu red de casa. Cada teléfono necesita tu permiso, y se lo puedes quitar cuando quieras.")));
        var on = new CheckBox { Style = E("Llave"), IsChecked = web.Activa }; AlCambiar(on, () => _ = PonerWeb(on.IsChecked == true));
        Pagina.Children.Add(Fila(Tr("Página para el móvil"), Tr("La primera vez, Windows puede preguntar si permites la conexión: acepta en redes privadas."), on));
        if (!web.Activa) return;
        if (web.Fallo != "") { var mal = Nota(web.Fallo); mal.Foreground = R("Rojo"); mal.Margin = new(0, 10, 0, 0); Pagina.Children.Add(mal); }
        Pagina.Children.Add(Fila(Tr("Puerto"), Tr("Cámbialo solo si ese ya lo usa otro programa."), Caja(web.Puerto.ToString(), 110, true, x => { if (x != web.Puerto.ToString()) _ = PonerWeb(true, x); })));
        if (web.Fallo == "") ConectarMovil();

        Pagina.Children.Add(Sub(Tr("Teléfonos con permiso")));
        if (web.Dispositivos.Length == 0) Pagina.Children.Add(Nota(Tr("Todavía no hay ninguno.")));
        foreach (var d in web.Dispositivos)
            Pagina.Children.Add(Fila(d.Nombre, string.Join("  ·  ", d.Papel >= Papel.Operador ? Tr("Puede manejar los servidores") : Tr("Solo puede mirar"), d.Dentro ? Tr("conectado ahora") : Tr($"visto el {d.Visto.ToString(Tr("dd/MM/yyyy  HH:mm"))}")), Boton(Tr("Quitar"), () =>
            {
                if (Sino(Tr($"¿Quitar el permiso a {d.Nombre}? Dejará de ver el panel al momento."))) _ = Ocupar(async () => { web = await agente.Pedir<WebVista>("web.quitar", new { id = d.Id }) ?? web; _ = Dispatcher.BeginInvoke(Dibujar); });
            })));

        Pagina.Children.Add(Sub(Tr("Para que funcione siempre")));
        if (!Bandeja.ConWindows) Pagina.Children.Add(Fila(Tr("Este PC tiene que estar encendido"), Tr("Con \"Empezar con Windows\", la página vuelve sola al encenderlo."), Boton(Tr("Ir a Automático"), () => Ir("Automatico"))));
        Pagina.Children.Add(Nota(web.Direcciones.Any(d => d.Fuera) ? Tr("Fuera de casa: usa la dirección de tu VPN, con ella encendida también en el teléfono.")
            : Tr("Fuera de casa: instala una VPN gratuita como Tailscale en este PC y en el teléfono, con la misma cuenta. Su dirección aparecerá aquí. No abras este puerto en el router ni en un túnel: la página no atiende a quien llega directo de internet.")));
    }

    void ConectarMovil()
    {
        Pagina.Children.Add(Sub(Tr("Conectar un teléfono")));
        if (web.Direcciones.Length == 0) { Pagina.Children.Add(Nota(Tr("Este PC no está conectado a ninguna red."))); return; }
        if (web.Direcciones.All(d => d.Url != direccionMovil)) direccionMovil = web.Direcciones[0].Url;
        Pagina.Children.Add(Fila(Tr("Qué podrá hacer"), Tr("Manejar es encender, apagar, reiniciar, cambiar de mapa y expulsar. Las contraseñas y las opciones solo se cambian en este PC."), Segmentos([("operador", Tr("Manejar")), ("observador", Tr("Solo mirar"))], papelMovil, x => { papelMovil = x; codigoMovil = null; Dispatcher.BeginInvoke(Dibujar); })));
        if (web.Direcciones.Length > 1) Pagina.Children.Add(Fila(Tr("Por dónde entra"), Tr("La red que compartan este PC y el teléfono."), Segmentos([.. web.Direcciones.Select(d => (d.Url, d.Fuera ? Tr($"Desde fuera ({d.Red})") : $"{new Uri(d.Url).Host} ({d.Red})"))], direccionMovil, x => { direccionMovil = x; Dispatcher.BeginInvoke(Dibujar); })));
        cuentaMovil = null;
        if (codigoMovil is not { } c || c.Hasta < DateTime.Now)
        {
            var crear = Boton(Tr("Crear código"), () => _ = Ocupar(async () => { if (await agente.Pedir<CodigoWeb>("web.codigo", new { papel = papelMovil }) is { } n) codigoMovil = (n, DateTime.Now.AddSeconds(n.Segundos)); _ = Dispatcher.BeginInvoke(Dibujar); }), true);
            Pagina.Children.Add(Fila(Tr("Código para entrar"), Tr("Vale para un solo teléfono y caduca a los cinco minutos."), crear)); return;
        }
        var limpia = direccionMovil.TrimEnd('/'); var qr = DibujoQr(direccionMovil + "#" + c.De.Codigo); AutomationProperties.SetName(qr, Tr("Código QR para conectar el teléfono"));
        TextBlock P(string t, double alto = 13.5) => new() { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = alto, Margin = new(0, 0, 0, 7) };
        var clave = P($"{c.De.Codigo[..4]} {c.De.Codigo[4..]}", 26); clave.FontFamily = new("Consolas"); clave.Foreground = R("Acento"); clave.Margin = new(0, 2, 0, 2); cuentaMovil = P(""); cuentaMovil.Foreground = R("Suave");
        var pasos = new StackPanel { Margin = new(22, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = {
            P(Tr("1. Conecta el teléfono a la misma red y escanea el dibujo con su cámara.")),
            P(Tr("2. El navegador avisará de que la conexión no es privada. Es normal: el certificado lo hace tu PC, no una empresa. En Android toca Configuración avanzada y Acceder; en iPhone, Mostrar detalles y Visitar este sitio web.")),
            P(Tr("3. Ponle un nombre y toca Conectar.")),
            P(Tr($"Sin cámara: abre {limpia} y escribe este código.")), clave, cuentaMovil } };
        DockPanel.SetDock(qr, Dock.Left); Pagina.Children.Add(new DockPanel { Margin = new(0, 14, 0, 6), Children = { qr, pasos } }); tarjetas.Add(ContarMovil); ContarMovil();
    }
    void ContarMovil()
    {
        if (cuentaMovil == null || codigoMovil is not { } c) return; var faltan = c.Hasta - DateTime.Now;
        if (faltan <= TimeSpan.Zero) { codigoMovil = null; Dispatcher.BeginInvoke(Dibujar); } else cuentaMovil.Text = Tr($"Caduca en {(int)faltan.TotalMinutes}:{faltan.Seconds:00}");
    }

    static Border DibujoQr(string texto)
    {
        var m = Qr.Crear(texto); int n = m.GetLength(0); var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y, x]) { int x1 = x; while (x + 1 < n && m[y, x + 1]) x++; g.Children.Add(new RectangleGeometry(new(x1, y, x - x1 + 1, 1))); }
        g.Freeze(); const double cuadro = 6;
        // El margen blanco de cuatro cuadros es parte del código: sin él muchas cámaras no lo leen.
        return new Border { Background = Brushes.White, Padding = new(4 * cuadro), VerticalAlignment = VerticalAlignment.Top, Child = new Path { Data = g, Fill = Brushes.Black, Width = n * cuadro, Height = n * cuadro, Stretch = Stretch.Fill, SnapsToDevicePixels = true } };
    }
}
