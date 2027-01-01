// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace PanelCoop;

public class FilaComando
{
    public required Entrada E { get; init; }
    public string Nombre => E.Nombre;
    public string Tipo => E.Comando ? Tr("Comando") : Tr("Variable");
    public string Valor { get; set; } = "";
    public string Detalle { get; init; } = "";
}

/// <summary>Órdenes al juego abierto, página "Mi juego" y buscador con todos los comandos.</summary>
public partial class Ventana
{
    static readonly HashSet<string> delicados = new(StringComparer.OrdinalIgnoreCase)
        { "unbindall", "flushbans", "cvar_restart", "kickall", "killserver", "quit", "!quit", "net_stop", "setRecommended" };
    bool buscarServidor = true;
    string buscarTipo = "", buscarTexto = "";
    Dictionary<string, string> valoresSrv = new(StringComparer.OrdinalIgnoreCase), valoresJuego = new(StringComparer.OrdinalIgnoreCase);

    bool Confirma(string cmd) => Sino(cmd.ToLowerInvariant() switch
    {
        "unbindall" => Tr("Esto borra TODAS las teclas de tu juego. ¿Continuar?"),
        "flushbans" => Tr("Esto borra todos los baneos y excepciones. ¿Continuar?"),
        "cvar_restart" => Tr("Esto devuelve TODAS las variables a su valor normal. ¿Continuar?"),
        "kickall" => Tr("Esto expulsa a todos los jugadores. ¿Continuar?"),
        _ => Tr($"\"{cmd}\" puede cerrar o cortar la partida. ¿Continuar?"),
    });

    void AlJuego_Checked(object s, RoutedEventArgs e) =>
        Escribir(Tr("Ahora la terminal habla con tu juego. ") + Ed.DentroDeLaPartida, "Suave");

    async Task<bool> AlJuegoVa(string orden, bool mostrar = true)
    {
        orden = SinAcentos(orden.Trim().TrimStart('/', '\\'));
        if (orden == "") return false;
        var x = yo; void Escribir(string t, string color) => this.Escribir(t, color, x);
        if (Ed.AntesDeEnviar(orden, datos, perfil, servidor, (cvar, valor) => Cambiar(Ed.Opciones.First(o => o.Cvar == cvar), valor), Escribir) is not { } va) return false;
        orden = va;
        if (mostrar) Escribir(Tr("juego> ") + orden, "Acento");
        if (!Juego.Abierto) { Escribir(Tr("El juego está cerrado. Ábrelo con \"Entrar a jugar\"."), "Rojo"); return false; }
        try
        {
            var r = await Juego.Enviar(Ed.Carpeta(datos), [orden]);
            if (r == null) { Escribir(Tr("El juego no recibió la orden. ") + Ed.ParaRecibir + Tr(" el menú o la consola del juego y asegúrate de haberlo abierto con \"Entrar a jugar\"."), "Rojo"); return false; }
            if (mostrar) foreach (var l in r.Take(400)) Escribir(l, "Texto");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Escribir(Rutas.Explicar(ex), "Rojo"); return false; }
    }

    void PrepararJuego()
    {
        Ed.PrepararCliente(datos, servidor);
        var copia = Path.Combine(Rutas.Datos, Ed.RespaldoDeConfiguracion(datos));
        if (File.Exists(Juego.CfgUsuario) && !File.Exists(copia)) File.Copy(Juego.CfgUsuario, copia);
        foreach (var dir in Juego.Carpetas(Ed.Carpeta(datos)))
        {
            File.WriteAllText(Path.Combine(dir, Juego.Config), datos.CfgJuego(perfil), Encoding.ASCII);
            File.WriteAllText(Path.Combine(dir, Juego.Orden), "", Encoding.ASCII);
        }
    }

    WrapPanel Botonera(params (string Texto, string Cmd)[] lista)
    {
        var w = new WrapPanel();
        foreach (var (t, c) in lista)
        {
            var b = Boton(t, () => { _ = AlJuegoVa(c); }); b.Margin = new(0, 0, 8, 8); b.ToolTip = c;
            w.Children.Add(b);
        }
        return w;
    }

    Button BotonTecla(string texto, Action<string> elegida)
    {
        var espera = Tr("Pulsa una tecla...");
        Button b = null!;
        b = Boton(texto, () => { b.Content = espera; b.Focus(); });
        b.MinWidth = 130; b.Margin = new(0);
        b.LostKeyboardFocus += (_, _) => b.Content = texto;
        b.PreviewKeyDown += (_, e) =>
        {
            if (b.Content as string != espera) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            string? q = k is >= Key.F1 and <= Key.F12 or >= Key.A and <= Key.Z ? k.ToString() : k is >= Key.D0 and <= Key.D9 ? k.ToString()[1..] : null;
            b.Content = texto;
            if (q != null) elegida(q);
        };
        return b;
    }

    /// <summary>Lee la tabla de "status" para saber el número de un jugador.</summary>
    async Task<string?> NumeroDe(string nombre)
    {
        var x = yo;
        if (x.Captura != null || servidor.Estado != Estado.Encendido) return null;
        x.Filtro = l => Regex.IsMatch(l, @"^(status$|map: |cl score|-- -----|\s*\d+\s+-?\d+\s)");
        x.Captura = []; x.Servidor.Enviar("status");
        await Task.Delay(900);
        var filas = x.Captura; x.Captura = null;
        if (x != yo) return null;      // la ventana pasó a otro servidor: la orden no debe caer allí
        var hallados = filas.Select(l => Regex.Match(l, Ed.PatronJugadores)).Where(m => m.Success && m.Groups[2].Value.Trim() == nombre.Trim()).ToList();
        if (hallados.Count == 1) return hallados[0].Groups[1].Value;
        Escribir(hallados.Count == 0 ? Tr($"No encuentro a {nombre} en el servidor.") : Tr($"Hay varios jugadores llamados {nombre}: usa \"Estado\" y su número."), "Rojo");
        return null;
    }

    FrameworkElement Acciones(Jugador j, Button expulsar) => new StackPanel { Orientation = Orientation.Horizontal, Children = {
        Boton(Tr("Mensaje"), async () =>
        {
            if (Preguntar(Tr($"Mensaje privado para {j.Nombre}"), "") is { Length: > 0 } t && await NumeroDe(j.Nombre) is { } n) Ordenar($"tell {n} {t}");
        }),
        Boton(Tr("Datos"), () => Ordenar($"dumpuser \"{j.Nombre}\"")),
        expulsar,
        Boton(Tr("Banear"), async () =>
        {
            if (!Sino(Tr($"¿Banear la IP de {j.Nombre}? No podrá volver hasta que quites el baneo."))) return;
            if (await NumeroDe(j.Nombre) is { } n) Ordenar(Ed.Banear.Jugador + n);
        }) } };

    // ---------- Mi juego ----------

    void CambiarJuego(string cvar, string valor)
    {
        datos.AjustesDe(Ed)[cvar] = valor; valoresJuego[cvar] = valor; Guardar();
        if (Juego.Abierto) _ = AlJuegoVa($"seta {cvar} \"{Perfil.Limpiar(valor)}\"");
    }

    /// <summary>Un ajuste de este PC que solo tiene ese juego.</summary>
    Border FilaEleccion(Eleccion e) => Fila(e.Nombre, e.Ayuda, e.Opciones.Length == 0 ? new TextBlock { Text = e.Valor } : Segmentos(e.Opciones, e.Valor, x =>
    {
        if (e.CambiaCliente && Juego.Abierto) Escribir(Tr("El cambio se aplica la próxima vez que entres a jugar."), "Suave");
        e.Poner(x);
        if (e.PideReiniciar) Pendiente(Aplica.ReiniciarServidor);
        if (e.CambiaCliente) Juego.Preparar(Ed, datos);
        Guardar();
        if (e.PideReiniciar) PintarEstado();
        if (e.CambiaCliente) Dispatcher.BeginInvoke(Dibujar);
    }));

    void PaginaJuego()
    {
        Pagina.Children.Add(Titulo(Tr("Mi juego")));
        Pagina.Children.Add(Nota(Tr("Opciones de tu propio juego. Si estás en la partida se aplican al momento; si no, al pulsar \"Entrar a jugar\". Solo se cambia lo que toques aquí.")));
        Pagina.Children.Add(Botonera((Tr("Reiniciar gráficos"), "vid_restart"), (Tr("Reiniciar sonido"), "snd_restart"), (Tr("Captura"), "screenshotJPEG"), (Tr("Grabar demo"), "record"), (Tr("Parar demo"), "stoprecord"), (Tr("Reaparecer"), "kill"), (Tr("Reconectar"), "reconnect"), (Tr("Salir del servidor"), "disconnect"), (Tr("Minimizar"), "minimize")));
        if (Ed.BotonesDeJuego is { Length: > 0 } propios) Pagina.Children.Add(Botonera(propios));
        foreach (var e in Ed.EleccionesDeJuego(datos)) Pagina.Children.Add(FilaEleccion(e));
        var guardados = Juego.Variables();
        foreach (var g in Ed.DeJuego.GroupBy(o => o.Seccion))
        {
            Pagina.Children.Add(Sub(Tr(g.Key)));
            if (g.Key == "Gráficos" && Ed.ImagenClara)
            {
                // Medido en la misma escena: sin estos dos efectos la imagen sale un 50 % más clara.
                var clara = new CheckBox { Style = E("Llave"), IsChecked = (datos.AjustesDe(Ed).GetValueOrDefault("r_toneMap") ?? guardados.GetValueOrDefault("r_toneMap")) == "0", HorizontalAlignment = HorizontalAlignment.Right };
                AlCambiar(clara, () => { foreach (var c in new[] { "r_toneMap", "r_autoExposure" }) CambiarJuego(c, clara.IsChecked == true ? "0" : "1"); });
                Pagina.Children.Add(Fila(Tr("Imagen más clara"), Tr("Quita el efecto que oscurece el juego. Actúa con el motor gráfico moderno (rend2)."), clara));
            }
            foreach (var o in g)
            {
                var v = datos.AjustesDe(Ed).GetValueOrDefault(o.Cvar) ?? guardados.GetValueOrDefault(o.Cvar) ?? Ed.Entradas.First(e => !e.Servidor && !e.Comando && e.Nombre == o.Cvar).Uso;
                void Pon(string x) { if (!cargando && x != v) { v = x; CambiarJuego(o.Cvar, x); } }
                FrameworkElement c;
                if (o.Tipo == Tipo.Interruptor)
                {
                    var k = new CheckBox { Style = E("Llave"), IsChecked = v is not ("0" or ""), HorizontalAlignment = HorizontalAlignment.Right };
                    AlCambiar(k, () => Pon(k.IsChecked == true ? "1" : "0")); c = k;
                }
                else c = o.Tipo == Tipo.Lista ? Segmentos(o.Lista!, v, Pon) : Caja(v, o.Tipo == Tipo.Numero ? 110 : 220, o.Tipo == Tipo.Numero, Pon);
                var f = Fila(o.Nombre, string.Join(" ", new[] { o.Ayuda, o.Aplica == Aplica.ReiniciarMapa ? Tr("En partida, pulsa después \"Reiniciar gráficos\".") : "" }.Where(x => x != "")), c);
                f.ToolTip = o.Cvar; Pagina.Children.Add(f);
            }
        }
        if (datos.TeclasDe(Ed).Count > 0) Pagina.Children.Add(Sub(Tr("Teclas que asignaste")));
        foreach (var (t, cmd) in datos.TeclasDe(Ed).ToList())
            Pagina.Children.Add(Fila(t, cmd, Boton(Tr("Quitar"), () => { datos.TeclasDe(Ed).Remove(t); Guardar(); Dibujar(); if (Juego.Abierto) _ = AlJuegoVa("unbind " + t); else Escribir(Tr($"{t} se quitó del panel. Si ya la usaste en el juego, libérala allí con: unbind {t}"), "Suave"); })));
    }

    // ---------- buscador ----------

    string Explicar(Entrada e)
    {
        if (e.Comando) return e.Detalle;
        var n = (e.Servidor ? Ed.Opciones : Ed.DeJuego).FirstOrDefault(o => o.Cvar.Equals(e.Nombre, StringComparison.OrdinalIgnoreCase))?.Nombre;
        return string.Join("  ·  ", new[] { n, e.Fija ? Tr("Solo lectura") : null, e.Trampa ? Tr("Necesita trucos") : null, !e.Comando && e.Detalle.Contains('G') ? Tr("Solo con el motor moderno (rend2)") : null, e.Reinicia ? Tr("Se aplica al reiniciar") : null }.Where(x => x != null));
    }

    async Task LeerValores()
    {
        var patron = Ed.PatronVariables;
        List<string> lineas;
        if (buscarServidor)
        {
            if (servidor.Estado != Estado.Encendido) { Escribir(Tr("Inicia el servidor para leer sus valores actuales."), "Rojo"); return; }
            var x = yo; if (x.Captura != null) return;
            x.Filtro = l => Regex.IsMatch(l, patron);
            x.Captura = []; x.Servidor.Enviar("cvarlist");
            await Task.Delay(1200);
            lineas = x.Captura; x.Captura = null; if (x != yo) return;
        }
        else
        {
            if (!Juego.Abierto || await Juego.Enviar(Ed.Carpeta(datos), ["cvarlist"], 1500) is not { } r) { Escribir(Tr("Para leer los valores en vivo debes estar dentro de la partida. Muestro los guardados."), "Suave"); return; }
            lineas = r;
        }
        var d = buscarServidor ? valoresSrv : valoresJuego;
        foreach (var l in lineas) if (Regex.Match(l, patron) is { Success: true } m) d[m.Groups[2].Value] = m.Groups[3].Value;
    }

    void PaginaAvanzado()
    {
        int nc = Ed.Entradas.Count(e => e.Servidor == buscarServidor && e.Comando), nv = Ed.Entradas.Count(e => e.Servidor == buscarServidor && !e.Comando);
        Pagina.Children.Add(Titulo(Tr("Todos los comandos")));
        Pagina.Children.Add(Nota(Tr($"La lista completa que da el propio motor: {nc} comandos y {nv} variables {(buscarServidor ? Tr("del servidor") : Tr("de tu juego"))}. Elige uno para usarlo.")));
        var destino = Segmentos([("s", Tr("Servidor")), ("j", Tr("Mi juego"))], buscarServidor ? "s" : "j", x => { buscarServidor = x == "s"; Dibujar(); });
        var tipo = Segmentos([("", Tr("Todo")), ("c", Tr("Comandos")), ("v", Tr("Variables"))], buscarTipo, x => { buscarTipo = x; Dibujar(); });
        destino.HorizontalAlignment = tipo.HorizontalAlignment = HorizontalAlignment.Left;
        var texto = new TextBox { Text = buscarTexto, Width = 230 };
        AutomationProperties.SetName(texto, Tr("Buscar comando"));
        Pagina.Children.Add(new WrapPanel { Children = { destino, new Border { Width = 14 }, tipo } });
        Pagina.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 8), Children = {
            new TextBlock { Text = Tr("Buscar"), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) }, texto, new Border { Width = 8 },
            Boton(Tr("Leer valores actuales"), async () => { await LeerValores(); if (pagina == "Avanzado") Dibujar(); }) } });

        var ajeno = buscarServidor ? [] : Juego.Variables();
        string Valor(Entrada e) => e.Comando ? "" : buscarServidor
            ? valoresSrv.GetValueOrDefault(e.Nombre) ?? perfil.Extras.GetValueOrDefault(e.Nombre) ?? e.Uso
            : valoresJuego.GetValueOrDefault(e.Nombre) ?? datos.AjustesDe(Ed).GetValueOrDefault(e.Nombre) ?? ajeno.GetValueOrDefault(e.Nombre) ?? e.Uso;
        var todas = Ed.Entradas.Where(e => e.Servidor == buscarServidor && (buscarTipo == "" || buscarTipo == "c" == e.Comando))
            .Select(e => new FilaComando { E = e, Valor = Valor(e), Detalle = Explicar(e) }).ToList();

        DataGridTextColumn Col(string t, string b, DataGridLength w) => new() { Header = t, Binding = new Binding(b), Width = w };
        var tabla = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column, Height = 270, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            Columns = { Col(Tr("Nombre"), "Nombre", 200), Col(Tr("Tipo"), "Tipo", 85), Col(Tr("Valor"), "Valor", 130), Col(Tr("Qué hace"), "Detalle", new(1, DataGridLengthUnitType.Star)) } };
        AutomationProperties.SetName(tabla, Tr("Lista de comandos"));
        var ficha = new StackPanel();
        void Ver()
        {
            var q = buscarTexto.Trim();
            tabla.ItemsSource = todas.Where(f => f.Nombre.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Detalle.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        }
        texto.TextChanged += (_, _) => { buscarTexto = texto.Text; Ver(); };
        tabla.SelectionChanged += (_, _) => { ficha.Children.Clear(); if (tabla.SelectedItem is FilaComando f) Ficha(ficha, f); };
        Pagina.Children.Add(tabla); Pagina.Children.Add(ficha); Ver();

        if (!buscarServidor || perfil.Extras.Count == 0) return;
        Pagina.Children.Add(Sub(Tr("Variables añadidas a este perfil")));
        foreach (var (k, v) in perfil.Extras.ToList())
            Pagina.Children.Add(Fila(k, v, Boton(Tr("Quitar"), () => { perfil.Extras.Remove(k); Guardar(); Dibujar(); })));
    }

    void Ficha(StackPanel p, FilaComando f)
    {
        var e = f.E;
        if (e.Fija) { p.Children.Add(Fila(e.Nombre, Tr("Solo lectura: el motor no deja cambiarla."), new TextBlock { Text = f.Valor })); return; }
        var caja = new TextBox { Width = 230, Text = e.Comando ? "" : f.Valor, MaxLength = 200 };
        void Usar()
        {
            var t = caja.Text.Trim();
            if (e.Comando)
            {
                if (delicados.Contains(e.Nombre) && !Confirma(e.Nombre)) return;
                var orden = (e.Nombre + " " + t).Trim();
                if (e.Servidor) Ordenar(orden); else _ = AlJuegoVa(orden);
                return;
            }
            f.Valor = t;
            if (!e.Servidor) { CambiarJuego(e.Nombre, t); if (!Juego.Abierto) Escribir(Tr($"{e.Nombre} se aplicará al entrar a jugar."), "Suave"); return; }
            valoresSrv[e.Nombre] = t;
            if (Ed.Opciones.FirstOrDefault(o => o.Cvar.Equals(e.Nombre, StringComparison.OrdinalIgnoreCase)) is { } o) { Cambiar(o, t); return; }
            perfil.Extras[e.Nombre] = t; Guardar();
            if (servidor.Estado == Estado.Encendido) Ordenar($"set {e.Nombre} \"{t}\""); else Escribir(Tr($"{e.Nombre} se aplicará al iniciar el servidor."), "Suave");
            if (e.Reinicia) { Pendiente(Aplica.ReiniciarMapa); PintarEstado(); }
        }
        caja.KeyDown += (_, k) => { if (k.Key == Key.Enter) Usar(); };
        var fila = new StackPanel { Orientation = Orientation.Horizontal, Children = { caja, new Border { Width = 8 }, Boton(e.Comando ? Tr("Ejecutar") : Tr("Aplicar"), Usar, true) } };
        p.Children.Add(Fila(e.Nombre, f.Detalle + (e.Comando && e.Uso != "" ? Tr($"\nSe completa con: {e.Uso}") : ""), fila));
        AutomationProperties.SetName(caja, Tr("Valor"));
        if (e.Servidor || !e.Comando || e.Nombre[0] == '-') return;
        p.Children.Add(Fila(Tr("Asignar a una tecla"), Tr("Usa también lo que escribas arriba. Si la tecla ya hace algo, se reemplaza."), BotonTecla(Tr("Elegir tecla"), q =>
        {
            var orden = (e.Nombre + " " + caja.Text.Trim()).Trim().Replace("\"", "");
            var antes = datos.TeclasDe(Ed).GetValueOrDefault(q) ?? perfil.Teclas.FirstOrDefault(t => t.Value == q).Key ?? Juego.Teclas().GetValueOrDefault(q);
            if (antes != null && antes != orden && !Sino(Tr($"{q} ya hace \"{antes}\". ¿Reemplazar?"))) return;
            datos.TeclasDe(Ed)[q] = orden; Guardar();
            if (Juego.Abierto) _ = AlJuegoVa($"bind {q} \"{orden}\""); else Escribir(Tr($"{q} hará \"{orden}\" al entrar a jugar."), "Suave");
        })));
    }
}
