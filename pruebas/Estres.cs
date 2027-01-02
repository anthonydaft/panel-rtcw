// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Pruebas que intentan romper el panel. Las usa Pruebas.cs con --estres y --mapas.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using PanelCoop;

/// <summary>Copia aislada de un juego hecha con enlaces: no ocupa disco ni toca tus archivos.</summary>
sealed class Entorno : IDisposable
{
    public readonly string Raiz, Falso, Rtcw;
    public readonly Edicion Ed;
    public readonly Servidor S;
    public readonly List<string> Lineas = [];
    public int Caidas;

    public Entorno(Edicion ed, string nombre = "PanelCoopEstres")
    {
        Ed = ed; Juego.Ed = ed;
        string coop = "";
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (Datos.EsCoop(d.FullName)) { coop = d.FullName; break; }
        Rtcw = Path.Combine(Directory.GetParent(coop)!.Parent!.FullName, "Return To Castle Wolfenstein");
        var origen = ed.PorRcon ? Path.Combine(Path.GetDirectoryName(coop)!, "mp") : coop;
        Raiz = Path.Combine(Path.GetTempPath(), nombre); Falso = Path.Combine(Raiz, "juego");
        if (Directory.Exists(Raiz)) Directory.Delete(Raiz, true);
        foreach (var sub in ed.PorRcon ? new[] { "", "Main", "omnibot", @"omnibot\with_lua" } : ["", "coopmain", "EE"])
        {
            Directory.CreateDirectory(Path.Combine(Falso, sub));
            foreach (var f in Directory.GetFiles(Path.Combine(origen, sub)).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll" or ".pk3"))
                if (!Memoria.CreateHardLink(Path.Combine(Falso, sub, Path.GetFileName(f)), f, 0)) File.Copy(f, Path.Combine(Falso, sub, Path.GetFileName(f)));
        }
        if (ed.PorRcon)
            foreach (var f in Directory.GetFiles(Path.Combine(origen, "omni-bot"), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".so")))
            { var a = Path.Combine(Falso, Path.GetRelativePath(origen, f)); Directory.CreateDirectory(Path.GetDirectoryName(a)!); File.Copy(f, a); }
        Servidor.CarpetaBiblioteca = Path.Combine(Raiz, "biblioteca");
        S = new Servidor { CarpetaDatos = ed.PorRcon ? Path.Combine(Raiz, "datos") : "" };
        S.Linea += l => { lock (Lineas) Lineas.Add(l); };
        S.Caida += _ => Caidas++;
    }
    public Perfil Nuevo(params (string, string)[] v)
    {
        var p = new Perfil { Edicion = Ed.Id, Mapa = Ed.Mapas[Ed.PorRcon ? 2 : 0].Id };
        p.Valores["net_port"] = "27981"; p.Valores[Catalogo.Trucos] = "1";
        if (!Ed.PorRcon) p.Valores["g_throwKnives"] = "5";       // todo el esfuerzo pasa por la lógica modificada
        foreach (var (k, x) in v) p.Valores[k] = x;
        return p;
    }
    public Task Iniciar(Perfil p, string? mapa = null) { if (mapa != null) p.Mapa = mapa; return S.Iniciar(Falso, Rtcw, p, Ed.Mapas.First(m => m.Id == p.Mapa)); }
    public List<string> Desde(int n) { lock (Lineas) return Lineas.Skip(n).ToList(); }
    public async Task<string> Pedir(string orden, int ms = 450) { int n = Desde(0).Count; S.Enviar(orden); await Task.Delay(ms + (Ed.PorRcon ? 750 : 0)); return string.Join("\n", Desde(n)); }
    public async Task<string?> Leer(string cvar) { var m = Regex.Matches(await Pedir(cvar), $"\"{cvar}\" is:\"(.*?)\"( default:|, the default|$)", RegexOptions.Multiline | RegexOptions.IgnoreCase); return m.Count == 0 ? null : m[^1].Groups[1].Value; }
    /// <summary>Solo los servidores de esta prueba: nunca uno que tenga abierto el usuario.</summary>
    public List<Process> Suyos() => [.. Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Ed.ExeServidor)).Where(p => { try { return p.MainModule!.FileName.StartsWith(Path.GetFullPath(Falso), StringComparison.OrdinalIgnoreCase); } catch (Exception x) when (x is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } })];
    public int Vivos() => Suyos().Count;
    public void Dispose() { S.Dispose(); Thread.Sleep(500); try { Directory.Delete(Raiz, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine("  Quedó sin borrar: " + Raiz); } }
}

static class Estres
{
    /// <summary>Lo que puede pasarle al archivo de perfiles. No abre ningún juego.</summary>
    public static void Archivos(Action<string, bool, string?> ok)
    {
        var dir = Path.Combine(Path.GetTempPath(), "PanelCoopArchivos"); var antes = Datos.Carpeta;
        var casos = new (string Nombre, string? Texto)[]
        {
            ("no existe", null), ("vacío", ""), ("cortado a la mitad", "{\"Perfiles\":[{\"Nombre\":\"a\",\"Val"), ("no es JSON", "hola"), ("solo null", "null"), ("una lista", "[]"),
            ("Perfiles null", "{\"Perfiles\":null}"), ("perfil null", "{\"Perfiles\":[null]}"), ("Valores null", "{\"Perfiles\":[{\"Nombre\":\"a\",\"Valores\":null,\"Extras\":null,\"Teclas\":null}]}"),
            ("valor null dentro", "{\"Perfiles\":[{\"Nombre\":\"a\",\"Valores\":{\"sv_hostname\":null}}]}"), ("Nombre null", "{\"Perfiles\":[{\"Nombre\":null}]}"),
            ("nombres repetidos", "{\"Perfiles\":[{\"Nombre\":\"a\"},{\"Nombre\":\"a\"}]}"), ("claves que solo cambian en mayúsculas", "{\"Perfiles\":[{\"Nombre\":\"a\",\"Valores\":{\"sv_fps\":\"20\",\"SV_FPS\":\"30\"}}]}"),
            ("edición desconocida", "{\"Edicion\":\"zz\",\"Perfiles\":[{\"Nombre\":\"a\",\"Edicion\":\"zz\"}]}"), ("ajustes null", "{\"Juego\":null,\"TeclasJuego\":null,\"JuegoMp\":null,\"TeclasMp\":null,\"UltimoPerfil\":null,\"CarpetaMp\":null,\"CarpetaCoop\":null,\"CarpetaRtcw\":null,\"Sonido\":null,\"Volumen\":null}"),
            ("mapa null", "{\"Perfiles\":[{\"Nombre\":\"a\",\"Mapa\":null}]}"), ("tipos cambiados", "{\"Perfiles\":[{\"Nombre\":5}]}"), ("carpeta inválida", "{\"CarpetaCoop\":\"Z:\\\\no|existe\"}"),
        };
        foreach (var (nombre, texto) in casos)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir); Datos.Carpeta = dir;
            if (texto != null) File.WriteAllText(Path.Combine(dir, "perfiles.json"), texto);
            try
            {
                var d = Datos.Cargar();
                foreach (var ed in Edicion.Todas)
                {
                    var p = d.Perfiles.First(p => p.Edicion == ed.Id);
                    _ = p.GenerarCfg() + d.CfgJuego(p);
                    if (d.Perfiles.Any(x => string.IsNullOrEmpty(x.Nombre) || x.Mapa == null)) throw new Exception("quedó un perfil sin nombre o mapa");
                }
                if (d.Perfiles.GroupBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) throw new Exception("quedaron nombres repetidos");
                if (d.Perfiles.All(p => p.Edicion != d.Edicion)) throw new Exception("quedó elegido un juego sin perfiles");
                d.Guardar(); var otra = Datos.Cargar();
                ok("perfiles.json " + nombre, otra.Perfiles.Count == d.Perfiles.Count, "no se conserva al volver a abrir");
                if (nombre is "cortado a la mitad" or "no es JSON" or "tipos cambiados") ok($"  guarda copia del dañado ({nombre})", Directory.GetFiles(dir, "*danado*").Length > 0, null);
            }
            catch (Exception e) { ok("perfiles.json " + nombre, false, e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
        }
        Datos.Carpeta = antes; Directory.Delete(dir, true);
        var raros = new[] { "", "\0\0\0", new string('x', 200000), "seta\nset\nset a\nset \"\" \"\"\nmap\n\"\"\"", "set sv_hostname \"a\" ; quit" };
        foreach (var (t, i) in raros.Select((t, i) => (t, i)))
            try { var p = Perfil.Importar(t, "x"); _ = p.GenerarCfg(); ok($"importa un .cfg raro {i + 1}", !p.GenerarCfg().Contains("quit"), null); } catch (Exception e) { ok($"importa un .cfg raro {i + 1}", false, e.Message); }
    }

    /// <summary>Contenido inventado: mapas buenos, de un jugador, dañados, disfrazados y a medio bajar.</summary>
    public static async Task Contenidos(Action<string, bool, string?> ok)
    {
        var raiz = Path.Combine(Path.GetTempPath(), "PanelCoopContenido"); if (Directory.Exists(raiz)) Directory.Delete(raiz, true);
        var app = Path.Combine(raiz, "steamapps"); var coop = Path.Combine(app, "common", "RealRTCW", "coop"); var mp = Path.Combine(app, "common", "RealRTCW", "mp"); var ws = Path.Combine(app, "workshop", "content", "1379630");
        void Pk(string ruta, params (string, string)[] dentro)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
            using var z = System.IO.Compression.ZipFile.Open(ruta, System.IO.Compression.ZipArchiveMode.Create);
            foreach (var (n, t) in dentro) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(t); }
        }
        try
        {
            Pk(Path.Combine(coop, "coopmain", "bin.pk3"), ("maps/deserie.bsp", ""), ("maps/deserie.coop.ai", ""));
            Pk(Path.Combine(coop, "main", "castillo.pk3"), ("maps/Castillo2.bsp", ""), ("maps/castillo2.coop.ai", ""), ("maps/castillo10.bsp", ""), ("maps/castillo10.coop.ai", ""), ("levelshots/castillo2.jpg", ""), ("scripts/c.arena", "{ // nota\n map \"castillo2\"\n longname \"^1Castillo ^7Dos\"\n type \"coop_normal\"\n}"));
            Pk(Path.Combine(coop, "main", "solo.pk3"), ("maps/solitario.bsp", ""), ("maps/solitario.ai", ""));
            Pk(Path.Combine(coop, "main", "escape.pk3"), ("maps/escape1.bsp", ""), ("maps/escape1.coop.ai", ""));
            File.WriteAllText(Path.Combine(coop, "main", "roto.pk3"), "esto no es un zip"); File.WriteAllText(Path.Combine(coop, "main", "disfrazado.pk3"), "Rar!..............");
            File.WriteAllText(Path.Combine(coop, "main", "bajando.pk3.tmp"), "1234");
            Pk(Path.Combine(coop, "mimod", "mod.pk3"), ("maps/isla.bsp", ""), ("coopgameinfo.txt", "gametypes {\n  { \"Battle\" 0 }\n  { \"Supervivencia\" 9 }\n}\n\njoingametypes {\n { \"All\" -1 }\n}")); Pk(Path.Combine(coop, "mimod", "ia.pk3"), ("maps/isla.coop.ai", ""));
            File.WriteAllText(Path.Combine(coop, "mimod", "description.txt"), "^2Mi mod\n");
            Pk(Path.Combine(ws, "777", "ET", "a.pk3"), ("maps/oasis9.bsp", ""), ("maps/oasis9.coop.ai", "")); Pk(Path.Combine(ws, "777", "coopmain", "b.pk3"), ("maps/manor.bsp", ""), ("maps/manor.coop.ai", "")); Pk(Path.Combine(ws, "888", "sp.pk3"), ("maps/campana.bsp", ""), ("maps/campana.ai", ""));
            Pk(Path.Combine(mp, "Main", "duelo.pk3"), ("maps/mp_duelo.bsp", ""), ("maps/mp_duelo_cp.script", ""), ("scripts/d.arena", "{\nmap mp_duelo\nlongname \"Duelo\"\ntype \"wolfcp\"\n}")); Pk(Path.Combine(mp, "Main", "te_x.pk3"), ("maps/te_x.bsp", ""), ("maps/te_x.script", "")); Pk(Path.Combine(mp, "Main", "sp2.pk3"), ("maps/zzz.bsp", ""), ("maps/zzz.script", ""), ("maps/zzz.ai", ""));
            var d = new Datos { CarpetaCoop = coop, CarpetaMp = mp };
            var h = Contenido.Buscar(d, Edicion.Coop); Mapa? M(string id) => h.Mapas.FirstOrDefault(m => m.Id == id);
            ok("mapa nuevo con su nombre, sin colores", M("castillo2") is { Nombre: "Castillo Dos", Mod: "", Raiz: "" } m1 && m1.Foto.EndsWith("castillo.pk3|levelshots/castillo2.jpg"), M("castillo2")?.ToString());
            ok("ordena castillo2 antes que castillo10", h.Mapas.FindIndex(m => m.Id == "castillo2") < h.Mapas.FindIndex(m => m.Id == "castillo10"), null);
            ok("no ofrece mapas de un jugador, que tumban el servidor", M("solitario") == null && M("campana") == null && h.Paquetes.Any(p => p.Individuales > 0), null);
            ok("no repite los de serie", M("escape1") == null && M("deserie") == null, null);
            var suelto = h.Paquetes.First(p => p.Nombre == "Archivos añadidos");
            ok("explica los archivos dañados, disfrazados y a medias", suelto.Problemas.Length == 3 && suelto.Problemas.Any(p => p.Contains("RAR")) && suelto.Problemas.Any(p => p.Contains("sin terminar")) && h.EnCurso, string.Join(" | ", suelto.Problemas));
            ok("mod en su carpeta, con piezas en varios archivos y su modo nuevo", M("isla") is { Mod: "mimod", Paquete: "Mi mod" } && h.Paquetes.Any(p => p.Modos.Contains(("9", "Supervivencia"))), null);
            ok("Workshop: carpeta externa y mod", M("oasis9") is { Mod: "ET" } o9 && o9.Raiz.EndsWith("777") && M("manor") is { Mod: "" } mn && mn.Raiz.EndsWith("777"), null);
            var lib = JuegoCoop.Unir(Path.Combine(raiz, "lib"), coop, M("oasis9")!);
            ok("une juego y Workshop con enlaces, sin copiar", File.Exists(Path.Combine(lib, "ET", "a.pk3")) && File.Exists(Path.Combine(lib, "coopmain", "b.pk3")) && File.Exists(Path.Combine(lib, "coopmain", "bin.pk3")), null);
            File.Delete(Path.Combine(ws, "777", "coopmain", "b.pk3")); JuegoCoop.Unir(Path.Combine(raiz, "lib"), coop, M("oasis9")!);
            ok("si se borra del Workshop, desaparece de la unión y el original no se toca", !File.Exists(Path.Combine(lib, "coopmain", "b.pk3")) && File.Exists(Path.Combine(ws, "777", "ET", "a.pk3")) && File.Exists(Path.Combine(coop, "coopmain", "bin.pk3")), null);
            var hm = Contenido.Buscar(d, Edicion.Mp);
            ok("multijugador: acepta los suyos y descarta los de campaña", hm.Mapas.Any(m => m.Id == "mp_duelo") && hm.Mapas.Any(m => m.Id == "te_x") && hm.Mapas.All(m => m.Id != "zzz"), null);
            ok("multijugador: respeta el modo de cada mapa añadido", Multijugador.Modo("mp_duelo", "5") == "7" && Multijugador.Modo("te_x", "7") == "5" && Multijugador.Modo("te_x", "6") == "6", null);

            var destino = Path.Combine(raiz, "destino"); var zip = Path.Combine(raiz, "paquete.zip"); Pk(Path.Combine(raiz, "bueno.pk3"), ("maps/q.bsp", ""));
            using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            { System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, Path.Combine(raiz, "bueno.pk3"), "../../fuera.pk3"); using var w = new StreamWriter(z.CreateEntry("virus.exe").Open()); w.Write("MZ"); }
            var r = await Contenido.Instalar([zip, Path.Combine(raiz, "bueno.pk3"), Path.Combine(coop, "main", "roto.pk3"), Path.Combine(raiz, "no_existe.pk3"), Path.Combine(raiz, "x.rar")], destino, _ => false);
            ok("instala desde .zip sin salirse de la carpeta ni copiar programas", File.Exists(Path.Combine(destino, "fuera.pk3")) && !File.Exists(Path.Combine(raiz, "fuera.pk3")) && Directory.GetFiles(destino).Length == 2, string.Join(" | ", r));
            r = await Contenido.Instalar([Path.Combine(raiz, "bueno.pk3")], destino, _ => false); ok("no reemplaza sin permiso", r[0].Contains("ya estaba"), r[0]);
            ok("sin carpetas configuradas no falla", Contenido.Buscar(new Datos(), Edicion.Coop).Mapas.Count == 0, null);
        }
        finally { Directory.Delete(raiz, true); }
    }

    /// <summary>Carga en el motor los mapas añadidos que hay de verdad en este PC.</summary>
    public static async Task Anadidos(Edicion ed, Action<string, bool, string?> ok, int desde, int cuantos)
    {
        using var e = new Entorno(ed); Servidor.CarpetaBiblioteca = Path.Combine(e.Raiz, "biblioteca");
        string coop = ""; for (var x = new DirectoryInfo(AppContext.BaseDirectory); x != null; x = x.Parent) if (Datos.EsCoop(x.FullName)) { coop = x.FullName; break; }
        var t0 = Stopwatch.StartNew(); var h = Contenido.Buscar(new Datos { CarpetaCoop = coop, CarpetaMp = Path.Combine(Path.GetDirectoryName(coop)!, "mp"), CarpetaRtcw = e.Rtcw }, ed);
        Console.WriteLine($"\n{ed.Nombre}: {h.Mapas.Count} mapas añadidos encontrados en {t0.Elapsed.TotalSeconds:n1} s");
        foreach (var q in h.Paquetes) Console.WriteLine($"   {q.Nombre}: {q.Mapas} mapas, {q.Individuales} individuales, {q.Archivos} archivos {string.Join(" / ", q.Problemas)}");
        foreach (var m in h.Mapas.Skip(desde).Take(cuantos))
        {
            var t = Stopwatch.StartNew(); string? error = null; int n = e.Desde(0).Count;
            try { var p = e.Nuevo(); p.Mapa = m.Id; await e.S.Iniciar(e.Falso, e.Rtcw, p, m); await Task.Delay(500); if (e.S.Estado != Estado.Encendido || e.S.Mapa != m.Id) error = $"{e.S.Estado} {e.S.Mapa}"; } catch (InvalidOperationException x) { error = x.Message; }
            error ??= e.Desde(n).FirstOrDefault(l => Regex.IsMatch(l, "signal 11|^ERROR"));
            ok($"{m.Id} \"{m.Nombre}\" [{m.Mod}] ({t.Elapsed.TotalSeconds:n0} s)", error == null, error); await e.S.Detener();
        }
        ok("ninguna caída", e.Caidas == 0, e.Caidas.ToString());
    }

    public static async Task Motor(Edicion ed, Action<string, bool, string?> ok, int parte)
    {
        Console.WriteLine($"\n{ed.Nombre}: estrés ({Memoria.LibreGB():n1} GB libres)");
        // La carpeta lleva espacios y acentos a propósito, como la de un usuario llamado José Núñez.
        using var e = new Entorno(ed, "Panel Coop ñandú José");
        int c;
        if (parte != 2)
        {
        try { await e.Iniciar(e.Nuevo()); } catch (Exception x) { ok("arranca en carpeta con espacios y acentos", false, x.Message); return; }
        ok("arranca en carpeta con espacios y acentos", e.S.Estado == Estado.Encendido, e.S.Estado.ToString());
        if (e.S.Estado != Estado.Encendido) { await e.S.Detener(); return; }

        // Avalancha: todas las órdenes deben llegar y en orden.
        int n = e.Desde(0).Count; for (int i = 0; i < 60; i++) e.S.Enviar($"echo N{i:00}");
        for (int i = 0; i < 60 && !e.Desde(n).Contains("N59"); i++) await Task.Delay(250);
        var vistos = e.Desde(n).Where(l => Regex.IsMatch(l, @"^N\d\d$")).ToList();
        ok("60 órdenes de golpe llegan todas y en orden", vistos.SequenceEqual(Enumerable.Range(0, 60).Select(i => $"N{i:00}")), $"llegaron {vistos.Distinct().Count()}");

        foreach (var clave in new[] { "con espacios dentro", "a&b=c", "http://a.b/c", "/*x*/", new string('k', 60) })
        { await e.Pedir($"set g_password \"{clave}\"", 250); var v = await e.Leer("g_password"); for (int i = 0; i < 4 && v != clave; i++) v = await e.Leer("g_password"); ok($"contraseña \"{(clave.Length > 30 ? "60 letras" : clave)}\"", v == clave, $"quedó \"{v}\""); }
        await e.Pedir("set g_password \"\"", 200);
        foreach (var clave in new[] { "con espacio;y%signos", "corta", "" })
        { await e.Pedir($"set rconPassword \"{clave}\"", 300); ok($"clave de administrador \"{clave}\": el panel sigue mandando", (await e.Pedir("echo MANDO")).Split('\n').Contains("MANDO"), null); }

        // Valores absurdos en vivo: el motor puede recortarlos, pero no caerse.
        foreach (var valor in new[] { "-1", "0", "999999" })
        {
            foreach (var o in ed.Opciones.Where(o => o.Tipo == Tipo.Numero && o.Cvar[0] != '@' && !o.Arranque && o.Cvar != ed.Cupo && o.Aplica != Aplica.ReiniciarServidor && o.Cvar is not "sv_timeout")) e.S.Enviar($"set {o.Cvar} {valor}");
            e.S.Enviar("map_restart 0"); await Task.Delay(ed.PorRcon ? 6000 : 5000);
            // Está reiniciando la partida: importa que conteste, no que lo haga en un segundo.
            bool sigue = false; for (int i = 0; i < 6 && !sigue; i++) sigue = (await e.Pedir("echo VIVO", 900)).Contains("VIVO");
            ok($"aguanta todas las opciones en {valor}", sigue && e.S.Estado == Estado.Encendido, $"estado {e.S.Estado}, caídas {e.Caidas}");
            if (e.S.Estado != Estado.Encendido) { await e.S.Detener(); await e.Iniciar(e.Nuevo()); }
        }
        ok("un mapa que no existe no tumba el servidor", (await e.Pedir((ed.PorRcon ? "map" : "coopmap") + " no_existe", 1500)) != null && (await e.Pedir("echo VIVO")).Contains("VIVO"), e.S.Estado.ToString());

        await e.S.Detener();
        var reloj = Stopwatch.StartNew(); string? sinMapa = null;
        try { await e.S.Iniciar(e.Falso, e.Rtcw, e.Nuevo(), new Mapa("no_existe", "Inventado", "")); } catch (InvalidOperationException x) { sinMapa = x.Message; }
        ok("si el mapa no existe al iniciar, lo dice pronto y no se queda esperando", sinMapa?.Contains("no_existe") == true && reloj.Elapsed.TotalSeconds < 12 && e.S.Estado == Estado.Apagado, $"{sinMapa} ({reloj.Elapsed.TotalSeconds:n0} s)");
        if (!ed.PorRcon)
        {
            // Un mapa con el guion roto: el motor se cierra solo. Debe explicarse, sin reabrirlo una y otra vez.
            using (var z = System.IO.Compression.ZipFile.Open(Path.Combine(e.Falso, "coopmain", "zz_roto.pk3"), System.IO.Compression.ZipArchiveMode.Create))
            {
                using var pak = System.IO.Compression.ZipFile.OpenRead(Path.Combine(e.Rtcw, "Main", "pak0.pk3"));
                foreach (var x in new[] { ".bsp", "_b0.aas", "_b1.aas" }) { using var a = pak.GetEntry("maps/escape1" + x)!.Open(); using var b = z.CreateEntry("maps/roto" + x).Open(); a.CopyTo(b); }
                foreach (var (nom, txt) in new[] { ("maps/roto.coop.ai", ""), ("maps/roto.ents", "{ \"classname\" \"info_notnull\"") }) { using var w = new StreamWriter(z.CreateEntry(nom).Open()); w.Write(txt); }
            }
            int c0 = e.Caidas; string? roto = null; try { await e.S.Iniciar(e.Falso, e.Rtcw, e.Nuevo(), new Mapa("roto", "Roto", "")); } catch (InvalidOperationException x) { roto = x.Message; }
            ok("mapa con error propio: lo explica y no lo trata como caída", roto?.Contains("propio mapa") == true && roto.Split('\n')[1].Length > 5 && e.Caidas == c0 && e.S.Estado == Estado.Apagado, roto ?? "no avisó");
            File.Delete(Path.Combine(e.Falso, "coopmain", "zz_roto.pk3"));
        }
        else
        {
            // Mapa bajado de otro servidor: vive fuera del juego y se enlaza al arrancar.
            var fuera = Path.Combine(e.Raiz, "descargas", "main"); Directory.CreateDirectory(fuera);
            using (var z = System.IO.Compression.ZipFile.Open(Path.Combine(fuera, "te_nuevo.pk3"), System.IO.Compression.ZipArchiveMode.Create))
            {
                using var pak = System.IO.Compression.ZipFile.OpenRead(Path.Combine(e.Rtcw, "Main", "mp_pak0.pk3"));
                foreach (var x in new[] { ".bsp", ".script" }) { using var a = pak.GetEntry("maps/mp_depot" + x)!.Open(); using var b = z.CreateEntry("maps/te_nuevo" + x).Open(); a.CopyTo(b); }
            }
            string? mal = null; try { await e.S.Iniciar(e.Falso, e.Rtcw, e.Nuevo(), new Mapa("te_nuevo", "Nuevo", "", Path.GetDirectoryName(fuera)!)); } catch (InvalidOperationException x) { mal = x.Message; }
            ok("carga un mapa descargado de otro servidor", mal == null && e.S.Estado == Estado.Encendido && e.S.Mapa == "te_nuevo", mal ?? e.S.Mapa); await e.S.Detener();
        }
        await e.Iniciar(e.Nuevo());

        // Caída: se detecta y se puede volver a arrancar.
        c = e.Caidas; foreach (var p in e.Suyos()) p.Kill();
        await Task.Delay(1500); ok("detecta una caída", e.Caidas == c + 1 && e.S.Estado == Estado.Apagado, $"{e.Caidas - c}, {e.S.Estado}");

        // Puerto ocupado por otro programa.
        using (var u = new UdpClient(new IPEndPoint(IPAddress.Any, 27981)))
        {
            string? error = null; try { await e.Iniciar(e.Nuevo()); } catch (InvalidOperationException x) { error = x.Message; }
            ok("avisa si el puerto está ocupado", error?.Contains("27981") == true && e.S.Estado == Estado.Apagado && e.Vivos() == 0, error);
        }
        foreach (var puerto in new[] { "", "abc", "80", "70000", "-5" })
        { string? error = null; try { await e.Iniciar(e.Nuevo(("net_port", puerto))); } catch (InvalidOperationException x) { error = x.Message; } ok($"rechaza el puerto \"{puerto}\"", error != null && e.Vivos() == 0, null); }

        }
        if (parte == 1) { ok("sin procesos sueltos al final", e.Vivos() == 0, null); return; }

        // Encender y apagar sin parar, y detener a mitad del arranque.
        int bien = 0; var tiempos = new List<double>();
        for (int i = 0; i < 6; i++) { var r = Stopwatch.StartNew(); await e.Iniciar(e.Nuevo()); if (e.S.Estado == Estado.Encendido) bien++; tiempos.Add(r.Elapsed.TotalSeconds); await e.S.Detener(); }
        ok("6 arranques seguidos", bien == 6 && e.Vivos() == 0, $"{bien}, quedan {e.Vivos()} procesos");
        c = e.Caidas;
        foreach (var ms in new[] { 0, 300, 1200 }) { var ini = e.Iniciar(e.Nuevo()); await Task.Delay(ms); await e.S.Detener(); await ini; }
        await Task.Delay(500);
        ok("detener a mitad del arranque", e.S.Estado == Estado.Apagado && e.Vivos() == 0 && e.Caidas == c, $"{e.S.Estado}, quedan {e.Vivos()}, falsas caídas {e.Caidas - c}");

        // Cerrar el panel mientras el servidor se reinicia: dos "detener" a la vez y un arranque detrás.
        int libres = 0;
        for (int i = 0; i < 4; i++)
        {
            await e.Iniciar(e.Nuevo()); var uno = e.S.Detener(); var dos = e.S.Detener(); await uno; var otra = e.Iniciar(e.Nuevo());
            if (await Task.WhenAny(dos, Task.Delay(4000)) == dos) libres++;
            await otra; await e.S.Detener();
        }
        ok("detener dos veces mientras se reinicia no se queda colgado", libres == 4 && e.Vivos() == 0, $"{libres} de 4");

        // Límites de jugadores y todos los modos.
        foreach (var cupo in new[] { "0", "1", "64", "500" }) { await e.Iniciar(e.Nuevo((ed.Cupo, cupo))); var q = await e.Leer(ed.Cupo); Console.WriteLine($"        pidiendo {cupo}, el motor deja {q}"); ok($"cupo de {cupo}", e.S.Estado == Estado.Encendido, e.S.Estado.ToString()); await e.S.Detener(); }
        foreach (var (v, nombre) in ed.Opciones.First(o => o.Cvar == "g_gametype").Lista!) { await e.Iniciar(e.Nuevo(("g_gametype", v)), ed.PorRcon ? "mp_base" : "escape1"); ok($"modo {nombre}", e.S.Estado == Estado.Encendido && await e.Leer("g_gametype") == v, e.S.Estado.ToString()); await e.S.Detener(); }
        ok("sin procesos sueltos al final", e.Vivos() == 0, null);
    }

    /// <summary>Carga todos los mapas, de verdad y de uno en uno.</summary>
    public static async Task Mapas(Edicion ed, Action<string, bool, string?> ok, int desde, int cuantos)
    {
        Console.WriteLine($"\n{ed.Nombre}: mapas {desde + 1} en adelante ({Memoria.LibreGB():n1} GB libres)");
        using var e = new Entorno(ed);
        var p = ed.PorRcon ? e.Nuevo((Multijugador.Bots, "1"), (Multijugador.MaxBots, "4")) : e.Nuevo();
        int sinDaga = 0;
        foreach (var m in ed.Mapas.Skip(desde).Take(cuantos))
        {
            int n = e.Desde(0).Count; var t = Stopwatch.StartNew(); string? error = null;
            try
            {
                if (e.S.Estado == Estado.Encendido && ed.PorRcon) { p.Mapa = m.Id; if (!await e.S.CambiarMapaEnVivo(m, p)) error = "no cambió en vivo"; await Task.Delay(3500); }
                else { await e.S.Detener(); await e.Iniciar(p, m.Id); await Task.Delay(700); }
            }
            catch (Exception x) { error = x.Message; }
            if (!e.S.ConDaga) sinDaga++;
            var log = e.Desde(n);
            error ??= e.S.Estado != Estado.Encendido ? "estado " + e.S.Estado : e.S.Mapa != m.Id ? "cargó " + e.S.Mapa : log.FirstOrDefault(l => Regex.IsMatch(l, "signal 11|^ERROR|couldn't load maps|Can't find map|No spawn", RegexOptions.IgnoreCase));
            if (error == null && ed.PorRcon) { for (int i = 0; i < 10 && e.S.Jugadores.Count < 2; i++) await Task.Delay(500); if (e.S.Jugadores.Count < 2) error = "no entraron bots"; }
            ok($"{m.Id} ({t.Elapsed.TotalSeconds:n0} s)", error == null, error);
        }
        await e.S.Detener();
        ok("ninguna caída", e.Caidas == 0, e.Caidas.ToString());
        if (!ed.PorRcon) { ok("todos con el lanzamiento de RealRTCW", sinDaga == 0, $"{sinDaga} sin él"); ok("el archivo del juego sigue intacto", Daga.Compatible(Path.Combine(e.Falso, "coopmain")), null); }
    }
}
