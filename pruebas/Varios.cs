// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Varios servidores a la vez: que ninguno estorbe, oiga ni tumbe a otro.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PanelCoop;

static class Varios
{
    public static void Logica(Action<string, bool, string?> ok)
    {
        Perfil N(string n, string ed) { var p = new Perfil { Nombre = n, Edicion = ed }; p.Normalizar(); return p; }
        var todos = new List<Perfil> { N("a", "coop"), N("b", "coop"), N("c", "mp"), N("d", "et") };
        ok("varios: sin otros encendidos no cambia nada", Lugares.Separar(todos[0], todos, []).Count == 0 && todos[0].Espacio == 0 && todos[0].Valor("net_port") == "27960", null);
        var x = Lugares.Nuevo("Año nuevo %", Edicion.Coop, todos);
        ok("varios: un servidor nuevo trae puerto libre y trucos apagados", x.Valor("net_port") is not "27960" && !x.Trucos && x.Valor("sv_hostname") == "Ano nuevo" && x.Mapa == "escape1", x.Valor("net_port") + " " + x.Valor("sv_hostname"));
        var y = Lugares.Nuevo("et", Edicion.Et, [.. todos, x]);
        ok("varios: el de Enemy Territory, también para la descarga", y.Valor(Territorio.PuertoWeb) != "27960" && y.Valor("net_port") != x.Valor("net_port"), y.Valor(Territorio.PuertoWeb));
        ok("varios: el puerto da la vuelta al llegar al último", Lugares.PuertoLibre(65535, x, "net_port", todos, [], _ => true) == 1024, null);
        ok("varios: respeta los de otros perfiles y los ocupados", Lugares.PuertoLibre(27959, x, "net_port", todos, [27961], n => n != 27962) == 27963, null);
        x.Espacio = 3; var c = x.Copia("copia"); ok("varios: una copia no hereda la carpeta", c.Espacio == 0 && x.Espacio == 3, null);
        var r = JsonSerializer.Deserialize<Perfil>(JsonSerializer.Serialize(x))!; r.Normalizar(); ok("varios: la carpeta se recuerda", r.Espacio == 3, null);
        foreach (var malo in new[] { -4, 1, 5000 }) { r.Espacio = malo; r.Normalizar(); ok($"varios: una carpeta imposible ({malo}) se corrige", r.Espacio == 0, null); }
        var dir = Path.Combine(Path.GetTempPath(), "PanelVariosLogica"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var antes = Servidor.CarpetaBiblioteca; Servidor.CarpetaBiblioteca = dir;
        foreach (var s in new[] { "_daga", "_s2/_daga", "_s3/_daga" }) Directory.CreateDirectory(Path.Combine(dir, s));
        Lugares.Borrar(todos[0], "x"); Lugares.Borrar(new Perfil { Edicion = "coop", Espacio = 2 }, "x");
        ok("varios: borrar un perfil quita solo su carpeta", Directory.Exists(Path.Combine(dir, "_daga")) && !Directory.Exists(Path.Combine(dir, "_s2")) && Directory.Exists(Path.Combine(dir, "_s3")), null);
        Directory.Delete(dir, true); Servidor.CarpetaBiblioteca = antes;
    }

    sealed class Uno(string nombre, Perfil p, string carpeta, string rtcw)
    {
        public readonly string Nombre = nombre; public readonly Perfil P = p; public readonly Servidor S = new(); public readonly List<string> Lineas = []; public int Caidas;
        public void Oir() { S.Linea += l => { lock (Lineas) Lineas.Add(l); }; S.Caida += _ => Caidas++; }
        public Task Iniciar() => S.Iniciar(carpeta, rtcw, P, P.Ed.Mapas.First(m => m.Id == P.Mapa));
        public async Task<string> Pedir(string o, int ms = 500) { int n; lock (Lineas) n = Lineas.Count; S.Enviar(o); await Task.Delay(ms + (P.Ed.PorRcon ? 900 : 200)); lock (Lineas) return string.Join("\n", Lineas.Skip(n)); }
    }

    /// <summary>Los .cfg que genera el panel, que llevan contraseñas.</summary>
    static List<string> Cfgs(List<Uno> l) => [.. l.SelectMany(u => (u.P.Ed.PorRcon ? [Servidor.CarpetaPropia(u.P.Ed, "", u.P.Espacio)] : new[] { Path.Combine(Servidor.BibliotecaDe(u.P.Espacio), "_daga") }).SelectMany(c => new[] { u.P.Ed.CfgServidor, "panel_srv.cfg" }.Select(n => Path.Combine(c, u.P.Ed.Principal, n)))).Where(File.Exists).Distinct()];

    static async Task<string> Nombre(int puerto)
    {
        for (int i = 0; i < 4; i++)
            try
            {
                using var u = new UdpClient(); u.Connect(IPAddress.Loopback, puerto); await u.SendAsync(Encoding.Latin1.GetBytes("\xff\xff\xff\xffgetstatus"));
                using var t = new CancellationTokenSource(1500); return Regex.Match(Encoding.Latin1.GetString((await u.ReceiveAsync(t.Token)).Buffer), @"\\sv_hostname\\([^\\\n]*)").Groups[1].Value;
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException) { await Task.Delay(1100); }
        return "(no responde)";
    }

    public static async Task Motor(Action<string, bool, string?> ok)
    {
        Console.WriteLine($"\nVarios servidores a la vez ({Memoria.LibreGB():n1} GB libres)");
        if (Memoria.LibreGB() < 3.5) { ok("memoria suficiente", false, "cierra programas y repite"); return; }
        using var mp = new Entorno(Edicion.Mp, "PanelVariosMp"); using var co = new Entorno(Edicion.Coop, "PanelVariosCoop");
        var d = Datos.Cargar(); string et = Environment.GetEnvironmentVariable("PANELRTCW_ET") ?? d.CarpetaEt, etl = Environment.GetEnvironmentVariable("PANELRTCW_ETL") ?? d.CarpetaEtl;
        Perfil P(string ed, string mapa, params (string, string)[] v)
        {
            var p = new Perfil { Nombre = mapa, Edicion = ed, Mapa = mapa }; p.Normalizar(); p.Valores["net_port"] = "27990"; p.Valores["dedicated"] = "1";
            foreach (var (k, x) in v) p.Valores[k] = x; return p;
        }
        var l = new List<Uno>
        {
            new("coop 1", P("coop", "escape1"), co.Falso, co.Rtcw), new("coop 2", P("coop", "tram", (Catalogo.Trucos, "0"), (Daga.Opcion, "0"), (Daga.Torretas, "0"), (EnVivo.Opcion, "0")), co.Falso, co.Rtcw),
            new("multi 1", P("mp", "mp_beach", (Multijugador.Bots, "1"), (Multijugador.MaxBots, "4")), mp.Falso, mp.Rtcw), new("multi 2", P("mp", "mp_base"), mp.Falso, mp.Rtcw),
        };
        if (EtLegacy.Es(etl) && EtLegacy.EsJuego(et)) l.AddRange([new("et 1", P("et", "oasis", (Multijugador.Bots, "1"), (Multijugador.MaxBots, "4"), (Territorio.PuertoWeb, "27990")), etl, et), new("et 2", P("et", "radar", (Territorio.PuertoWeb, "27990")), etl, et)]);
        else ok("Enemy Territory está para probar", false, $"<{et}> <{etl}>");
        var todos = l.Select(u => u.P).ToList(); foreach (var u in l) u.Oir();
        var carpetas = new List<string>();
        try
        {
            // Todos piden el mismo puerto. Se encienden casi juntos, como quien pulsa "Iniciar" en cada tarjeta.
            var t = Stopwatch.StartNew(); var arranques = new List<Task>();
            foreach (var u in l) { Lugares.Separar(u.P, todos, [.. l.Where(o => o.S.Estado != Estado.Apagado).Select(o => o.S)]); arranques.Add(u.Iniciar()); }
            await Task.WhenAll(arranques);
            ok($"encienden los {l.Count} a la vez", l.All(u => u.S.Estado == Estado.Encendido), $"{t.Elapsed.TotalSeconds:n0} s; {Memoria.LibreGB():n1} GB libres");
            ok("cada uno en su puerto", l.Select(u => u.S.Puerto).Distinct().Count() == l.Count, string.Join(" ", l.Select(u => u.S.Puerto)));
            ok("cada uno en su carpeta", l.GroupBy(u => (u.P.Ed, u.S.Espacio)).All(g => g.Count() == 1), string.Join(" ", l.Select(u => u.S.Espacio)));
            ok("cada uno en su mapa", l.All(u => u.S.Mapa == u.P.Mapa), string.Join(" ", l.Select(u => u.S.Mapa)));
            ok("cada uno dice su memoria y desde cuándo", l.All(u => u.S.Memoria > 20 << 20 && u.S.Desde != null), string.Join(" ", l.Select(u => $"{u.Nombre} {u.S.Memoria >> 20} MB")));
            _ = l.Sum(u => u.S.Cpu); await Task.Delay(2000); var cpus = l.Select(u => u.S.Cpu).ToList(); ok("cada uno dice cuánto procesador usa", cpus.All(c => c is >= 0 and <= 100) && cpus.Any(c => c > 0), string.Join(" ", cpus.Select(c => $"{c:0.0} %")));
            ok("con el servidor encendido, su .cfg está", Cfgs(l).Count >= l.Count, null);
            ok("el panel los reconoce como suyos", Servidor.Propios.Count == l.Count, null);
            if (l.Count > 4) ok("dos descargas rápidas, cada una en su puerto", l[4].S.PuertoReparto > 0 && l[5].S.PuertoReparto > 0 && l[4].S.PuertoReparto != l[5].S.PuertoReparto, $"{l[4].S.PuertoReparto} {l[5].S.PuertoReparto}");
            ok("el segundo del coop no escribe en la carpeta del juego", l[1].Lineas.Any(x => x.Contains("_s2")) || File.Exists(Path.Combine(Servidor.BibliotecaDe(2), "_daga", "coopmain", "panel_coop.cfg")), null);
            ok("y sin las opciones del panel usa la lógica original", !l[1].S.ConLogica && l[0].S.ConLogica && Daga.Compatible(Path.Combine(Servidor.BibliotecaDe(2), "_daga", "coopmain")), null);

            for (int v = 0; v < 3; v++) foreach (var u in l) u.S.Enviar($"set sv_hostname \"Soy {u.Nombre} {v}\"");      // avalancha mezclada
            await Task.Delay(9000); var dicen = new List<string>(); foreach (var u in l) dicen.Add(await Nombre(u.S.Puerto));
            ok("cada orden llega solo a su servidor", l.Zip(dicen).All(z => z.Second == $"Soy {z.First.Nombre} 2"), string.Join(" | ", dicen));

            foreach (var par in new[] { (l[0], l[1]), (l[2], l[3]) })
            {
                await par.Item1.Pedir("banaddr 10.9.8.7"); var (a, b) = (await par.Item1.Pedir("listbans"), await par.Item2.Pedir("listbans"));
                ok($"{par.Item1.Nombre}: sus baneos no pasan al otro", a.Contains("10.9.8.7") && !b.Contains("10.9.8.7"), a + " / " + b);
            }
            foreach (var (u, mapa) in new[] { (l[1], "village1"), (l[3], "mp_ice") })
            {
                var otros = l.Where(o => o != u).Select(o => o.S.Mapa).ToList(); var va = await u.S.CambiarMapaEnVivo(u.P.Ed.Mapas.First(m => m.Id == mapa), u.P); await Task.Delay(4000);
                ok($"{u.Nombre}: cambia de mapa sin mover a los demás", l.Where(o => o != u).Select(o => o.S.Mapa).SequenceEqual(otros) && (!va || u.S.Mapa == mapa) && l.All(o => o.S.Estado == Estado.Encendido), $"{u.S.Mapa} (en vivo: {va})");
            }

            var victima = l[1]; var pid = Servidor.Propios.Keys.Select(Process.GetProcessById).First(p => p.ProcessName.StartsWith("RTCWCoopDED") && Math.Abs((p.StartTime - victima.S.Desde!.Value).TotalSeconds) < 1.5 && Math.Abs((p.StartTime - l[0].S.Desde!.Value).TotalSeconds) >= Math.Abs((p.StartTime - victima.S.Desde!.Value).TotalSeconds));
            pid.Kill(); for (int i = 0; i < 40 && victima.S.Estado != Estado.Apagado; i++) await Task.Delay(250);
            ok("si uno se cae, avisa solo él", victima.Caidas == 1 && l.Where(o => o != victima).All(o => o.Caidas == 0 && o.S.Estado == Estado.Encendido), string.Join(" ", l.Select(o => $"{o.Nombre}:{o.Caidas}{o.S.Estado}")));
            int puerto = int.Parse(victima.P.Valor("net_port")), esp = victima.P.Espacio;
            Lugares.Separar(victima.P, todos, [.. l.Where(o => o != victima).Select(o => o.S)]); victima.P.Mapa = "tram"; await victima.Iniciar();
            ok("y vuelve en su mismo puerto y carpeta", victima.S.Estado == Estado.Encendido && victima.S.Puerto == puerto && victima.S.Espacio == esp, $"{victima.S.Puerto} {victima.S.Espacio}");

            await l[0].S.Detener(); await Task.Delay(1500);
            ok("detener uno deja a los demás", l[0].S.Estado == Estado.Apagado && l.Skip(1).All(o => o.S.Estado == Estado.Encendido) && l[0].S.Puerto == 0 && l[0].S.Memoria == 0, null);
            ok("los demás siguen contestando", (await Task.WhenAll(l.Skip(1).Select(o => Nombre(o.S.Puerto)))).All(n => n != "(no responde)"), null);
            carpetas = [.. l.Where(u => u.P.Ed.PorRcon).Select(u => Servidor.CarpetaPropia(u.P.Ed, "", u.P.Espacio))];
            t.Restart(); await Task.WhenAll(l.Where(o => o.S.Estado != Estado.Apagado).Select(o => o.S.Detener()));
            ok("detener todos a la vez", l.All(o => o.S.Estado == Estado.Apagado) && Servidor.Propios.IsEmpty, $"{t.Elapsed.TotalSeconds:n1} s");
            ok("al apagarlos no quedan contraseñas en claro en sus .cfg", Cfgs(l).Count == 0, string.Join(" ", Cfgs(l)));
            ok("ninguno se dio por caído al detenerlo", l.Sum(o => o.Caidas) == 1, null);
            ok("el archivo del juego sigue intacto", Daga.Compatible(Path.Combine(co.Falso, "coopmain")), null);
            Lugares.Borrar(l[1].P, ""); ok("al eliminar el perfil desaparece su carpeta y el juego sigue", !Directory.Exists(Servidor.BibliotecaDe(2)) && File.Exists(Path.Combine(co.Falso, "coopmain", "sp_pak_coop1.pk3")), null);
        }
        catch (InvalidOperationException e) { ok("sin errores", false, e.Message); }
        finally
        {
            foreach (var u in l) u.S.Dispose(); await Task.Delay(800);
            if (Environment.GetEnvironmentVariable("PANELRTCW_DATOS") != null) foreach (var c in carpetas) try { Directory.Delete(c, true); } catch (IOException) { }
        }
    }
}
