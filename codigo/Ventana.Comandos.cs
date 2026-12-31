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
    public string Tipo => E.Comando ? "Comando" : "Variable";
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
        "unbindall" => "Esto borra TODAS las teclas de tu juego. ¿Continuar?",
        "flushbans" => "Esto borra todos los baneos y excepciones. ¿Continuar?",
        "cvar_restart" => "Esto devuelve TODAS las variables a su valor normal. ¿Continuar?",
        "kickall" => "Esto expulsa a todos los jugadores. ¿Continuar?",
        _ => $"\"{cmd}\" puede cerrar o cortar la partida. ¿Continuar?",
    });

    void AlJuego_Checked(object s, RoutedEventArgs e) =>
        Escribir("Ahora la terminal habla con tu juego. Debes estar dentro de la partida, no en el menú" + (Ed.EsEt ? " ni eligiendo equipo." : "."), "Suave");

    async Task<bool> AlJuegoVa(string orden, bool mostrar = true)
    {
        orden = SinAcentos(orden.Trim().TrimStart('/', '\\'));
        if (orden == "") return false;
        var x = yo; void Escribir(string t, string color) => this.Escribir(t, color, x);
        if (Regex.IsMatch(orden, @"^(vstr cuchillos|(give|dar) (cuchillos?|knives))$", RegexOptions.IgnoreCase))
        {
            // Tener cuchillos no sirve si el servidor no deja lanzarlos.
            if (!Ed.PorRcon && !perfil.LanzaCuchillos && servidor.Estado == Estado.Encendido) { Cambiar(Ed.Opciones.First(o => o.Cvar == "g_throwKnives"), "-1"); Escribir("Activé \"Lanzar cuchillos\" en el servidor.", "Suave"); }
            Escribir(perfil.LanzaCuchillos ? (perfil.ConDaga ? "Para lanzarlos: saca el cuchillo y pulsa el botón derecho del ratón." : $"Para lanzarlos: saca el cuchillo y pulsa {datos.TeclaCuchillo}.") : Ed.PorRcon ? "Para poder lanzarlos, activa los bots y pon \"Cuchillos para lanzar\" en 5 o más (página Bots)." : "Para poder lanzarlos, activa \"Lanzar cuchillos\" en Reglas.", "Suave");
            orden = Catalogo.OrdenCuchillos;
        }
        if (orden == Catalogo.ArmasNormales && servidor.Estado == Estado.Encendido && !servidor.ConLogica) { Escribir("\"Armas normales\" no existe en este servidor. Reinícialo con los trucos permitidos; si sigue igual, este mapa o tu versión del coop trae otra lógica.", "Rojo"); return false; }
        if (mostrar) Escribir("juego> " + orden, "Acento");
        if (!Juego.Abierto) { Escribir("El juego está cerrado. Ábrelo con \"Entrar a jugar\".", "Rojo"); return false; }
        try
        {
            var r = await Juego.Enviar(Ed.Carpeta(datos), [orden]);
            if (r == null) { Escribir("El juego no recibió la orden. " + (Ed.EsEt ? "Elige equipo, cierra" : "Entra a la partida, cierra") + " el menú o la consola del juego y asegúrate de haberlo abierto con \"Entrar a jugar\".", "Rojo"); return false; }
            if (mostrar) foreach (var l in r.Take(400)) Escribir(l, "Texto");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Escribir(Rutas.Explicar(ex), "Rojo"); return false; }
    }

    void PrepararJuego()
    {
        if (Ed.Cliente(datos) is { } et)
        {
            EtLegacy.Completar(datos.CarpetaEtl == "" ? et.Carpeta : datos.CarpetaEtl, Path.Combine(datos.CarpetaEt, "etmain"));
            // El paquete de ET: Legacy ya está en este PC: con él en su sitio, tu propio juego no tiene que descargarlo.
            if (et.Casa != "" && servidor.Mod == "legacy") Contenido.Sumar(Path.Combine(Juego.Documentos, "legacy"), Directory.GetFiles(Path.Combine(datos.CarpetaEtl, "legacy"), "legacy_v*.pk3"));
        }
        var copia = Path.Combine(Rutas.Datos, Ed.EsEt ? (Ed.Cliente(datos)?.Casa == "" ? "respaldo_configuracion_etl.cfg" : "respaldo_configuracion_et.cfg") : Ed.PorRcon ? "respaldo_configuracion_mp.cfg" : "respaldo_configuracion_juego.cfg");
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
        const string espera = "Pulsa una tecla...";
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
        var hallados = filas.Select(l => Regex.Match(l, Ed.EsEt ? @"^\s*(\d+)\s+-?\d+\s+\S+\s+(.*?)\s+-?\d+\s+\S+\s+\d+\s+\d+(\s.*)?$" : @"^\s*(\d+)\s+-?\d+\s+\S+\s+(.*?)\s+(\S+)\s+\d+\s*$")).Where(m => m.Success && m.Groups[2].Value.Trim() == nombre.Trim()).ToList();
        if (hallados.Count == 1) return hallados[0].Groups[1].Value;
        Escribir(hallados.Count == 0 ? $"No encuentro a {nombre} en el servidor." : $"Hay varios jugadores llamados {nombre}: usa \"Estado\" y su número.", "Rojo");
        return null;
    }

    FrameworkElement Acciones(Jugador j, Button expulsar) => new StackPanel { Orientation = Orientation.Horizontal, Children = {
        Boton("Mensaje", async () =>
        {
            if (Preguntar($"Mensaje privado para {j.Nombre}", "") is { Length: > 0 } t && await NumeroDe(j.Nombre) is { } n) Ordenar($"tell {n} {t}");
        }),
        Boton("Datos", () => Ordenar($"dumpuser \"{j.Nombre}\"")),
        expulsar,
        Boton("Banear", async () =>
        {
            if (!Sino($"¿Banear la IP de {j.Nombre}? No podrá volver hasta que quites el baneo.")) return;
            if (await NumeroDe(j.Nombre) is { } n) Ordenar((Ed.EsEt ? "ban " : "banaddr ") + n);
        }) } };

    // ---------- Mi juego ----------

    void CambiarJuego(string cvar, string valor)
    {
        datos.AjustesDe(Ed)[cvar] = valor; valoresJuego[cvar] = valor; Guardar();
        if (Juego.Abierto) _ = AlJuegoVa($"seta {cvar} \"{Perfil.Limpiar(valor)}\"");
    }

    /// <summary>Con qué Enemy Territory se juega, si hay para elegir.</summary>
    Border FilaJuegoEt()
    {
        bool steam = File.Exists(Path.Combine(datos.CarpetaEt == "" ? "x" : datos.CarpetaEt, "et.exe")), legacy = EtLegacy.Es(datos.CarpetaEtl); var usa = Ed.Cliente(datos)?.Exe;
        return Fila("Con qué juego entras", "El de Steam conserva tu nombre y tus teclas. ET: Legacy es más moderno y guarda los suyos aparte." + (legacy ? "" : " Para usarlo, descárgalo en Ajustes."),
            !steam || !legacy ? new TextBlock { Text = usa == null ? "Sin encontrar" : usa == "et.exe" ? "Steam" : "ET: Legacy" }
            : Segmentos([("", "Steam"), ("legacy", "ET: Legacy")], usa == "et.exe" ? "" : "legacy", x =>
            {
                if (Juego.Abierto) Escribir("El cambio se aplica la próxima vez que entres a jugar.", "Suave");
                datos.EtJuego = x; Juego.Preparar(Ed, datos); Guardar(); Dispatcher.BeginInvoke(Dibujar);
            }));
    }

    void PaginaJuego()
    {
        Pagina.Children.Add(Titulo("Mi juego"));
        Pagina.Children.Add(Nota("Opciones de tu propio juego. Si estás en la partida se aplican al momento; si no, al pulsar \"Entrar a jugar\". Solo se cambia lo que toques aquí."));
        Pagina.Children.Add(Botonera(("Reiniciar gráficos", "vid_restart"), ("Reiniciar sonido", "snd_restart"), ("Captura", "screenshotJPEG"), ("Grabar demo", "record"), ("Parar demo", "stoprecord"), ("Reaparecer", "kill"), ("Reconectar", "reconnect"), ("Salir del servidor", "disconnect"), ("Minimizar", "minimize")));
        if (Ed.EsEt) { Pagina.Children.Add(Botonera(("Elegir equipo", "openlimbomenu"), ("Reaparecer sin médico", "forcetapout"), ("Ver estadísticas", "weaponstats"))); Pagina.Children.Add(FilaJuegoEt()); }
        var guardados = Juego.Variables();
        foreach (var g in Ed.DeJuego.GroupBy(o => o.Seccion))
        {
            Pagina.Children.Add(Sub(g.Key));
            if (g.Key == "Gráficos" && !Ed.EsEt)
            {
                // Medido en la misma escena: sin estos dos efectos la imagen sale un 50 % más clara.
                var clara = new CheckBox { Style = E("Llave"), IsChecked = (datos.AjustesDe(Ed).GetValueOrDefault("r_toneMap") ?? guardados.GetValueOrDefault("r_toneMap")) == "0", HorizontalAlignment = HorizontalAlignment.Right };
                AlCambiar(clara, () => { foreach (var c in new[] { "r_toneMap", "r_autoExposure" }) CambiarJuego(c, clara.IsChecked == true ? "0" : "1"); });
                Pagina.Children.Add(Fila("Imagen más clara", "Quita el efecto que oscurece el juego. Actúa con el motor gráfico moderno (rend2).", clara));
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
                var f = Fila(o.Nombre, string.Join(" ", new[] { o.Ayuda, o.Aplica == Aplica.ReiniciarMapa ? "En partida, pulsa después \"Reiniciar gráficos\"." : "" }.Where(x => x != "")), c);
                f.ToolTip = o.Cvar; Pagina.Children.Add(f);
            }
        }
        if (datos.TeclasDe(Ed).Count > 0) Pagina.Children.Add(Sub("Teclas que asignaste"));
        foreach (var (t, cmd) in datos.TeclasDe(Ed).ToList())
            Pagina.Children.Add(Fila(t, cmd, Boton("Quitar", () => { datos.TeclasDe(Ed).Remove(t); Guardar(); Dibujar(); if (Juego.Abierto) _ = AlJuegoVa("unbind " + t); else Escribir($"{t} se quitó del panel. Si ya la usaste en el juego, libérala allí con: unbind {t}", "Suave"); })));
    }

    // ---------- buscador ----------

    string Explicar(Entrada e)
    {
        if (e.Comando) return e.Detalle;
        var n = (e.Servidor ? Ed.Opciones : Ed.DeJuego).FirstOrDefault(o => o.Cvar.Equals(e.Nombre, StringComparison.OrdinalIgnoreCase))?.Nombre;
        return string.Join("  ·  ", new[] { n, e.Fija ? "Solo lectura" : null, e.Trampa ? "Necesita trucos" : null, !e.Comando && e.Detalle.Contains('G') ? "Solo con el motor moderno (rend2)" : null, e.Reinicia ? "Se aplica al reiniciar" : null }.Where(x => x != null));
    }

    async Task LeerValores()
    {
        // ET: Legacy añade el valor de fábrica al final de cada línea.
        var patron = Ed.EsEt ? "^([A-Za-z ?]{0,13}?) *(\\w+) +\"(.*?)\"(?: [-!] \".*\")?$" : "^([SsU RIALCM?]{6,12}) (\\w+) \"(.*)\"$";
        List<string> lineas;
        if (buscarServidor)
        {
            if (servidor.Estado != Estado.Encendido) { Escribir("Inicia el servidor para leer sus valores actuales.", "Rojo"); return; }
            var x = yo; if (x.Captura != null) return;
            x.Filtro = l => Regex.IsMatch(l, patron);
            x.Captura = []; x.Servidor.Enviar("cvarlist");
            await Task.Delay(1200);
            lineas = x.Captura; x.Captura = null; if (x != yo) return;
        }
        else
        {
            if (!Juego.Abierto || await Juego.Enviar(Ed.Carpeta(datos), ["cvarlist"], 1500) is not { } r) { Escribir("Para leer los valores en vivo debes estar dentro de la partida. Muestro los guardados.", "Suave"); return; }
            lineas = r;
        }
        var d = buscarServidor ? valoresSrv : valoresJuego;
        foreach (var l in lineas) if (Regex.Match(l, patron) is { Success: true } m) d[m.Groups[2].Value] = m.Groups[3].Value;
    }

    void PaginaAvanzado()
    {
        int nc = Ed.Entradas.Count(e => e.Servidor == buscarServidor && e.Comando), nv = Ed.Entradas.Count(e => e.Servidor == buscarServidor && !e.Comando);
        Pagina.Children.Add(Titulo("Todos los comandos"));
        Pagina.Children.Add(Nota($"La lista completa que da el propio motor: {nc} comandos y {nv} variables {(buscarServidor ? "del servidor" : "de tu juego")}. Elige uno para usarlo."));
        var destino = Segmentos([("s", "Servidor"), ("j", "Mi juego")], buscarServidor ? "s" : "j", x => { buscarServidor = x == "s"; Dibujar(); });
        var tipo = Segmentos([("", "Todo"), ("c", "Comandos"), ("v", "Variables")], buscarTipo, x => { buscarTipo = x; Dibujar(); });
        destino.HorizontalAlignment = tipo.HorizontalAlignment = HorizontalAlignment.Left;
        var texto = new TextBox { Text = buscarTexto, Width = 230 };
        AutomationProperties.SetName(texto, "Buscar comando");
        Pagina.Children.Add(new WrapPanel { Children = { destino, new Border { Width = 14 }, tipo } });
        Pagina.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 8), Children = {
            new TextBlock { Text = "Buscar", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0) }, texto, new Border { Width = 8 },
            Boton("Leer valores actuales", async () => { await LeerValores(); if (pagina == "Avanzado") Dibujar(); }) } });

        var ajeno = buscarServidor ? [] : Juego.Variables();
        string Valor(Entrada e) => e.Comando ? "" : buscarServidor
            ? valoresSrv.GetValueOrDefault(e.Nombre) ?? perfil.Extras.GetValueOrDefault(e.Nombre) ?? e.Uso
            : valoresJuego.GetValueOrDefault(e.Nombre) ?? datos.AjustesDe(Ed).GetValueOrDefault(e.Nombre) ?? ajeno.GetValueOrDefault(e.Nombre) ?? e.Uso;
        var todas = Ed.Entradas.Where(e => e.Servidor == buscarServidor && (buscarTipo == "" || buscarTipo == "c" == e.Comando))
            .Select(e => new FilaComando { E = e, Valor = Valor(e), Detalle = Explicar(e) }).ToList();

        DataGridTextColumn Col(string t, string b, DataGridLength w) => new() { Header = t, Binding = new Binding(b), Width = w };
        var tabla = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, HeadersVisibility = DataGridHeadersVisibility.Column, Height = 270, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            Columns = { Col("Nombre", "Nombre", 200), Col("Tipo", "Tipo", 85), Col("Valor", "Valor", 130), Col("Qué hace", "Detalle", new(1, DataGridLengthUnitType.Star)) } };
        AutomationProperties.SetName(tabla, "Lista de comandos");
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
        Pagina.Children.Add(Sub("Variables añadidas a este perfil"));
        foreach (var (k, v) in perfil.Extras.ToList())
            Pagina.Children.Add(Fila(k, v, Boton("Quitar", () => { perfil.Extras.Remove(k); Guardar(); Dibujar(); })));
    }

    void Ficha(StackPanel p, FilaComando f)
    {
        var e = f.E;
        if (e.Fija) { p.Children.Add(Fila(e.Nombre, "Solo lectura: el motor no deja cambiarla.", new TextBlock { Text = f.Valor })); return; }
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
            if (!e.Servidor) { CambiarJuego(e.Nombre, t); if (!Juego.Abierto) Escribir($"{e.Nombre} se aplicará al entrar a jugar.", "Suave"); return; }
            valoresSrv[e.Nombre] = t;
            if (Ed.Opciones.FirstOrDefault(o => o.Cvar.Equals(e.Nombre, StringComparison.OrdinalIgnoreCase)) is { } o) { Cambiar(o, t); return; }
            perfil.Extras[e.Nombre] = t; Guardar();
            if (servidor.Estado == Estado.Encendido) Ordenar($"set {e.Nombre} \"{t}\""); else Escribir($"{e.Nombre} se aplicará al iniciar el servidor.", "Suave");
            if (e.Reinicia) { Pendiente(Aplica.ReiniciarMapa); PintarEstado(); }
        }
        caja.KeyDown += (_, k) => { if (k.Key == Key.Enter) Usar(); };
        var fila = new StackPanel { Orientation = Orientation.Horizontal, Children = { caja, new Border { Width = 8 }, Boton(e.Comando ? "Ejecutar" : "Aplicar", Usar, true) } };
        p.Children.Add(Fila(e.Nombre, f.Detalle + (e.Comando && e.Uso != "" ? $"\nSe completa con: {e.Uso}" : ""), fila));
        AutomationProperties.SetName(caja, "Valor");
        if (e.Servidor || !e.Comando || e.Nombre[0] == '-') return;
        p.Children.Add(Fila("Asignar a una tecla", "Usa también lo que escribas arriba. Si la tecla ya hace algo, se reemplaza.", BotonTecla("Elegir tecla", q =>
        {
            var orden = (e.Nombre + " " + caja.Text.Trim()).Trim().Replace("\"", "");
            var antes = datos.TeclasDe(Ed).GetValueOrDefault(q) ?? perfil.Teclas.FirstOrDefault(t => t.Value == q).Key ?? Juego.Teclas().GetValueOrDefault(q);
            if (antes != null && antes != orden && !Sino($"{q} ya hace \"{antes}\". ¿Reemplazar?")) return;
            datos.TeclasDe(Ed)[q] = orden; Guardar();
            if (Juego.Abierto) _ = AlJuegoVa($"bind {q} \"{orden}\""); else Escribir($"{q} hará \"{orden}\" al entrar a jugar.", "Suave");
        })));
    }
}
