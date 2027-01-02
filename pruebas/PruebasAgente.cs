// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO.Pipes;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>El agente sin juegos: tareas con un reloj inventado, avisos a una red de mentira y el canal con quien lo use mal.</summary>
static class PruebasAgente
{
    sealed class RedFalsa(Func<HttpRequestMessage, string, HttpStatusCode> que) : HttpMessageHandler
    {
        public readonly List<(string Url, string Cuerpo)> Vistas = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage p, CancellationToken tk) { var c = await p.Content!.ReadAsStringAsync(tk); lock (Vistas) Vistas.Add((p.RequestUri!.ToString(), c)); return new(que(p, c)); }
    }
    const string Discord = "https://discord.com/api/webhooks/123456789012345678/abcdefghijklmnopqrstuvwxyz_ABCDEF-0123456789";

    public static async Task Logica(Action<string, bool, string?> ok)
    {
        // ---------- cuándo toca una tarea ----------
        var lunes = new DateTime(2026, 12, 28, 12, 0, 0); var t = new Tarea { Perfil = "x", Hora = "05:00" };
        ok("tarea: la próxima es mañana si hoy ya pasó", t.Proxima(lunes) == lunes.Date.AddDays(1).AddHours(5), t.Proxima(lunes)?.ToString());
        t.Dias = Tarea.Bit(DayOfWeek.Monday); ok("tarea: solo los lunes, dentro de una semana", t.Proxima(lunes) == lunes.Date.AddDays(7).AddHours(5) && t.Proxima(lunes.AddHours(-10)) == lunes.Date.AddHours(5), t.Proxima(lunes)?.ToString());
        ok("tarea: arregla y rechaza lo escrito a mano", new Tarea { Perfil = "x", Hora = "5:00" } is var u && u.Normalizar() && u.Hora == "05:00" && !new Tarea { Perfil = "x", Hora = "25:00" }.Normalizar() && !new Tarea { Perfil = "", Hora = "05:00" }.Normalizar() && !new Tarea { Perfil = "x", Que = "formatear" }.Normalizar()
            && !new Tarea { Perfil = "x", Dias = 0 }.Normalizar() && !new Tarea { Perfil = "x", Hora = "inicio" }.Normalizar() && new Tarea { Perfil = "x", Que = "encender", Hora = "inicio", Dias = 0 }.Normalizar() && new Tarea { Que = "copia" }.Normalizar(), null);

        // ---------- direcciones de aviso ----------
        ok("avisos: solo webhooks de Discord de verdad", Avisador.ValeDiscord(Discord) && new[] { "http" + Discord[5..], "https://discord.com.malo.net/api/webhooks/123456/" + new string('a', 30), "https://malo.net/?https://discord.com/api/webhooks/1/a", Discord + "?x=1", Discord + "/../..", "https://x@discord.com/api/webhooks/123456/" + new string('a', 30) }.All(x => !Avisador.ValeDiscord(x)), null);
        ok("avisos: ntfy sin cifrar solo dentro de la red", Avisador.ValeNtfy("https://ntfy.sh") && Avisador.ValeNtfy("http://192.168.1.5:8080") && Avisador.ValeNtfy("http://127.0.0.1:9") && new[] { "http://ntfy.sh", "http://8.8.8.8", "ftp://127.0.0.1", "https://a:b@ntfy.sh", "file:///c:/x", "no" }.All(x => !Avisador.ValeNtfy(x)) && !Avisador.ValeTema("a/b") && !Avisador.ValeTema("corto"), null);

        var antes = Datos.Carpeta; var antesB = Servidor.CarpetaBiblioteca; var dir = Path.Combine(Path.GetTempPath(), "PanelAgente"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); Datos.Carpeta = dir;
        try
        {
            // ---------- mandar avisos ----------
            int veces = 0; var red = new RedFalsa((p, _) => p.RequestUri!.Host == "discord.com" ? (++veces < 3 ? HttpStatusCode.BadGateway : HttpStatusCode.NoContent) : HttpStatusCode.OK); string? mal = null; var globos = new List<string>();
            var d = Datos.Cargar(); d.Avisos[Avisador.Discord] = Discord; d.Avisos[Avisador.Tema] = "panel-secreto123"; d.Guardar();
            ok("avisos: las direcciones se guardan cifradas", File.ReadAllText(Path.Combine(dir, "perfiles.json")) is var j && !j.Contains("webhooks") && !j.Contains("secreto123") && j.Contains("discord_pass") && Datos.Cargar().Avisos[Avisador.Discord] == Discord, null);
            using (var a = new Avisador(red, [TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(5)], 3))
            {
                a.Globo += globos.Add; a.Fallo += x => mal = x; a.Avisar(d, Avisador.Caida, "@everyone se cayó"); a.Avisar(d, Avisador.Gente, "no interesa"); await Hasta(() => red.Vistas.Count >= 4);
                ok("avisos: insiste si falla y llega a los dos", veces == 3 && red.Vistas.Count == 4 && red.Vistas[^1].Url.StartsWith("https://ntfy.sh") && mal == null, $"{veces} {red.Vistas.Count} {mal}");
                ok("avisos: sin menciones, y lo desactivado no sale", JsonDocument.Parse(red.Vistas[0].Cuerpo).RootElement is var r && r.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength() == 0 && r.GetProperty("content").GetString() == "@everyone se cayó" && globos is ["@everyone se cayó"], string.Join("|", globos));
                for (int i = 0; i < 20; i++) a.Avisar(d, Avisador.Caida, "otra " + i); ok("avisos: un servidor que no para de caerse no llena el teléfono", globos.Count == 4 && globos[^1].Contains("demasiados"), string.Join("|", globos));
            }
            var roto = new RedFalsa((_, _) => HttpStatusCode.NotFound); mal = null;
            using (var a = new Avisador(roto, [TimeSpan.FromMilliseconds(1)])) { a.Fallo += x => mal ??= x; a.Avisar(d, Avisador.Caida, "x"); await Hasta(() => mal != null); ok("avisos: si no llega lo cuenta, sin enseñar la dirección", mal is { } m && m.StartsWith("Discord") && !m.Contains("http"), mal); var p = await a.Probar(d, "prueba"); ok("avisos: la prueba dice cómo fue en cada sitio", p.Count == 3 && p[0].Fallo == "" && p[1].Fallo != "" && p[2].Fallo != "", string.Join("|", p)); }

            Tarea Rep(string h, int dias, string que = Tarea.Reiniciar) => new() { Perfil = "x", Hora = h, Dias = dias, Que = que }; ok("tarea: reconoce una repetida, pero no la de otro día u otra acción", Rep("05:00", 127).Repite(Rep("05:00", 1)) && !Rep("05:00", 1).Repite(Rep("05:00", 2)) && !Rep("05:00", 1).Repite(Rep("05:01", 1)) && !Rep("05:00", 1).Repite(Rep("05:00", 1, Tarea.Apagar)), null);

            // ---------- programador, con reloj inventado ----------
            d.Avisos.Clear(); d.Avisos[Avisador.Windows] = "0"; var copia = new Tarea { Que = Tarea.Copia, Hora = "05:00", Desde = lunes }; d.Tareas = [copia]; d.Guardar(); var hora = lunes; int Copias() => Respaldos.Lista().Count(c => c.Motivo == Respaldos.Programada);
            using (var g = new Gestor(new Avisador(red), () => hora))
            {
                await g.Pulso(); ok("programador: al crearla no se hace la de hoy, que ya pasó", Copias() == 0, null);
                hora = lunes.Date.AddDays(1).AddHours(4).AddMinutes(59); await g.Pulso(); var n0 = Copias(); hora = hora.AddMinutes(1).AddSeconds(3); await g.Pulso(); await g.Pulso(); hora = hora.AddMinutes(20); await g.Pulso(); ok("programador: a su hora, una sola vez", n0 == 0 && Copias() == 1, Copias().ToString());
            }
            using (var g = new Gestor(new Avisador(red), () => hora))
            {
                await g.Pulso(); ok("programador: no la repite si el agente se reinicia", Copias() == 1, null);
                hora = lunes.Date.AddDays(2).AddHours(5).AddMinutes(40); await g.Pulso(); ok("programador: el PC durmió un rato: la hace al despertar", Copias() == 2, Copias().ToString());
                hora = lunes.Date.AddDays(3).AddHours(9); await g.Pulso(); ok("programador: durmió de más: la deja para mañana", Copias() == 2, null);
                hora = lunes.Date.AddDays(4).AddHours(5); d = Datos.Cargar(); d.Tareas[0].Activa = false; d.Guardar(); await g.Pulso(); ok("programador: en pausa no hace nada", Copias() == 2, null);
                d.Tareas[0].Activa = true; d.Tareas[0].Hora = "23:55"; d.Tareas[0].Desde = hora; d.Guardar(); hora = hora.Date.AddDays(1).AddMinutes(10); await g.Pulso(); ok("programador: cruza la medianoche", Copias() == 3, Copias().ToString());
                // Con gente dentro.
                var quien = d.Perfiles[0].Id; int gente = 2; var dicho = new List<string>(); g.Simulada = _ => gente; g.Linea += r => { if (r.Color == "Acento") dicho.Add(r.Texto); };
                async Task Ve(DateTime h) { hora = h; await g.Pulso(); await g.Pulso(); }
                var rei = new Tarea { Perfil = quien, Hora = "05:00", Desde = hora }; d.Tareas = [rei]; d.Guardar(); var dia = hora.Date.AddDays(1).AddHours(5); DateTime? Hecha() => g.Tareas(d)[0].Ultima;
                await Ve(dia.AddMinutes(-7)); var n1 = dicho.Count; await Ve(dia.AddMinutes(-5)); await Ve(dia.AddMinutes(-3)); await Ve(dia.AddMinutes(-1)); await Ve(dia.AddSeconds(-20));
                ok("programador: avisa en el chat a los 5 minutos y al minuto", n1 == 0 && dicho is ["El servidor se reinicia en 5 minutos.", "El servidor se reinicia en 1 minuto."] && Hecha() == null, string.Join("|", dicho)); await Ve(dia); ok("programador: y lo hace a su hora", Hecha() == dia, Hecha()?.ToString());
                dia = dia.AddDays(1); dicho.Clear(); gente = 0; await Ve(dia.AddMinutes(-1)); gente = 1; await Ve(dia.AddSeconds(5)); var aun = Hecha() != hora; await Ve(dia.AddSeconds(70)); ok("programador: si alguien entra a última hora, le da un minuto", aun && dicho.Count == 1 && Hecha() == hora, string.Join("|", dicho));
                rei.SiHayGente = Tarea.Esperar; d.Guardar(); dia = dia.AddDays(1); dicho.Clear(); await Ve(dia); await Ve(dia.AddHours(2)); aun = Hecha() != hora; gente = 0; await Ve(dia.AddHours(2).AddMinutes(1)); ok("programador: espera a que salgan, sin molestar", aun && dicho.Count == 0 && Hecha() == hora, Hecha()?.ToString());
                gente = 1; dia = dia.AddDays(1); await Ve(dia); await Ve(dia.AddHours(3).AddMinutes(1)); ok("programador: pero no para siempre", g.Historial.Leer(1) is [{ Bien: false, Que: "reiniciar" }], null);
                rei.SiHayGente = Tarea.Saltar; d.Guardar(); dia = dia.AddDays(1); await Ve(dia); gente = 0; await Ve(dia.AddMinutes(2)); ok("programador: o se lo salta", Hecha() == dia && g.Historial.Leer(1)[0].Detalle.Contains("se saltó"), null); g.Simulada = null; hora = hora.AddDays(1);
                ok("bots: no cuentan como personas", Juegos.Mp.EsBot(new("[BOT]Grog", 0, 0)) && !Juegos.Mp.EsBot(new("Ana", 0, 0)) && !Juegos.Coop.EsBot(new("[BOT]x", 0, 0)), null);
                d.Tareas = [new() { Perfil = new string('a', 32), Hora = "06:00", Desde = hora }]; d.Guardar(); hora = hora.Date.AddHours(6); await g.Pulso(); ok("programador: una tarea de un servidor borrado no molesta", g.Activos.Length == 0, null);
            }

            // ---------- varios a la vez, sin ventana ----------
            using (var g = new Gestor(new Avisador(red)))
            {
                var fallos = new List<string>(); int perdidos = 0; var tres = Datos.Cargar().Perfiles.DistinctBy(p => p.Edicion).ToArray();
                for (int v = 0; v < 12; v++)
                {
                    var quiere = tres.Select(p => (p.Id, Mapa: p.Ed.Mapas[v % 4].Id)).ToArray(); await Task.WhenAll(quiere.Select(q => Task.Run(async () => { try { await g.CambiarMapa(q.Id, q.Mapa, false, "ventana"); } catch (InvalidOperationException e) { lock (fallos) fallos.Add(e.Message); } })));
                    var hay = Datos.Cargar(); perdidos += quiere.Count(q => hay.Perfiles.First(p => p.Id == q.Id).Mapa != q.Mapa);
                }
                ok("agente: tres servidores guardan a la vez sin chocar ni pisarse", fallos.Count == 0 && perdidos == 0, $"{perdidos} perdidos; {fallos.FirstOrDefault()}"); d = Datos.Cargar();
            }

            // ---------- dos guardados seguidos ----------
            using (var g = new Gestor(new Avisador(red)))
            {
                int viejos = 0; var ruta = Path.Combine(dir, "perfiles.json"); for (int i = 0; i < 100; i++) { d.AlCerrar = i % 2 == 0 ? "seguir" : "apagar"; d.Guardar(); if (g.Vista().AlCerrar != d.AlCerrar) viejos++; }
                var hace = File.GetLastWriteTimeUtc(ruta); d.AlCerrar = "seguir"; d.Guardar(); File.SetLastWriteTimeUtc(ruta, hace); if (g.Vista().AlCerrar != "seguir") viejos++;      // el reloj de Windows no siempre distingue dos guardados
                ok("agente: ve el último guardado aunque vayan seguidos", viejos == 0, viejos.ToString());
            }

            // ---------- registro ----------
            var h = new Historial(dir); h.Anotar("ventana", "orden", "Mío", true, "rcon"); ok("registro: lo último, primero", h.Leer(50) is [{ Que: "orden", Servidor: "Mío" }, ..] y0 && y0.Any(x => x.Que == "copia"), null);
            File.AppendAllText(Path.Combine(dir, "historial.jsonl"), "{roto\n" + new string('x', 1_100_000) + "\n"); h.Anotar("ventana", "encender", "B", true); ok("registro: no crece sin fin y aguanta líneas rotas", new FileInfo(Path.Combine(dir, "historial.jsonl")).Length < 1000 && h.Leer(3) is [{ Que: "encender" }, { Que: "orden" }, ..], null);

            // ---------- el canal ----------
            using (var a = new Agente(new Gestor(new Avisador(red))) { SeCierraSolo = false })
            using (var otro = new Agente(new Gestor(new Avisador(red))))
            {
                ok("agente: uno por carpeta de datos", a.Empezar() && !otro.Empezar(), null);
                using var c = new ClienteAgente(() => false); ok("agente: la ventana se conecta y se reconocen", await c.Intentar() && c.Quien is { Api: 1 } q && q.Version == Rutas.Version && a.Ventanas == 1, null);
                async Task<string> Falla(Func<Task> f) { try { await f(); return ""; } catch (InvalidOperationException e) { return e.Message; } }
                ok("agente: rechaza lo que no conoce", (await Falla(() => c.Pedir("formatear"))).Contains("formatear") && (await Falla(() => c.Pedir("encender", new { perfil = "../../x" }))).Contains("no existe") && (await Falla(() => c.Pedir("encender", new { perfil = new string('b', 32) }))).Contains("no existe"), null);
                ok("agente: no manda órdenes a un servidor apagado ni con saltos de línea", (await Falla(() => c.Pedir("orden", new { perfil = d.Perfiles[0].Id, orden = "status" }))).Contains("apagado"), null);
                // Otro programa del mismo usuario que lo use mal: no lo tumba ni estorba a la ventana.
                async Task<string?> Bruto(byte[] b) { using var p = new NamedPipeClientStream(".", Protocolo.Canal(dir), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); await p.ConnectAsync(2000); try { await p.WriteAsync(b); using var tk = new CancellationTokenSource(1500); return await new Lector(p).Linea(tk.Token); } catch (Exception e) when (e is IOException or OperationCanceledException) { return null; } }
                var basura = await Bruto(Encoding.UTF8.GetBytes("esto no es nada\n")); var vacio = await Bruto("{\"id\":5}\n"u8.ToArray()); await Bruto(new byte[Protocolo.TopeLinea + 50_000]); var mudo = new NamedPipeClientStream(".", Protocolo.Canal(dir), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); await mudo.ConnectAsync(2000);
                ok("agente: aguanta basura, líneas sin fin y quien no lee", basura?.Contains("No se entiende") == true && vacio?.Contains("No se entiende") == true && c.Conectado && await c.Pedir("historial") is { } y && y.GetArrayLength() > 0, $"{basura}|{vacio}"); mudo.Dispose();
                ok("agente: el canal solo deja entrar a este usuario", Abierto(dir), null);
                var varias = await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => c.Pedir("estado"))); ok("agente: 200 peticiones a la vez, cada una con su respuesta", varias.Length == 200 && varias.All(v => v is { ValueKind: JsonValueKind.Array }), null);
                bool perdido = false; c.Conexion += si => perdido |= !si; var s = c.De(d.Perfiles[0].Id); a.Dispose(); await Hasta(() => perdido); ok("agente: si desaparece, la ventana se entera", perdido && !c.Conectado && s.Estado == Estado.Apagado, null);
            }
            ok("permisos: cada papel, lo suyo", Agente.Puede(Papel.Observador, "estado") && !Agente.Puede(Papel.Observador, "reiniciar") && Agente.Puede(Papel.Operador, "reiniciar") && !Agente.Puede(Papel.Operador, "orden") && !Agente.Puede(Papel.Operador, "salir") && Agente.Puede(Papel.Administrador, "orden") && !Agente.Puede(Papel.Administrador, "loquesea"), null);

            // ---------- se acaba cuando sobra, y el plan B ----------
            d.Tareas = []; d.Guardar();
            using (var a = new Agente(new Gestor(new Avisador(red))) { Gracia = TimeSpan.Zero, Cada = 1 }) { a.Empezar(); ok("agente: sin ventana, servidores ni tareas, se cierra solo", await Task.WhenAny(a.Acabado, Task.Delay(13000)) == a.Acabado, null); }
            using (var c = new ClienteAgente(() => false)) { await c.Asegurar(); ok("agente: si no se puede abrir aparte, va dentro de la ventana", c.Conectado && c.Dentro, null); }
        }
        finally { Datos.Carpeta = antes; Servidor.CarpetaBiblioteca = antesB; try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    /// <summary>Abierto como administrador, Windows pone de dueño al grupo de administradores. Así corre en GitHub.</summary>
    static bool Administrador => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    /// <summary>Los permisos del canal: nadie más que el usuario actual.</summary>
    static bool Abierto(string dir)
    {
        using var p = new NamedPipeClientStream(".", Protocolo.Canal(dir), PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize | PipeAccessRights.ReadAttributes | PipeAccessRights.WriteAttributes, PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Anonymous, HandleInheritability.None);
        p.Connect(2000); var yo = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        return p.GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<PipeAccessRule>().All(r => r.IdentityReference.Equals(yo) || Administrador && r.IdentityReference.Equals(System.Security.Principal.WindowsIdentity.GetCurrent().Owner));
    }
    public static async Task Hasta(Func<bool> f, int ms = 5000) { for (int i = 0; i < ms / 20 && !f(); i++) await Task.Delay(20); }
}
