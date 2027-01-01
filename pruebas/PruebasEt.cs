// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using PanelCoop;
using Juego = PanelCoop.Juego;

/// <summary>Enemy Territory. Necesita el juego y ET: Legacy: los busca el panel o se indican con PANELRTCW_ET y PANELRTCW_ETL.</summary>
static class PruebasEt
{
    static async Task<string> Web(int puerto, string pide)
    {
        using var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, puerto); var s = c.GetStream();
        await s.WriteAsync(Encoding.ASCII.GetBytes(pide)); using var m = new MemoryStream(); using var t = new CancellationTokenSource(4000);
        try { await s.CopyToAsync(m, t.Token); } catch (Exception e) when (e is IOException or OperationCanceledException) { }
        return Encoding.Latin1.GetString(m.ToArray());
    }

    public static async Task Logica(Action<string, bool, string?> ok)
    {
        void Igual(string q, string a, string b) => ok(q, a == b, a == b ? null : $"esperaba <{a}> y salió <{b}>");
        var et = Edicion.Et; var p = new Perfil { Edicion = "et", Mapa = "radar" }; p.Normalizar();
        ok("ET: el perfil se reconoce", p.Ed == et && new Perfil { Edicion = "otra" } is var q0 && Norm(q0).Edicion == "coop", null);
        Igual("ET: un mapa de serie admite campaña", "4", et.Modo("radar", "4")); Igual("ET: uno añadido no", "2", et.Modo("mapa_raro", "4"));
        Territorio.ModosExtra["m1"] = Territorio.ModosDe("wolfmp wolfsw"); Igual("ET: cronómetro si el mapa lo admite", "3", et.Modo("m1", "3")); Igual("ET: último en pie, no", "2", et.Modo("m1", "5"));
        Igual("ET: tras Radar viene Rail Gun", "set nextmap \"vstr panel_r4\"", et.Siguiente(p, "radar")); Igual("ET: tras Fuel Dump, vuelta a Oasis", "set nextmap \"vstr panel_r0\"", et.Siguiente(p, "fueldump"));
        p.Valores["g_gametype"] = "4"; Igual("ET: tras Europa Central, África", "set nextcampaign \"vstr panel_c0\"", et.Siguiente(p, "radar")); Igual("ET: y al revés", "set nextcampaign \"vstr panel_c1\"", et.Siguiente(p, "battery"));
        p.Valores[Multijugador.Rotacion] = "0"; Igual("ET: sin rotación repite la campaña", "set nextcampaign \"vstr panel_c1\"", et.Siguiente(p, "radar"));
        Igual("ET: los bots ceden su lugar", "bot minbots 0; bot maxbots 6", et.Orden(Multijugador.MaxBots, "6") ?? "");
        ok("ET: sus opciones existen en el motor", et.Opciones.Where(o => o.Cvar[0] != '@').All(o => et.Entradas.Any(e => e.Servidor && !e.Comando && e.Nombre.Equals(o.Cvar, StringComparison.OrdinalIgnoreCase))), null);
        ok("ET: la lista de comandos no lleva datos de nadie", !et.Entradas.Any(e => Regex.IsMatch(e.Uso, @"Users\\|DESKTOP", RegexOptions.IgnoreCase) || e.Nombre == "username"), null);

        // Tu juego
        var d = new Datos { CarpetaEt = Path.Combine(Path.GetTempPath(), "PanelEtCliente", "steam"), CarpetaEtl = Path.Combine(Path.GetTempPath(), "PanelEtCliente", "legacy") }; var cd = Path.GetDirectoryName(d.CarpetaEt)!; if (Directory.Exists(cd)) Directory.Delete(cd, true);
        void Pon(string f, string t = "x") { f = Path.Combine(cd, f); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, t); }
        ok("ET: sin ningún juego no inventa uno", et.Cliente(d) == null, null);
        Pon("legacy/etl.exe"); Igual("ET: solo con ET: Legacy, ese", "etl.exe F13", $"{et.Cliente(d)?.Exe} {et.Cliente(d)?.Tecla}");
        Pon("steam/et.exe"); Igual("ET: con los dos, el de Steam", "et.exe PAUSE", $"{et.Cliente(d)?.Exe} {et.Cliente(d)?.Tecla}"); d.EtJuego = "legacy"; Igual("ET: salvo que elijas el otro", "etl.exe", et.Cliente(d)?.Exe ?? "");
        ok("ET: el coop sigue con su programa", Edicion.Coop.Cliente(d) == null, null);
        foreach (var f in new[] { "pak0", "pak1", "pak2" }) Pon($"steam/etmain/{f}.pk3", f); Pon("steam/etmain/z_menu.pk3");
        EtLegacy.Completar(d.CarpetaEtl, Path.Combine(d.CarpetaEt, "etmain")); Igual("ET: Legacy recibe solo los archivos oficiales", "pak0.pk3 pak1.pk3 pak2.pk3", string.Join(" ", Directory.GetFiles(Path.Combine(d.CarpetaEtl, "etmain")).Select(Path.GetFileName).Order()));
        Pon("legacy2/etmain/pak0.pk3", "mio"); EtLegacy.Completar(Path.Combine(cd, "legacy2"), Path.Combine(d.CarpetaEt, "etmain")); ok("ET: una instalación que ya los tiene no se toca", Directory.GetFiles(Path.Combine(cd, "legacy2", "etmain")).Length == 1 && File.ReadAllText(Path.Combine(cd, "legacy2", "etmain", "pak0.pk3")) == "mio", null);
        d.EtJuego = ""; if (PanelCoop.Juego.Prueba == null)
        {
            Pon("steam/legacy/profiles/viejo/etconfig.cfg", "bind F1 \"viejo\"\n"); File.SetLastWriteTimeUtc(Path.Combine(cd, "steam/legacy/profiles/viejo/etconfig.cfg"), DateTime.UtcNow.AddDays(-2)); Pon("steam/etmain/profiles/yo/etconfig.cfg", "seta cg_fov \"104\"\nbind F1 \"vote yes\"\nbind w \"+forward\"\n");
            PanelCoop.Juego.Preparar(et, d); Igual("ET: lee la configuración del último perfil usado", "104 vote yes", $"{PanelCoop.Juego.Variables().GetValueOrDefault("cg_fov")} {PanelCoop.Juego.Teclas().GetValueOrDefault("f1")}");
        }
        d.JuegoEt["cg_fov"] = "100"; d.Juego["cg_fov"] = "80"; d.TeclasEt["F11"] = "vsay Medic"; PanelCoop.Juego.Preparar(et, d); var pt = new Perfil { Edicion = "et" }; pt.Normalizar(); pt.Valores[Catalogo.Trucos] = "1"; var cfg = d.CfgJuego(pt);
        ok("ET: su configuración lleva sus ajustes y no los del coop", cfg.Contains("seta cg_fov \"100\"") && !cfg.Contains("\"80\"") && cfg.Contains("bind F11 \"vsay Medic\"") && cfg.Contains("bind PAUSE \"exec panel_orden.cfg\"") && !cfg.Contains("cuchillos"), cfg);
        ok("ET: los trucos no pisan las teclas del juego", cfg.Contains("bind F5 \"god\"") && !Regex.IsMatch(cfg, @"bind (F1|F2|F3|F4|K) "), cfg); pt.Valores[Catalogo.Trucos] = "0"; ok("ET: sin trucos no asigna sus teclas", !d.CfgJuego(pt).Contains("\"god\""), null);
        var viejo = new Perfil { Edicion = "et", Teclas = Catalogo.Teclas.ToDictionary(t => t.Cmd, t => t.Tecla) }; viejo.Normalizar(); Igual("ET: un perfil de la etapa anterior cambia a las teclas nuevas", "F10,F5,F6,F8,F9", string.Join(",", viejo.Teclas.Values.Order()));
        d.EtJuego = "legacy"; PanelCoop.Juego.Preparar(et, d); ok("ET: con ET: Legacy la tecla es F13", d.CfgJuego(pt).Contains("bind F13 "), null); PanelCoop.Juego.Preparar(Edicion.Coop, d); ok("el coop conserva la suya", d.CfgJuego(new Perfil()).Contains("bind F13 ") && d.CfgJuego(new Perfil()).Contains("cuchillos"), null); Directory.Delete(cd, true);

        var dir = Path.Combine(Path.GetTempPath(), "PanelEtReparto"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
        foreach (var f in new[] { "pak0.pk3", "PAK1.PK3", "mp_bin.pk3", "mapa.pk3", "secreto.txt" }) File.WriteAllText(Path.Combine(dir, f), new string('x', 200_000) + f);
        var lista = JuegoTerritorio.Repartible(("etmain", dir)); ok("reparto: solo los .pk3 que no son del juego original", lista.Keys is { Count: 1 } && lista.ContainsKey("etmain/mapa.pk3"), string.Join(", ", lista.Keys));
        using (var r = new Reparto(0, () => lista))
        {
            var a = await Web(r.Puerto, "GET /etmain/mapa.pk3 HTTP/1.1\r\nHost: x\r\n\r\n"); ok("reparto: entrega el archivo entero", a.StartsWith("HTTP/1.1 200") && a.EndsWith("mapa.pk3") && a.Length > 200_000, a.Length.ToString());
            a = await Web(r.Puerto, "HEAD /etmain/mapa.pk3 HTTP/1.0\r\n\r\n"); ok("reparto: responde HEAD sin contenido", a.Contains("Content-Length: 200008") && a.EndsWith("\r\n\r\n"), a);
            a = await Web(r.Puerto, "GET /etmain/mapa.pk3 HTTP/1.1\r\nRange: bytes=200000-\r\n\r\n"); ok("reparto: continúa una descarga cortada", a.StartsWith("HTTP/1.1 206") && a.EndsWith("\r\n\r\nmapa.pk3"), a);
            foreach (var malo in new[] { "/etmain/pak0.pk3", "/etmain/secreto.txt", "/etmain/../etmain/secreto.txt", "/etmain/%2e%2e/secreto.txt", "/etmain/..%5Csecreto.txt", "/C:/Windows/win.ini", "//etmain/", "/" })
                ok("reparto: no entrega " + malo, (await Web(r.Puerto, $"GET {malo} HTTP/1.1\r\n\r\n")) is var x && !x.Contains(" 200 ") && !x.Contains("xxxx"), null);
            foreach (var malo in new[] { "POST /etmain/mapa.pk3 HTTP/1.1\r\n\r\n", "hola\r\n\r\n", new string('a', 5000) }) ok("reparto: rechaza un pedido raro", (await Web(r.Puerto, malo)) is var x && !x.Contains(" 200 "), null);
            var juntos = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Web(r.Puerto, "GET /etmain/mapa.pk3 HTTP/1.1\r\n\r\n"))); ok("reparto: 20 descargas a la vez", juntos.All(x => x.EndsWith("mapa.pk3")), null);
        }
        var falso = Path.Combine(dir, "falso.zip"); File.WriteAllText(falso, "no es el oficial"); string? mal = null;
        try { await EtLegacy.Instalar(falso); } catch (InvalidOperationException e) { mal = e.Message; }
        ok("ET: Legacy: un archivo que no es el oficial no se usa", mal?.Contains("no coincide") == true && !Directory.Exists(Path.Combine(Path.GetDirectoryName(EtLegacy.Carpeta)!, "nuevo")), mal);
        Directory.Delete(dir, true);
    }
    static Perfil Norm(Perfil p) { p.Normalizar(); return p; }

    public static async Task Motor(Action<string, bool, string?> ok, bool steam)
    {
        var d = Datos.Cargar(); string juego = Environment.GetEnvironmentVariable("PANELRTCW_ET") ?? d.CarpetaEt, legacy = Environment.GetEnvironmentVariable("PANELRTCW_ETL") ?? d.CarpetaEtl;
        var motor = steam ? juego : legacy; Console.WriteLine($"\nEnemy Territory: servidor de {(steam ? "Steam" : "ET: Legacy")}");
        if (!EtLegacy.EsJuego(juego) || !Edicion.Et.Valida(motor)) { ok("Enemy Territory y su servidor están", false, $"juego <{juego}> servidor <{motor}>"); return; }
        var raiz = Path.Combine(Path.GetTempPath(), "PanelEtPruebas" + (steam ? "S" : "")); if (Directory.Exists(raiz)) Directory.Delete(raiz, true); Directory.CreateDirectory(raiz);
        var antes = Directory.GetFiles(Path.Combine(juego, "etmain")).Select(f => new FileInfo(f)).Select(f => $"{f.Name}{f.Length}{f.LastWriteTimeUtc.Ticks}").ToList();
        using var s = new Servidor { CarpetaDatos = raiz }; var lineas = new List<string>(); int caidas = 0; s.Linea += l => { lock (lineas) lineas.Add(l); }; s.Caida += _ => caidas++;
        async Task<List<string>> Pedir(string o, int ms = 500) { int n; lock (lineas) n = lineas.Count; s.Enviar(o); await Task.Delay(ms + 900); lock (lineas) return [.. lineas.Skip(n)]; }
        async Task<string> Leer(string v) => (await Pedir(v)).Select(l => Regex.Match(l, $"^\"{v}\" is:\\s*\"(.*?)\"", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success)?.Groups[1].Value ?? "(nada)";
        async Task<bool> Espera(Func<bool> f, int seg) { for (int i = 0; i < seg * 4 && !f(); i++) await Task.Delay(250); return f(); }
        try
        {
            var p = new Perfil { Edicion = "et", Mapa = "oasis" }; foreach (var (k, v) in new[] { ("net_port", "27985"), (Territorio.PuertoWeb, "27986"), (Multijugador.Bots, "1"), (Multijugador.MaxBots, "6"), ("g_gravity", "600"), ("g_friendlyFire", "0"), ("sv_maxclients", "18"), ("team_maxMortars", "1"), ("g_userAxisRespawnTime", "12") }) p.Valores[k] = v;
            var t = Stopwatch.StartNew(); await s.Iniciar(motor, juego, p, p.Ed.Mapas[0]); ok("arranca", s.Estado == Estado.Encendido && s.Mapa == "oasis", $"{t.Elapsed.TotalSeconds:n1} s");
            if (s.Estado != Estado.Encendido) return;
            ok("la hora no ensucia el registro", !lineas.Any(l => Regex.IsMatch(l, @"^ *\d+ (Server:|----)")), null);
            var mal = new List<string>(); var lista = await Pedir("cvarlist", 1800);
            foreach (var o in p.Ed.Opciones.Where(o => o.Cvar[0] != '@' && o.Cvar is not ("rconPassword" or "g_gravity")))
            {
                var m = lista.Select(l => Regex.Match(l, $"\\b{o.Cvar} +\"(.*?)\"", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success);
                if (m == null) { if (!steam) mal.Add(o.Cvar + " no está"); } else if (m.Groups[1].Value != Perfil.Limpiar(p[o])) mal.Add($"{o.Cvar}: pedí <{p[o]}> y tiene <{m.Groups[1].Value}>");
            }
            ok($"las {p.Ed.Opciones.Count(o => o.Cvar[0] != '@')} opciones llegan al motor", mal.Count == 0, string.Join(" | ", mal.Take(12)));
            if (!steam)
            {
                ok("entran los bots pedidos", await Espera(() => s.Jugadores.Count == 6, 25), s.Jugadores.Count.ToString());
                await Pedir("bot minbots 0; bot maxbots 3"); ok("bajar los bots en vivo", await Espera(() => s.Jugadores.Count == 3, 20), s.Jugadores.Count.ToString());
                var st = await Pedir("status"); var j = s.Jugadores.FirstOrDefault(); ok("se halla el número de un jugador en \"status\"", j != null && st.Any(l => Regex.IsMatch(l, @"^\s*(\d+)\s+-?\d+\s+\S+\s+(.*?)\s+-?\d+\s+\S+\s+\d+\s+\d+(\s.*)?$") && l.Contains(j.Nombre)), j?.Nombre + " | " + string.Join(" / ", st.TakeLast(4)));
            }
            await Pedir("set g_password \"Clave 1_x-!\""); ok("contraseña en vivo", await Leer("g_needpass") == "1", null); await Pedir("set g_password \"\""); ok("quitarla en vivo", await Leer("g_needpass") == "0", null);
            await Pedir("set rconPassword \"\""); ok("quitar la clave rcon no deja al panel sin control", await Leer("sv_fps") == "20", null);
            await Pedir("set rconPassword \"nueva1\""); ok("cambiar la clave rcon tampoco", await Leer("sv_maxclients") == "18", null);
            await Pedir("addip 10.1.2.3"); ok("banear una IP", (await Leer("g_banIPs")).Contains("10.1.2.3"), null); await Pedir("removeip 10.1.2.3"); ok("quitar el baneo", !(await Leer("g_banIPs")).Contains("10.1.2.3"), null);
            foreach (var m in p.Ed.Mapas.Skip(1).Append(p.Ed.Mapas[0])) ok("cambia en vivo a " + m.Id, await s.CambiarMapaEnVivo(m, p) && await Espera(() => s.Mapa == m.Id, 6), s.Mapa);
            await Task.Delay(2500); ok("la gravedad se puede reponer", (await Pedir("set g_gravity 600")).Count >= 0 && await Leer("g_gravity") == "600", null);
            s.Enviar("vstr nextmap"); ok("la rotación pasa al siguiente", await Espera(() => s.Mapa == "battery", 15), s.Mapa); await Task.Delay(1500);
            s.Enviar("vstr nextmap"); ok("y sigue", await Espera(() => s.Mapa == "goldrush", 15), s.Mapa); await Task.Delay(1500);
            foreach (var g in new[] { "3", "5", "4" }) { p.Valores["g_gametype"] = g; await s.CambiarMapaEnVivo(p.Ed.Mapas[2], p); await Task.Delay(2500); ok($"modo {g}", await Leer("g_gametype") == g, null); }
            ok("la campaña empieza por su primer mapa", s.Mapa == "oasis", s.Mapa); await Pedir("campaign cmpgn_northafrica", 3500); ok("volver a empezar la campaña", s.Mapa == "oasis" && await Leer("g_gametype") == "4", s.Mapa);
            s.Enviar(p.Ed.Siguiente(p, "oasis")); await Task.Delay(900);
            s.Enviar("vstr nextcampaign"); ok("una campaña lleva a la otra", await Espera(() => s.Mapa == "radar", 15), s.Mapa); ok("y deja puesta la vuelta", (await Leer("nextcampaign")).Contains("panel_c0"), null);
            ok("un mapa que no existe no rompe nada", !await s.CambiarMapaEnVivo(new Mapa("noexiste", "x", ""), p) && s.Estado == Estado.Encendido, null);

            ok("la descarga rápida está abierta y el motor lo sabe", s.PuertoReparto == 27986 && await Leer("sv_wwwBaseURL") == "http://127.0.0.1:27986" && await Leer("sv_wwwDownload") == "1", await Leer("sv_wwwBaseURL"));
            var refs = await Leer("sv_referencedPakNames"); var pide = refs.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(x => !Regex.IsMatch(x, "/(pak\\d|mp_bin)$")).ToList(); foreach (var x in pide) ok("reparte " + x, (await Web(s.PuertoReparto, $"HEAD /{x}.pk3 HTTP/1.1\r\n\r\n")).Contains(" 200 "), refs);
            ok("no reparte los archivos del juego", !(await Web(s.PuertoReparto, "HEAD /etmain/pak0.pk3 HTTP/1.1\r\n\r\n")).Contains(" 200 "), null);
            await s.Detener(); ok("se detiene sin caerse", s.Estado == Estado.Apagado && caidas == 0, caidas.ToString()); ok("y cierra la descarga rápida", s.PuertoReparto == 0, null);

            // Mapas añadidos por el usuario.
            var hallados = Contenido.Buscar(new Datos { CarpetaEt = juego, CarpetaEtl = legacy }, Edicion.Et); Console.WriteLine($"  mapas añadidos: {string.Join(", ", hallados.Mapas.Select(m => $"{m.Id} ({m.Nombre})"))}");
            p.Valores["g_gametype"] = "4";
            foreach (var m in hallados.Mapas.Take(3)) { await s.Iniciar(motor, juego, p, m); await Task.Delay(1500); ok("mapa añadido " + m.Id, s.Mapa == m.Id && await Leer("g_gametype") == "2", s.Mapa); refs = await Leer("sv_referencedPakNames"); var f = Path.GetFileNameWithoutExtension(m.Foto.Split('|')[0]); ok("  se reparte a quien no lo tenga", refs.Contains(f) && (await Web(s.PuertoReparto, $"HEAD /etmain/{f}.pk3 HTTP/1.1\r\n\r\n")).Contains(" 200 "), refs); await s.Detener(); }

            using (var o = new TcpListener(IPAddress.Any, 27986) { ExclusiveAddressUse = true }) { o.Start(); await s.Iniciar(motor, juego, p, p.Ed.Mapas[0]); ok("puerto web ocupado: el servidor enciende igual y avisa", s.Estado == Estado.Encendido && s.PuertoReparto == 0 && lineas.Any(l => l.Contains("descarga rápida queda apagada")), null); await s.Detener(); }
            string? error = null; try { await s.Iniciar(motor, juego, p, new Mapa("noexiste", "No existe", "")); } catch (InvalidOperationException e) { error = e.Message; } ok("arrancar con un mapa que falta se explica", error != null && s.Estado == Estado.Apagado, error);
            error = null; try { await s.Iniciar(motor, raiz + "_nada", p, p.Ed.Mapas[0]); } catch (InvalidOperationException e) { error = e.Message; } ok("sin el juego original se explica", error?.Contains("etmain") == true, error);
            ok("tu Enemy Territory sigue igual", antes.SequenceEqual(Directory.GetFiles(Path.Combine(juego, "etmain")).Select(f => new FileInfo(f)).Select(f => $"{f.Name}{f.Length}{f.LastWriteTimeUtc.Ticks}")), null);
        }
        finally { if (s.Estado != Estado.Apagado) await s.Detener(); await Task.Delay(400); try { File.WriteAllLines(Path.Combine(Path.GetTempPath(), "PanelEt" + (steam ? "S" : "L") + ".log"), lineas); Directory.Delete(raiz, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine("  Quedó sin borrar: " + raiz); } }
    }

    /// <summary>El juego real entra al servidor real y obedece al panel. Usa copias: nunca tu juego ni tu configuración.</summary>
    public static async Task ConJuego(Action<string, bool, string?> ok, bool steam)
    {
        string juego = Environment.GetEnvironmentVariable("PANELRTCW_ET") ?? "", legacy = Environment.GetEnvironmentVariable("PANELRTCW_ETL") ?? ""; Console.WriteLine($"\nEnemy Territory: jugando con {(steam ? "Steam" : "ET: Legacy")}");
        if (Juego.Prueba == null || !EtLegacy.EsJuego(juego) || !EtLegacy.Es(legacy)) { ok("hacen falta copias para probar", false, "define PANELCOOP_PRUEBA, PANELRTCW_ET y PANELRTCW_ETL"); return; }
        var casa = Juego.Prueba; if (Directory.Exists(casa)) Directory.Delete(casa, true); Directory.CreateDirectory(casa); var raiz = Path.Combine(Path.GetTempPath(), "PanelEtJ"); if (Directory.Exists(raiz)) Directory.Delete(raiz, true); Directory.CreateDirectory(raiz);
        var d = new Datos { CarpetaEt = juego, CarpetaEtl = legacy, EtJuego = steam ? "" : "legacy" }; d.JuegoEt["cg_fov"] = "101"; d.JuegoEt["name"] = "Probador"; d.TeclasEt["F11"] = "vsay Medic";
        var p = new Perfil { Edicion = "et", Mapa = "oasis" }; p.Normalizar(); foreach (var (k, v) in new[] { ("net_port", "27985"), (Territorio.PuertoWeb, "27986"), (Catalogo.Trucos, "1"), ("g_password", "Clave 1_x-!") }) p.Valores[k] = v;
        using var s = new Servidor { CarpetaDatos = raiz }; Process? c = null; Juego.Preparar(Edicion.Et, d); var cl = Edicion.Et.Cliente(d)!;
        try
        {
            await s.Iniciar(legacy, juego, p, p.Ed.Mapas[0]); EtLegacy.Completar(legacy, Path.Combine(juego, "etmain"));
            foreach (var x in Juego.Carpetas("")) { File.WriteAllText(Path.Combine(x, Juego.Config), d.CfgJuego(p), Encoding.ASCII); File.WriteAllText(Path.Combine(x, Juego.Orden), ""); }
            Contenido.Sumar(Path.Combine(casa, "legacy"), Directory.GetFiles(Path.Combine(legacy, "legacy"), "legacy_v*.pk3"));
            var psi = new ProcessStartInfo(Path.Combine(cl.Carpeta, cl.Exe)) { WorkingDirectory = cl.Carpeta, UseShellExecute = true };
            foreach (var a in new[] { "fs_basepath", Servidor.Ruta(cl.Carpeta, cl.Carpeta), "fs_homepath", Servidor.Ruta(casa, cl.Carpeta, true), "fs_game", s.Mod, "logfile", "2", "r_fullscreen", "0", "r_mode", "3", "s_volume", "0", "s_musicvolume", "0", "in_nograb", "1", "in_mouse", "0", "com_maxfps", "40", "com_introplayed", "1", "password", "Clave 1_x-!" }.Chunk(2)) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(a[0]); psi.ArgumentList.Add(a[1]); }
            foreach (var a in new[] { "+exec", Juego.Config, "+connect", "127.0.0.1:27985" }) psi.ArgumentList.Add(a);
            c = Process.Start(psi)!; var t = Stopwatch.StartNew(); while (t.Elapsed.TotalSeconds < 50 && !s.Jugadores.Any(j => j.Nombre == "Probador" && j.Ping < 900)) await Task.Delay(500);
            ok("entra con contraseña y su nombre", s.Jugadores.Any(j => j.Nombre == "Probador"), $"{t.Elapsed.TotalSeconds:n0} s, {string.Join(", ", s.Jugadores)}"); await Task.Delay(4000);
            ok("el panel ve el juego abierto", Juego.Abierto, null); List<string>? r = null;
            // Una pulsación cierra la pantalla de equipo o el menú; si no había nada abierto, abre el menú y hace falta otra.
            for (int i = 0; i < 4 && r == null; i++) { Escape(c.Id); await Task.Delay(1200); r = await Juego.Enviar("", ["cg_fov"]); }
            ok("recibe órdenes y aplica los ajustes", r?.Any(l => l.Contains("\"101\"")) == true, r == null ? "no respondió" : string.Join(" / ", r.Take(4))); if (r == null) return;
            r = await Juego.Enviar("", ["seta cg_fov 110", "cg_fov"]); ok("cambia un ajuste en la partida", r?.Any(l => l.Contains("\"110\"")) == true, null);
            s.Mirar(true); await Juego.Enviar("", ["team b 1 8"]); Punto? yo = null; for (int i = 0; i < 80 && yo is not { Vivo: true }; i++) { await Task.Delay(400); yo = EnVivo.LeerArchivo(s.ArchivoMapa)?.Puntos.FirstOrDefault(x => x.Nombre == "Probador"); }
            ok("sale en el mapa en vivo como persona y Aliado", yo is { Persona: true, Vivo: true, Equipo: 2 }, yo?.ToString());
            r = await Juego.Enviar("", ["viewpos"], 600); var vp = Regex.Match(string.Join("\n", r ?? []), @"\((-?\d+)[ ,]+(-?\d+)[ ,]+(-?\d+)\)"); yo = EnVivo.LeerArchivo(s.ArchivoMapa)?.Puntos.FirstOrDefault(x => x.Nombre == "Probador");
            ok("en el sitio que dice el juego", vp.Success && yo != null && Math.Abs(int.Parse(vp.Groups[1].Value) - yo.X) < 14 && Math.Abs(int.Parse(vp.Groups[2].Value) - yo.Y) < 14, $"juego {vp.Value}; panel {yo?.X} {yo?.Y}: {string.Join(" / ", r?.Take(3) ?? [])}"); s.Mirar(false);
            r = await Juego.Enviar("", ["bind F11", "bind F5", "bind F1"]); ok("las teclas quedan asignadas y F1 sigue votando", r?.Any(l => l.Contains("vsay Medic")) == true && r.Any(l => l.Contains("god")) && r.Any(l => l.Contains("vote yes")), string.Join(" / ", r?.Take(5) ?? []));
            r = await Juego.Enviar("", ["god", "noclip", "give all"], 1200); foreach (var x in new[] { "godmode ON", "noclip ON" }) ok("truco " + x, r?.Any(l => l.Contains(x)) == true, null);
            r = await Juego.Enviar("", ["cvarlist"], 1500) ?? []; var hay = r.Select(l => Regex.Match(l, "(\\w+) +\"").Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var faltan = Edicion.Et.DeJuego.Where(o => !hay.Contains(o.Cvar) && !(steam && o.Ayuda.Contains("Solo en ET: Legacy"))).Select(o => o.Cvar).ToList(); ok($"existen las {Edicion.Et.DeJuego.Length} opciones de \"Mi juego\"", faltan.Count == 0, string.Join(", ", faltan)); Console.WriteLine($"  variables leídas: {hay.Count}");
            r = await Juego.Enviar("", ["cmdlist"], 1500) ?? []; var cmds = r.Select(l => Regex.Match(l.Trim(), @"^[+\-]?\w+").Value).ToHashSet(StringComparer.OrdinalIgnoreCase); faltan = [.. new[] { "vid_restart", "snd_restart", "screenshotJPEG", "record", "stoprecord", "kill", "reconnect", "disconnect", "openlimbomenu", "forcetapout", "weaponstats" }.Where(x => !cmds.Contains(x))]; ok("existen las órdenes de los botones", faltan.Count == 0, string.Join(", ", faltan));
            await Juego.Enviar("", ["disconnect"]); await Task.Delay(1500);
        }
        finally { if (c is { HasExited: false }) { c.Kill(); await c.WaitForExitAsync(); } await s.Detener(); await Task.Delay(500); try { Directory.Delete(raiz, true); Directory.Delete(casa, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
    [System.Runtime.InteropServices.DllImport("user32")] static extern bool PostMessageW(IntPtr h, uint m, nint w, nint l);
    static void Escape(int pid) { var h = Process.GetProcessById(pid).MainWindowHandle; PostMessageW(h, 0x100, 0x1B, 1 | 1 << 16); Thread.Sleep(60); PostMessageW(h, 0x101, 0x1B, unchecked((nint)(int)0xC0010001)); }
}
