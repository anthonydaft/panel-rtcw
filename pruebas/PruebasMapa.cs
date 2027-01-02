// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Mapa en vivo: el texto de posiciones, los planos de todos los mapas y servidores de verdad.
using System.Diagnostics;
using PanelCoop;

static class PruebasMapa
{
    public static void Logica(Action<string, bool, string?> ok)
    {
        const string bueno = "PANELMAPA escape1 1200\nJ 0 2 100 -90 10 -20 30 -1 ^1Ana la del 5\nE 9 1 80 270 1 2 3 -1 \nB 3 1 0 10 5 5 5 2 [BOT]X\nFIN\n";
        var e = EnVivo.Leer(bueno);
        ok("mapa: lee personas, bots y enemigos", e is { Mapa: "escape1", Hora: 1200, Puntos.Length: 3 } && e.Puntos[0] is { Persona: true, Vivo: true, Nombre: "Ana la del 5", X: 10, Y: -20 } && e.Puntos[1].Nombre == "" && !e.Puntos[2].Vivo && EnVivo.Clase(e.Puntos[2], Edicion.Et) == "Ingeniero", e?.Puntos.Length.ToString());
        ok("mapa: también con saltos de línea de Windows", EnVivo.Leer(bueno.Replace("\n", "\r\n"))?.Puntos.Length == 3, null);
        int mal = 0; for (int i = 0; i < bueno.Length - 1; i++) if (EnVivo.Leer(bueno[..i]) != null) mal++;
        ok("mapa: un archivo a medio escribir se descarta", mal == 0, mal.ToString());
        ok("mapa: una línea rara no estropea las demás", EnVivo.Leer("PANELMAPA a 1\nJ 99999999999 x\nJ 1 2 5 0 1 1 1 -1 Z\n\0\0\nFIN\n")?.Puntos.Length == 1 && EnVivo.Leer("") == null && EnVivo.Leer("hola\nFIN\n") == null, null);
        var azar = new Random(5); var basura = new byte[60_000]; int raros = 0;
        for (int i = 0; i < 300; i++) { azar.NextBytes(basura); "IBSP"u8.CopyTo(basura); basura[4] = 47; basura[5] = basura[6] = basura[7] = 0; if (i % 2 == 0) for (int k = 8; k < 144; k += 4) { BitConverter.GetBytes(azar.Next(0, 59_000)).CopyTo(basura, k); } try { Plano.Leer(basura); } catch { raros++; } }
        ok("mapa: 300 planos dañados no rompen nada", raros == 0 && Plano.Leer([]) == null, raros.ToString());
        var c = new Perfil(); c.Normalizar(); var m = new Perfil { Edicion = "mp" }; m.Normalizar();
        ok("mapa: encendido en los tres juegos", c.ConMapa && c.ConLogica && m.ConMapa && Edicion.Todas.All(x => x.Paginas[1] == "EnVivo") && Edicion.Mp.Paginas[8] == "Bots" && Edicion.Et.Paginas[8] == "Bots", string.Join(",", Edicion.Mp.Paginas));
        foreach (var o in new[] { Daga.Opcion, Daga.Torretas, Catalogo.Trucos, EnVivo.Opcion }) c.Valores[o] = "0";
        ok("mapa: con todo apagado, la lógica original", !c.ConLogica, null);
    }

    static (string Coop, string Rtcw, string Et, string Etl) Casa()
    {
        string coop = ""; for (var x = new DirectoryInfo(AppContext.BaseDirectory); x != null; x = x.Parent) if (Datos.EsCoop(x.FullName)) { coop = x.FullName; break; }
        var d = Datos.Cargar(); return (coop, Path.Combine(Directory.GetParent(coop)!.Parent!.FullName, "Return To Castle Wolfenstein"), Environment.GetEnvironmentVariable("PANELRTCW_ET") ?? d.CarpetaEt, Environment.GetEnvironmentVariable("PANELRTCW_ETL") ?? d.CarpetaEtl);
    }

    public static void Planos(Action<string, bool, string?> ok, string? salida)
    {
        Console.WriteLine("\nPlanos de los mapas"); var h = Casa(); long peor = 0; var lento = "";
        foreach (var (ed, m) in Edicion.Todas.SelectMany(e => e.Mapas.Select(m => (e, m))))
        {
            var t = Stopwatch.StartNew(); var p = Plano.Buscar(m.Id, ed.CarpetasDeMapas(m, ed.EsEt ? h.Et : ed.EsMp ? Path.Combine(Path.GetDirectoryName(h.Coop)!, "mp") : h.Coop, ed.EsEt ? h.Et : h.Rtcw)); var ms = t.ElapsedMilliseconds;
            if (p == null) { ok($"{m.Id}: tiene plano", false, null); continue; }
            t.Restart(); double k = 620 / Math.Max(p.Todo.Ancho, p.Todo.Alto); int w = (int)(p.Todo.Ancho * k), a = (int)(p.Todo.Alto * k); var b = p.Dibujar(p.Todo, w, a, null); var ms2 = t.ElapsedMilliseconds;
            if (ms2 > peor) (peor, lento) = (ms2, m.Id);
            int lleno = 0; for (int i = 0; i < b.Length; i += 4) if (b[i + 2] != 16) lleno++;
            ok($"{m.Id}: tiene plano", lleno > b.Length / 4 * .1 && (!ed.EsEt || p.Foto != null), $"{p.Triangulos} suelos, {ms} ms en leer y {ms2} en dibujar, {lleno * 400 / b.Length} % cubierto{(p.Foto != null ? ", con imagen del juego" : "")}");
            if (salida != null) { using var f = File.Create(Path.Combine(salida, m.Id + ".ppm")); f.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {w} {a} 255\n")); for (int i = 0; i < b.Length; i += 4) { f.WriteByte(b[i + 2]); f.WriteByte(b[i + 1]); f.WriteByte(b[i]); } }
        }
        ok("ningún plano tarda en dibujarse", peor < 1500, $"el más lento, {lento}: {peor} ms");
    }

    public static async Task Motor(Action<string, bool, string?> ok, bool coop, bool mp, bool et)
    {
        if (mp)
        {
            using var e = new Entorno(Edicion.Mp, "PanelMapaMp"); Console.WriteLine("\nMapa en vivo: multijugador con bots");
            var p = e.Nuevo(("net_port", "27989"), ("dedicated", "1"), (Multijugador.Bots, "1"), (Multijugador.MaxBots, "8"), ("g_userAxisRespawnTime", "3"), ("g_userAlliedRespawnTime", "3"), ("g_doWarmup", "0"));
            await e.Iniciar(p, "mp_beach"); ok("con bots: el servidor puede dar posiciones", e.S.ConMapa && e.S.Mod == "omnibot", string.Join(" | ", e.Desde(0).Where(x => x.Contains("Lua", StringComparison.Ordinal) || x.Contains("Loading DLL")).Take(5)));
            e.S.Mirar(true); for (int i = 0; i < 120 && !(EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Puntos.Count(x => x.Vivo) >= 6); i++) await Task.Delay(500); e.S.Mirar(false);
            await Comun(ok, e.S, 6);
            ok("el guion no da errores", !e.Desde(0).Any(x => x.Contains("Lua API", StringComparison.Ordinal) && (x.Contains("error") || x.Contains("can not"))), string.Join(" | ", e.Desde(0).Where(x => x.Contains("Lua API")).Take(4)));
            var giros = new HashSet<int>(); for (int i = 0; i < 40; i++) { foreach (var x in EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Puntos ?? []) giros.Add(x.Giro); await Task.Delay(200); }
            ok("los bots giran", giros.Count > 12, giros.Count.ToString());
            await Reaparecen(ok, e.S);
            await e.S.CambiarMapaEnVivo(p.Ed.Mapas.First(m => m.Id == "mp_ice"), p); for (int i = 0; i < 60 && EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Mapa != "mp_ice"; i++) await Task.Delay(200);
            ok("tras cambiar de mapa sigue solo", EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Mapa == "mp_ice", null); await e.S.Detener();

            Console.WriteLine("\nMapa en vivo: multijugador sin bots, con un jugador de verdad"); int n = e.Desde(0).Count;
            p = e.Nuevo(("net_port", "27989"), ("dedicated", "1"), ("g_userAxisRespawnTime", "3"), ("g_userAlliedRespawnTime", "3"), ("g_doWarmup", "0")); await e.Iniciar(p, "mp_beach");
            ok("sin bots: el servidor puede dar posiciones", e.S.ConMapa && e.S.Mod == "" && e.Desde(n).Any(x => x.Contains("Loading DLL") && x.Contains("datos")), string.Join(" | ", e.Desde(n).Where(x => x.Contains("Loading DLL")))); if (!e.S.ConMapa) return;
            ok("el archivo del juego sigue intacto", Daga.Huella(Path.Combine(e.Falso, "Main", "qagame_mp_x86.dll")) != Daga.Huella(Path.Combine(e.Raiz, "datos", "Main", "qagame_mp_x86.dll")), null);
            if (Juego.Prueba == null) { ok("carpeta de prueba", false, "define PANELCOOP_PRUEBA"); return; }
            Directory.CreateDirectory(Juego.Prueba); Juego.Ed = Edicion.Mp;
            // Como en un PC donde ya se jugó: configuración de una versión de 64 bits y la marca de un cierre brusco.
            Directory.CreateDirectory(Path.Combine(Juego.Prueba, "main")); File.WriteAllText(Path.Combine(Juego.Prueba, "main", "wolfconfig_mp.cfg"), "seta s_alDriver \"OpenAL64.dll\"\nseta s_useOpenAL \"1\"\n"); File.WriteAllText(Path.Combine(Juego.Prueba, "main", "iowolfmp.pid"), "4242");
            Juego.OlvidarCierre(); ok("olvida la marca de un cierre brusco", !File.Exists(Path.Combine(Juego.Prueba, "main", "iowolfmp.pid")), null);
            File.WriteAllText(Path.Combine(e.Falso, "Main", Juego.Config), new Datos().CfgJuego(new Perfil { Edicion = "mp" })); File.WriteAllText(Path.Combine(e.Falso, "Main", Juego.Orden), "");
            var psi = new ProcessStartInfo(Path.Combine(e.Falso, Edicion.Mp.ExeCliente)) { UseShellExecute = true, WorkingDirectory = e.Falso };
            foreach (var a in new[] { "fs_steampath", e.Rtcw, "fs_homepath", Juego.Prueba, "logfile", "2", "r_fullscreen", "0", "r_mode", "3", "s_volume", "0", "s_musicvolume", "0", "in_nograb", "1", "com_maxfps", "30", "name", "Probador", "s_alDriver", Juego.Ed.BibliotecaDeSonido! }.Chunk(2)) foreach (var x in new[] { "+set", a[0], a[1] }) psi.ArgumentList.Add(x);
            foreach (var x in new[] { "+exec", Juego.Config, "+connect", "127.0.0.1:27989" }) psi.ArgumentList.Add(x);
            using var c = Process.Start(psi)!;
            try
            {
                e.S.Mirar(true); Punto? Yo() => EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Puntos.FirstOrDefault(p => p.Nombre == "Probador");
                for (int i = 0; i < 90 && Yo() == null; i++) await Task.Delay(500); await Task.Delay(2500);
                string Que() => $"archivo {(File.Exists(e.S.ArchivoMapa) ? $"de hace {(DateTime.UtcNow - File.GetLastWriteTimeUtc(e.S.ArchivoMapa)).TotalSeconds:n1} s: " + File.ReadAllText(e.S.ArchivoMapa).Replace('\n', '/') : "no hay")}; jugadores {string.Join(",", e.S.Jugadores)}; registro: {string.Join(" / ", e.Desde(n).TakeLast(14))}";
                ok("quien aún no elige equipo consta como mirando", Yo() is { Equipo: 3, Vivo: false }, Yo()?.ToString() ?? Que());
                await Juego.Enviar(e.Falso, ["team red"]); for (int i = 0; i < 40 && Yo() is not { Vivo: true }; i++) await Task.Delay(500);
                await Task.Delay(1500); var antes = Yo(); ok("aparece el jugador en su equipo", antes is { Vivo: true, Persona: true, Equipo: 1 }, antes?.ToString());
                await Juego.Enviar(e.Falso, ["+forward"]); await Task.Delay(1500); await Juego.Enviar(e.Falso, ["-forward", "+left"], 300); await Juego.Enviar(e.Falso, ["-left"]); await Task.Delay(700); var luego = Yo();
                ok("se ve cómo camina y gira", antes != null && luego != null && Math.Abs(luego.X - antes.X) + Math.Abs(luego.Y - antes.Y) > 40 && luego.Giro != antes.Giro, $"{antes?.X},{antes?.Y} {antes?.Giro}° → {luego?.X},{luego?.Y} {luego?.Giro}°");
                var dice = string.Join("\n", await Juego.Enviar(e.Falso, ["viewpos"], 600) ?? []); var v = System.Text.RegularExpressions.Regex.Match(dice, @"\((-?\d+) (-?\d+) (-?\d+)\) : (-?\d+)"); luego = Yo();
                ok("coincide con lo que dice el propio juego", v.Success && luego != null && Math.Abs(int.Parse(v.Groups[1].Value) - luego.X) < 12 && Math.Abs(int.Parse(v.Groups[2].Value) - luego.Y) < 12, $"juego {v.Value}; panel {luego?.X} {luego?.Y} {luego?.Z}: {dice[..Math.Min(80, dice.Length)]}");
                // La oleada puede llegar enseguida: se mira todo el proceso, no un solo instante.
                var antesDe = Yo(); bool cayo = false; var orden = Juego.Enviar(e.Falso, ["kill"]); for (int i = 0; i < 120 && !(cayo && Yo() is { Vivo: true }); i++) { cayo |= Yo() is { Vivo: false }; await Task.Delay(100); } await orden;
                ok("al caer deja de contar como vivo, y luego reaparece", cayo && Yo() is { Vivo: true }, $"cayó: {cayo}; {antesDe?.X},{antesDe?.Y} → {Yo()?.X},{Yo()?.Y}");
            }
            finally { if (!c.HasExited) { c.CloseMainWindow(); if (!c.WaitForExit(6000)) c.Kill(); } }
            ok("al cerrarlo bien, no parece un fallo", c.ExitCode == 0, c.ExitCode.ToString("X"));
            await e.S.Detener(); p.Valores[EnVivo.Opcion] = "0"; n = e.Desde(0).Count; await e.Iniciar(p, "mp_beach");
            // El estado llega por la red y el registro por el disco: puede ir un poco por detrás.
            for (int i = 0; i < 50 && !e.Desde(n).Any(x => x.Contains("Loading DLL")); i++) await Task.Delay(100);
            ok("apagado, usa la lógica del juego", !e.S.ConMapa && !File.Exists(Path.Combine(e.Raiz, "datos", "Main", "qagame_mp_x86.dll")) && e.Desde(n).Any(x => x.Contains("Loading DLL") && x.Contains("juego")), string.Join(" | ", e.Desde(n).Where(x => x.Contains("Loading DLL"))));
        }
        if (coop)
        {
            using var e = new Entorno(Edicion.Coop, "PanelMapaCoop"); Console.WriteLine("\nMapa en vivo: coop");
            await e.Iniciar(e.Nuevo(("net_port", "27987"), ("dedicated", "1")), "escape1");
            ok("el servidor puede dar posiciones", e.S.ConMapa && e.S.Estado == Estado.Encendido, e.S.ArchivoMapa);
            await Task.Delay(1500); ok("sin nadie mirando no escribe nada", !File.Exists(e.S.ArchivoMapa), null);
            // En el coop los enemigos nacen cuando entra el primer jugador: entra uno de verdad, en una ventana pequeña y sin sonido.
            if (Juego.Prueba == null) { ok("carpeta de prueba", false, "define PANELCOOP_PRUEBA"); return; }
            Directory.CreateDirectory(Juego.Prueba); Juego.Ed = Edicion.Coop;
            File.WriteAllText(Path.Combine(e.Falso, "coopmain", Juego.Config), new Datos().CfgJuego(new Perfil())); File.WriteAllText(Path.Combine(e.Falso, "coopmain", Juego.Orden), "");
            var psi = new ProcessStartInfo(Path.Combine(e.Falso, Edicion.Coop.ExeCliente)) { UseShellExecute = true, WorkingDirectory = e.Falso };
            foreach (var a in new[] { "fs_steampath", e.Rtcw, "fs_homepath", Juego.Prueba, "logfile", "2", "r_fullscreen", "0", "r_mode", "3", "s_volume", "0", "s_musicvolume", "0", "in_nograb", "1", "com_maxfps", "30", "name", "Probador", "s_alDriver", Juego.Ed.BibliotecaDeSonido! }.Chunk(2)) foreach (var x in new[] { "+set", a[0], a[1] }) psi.ArgumentList.Add(x);
            foreach (var x in new[] { "+exec", Juego.Config, "+connect", "127.0.0.1:27987" }) psi.ArgumentList.Add(x);
            using var c = Process.Start(psi)!;
            try
            {
                e.S.Mirar(true); Punto? Yo() => EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Puntos.FirstOrDefault(p => p.Persona);
                for (int i = 0; i < 100 && Yo() is not { Vivo: true }; i++) await Task.Delay(500);
                await Task.Delay(4000); var antes = Yo(); ok("aparece el jugador, con su nombre", antes is { Vivo: true, Nombre: "Probador", Equipo: 2 }, antes?.ToString());
                await Juego.Enviar(e.Falso, ["god", "notarget", "+forward"]); await Task.Delay(1500); await Juego.Enviar(e.Falso, ["-forward", "+left"], 300); await Juego.Enviar(e.Falso, ["-left"]); var luego = Yo();
                ok("se ve cómo camina y gira", antes != null && luego != null && Math.Abs(luego.X - antes.X) + Math.Abs(luego.Y - antes.Y) > 40 && luego.Giro != antes.Giro, $"{antes?.X},{antes?.Y} {antes?.Giro}° → {luego?.X},{luego?.Y} {luego?.Giro}°");
                var dice = string.Join("\n", await Juego.Enviar(e.Falso, ["viewpos"], 600) ?? []); var v = System.Text.RegularExpressions.Regex.Match(dice, @"\((-?\d+) (-?\d+) (-?\d+)\) : (-?\d+)"); luego = Yo();
                ok("coincide con lo que dice el propio juego", v.Success && luego != null && Math.Abs(int.Parse(v.Groups[1].Value) - luego.X) < 12 && Math.Abs(int.Parse(v.Groups[2].Value) - luego.Y) < 12, $"juego {v.Value}; panel {luego?.X} {luego?.Y} {luego?.Z}");
                var malos = EnVivo.LeerArchivo(e.S.ArchivoMapa)!.Puntos.Count(p => p.Tipo == 'E'); ok("y los enemigos que ya nacieron", malos > 0, malos.ToString());
                e.S.Mirar(false); await Comun(ok, e.S, 2);
            }
            finally { if (!c.HasExited) { c.CloseMainWindow(); if (!c.WaitForExit(6000)) c.Kill(); } }
            await e.S.Detener(); await e.Iniciar(e.Nuevo(("net_port", "27987"), ("dedicated", "1")), "tram"); for (int i = 0; i < 40 && EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Mapa != "tram"; i++) await Task.Delay(200);
            ok("tras reiniciar en otro mapa sigue solo", EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Mapa == "tram", EnVivo.LeerArchivo(e.S.ArchivoMapa)?.Mapa);
        }
        if (et)
        {
            var h = Casa(); Console.WriteLine("\nMapa en vivo: ET: Legacy"); var raiz = Path.Combine(Path.GetTempPath(), "PanelMapaEt"); if (Directory.Exists(raiz)) Directory.Delete(raiz, true);
            using var s = new Servidor { CarpetaDatos = raiz }; var l = new List<string>(); s.Linea += x => { lock (l) l.Add(x); };
            var p = new Perfil { Edicion = "et", Mapa = "oasis" }; p.Normalizar(); foreach (var (k, v) in new[] { ("net_port", "27988"), (Territorio.Web, "0"), (Multijugador.Bots, "1"), (Multijugador.MaxBots, "8"), ("dedicated", "1"), ("g_userAxisRespawnTime", "5"), ("g_userAlliedRespawnTime", "5") }) p.Valores[k] = v;
            await s.Iniciar(h.Etl, h.Et, p, p.Ed.Mapas[0]); ok("el servidor puede dar posiciones", s.ConMapa && s.Estado == Estado.Encendido, null);
            for (int i = 0; i < 60 && s.Jugadores.Count < 6; i++) await Task.Delay(500);
            await Comun(ok, s, 6);
            ok("el guion no da errores", !l.Any(x => x.Contains("lua", StringComparison.OrdinalIgnoreCase) && x.Contains("error", StringComparison.OrdinalIgnoreCase)), string.Join(" | ", l.Where(x => x.Contains("lua", StringComparison.OrdinalIgnoreCase)).Take(4)));
            await Reaparecen(ok, s);
            await s.CambiarMapaEnVivo(p.Ed.Mapas.First(m => m.Id == "radar"), p); for (int i = 0; i < 60 && EnVivo.LeerArchivo(s.ArchivoMapa)?.Mapa != "radar"; i++) await Task.Delay(200);
            int van = 0; for (int i = 0; i < 20; i++) { if (EnVivo.LeerArchivo(s.ArchivoMapa) is { Mapa: "radar", Puntos.Length: > 0 }) van++; await Task.Delay(150); } ok("y sin cortes", van >= 17, $"{van} de 20 lecturas");
            ok("tras cambiar de mapa sigue solo", EnVivo.LeerArchivo(s.ArchivoMapa)?.Mapa == "radar", EnVivo.LeerArchivo(s.ArchivoMapa)?.Mapa);
            await s.Detener(); s.Dispose(); await Task.Delay(500); try { Directory.Delete(raiz, true); } catch (IOException) { }
        }
    }

    /// <summary>Quien cae debe volver a verse vivo al reaparecer, y mientras tanto quedarse donde cayó.</summary>
    static async Task Reaparecen(Action<string, bool, string?> ok, Servidor s)
    {
        s.Mirar(true); var caidos = new Dictionary<int, Punto>(); var vuelven = new HashSet<int>(); int saltos = 0, vistos = 0; var vivos = new List<int>(); var t = Stopwatch.StartNew();
        while (t.Elapsed.TotalSeconds < 75 && vuelven.Count < 3)
        {
            if (EnVivo.LeerArchivo(s.ArchivoMapa) is { Puntos.Length: > 0 } e)
            {
                vivos.Add(e.Puntos.Count(p => p.Vivo));
                foreach (var p in e.Puntos.Where(p => p.Equipo is 1 or 2))
                    if (p.Vivo) { if (caidos.Remove(p.Num)) vuelven.Add(p.Num); }
                    else { if (caidos.TryGetValue(p.Num, out var a)) { vistos++; if (Math.Abs(a.X - p.X) + Math.Abs(a.Y - p.Y) > 300) saltos++; } caidos[p.Num] = p; }
            }
            await Task.Delay(200);
        }
        ok("quien cae vuelve a verse vivo al reaparecer", vuelven.Count >= 2, $"{vuelven.Count} reaparecieron en {t.Elapsed.TotalSeconds:n0} s; vivos de {vivos.Min()} a {vivos.Max()}, ahora {vivos[^1]}");
        ok("y mientras espera se queda donde cayó", saltos <= vistos / 50 + 1, $"{saltos} saltos en {vistos} lecturas");
    }

    static async Task Comun(Action<string, bool, string?> ok, Servidor s, int minimo)
    {
        s.Mirar(true); await Task.Delay(s.Ed.PorRcon ? 2500 : 1500);
        int leidas = 0, malas = 0; var horas = new HashSet<int>(); Escena? primera = null, u = null; var t = Stopwatch.StartNew();
        while (t.ElapsedMilliseconds < 6000) { if (EnVivo.LeerArchivo(s.ArchivoMapa) is { } x) { leidas++; horas.Add(x.Hora); primera ??= x; if (u == null || x.Puntos.Length >= minimo) u = x; }      // al reiniciarse la partida hay un instante sin nadie
            else malas++; await Task.Delay(50); }
        ok("unas cinco posiciones por segundo", horas.Count is >= 20 and <= 45, $"{horas.Count} en 6 s; {leidas} lecturas buenas y {malas} a medias");
        ok("es el mapa del servidor", u?.Mapa == s.Mapa, u?.Mapa); if (u == null) return;
        ok($"hay al menos {minimo}", u.Puntos.Length >= minimo, string.Join(" · ", u.Puntos.Take(9).Select(p => $"{p.Tipo}{p.Num} eq{p.Equipo} {p.Salud} ({p.X},{p.Y},{p.Z}) {EnVivo.Clase(p, s.Ed)} {p.Nombre}")));
        var h = Casa(); var pl = Plano.Buscar(u.Mapa, s.Ed.CarpetasDeMapas(s.Ed.Mapas.First(m => m.Id == u.Mapa), s.Ed.EsEt ? h.Et : s.Ed.EsMp ? Path.Combine(Path.GetDirectoryName(h.Coop)!, "mp") : h.Coop, s.Ed.EsEt ? h.Et : h.Rtcw))!;
        var vivos = u.Puntos.Where(p => p.Vivo).ToList(); ok("todos caen dentro del plano", vivos.Count > 0 && vivos.All(p => p.X > pl.Todo.X0 && p.X < pl.Todo.X1 && p.Y > pl.Todo.Y0 && p.Y < pl.Todo.Y1), $"{vivos.Count} vivos en {pl.Todo}");
        if (minimo > 5) ok("se mueven", u.Puntos.Any(p => primera!.Puntos.FirstOrDefault(q => q.Num == p.Num) is { } q && Math.Abs(p.X - q.X) + Math.Abs(p.Y - q.Y) > 60), null);
        s.Mirar(false); await Task.Delay(2500); var a = File.GetLastWriteTimeUtc(s.ArchivoMapa); await Task.Delay(1500); ok("al cerrar el mapa deja de escribir", File.GetLastWriteTimeUtc(s.ArchivoMapa) == a, null);
        s.Mirar(true); await Task.Delay(1800);
    }
}
