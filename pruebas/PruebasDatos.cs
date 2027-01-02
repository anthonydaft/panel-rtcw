// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Perfiles, contraseñas, copias de seguridad y perfiles compartidos.
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using PanelCoop;

static class PruebasDatos
{
    const string Vieja = """
        {"CarpetaCoop":"","TeclaCuchillo":"V","Actual":"Casa","Edicion":"mp","DelFuturo":{"a":[1,2]},"JuegoMp":{"password":"entro","cg_fov":"100"},
         "Perfiles":[{"Nombre":"Casa","Edicion":"mp","Mapa":"mp_base","Espacio":3,"Valores":{"g_password":"Ñandú 1","rconPassword":"abc123","sv_hostname":"Mi casa","net_port":"27977"},"Extras":{"sv_zombietime":"2","refereePassword":"juez"},"Relanzar":false,"DireccionPublica":"casa.example:27977","Nuevo":7},
                     {"Nombre":"Coop","Edicion":"coop","Mapa":"tram","Valores":{"a3_pass":"none","@trucos":"1"},"Teclas":{"god":"F7"}},
                     {"Nombre":"ET","Edicion":"et","Mapa":"radar","Valores":{"@bots":"1"}}]}
        """;

    public static void Logica(Action<string, bool, string?> ok)
    {
        { var q = new Perfil { Edicion = "coop" }; q.Valores["com_hunkMegs"] = "256"; q.Valores["sv_hostname"] = new string('x', 5000); q.Valores["com_zoneMegs"] = "128"; q.Normalizar(); ok("perfil: la memoria con la que el coop no arranca pasa a la normal", q.Valor("com_hunkMegs") == "512" && q.Valor("com_zoneMegs") == "128", q.Valor("com_hunkMegs")); ok("perfil: los lugares reservados no pueden ser negativos", new[] { ("-1", "0"), ("3", "3"), ("999999999999", "8"), ("x", "x") }.All(x => { q.Valores["sv_privateClients"] = x.Item1; return q.Valor("sv_privateClients") == x.Item2; }), q.Valor("sv_privateClients")); ok("perfil: un texto larguísimo no llega al motor", q.GenerarCfg().Split('\n').All(l => l.Length < 250), null); }
        var g = Path.Combine(Path.GetTempPath(), "PanelGuardar" + Environment.ProcessId + ".json");
        try
        {
            Rutas.Guardar(g, "uno"); var lee = new FileStream(g, FileMode.Open, FileAccess.Read, FileShare.Read); _ = Task.Run(async () => { await Task.Delay(150); lee.Dispose(); }); Rutas.Guardar(g, "dós"); ok("guardar: espera a quien lo está leyendo y no deja restos", File.ReadAllText(g) == "dós" && !File.Exists(g + ".tmp"), null);
            using (new FileStream(g, FileMode.Open, FileAccess.Read, FileShare.Read)) { var fallo = false; try { Rutas.Guardar(g, "tres"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { fallo = true; } ok("guardar: si no puede, lo dice y el de antes sigue entero", fallo && File.ReadAllText(g) == "dós", null); }
            var choca = 0; Parallel.For(0, 60, i => { try { Rutas.Guardar(g, new string('z', 2000)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Interlocked.Increment(ref choca); } }); ok("guardar: 60 a la vez no chocan", choca == 0 && File.ReadAllText(g).Length == 2000, choca.ToString()); Rutas.Guardar(g, "dós");
            var hilos = Enumerable.Range(0, 60).Select(i => new string((char)('a' + i % 26), 50_000)).ToArray(); bool roto = false; var va = true; var mira = Task.Run(() => { while (va) try { var t = File.ReadAllText(g); if (t.Length is not (3 or 50_000) || t.Distinct().Count() > 3) roto = true; } catch (IOException) { } catch (UnauthorizedAccessException) { } }); foreach (var t in hilos) Rutas.Guardar(g, t); va = false; mira.Wait(); ok("guardar: nadie lo ve nunca a medias, en 60 guardados", !roto, null);
        }
        finally { File.Delete(g); File.Delete(g + ".tmp"); }
        foreach (var t in new[] { "Q7", "Clave 1_x-!", "ñÑ€漢字", new string('k', 500) }) ok($"cifrado: ida y vuelta ({t[..Math.Min(8, t.Length)]})", Secretos.Cifrar(t) is var c && (t.Length < 4 ? c != t : !c.Contains(t)) && Secretos.Descifrar(c) == t, null);      // dos letras pueden salir por azar en el texto cifrado
        ok("cifrado: vacía sigue vacía y lo antiguo se lee igual", Secretos.Cifrar("") == "" && Secretos.Descifrar("vieja") == "vieja", null);
        var dado = Secretos.Cifrar("secreto"); ok("cifrado: dañado o de otro PC, no se inventa nada", Secretos.Descifrar("cifrado:no es base64") == null && Secretos.Descifrar(dado[..^8] + "AAAAAAA=") == null && Secretos.Descifrar("cifrado:" + Convert.ToBase64String(new byte[200])) == null, null);
        ok("cifrado: sabe qué es una contraseña", new[] { "g_password", "rconPassword", "sv_privatePassword", "a3_pass", "refereePassword", "password" }.All(Secretos.EsClave) && !new[] { "g_needpass", "cg_drawCompass", "ui_browserShowPasswordProtected", "sv_hostname" }.Any(Secretos.EsClave), null);
        ok("cifrado: cubre todas las opciones de tipo clave", Edicion.Todas.SelectMany(e => e.Opciones).Where(o => o.Tipo == Tipo.Clave).All(o => Secretos.EsClave(o.Cvar)), string.Join(",", Edicion.Todas.SelectMany(e => e.Opciones).Where(o => o.Tipo == Tipo.Clave && !Secretos.EsClave(o.Cvar)).Select(o => o.Cvar)));

        var (antes, antesB) = (Datos.Carpeta, Servidor.CarpetaBiblioteca); var dir = Path.Combine(Path.GetTempPath(), "PanelDatos"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
        Datos.Carpeta = dir; Servidor.CarpetaBiblioteca = Path.Combine(dir, "biblioteca"); string F(string n) => Path.Combine(dir, n);
        try
        {
            File.WriteAllText(F("perfiles.json"), Vieja); var d = Datos.Cargar(); var casa = d.Perfiles.First(p => p.Nombre == "Casa"); var texto = File.ReadAllText(F("perfiles.json"));
            ok("migrar: no se pierde nada", casa is { Mapa: "mp_base", Espacio: 3, Relanzar: false, DireccionPublica: "casa.example:27977" } && casa.Valores["g_password"] == "Ñandú 1" && casa.Valor("rconPassword") == "abc123" && casa.Extras["refereePassword"] == "juez" && casa.Extras["sv_zombietime"] == "2" && d.JuegoMp["password"] == "entro" && d.Actual == "Casa" && d.Perfiles.First(p => p.Nombre == "Coop").Teclas["god"] == "F7", null);
            ok("migrar: ninguna contraseña queda a la vista", !new[] { "andú 1", "abc123", "juez", "entro" }.Any(texto.Contains) && texto.Contains("cifrado:") && texto.Contains("Mi casa"), null);
            ok("migrar: conserva lo que no conoce", texto.Contains("DelFuturo") && texto.Contains("\"Nuevo\": 7"), null);
            ok("migrar: queda una copia de antes", Respaldos.Lista() is [{ } r0] && r0.Motivo.StartsWith("antes de la") && Respaldos.Abrir(r0.Ruta).Perfiles.Count == d.Perfiles.Count, string.Join(",", Respaldos.Lista().Select(c => c.Motivo)));
            var otra = Datos.Cargar(); ok("identificador: fijo y distinto en cada perfil", otra.Perfiles.Select(p => p.Id).SequenceEqual(d.Perfiles.Select(p => p.Id)) && d.Perfiles.Select(p => p.Id).Distinct().Count() == d.Perfiles.Count && Respaldos.Lista().Count == 1, null);
            var copia = casa.Copia("Casa 2"); ok("identificador: una copia del perfil lleva el suyo", copia.Id != casa.Id && copia.Id.Length == 32 && copia.Valores["g_password"] == "Ñandú 1", null);
            var n = JsonNode.Parse(File.ReadAllText(F("perfiles.json")))!; n["Esquema"] = 9; n["Perfiles"]![1]!["Id"] = n["Perfiles"]![0]!["Id"]!.GetValue<string>(); File.WriteAllText(F("perfiles.json"), n.ToJsonString()); d = Datos.Cargar(); d.Guardar();
            ok("un archivo de una versión futura se abre y no se degrada", d.Esquema == 9 && File.ReadAllText(F("perfiles.json")).Contains("\"Esquema\": 9") && d.Perfiles.Select(p => p.Id).Distinct().Count() == d.Perfiles.Count, null);

            // Contraseña cifrada en otro PC.
            n = JsonNode.Parse(File.ReadAllText(F("perfiles.json")))!; n["Esquema"] = 2; var pm = n["Perfiles"]!.AsArray().First(p => (string?)p!["Nombre"] == "Casa")!; pm["Valores"]!["g_password"] = "cifrado:" + Convert.ToBase64String(new byte[180]); File.WriteAllText(F("perfiles.json"), n.ToJsonString());
            d = Datos.Cargar(); d.Guardar(); d = Datos.Cargar(); casa = d.Perfiles.First(p => p.Nombre == "Casa");
            ok("contraseña de otro PC: avisa y lo recuerda", casa.Perdidas.Contains("g_password") && casa.Valor("g_password") == "" && casa.Valor("rconPassword") == "abc123" && d.Aviso.Contains("Casa"), d.Aviso);

            // Copias de seguridad.
            Directory.CreateDirectory(F("mp/Main")); d.CarpetaMp = F("mp"); File.WriteAllText(F("mp/ioWolfMP.x86.exe"), ""); var ban = Path.Combine(Servidor.CarpetaPropia(Edicion.Mp, d.CarpetaMp, 3), "Main", Daga.Baneos); var creada = !Directory.Exists(Servidor.CarpetaPropia(Edicion.Mp, d.CarpetaMp, 3));
            Directory.CreateDirectory(Path.GetDirectoryName(ban)!); File.WriteAllText(ban, "ban 10.1.1.1/32\n"); d.Guardar();
            var ruta = Respaldos.Crear(d, Respaldos.Manual); using (var z = ZipFile.OpenRead(ruta)) { using var r = new StreamReader(z.GetEntry("perfiles.json")!.Open()); var dentro = r.ReadToEnd(); ok("copia: lleva baneos y contraseñas cifradas", z.GetEntry("baneos/mp_3.txt") != null && dentro.Contains("cifrado:") && !dentro.Contains("abc123"), string.Join(",", z.Entries.Select(e => e.FullName))); }
            d.Perfiles.First(p => p.Nombre == "Casa").Valores["rconPassword"] = "cambiada"; d.Perfiles.RemoveAll(p => p.Nombre == "ET"); File.WriteAllText(ban, "ban 10.9.9.9/32\n"); d.Guardar();
            var de = Respaldos.Restaurar(ruta, d); ok("restaurar: vuelve todo", de.Perfiles.Any(p => p.Nombre == "ET") && de.Perfiles.First(p => p.Nombre == "Casa").Valor("rconPassword") == "abc123" && File.ReadAllText(ban).Contains("10.1.1.1"), null);
            ok("restaurar: lo de antes también queda guardado", Respaldos.Lista().FirstOrDefault(c => c.Motivo == "antes de restaurar") is { } a && Respaldos.Abrir(a.Ruta).Perfiles.First(p => p.Nombre == "Casa").Valor("rconPassword") == "cambiada", null);
            if (creada) Directory.Delete(Servidor.CarpetaPropia(Edicion.Mp, d.CarpetaMp, 3), true);
            Respaldos.Hoy(de); Respaldos.Hoy(de); ok("copia automática: una al día", Respaldos.Lista().Count(c => c.Motivo == Respaldos.Diaria) == 1, null);
            for (int i = 1; i < 14; i++) File.Copy(ruta, Path.Combine(Respaldos.Carpeta, $"2025-01-{i:00} 10.00.00 {Respaldos.Diaria}.zip")); File.WriteAllText(Path.Combine(Respaldos.Carpeta, "apuntes.zip"), "mío"); Respaldos.Crear(de, Respaldos.Diaria);
            ok("copia automática: quedan 10 y no toca las demás", Respaldos.Lista().Count(c => c.Motivo == Respaldos.Diaria) == 10 && File.Exists(ruta) && File.Exists(Path.Combine(Respaldos.Carpeta, "apuntes.zip")), Respaldos.Lista().Count(c => c.Motivo == Respaldos.Diaria).ToString());
            File.WriteAllText(F("rota.zip"), "PK no"); using (var z = ZipFile.Open(F("ajena.zip"), ZipArchiveMode.Create)) z.CreateEntry("otra.txt"); using (var z = ZipFile.Open(F("mal.zip"), ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("perfiles.json").Open()); w.Write("{\"Perfiles\":5}"); }
            var intacto = File.ReadAllText(F("perfiles.json")); foreach (var m in new[] { "rota.zip", "ajena.zip", "mal.zip" }) { string? e = null; try { Respaldos.Restaurar(F(m), de); } catch (InvalidOperationException x) { e = x.Message; } ok($"restaurar: rechaza {m} sin tocar nada", e != null && File.ReadAllText(F("perfiles.json")) == intacto, e); }
            File.WriteAllText(F("perfiles.json"), "{ roto"); d = Datos.Cargar(); ok("archivo de perfiles dañado: abre y señala las copias", d.Perfiles.Count > 0 && d.Aviso.Contains("Copias de seguridad"), d.Aviso);

            // Compartir.
            var hoja = Compartido.Exportar(casa = de.Perfiles.First(p => p.Nombre == "Casa")); ok("exportar: sin contraseñas, direcciones ni identificador", !new[] { "abc123", "andú", "juez", "example", casa.Id, "cifrado", "assword" }.Any(hoja.Contains) && hoja.Contains("Mi casa"), null);
            var (imp, _) = Compartido.Importar(hoja, ["casa"]); ok("importar: nombre libre y mismas reglas", imp is { Nombre: "Casa 2", Mapa: "mp_base", Edicion: "mp", Espacio: 0 } && imp.Id != casa.Id && imp.Valor("sv_hostname") == "Mi casa" && imp.Valor("net_port") == "27977" && imp.Extras["sv_zombietime"] == "2", null);
            var malo = JsonSerializer.Serialize(new { Formato = "panel-rtcw-perfil", Esquema = 2, Panel = "x", Nombre = "malo\nquit", Edicion = "mp", Mapa = "mp_beach; quit", Valores = new Dictionary<string, string> { ["dedicated"] = "2", ["rconPassword"] = "suya", ["g_password"] = "x", ["raro"] = "1", ["g_gravity"] = "500\"; quit" }, Extras = new Dictionary<string, string> { ["x\";quit;\"\nquit"] = "1", ["sv_dlURL"] = "http://malo", ["fs_game"] = "otro", ["lua_modules"] = "malo.lua", ["sv_zombietime"] = "3" }, Teclas = new Dictionary<string, string> { ["quit"] = "W", ["god"] = "F1; quit", ["noclip"] = "F9" } });
            var (m2, f2) = Compartido.Importar(malo, []); var cfg = m2.GenerarCfg(); var cfgJ = new Datos().CfgJuego(m2);
            ok("importar: un perfil malicioso no cuela órdenes", cfg.Split("\r\n").All(l => l == "" || l.StartsWith("//") || System.Text.RegularExpressions.Regex.IsMatch(l, "^set \\w+ \"[^\"]*\"$")) && !cfgJ.Contains("quit") && !cfg.Contains("malo") && m2.Mapa == "mp_beach" && !m2.Nombre.Contains('\n'), string.Join(" | ", cfgJ.Split("\r\n").Where(l => l.Contains("quit"))));
            ok("importar: ni su contraseña de administrador ni salir a internet", m2.Valor("rconPassword") == "" && m2.Valor("dedicated") == "1" && m2.Extras.Keys.SequenceEqual(["sv_zombietime"]) && f2.Count >= 7, string.Join(",", f2.Select(x => x.Length > 12 ? x[..12] : x)));
            foreach (var x in new[] { "", "{}", "[]", "hola", hoja.Replace("\"mp\"", "\"doom\""), new string(' ', Compartido.Tope + 5), "{\"Formato\":\"panel-rtcw-perfil\",\"Edicion\":\"mp\"}", hoja.Replace("\"Esquema\": 2", "\"Esquema\": 99") }) { string? e = null; bool bien = false; try { bien = Compartido.Importar(x, []).Perfil.Mapa == "mp_beach"; } catch (InvalidOperationException z) { e = z.Message; } ok($"importar: archivo raro ({x[..Math.Min(12, x.Length)].Trim()}...)", bien || e != null, e); }
            var sucio = new Perfil { Extras = { ["a b\nquit"] = "1", ["bien_1"] = "2" }, Mapa = "x\nquit" }; sucio.Normalizar(); ok("un perfiles.json manipulado tampoco cuela variables", sucio.Extras.Keys.SequenceEqual(["bien_1"]) && sucio.Mapa == "escape1", sucio.Mapa);
        }
        finally { Datos.Carpeta = antes; Servidor.CarpetaBiblioteca = antesB; Directory.Delete(dir, true); }
    }

    /// <summary>Pasa por la versión nueva una copia de perfiles.json de verdad y compara valor por valor. No enseña ninguno.</summary>
    public static void Comparar(Action<string, bool, string?> ok, string original)
    {
        var antes = Datos.Carpeta; var dir = Path.Combine(Path.GetTempPath(), "PanelComparar"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); Datos.Carpeta = dir;
        try
        {
            File.Copy(original, Path.Combine(dir, "perfiles.json")); var viejo = JsonNode.Parse(File.ReadAllText(original))!; Datos.Cargar(); var d = Datos.Cargar(); var dif = new List<string>(); int n = 0;
            foreach (var p in viejo["Perfiles"]!.AsArray())
            {
                var q = d.Perfiles.FirstOrDefault(x => x.Nombre == (string?)p!["Nombre"]); if (q == null) { dif.Add("falta un perfil"); continue; }
                foreach (var (tabla, ya) in new[] { ("Valores", q.Valores), ("Extras", q.Extras), ("Teclas", q.Teclas) }) foreach (var (k, v) in p![tabla]?.AsObject() ?? []) { n++; if (ya.GetValueOrDefault(k) != (string?)v) dif.Add($"{q.Nombre}: {tabla}.{k}"); }
                foreach (var (k, v) in JsonSerializer.SerializeToNode(q)!.AsObject()) if (p!.AsObject().ContainsKey(k) && k is not ("Valores" or "Extras" or "Teclas") && p[k]?.ToJsonString() != v?.ToJsonString()) dif.Add($"{q.Nombre}: {k}");
            }
            foreach (var t in new[] { "Juego", "JuegoMp", "JuegoEt", "TeclasJuego", "TeclasMp", "TeclasEt", "Vistos", "Actual", "Edicion", "Sonido" }) if (viejo[t] is { } v && v.ToJsonString() != JsonSerializer.SerializeToNode(d)![t]!.ToJsonString()) dif.Add(t);
            var claves = viejo["Perfiles"]!.AsArray().SelectMany(p => p!["Valores"]!.AsObject().Concat(p["Extras"]?.AsObject() ?? [])).Where(x => Secretos.EsClave(x.Key) && ((string?)x.Value)?.Length > 4).Select(x => (string)x.Value!).ToList(); var disco = File.ReadAllText(Path.Combine(dir, "perfiles.json"));
            ok($"{Path.GetFileName(original)}: {n} valores iguales tras pasar a la versión nueva", dif.Count == 0 && claves.All(c => !disco.Contains(c)), dif.Count > 0 ? string.Join(", ", dif.Take(8)) : $"{claves.Count} contraseña(s), ya cifradas");
        }
        finally { Datos.Carpeta = antes; Directory.Delete(dir, true); }
    }
}
