// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace PanelCoop;

/// <summary>Lo que ve el móvil: el estado de los servidores, el mapa en vivo, el registro y los textos de la página.</summary>
public sealed partial class Web
{
    object[] Servidores()
    {
        var d = gestor.Vista(); return [.. d.Perfiles.Select(p =>
        {
            var s = gestor.De(p.Id).Servidor; var (ed, on) = (p.Ed, s.Estado == Estado.Encendido); var mapa = s.Estado == Estado.Apagado || s.Mapa == "" ? p.Mapa : s.Mapa;
            return (object)new
            {
                id = p.Id, nombre = p.Nombre, juego = ed.Etiqueta, estado = s.Estado.ToString().ToLowerInvariant(), ocupado = gestor.De(p.Id).Ocupado, mapa, nombreMapa = gestor.NombreDeMapa(ed, mapa), cupo = p.Valor(ed.Cupo),
                jugadores = s.Jugadores.Select(j => new { nombre = j.Nombre, puntos = j.Puntos, ping = j.Ping, bot = ed.EsBot(j) }), desde = on && s.Desde is { } t ? new DateTimeOffset(t).ToUnixTimeMilliseconds() : 0, cpu = Math.Round(s.Cpu), memoria = s.Memoria >> 20, puerto = on ? s.Puerto.ToString() : p.Valor("net_port"),
                sinMapa = !on ? Tr("Enciende el servidor para ver a los jugadores.") : s.ConMapa ? "" : p.ConMapa ? ed.SinPosiciones : Tr("El mapa en vivo está apagado en este servidor. Actívalo en el panel del PC y reinícialo."),
                porPisos = ed.PorPisos, otros = ed.Otros, leyenda = ed.Leyenda.Select(l => new { color = l.Color, texto = l.Texto }),
            };
        })];
    }

    /// <summary>Una conexión que se queda abierta: el estado cuando cambia y, si se está mirando un mapa, las posiciones.</summary>
    async Task Eventos(HttpContext x, Dispositivo yo)
    {
        if (Abiertas(yo.Id) >= 6) { await Falla(x, 429, Tr("Hay demasiadas páginas abiertas en este teléfono.")); return; }
        using var fin = CancellationTokenSource.CreateLinkedTokenSource(x.RequestAborted, corte.Token); var clave = new object(); abiertas[clave] = (yo.Id, fin); var mira = x.Request.Query["mapa"].ToString(); var tk = fin.Token;
        if (gestor.Vista().Perfiles.All(p => p.Id != mira)) mira = "";
        try
        {
            lock (llave) { if (!Mia.Dispositivos.Contains(yo)) return; yo.Visto = DateTime.Now; Guardar(); } Cambio?.Invoke();
            var r = x.Response; r.ContentType = "text/event-stream; charset=utf-8"; async Task Di(string que, string dato) { await r.WriteAsync($"event: {que}\ndata: {dato}\n\n", tk); await r.Body.FlushAsync(tk); }
            if (mira != "") gestor.Mirar(mira, clave, true);
            string antes = ""; long ultimo = Stopwatch.GetTimestamp(); int hora = int.MinValue;
            for (int i = 0; ; i++)
            {
                if (i % 5 == 0 && JsonSerializer.Serialize(Servidores(), forma) is var t && t != antes) { await Di("estado", antes = t); ultimo = Stopwatch.GetTimestamp(); }
                if (mira != "" && gestor.De(mira).Servidor is { Estado: Estado.Encendido, ConMapa: true } s && EnVivo.LeerArchivo(s.ArchivoMapa) is { } e && e.Mapa == s.Mapa && e.Hora != hora)
                { hora = e.Hora; await Di("vivo", JsonSerializer.Serialize(new { mapa = e.Mapa, puntos = e.Puntos.Select(p => new object[] { p.Tipo.ToString(), p.Num, p.Equipo, p.Salud, p.Giro, p.X, p.Y, p.Z, p.Nombre, s.Ed.Clase(p), p.Clase < 0 }) }, forma)); ultimo = Stopwatch.GetTimestamp(); }
                // Si el teléfono se fue sin avisar, este renglón lo descubre.
                if (Stopwatch.GetElapsedTime(ultimo).TotalSeconds > 15) { await r.WriteAsync(":\n\n", tk); await r.Body.FlushAsync(tk); ultimo = Stopwatch.GetTimestamp(); }
                await Task.Delay(200, tk);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException) { }
        finally { abiertas.TryRemove(clave, out _); gestor.DejarDeMirar(clave); Cambio?.Invoke(); }
    }

    // ---------- el plano ----------

    readonly SemaphoreSlim dibuja = new(1); (string Clave, Plano? Plano) ultimoPlano; readonly Dictionary<string, (byte[] Png, string Zona)> dibujos = []; readonly Queue<string> orden = [];
    /// <summary>El mapa del servidor visto desde arriba. Con ?techo=N, solo lo que hay por debajo de esa altura.</summary>
    async Task DarPlano(HttpContext x, Perfil p)
    {
        int? techo = int.TryParse(x.Request.Query["techo"], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? Math.Clamp((int)Math.Round(n / 48.0) * 48, -65520, 65520) : null;
        var s = gestor.De(p.Id).Servidor; var mapa = s.Estado == Estado.Apagado || s.Mapa == "" ? p.Mapa : s.Mapa; var clave = $"{p.Edicion}/{mapa}"; var k = $"{clave}/{techo}"; (byte[] Png, string Zona) v;
        await dibuja.WaitAsync(x.RequestAborted);
        try
        {
            if (!dibujos.TryGetValue(k, out v))
            {
                v = await Task.Run(() =>
                {
                    if (ultimoPlano.Clave != clave) { var d = gestor.Vista(); var m = gestor.Mapas(p.Id).FirstOrDefault(a => a.Id == mapa) ?? new(mapa, mapa, ""); ultimoPlano = (clave, Plano.Buscar(mapa, p.Ed.CarpetasDeMapas(m, p.Ed.CarpetaDePlanos(d), p.Ed.Base(d)))); }
                    if (ultimoPlano.Plano is not { } q) return ([], "");
                    var z = q.Todo; var e = 1500 / Math.Max(z.Ancho, z.Alto); int w = Math.Max(8, (int)(z.Ancho * e)), h = Math.Max(8, (int)(z.Alto * e));
                    return (Png.Crear(q.Dibujar(z, w, h, techo), w, h), string.Create(CultureInfo.InvariantCulture, $"{z.X0:0},{z.Y0:0},{z.X1:0},{z.Y1:0}"));
                }, x.RequestAborted);
                dibujos[k] = v; orden.Enqueue(k); if (orden.Count > 24) dibujos.Remove(orden.Dequeue());
            }
        }
        finally { dibuja.Release(); }
        if (v.Png.Length == 0) { await Falla(x, 404, Tr($"No encuentro el plano de {gestor.NombreDeMapa(p.Ed, mapa)}.")); return; }
        x.Response.Headers["X-Zona"] = v.Zona; x.Response.Headers["X-Mapa"] = mapa; x.Response.ContentType = "image/png"; x.Response.ContentLength = v.Png.Length; await x.Response.Body.WriteAsync(v.Png, x.RequestAborted);
    }

    // ---------- registro y actividad ----------

    static readonly Regex ruido = new(@"^(\*{10}|Userinfo: |Hitch warning|Sending heartbeat|ClientUserinfoChanged|ClientConnect:|ClientBegin:|Rcon from 127|execing panel_|(set )?g_panelMap|Item: |Writing session|IP6?: |[A-Za-z]:\\.*\.pk3 )|^\s*$");
    object[] Registro(string id) => [.. gestor.De(id).Lineas.Where(r => !ruido.IsMatch(r.Texto)).TakeLast(200).Select(r => new { texto = Tapar(r.Texto), panel = r.Color != null, mal = r.Color == "Rojo" })];

    /// <summary>A la red no sale ninguna contraseña de los perfiles ni el nombre del usuario de Windows que va en las rutas.</summary>
    public string Tapar(string t)
    {
        foreach (var c in gestor.Vista().Perfiles.SelectMany(p => p.Valores.Concat(p.Extras)).Where(v => Secretos.EsClave(v.Key) && v.Value != "").Select(v => v.Value).Distinct().OrderByDescending(v => v.Length))
            t = c.Length > 3 ? t.Replace(c, "•••", StringComparison.Ordinal) : Regex.Replace(t, $@"(?<!\w){Regex.Escape(c)}(?!\w)", "•••");
        t = Regex.Replace(t, @"(rconpassword|g_password|sv_privatepassword|refereepassword)(\\| +(is: *)?""?)[^\\""\s]+", "$1$2•••", RegexOptions.IgnoreCase);
        return Regex.Replace(t, @"([A-Za-z]:[\\/]Users[\\/])[^\\/""]+", "$1•••", RegexOptions.IgnoreCase);
    }

    /// <summary>De lo que salió mal no se cuenta el porqué: el texto de un error puede llevar rutas del PC.</summary>
    object[] Actividad() => [.. gestor.Historial.Leer(30).Select(s => new { hora = new DateTimeOffset(s.Hora).ToUnixTimeMilliseconds(), quien = s.Quien, que = s.Que, servidor = s.Servidor, bien = s.Bien, detalle = s.Bien && s.Que is "mapa" or "orden" or "expulsar" ? s.Detalle : "" })];

    /// <summary>Los textos que escribe la página. Ella los pide por su texto en español, igual que el resto del panel.</summary>
    static Dictionary<string, string> Textos() => new[]
    {
        Luego("Servidores"), Luego("Actividad"), Luego("Sin conexión con el PC. Lo vuelvo a intentar..."), Luego("Reintentar"),
        Luego("Conectar este teléfono"), Luego("En el panel del PC abre \"Móvil\", crea un código y escríbelo aquí."), Luego("Código"), Luego("Nombre de este teléfono"), Luego("Conectar"), Luego("Mi teléfono"),
        Luego("Encendido"), Luego("Apagado"), Luego("Iniciando..."), Luego("Deteniendo..."), Luego("Encender"), Luego("Detener"), Luego("Reiniciar"), Luego("Cambiar de mapa"), Luego("Cancelar"), Luego("Cerrar"),
        Luego("¿Detener {0}?"), Luego("¿Reiniciar {0}? Los jugadores tendrán que volver a entrar."), Luego("Hay 1 jugador dentro."), Luego("Hay {0} jugadores dentro."), Luego("¿Expulsar a {0}? Podrá volver a entrar."), Luego("Expulsar"), Luego("¿Pasar a {0}?"), Luego("Cambiar"),
        Luego("{0} de {1} jugadores"), Luego("Jugadores"), Luego("Todavía no hay nadie."), Luego("Bot"), Luego("Ping {0}  ·  {1} puntos"), Luego("Procesador"), Luego("Memoria"), Luego("Puerto"),
        Luego("Mapa en vivo"), Luego("Por pisos"), Luego("Ver todo"), Luego("Nombres"), Luego("Registro"), Luego("El registro está vacío."), Luego("Buscar mapa"), Luego("Ningún mapa con ese nombre."), Luego("Esperando posiciones..."), Luego("Cargando el plano..."), Luego("Toca a un jugador para seguirlo."), Luego("Siguiendo a {0}"),
        Luego("Este teléfono solo puede mirar."), Luego("Listo."), Luego("Desconectar este teléfono"), Luego("¿Desconectar este teléfono? Para volver a entrar hará falta un código nuevo."), Luego("Desconectar"), Luego("Conectado a {0}  ·  Panel RTCW {1}"),
        Luego("Todavía no ha pasado nada."), Luego("Encendido"), Luego("Apagado"), Luego("Reiniciado"), Luego("Vuelto a abrir"), Luego("Mapa: {0}"), Luego("Orden: {0}"), Luego("Se cayó"), Luego("Copia de seguridad"), Luego("No llegó un aviso"), Luego("Expulsó a {0}"), Luego("Teléfono conectado"), Luego("falló"),
        Luego("desde el panel"), Luego("por una tarea"), Luego("desde el icono junto al reloj"), Luego("al apagarse el PC"), Luego("el panel solo"), Luego("desde {0}"),
    }.Distinct().ToDictionary(t => t, t => Tr(t));
}
