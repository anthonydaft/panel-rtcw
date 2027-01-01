// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Pruebas de Panel Coop. Sin paquetes externos.
//   pruebas            solo lógica: menos de 1 segundo, no abre el juego
//   pruebas --motor    además un servidor real, aislado y en red local
//   pruebas --juego    además tu juego en una ventana de 640x480 sin sonido
//   pruebas --estres   intenta romperlo: archivos dañados, avalanchas, caídas, valores absurdos
//                      (añade --1 o --2 para hacer solo la primera o la segunda mitad)
//   pruebas --mapas    carga todos los mapas (o --mapas DESDE CUANTOS)
//   pruebas --anadidos carga los mapas que tú hayas descargado (o --anadidos DESDE CUANTOS)
//   pruebas --perfiles ARCHIVOS  comprueba que un perfiles.json de verdad no pierde nada al actualizar
//   pruebas --varios   dos servidores de cada juego encendidos a la vez
//   pruebas --planos   dibuja el plano de todos los mapas; --vivo comprueba el mapa en vivo con servidores reales
//   con --coop o --mp prueba solo uno de los dos juegos; si no, uno después del otro
// Un proceso pesado a la vez, prioridad baja, y se niega a empezar con poca memoria libre.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PanelCoop;

Console.OutputEncoding = Encoding.UTF8;
Environment.SetEnvironmentVariable("PANELRTCW_IDIOMA", "es");      // las pruebas comparan textos en español, en cualquier PC
Plataforma.Actual = new PlataformaWindows(); Juegos.Registrar();
const string Fila = "^([SsU RIALCM?]{6,12}) (\\w+) \"(.*)\"$";
const double MemoriaMinima = 2.5;       // GB libres; el servidor usa menos de 1
int bien = 0, mal = 0; bool detallado = false;
var reloj = Stopwatch.StartNew();
bool conJuego = args.Contains("--juego"), conMotor = conJuego || args.Contains("--motor");

void Ok(string que, bool cumple, string? detalle = null)
{
    if (cumple) bien++; else mal++;
    if (!cumple || detallado) Console.WriteLine($"{(cumple ? "  bien " : "  MAL  ")} {que}{(string.IsNullOrEmpty(detalle) || cumple && args.Contains("--estres") ? "" : ": " + detalle)}");
}
void Igual<T>(string que, T esperado, T real) => Ok(que, Equals(esperado, real), Equals(esperado, real) ? null : $"esperaba <{esperado}> y salió <{real}>");

Console.WriteLine("Lógica");
{
    Igual("quita acentos", "Nandu coop", Perfil.Limpiar("Ñandú coop"));
    Igual("no deja colar otra orden", "a; quitb", Perfil.Limpiar("a\"; quit\r\nb"));
    Igual("las claves pierden los símbolos que el motor rompe", "abcde f", Perfil.Valido(" a%b;c\\d$e f "));
    Igual("la clave rcon no lleva espacios", "abc", Edicion.Mp.Ajustar("rconPassword", "a b;c"));
    var conSimbolos = new Perfil(); conSimbolos.Valores["g_password"] = "x;y%z";
    Igual("también las que vienen de un archivo", "xyz", conSimbolos.Valor("g_password"));
    Igual("quita códigos de color", "Hola", Servidor.SinColor("^1Ho^7la"));

    var p = Perfil.Importar("// nota\nseta sv_hostname \"Mi casa\"\nseta g_password \"\"\nseta rconpassword \"x1\"\nset SV_FPS 30\nseta sv_maxclients \"64\"\nseta sv_zombietime \"2\"\r\ncoopdevmap tram\r\n", "p");
    Igual("importa el nombre", "Mi casa", p.Valor("sv_hostname"));
    Igual("importa rcon sin importar mayúsculas", "x1", p.Valor("rconPassword"));
    Igual("importa valores sin comillas", "30", p.Valor("sv_fps"));
    Igual("importa el mapa", "tram", p.Mapa);
    Igual("coopdevmap activa trucos", true, p.Trucos);
    Igual("coopmap desactiva trucos", false, Perfil.Importar("coopmap dam", "p").Trucos);
    Ok("guarda lo que no conoce", p.Extras.ContainsKey("sv_zombietime") && !p.Extras.ContainsKey("sv_maxclients"));
    p.Valores["sv_hostname"] = "x\"\nquit";
    var cfg = p.GenerarCfg();
    Ok("el .cfg no permite inyectar líneas", cfg.Split("\r\n").All(l => l == "" || l.StartsWith("//") || Regex.IsMatch(l, "^set \\w+ \"[^\"]*\"$")));
    Ok("el .cfg no lleva opciones internas", !cfg.Contains('@') && !cfg.Contains("fs_"));
    var c = p.Copia("otro"); c.Valores["sv_fps"] = "20";
    Ok("copiar un perfil no toca el original", p.Valor("sv_fps") == "30" && c.Valores.ContainsKey("SV_FPS"));

    var d = JsonSerializer.Deserialize<Datos>("{\"Perfiles\":[{\"Nombre\":\"viejo\"}]}")!;
    Ok("abre perfiles de versiones anteriores", d.Perfiles[0].Nombre == "viejo" && d.Juego.Count == 0);
    d.Juego["cg_fov"] = "100"; d.TeclasJuego["K"] = "weapon 3";
    var j = d.CfgJuego(new Perfil());
    Ok("el .cfg del juego lleva ajustes y teclas", j.Contains("seta cg_fov \"100\"") && j.Contains("bind K \"weapon 3\"") && j.Contains("bind F1 \"god\"") && j.Contains("bind F13 "));
    var sin = new Perfil(); sin.Valores[Catalogo.Trucos] = "0";
    Ok("sin trucos no asigna sus teclas", !d.CfgJuego(sin).Contains("god"));

    var e = Edicion.Coop.Entradas;
    Igual("comandos del servidor", 63, e.Count(x => x.Servidor && x.Comando));
    Igual("variables del servidor", 289, e.Count(x => x.Servidor && !x.Comando));
    Igual("comandos del juego", 276, e.Count(x => !x.Servidor && x.Comando));
    Igual("variables del juego", 708, e.Count(x => !x.Servidor && !x.Comando));
    e = Edicion.Mp.Entradas;
    Igual("multijugador: comandos y variables", "59 338 245 671", $"{e.Count(x => x.Servidor && x.Comando)} {e.Count(x => x.Servidor && !x.Comando)} {e.Count(x => !x.Servidor && x.Comando)} {e.Count(x => !x.Servidor && !x.Comando)}");
    foreach (var ed in Edicion.Todas)
    {
        e = ed.Entradas;
        Ok($"{ed.Id}: la lista no lleva datos personales", !e.Any(x => Regex.IsMatch(x.Uso, @"\\|192\.168|" + Regex.Escape(Environment.UserName), RegexOptions.IgnoreCase)));
        foreach (var (nombre, ops, srv) in new[] { ("servidor", ed.Opciones, true), ("juego", ed.DeJuego, false) })
        {
            Igual($"{ed.Id}: opciones del {nombre} sin repetir", ops.Length, ops.Select(o => o.Cvar.ToLowerInvariant()).Distinct().Count());
            var faltan = ops.Where(o => o.Cvar[0] != '@' && !e.Any(x => x.Servidor == srv && !x.Comando && x.Nombre.Equals(o.Cvar, StringComparison.OrdinalIgnoreCase))).Select(o => o.Cvar).ToList();
            Ok($"{ed.Id}: cada botón del {nombre} existe en el motor", faltan.Count == 0, string.Join(", ", faltan));
            Ok($"{ed.Id}: valores iniciales válidos del {nombre}", ops.All(o => o.Defecto == "" || o.Lista == null || o.Lista.Any(l => l.Valor == o.Defecto)));
        }
        Ok($"{ed.Id}: cada opción tiene su página", ed.Opciones.All(o => ed.Paginas.Contains(o.Seccion)));
    }
    Igual("el cupo se ajusta a lo que admite cada motor", "8 1 64 20", string.Join(" ", Edicion.Coop.Ajustar("sv_maxcoopclients", "500"), Edicion.Coop.Ajustar("sv_maxcoopclients", "-3"), Edicion.Mp.Ajustar("sv_maxclients", "999"), Edicion.Mp.Ajustar("sv_maxclients", "20")));
    {
        string coop = ""; for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) if (Datos.EsCoop(dir.FullName)) { coop = dir.FullName; break; }
        if (coop == "") { Console.WriteLine("  (los juegos no están cerca: no se prueban los sonidos)"); goto sinJuegos; }
        var rtcw = Path.Combine(Directory.GetParent(coop)!.Parent!.FullName, "Return To Castle Wolfenstein");
        int Pico(byte[] w) { int m = 0, d = w.AsSpan().IndexOf("data"u8) + 8, fin = Math.Min(w.Length, d + BitConverter.ToInt32(w, d - 4)); for (int i = d; i + 1 < fin; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(w, i))); return m; }
        var real = Sonidos.Leer(coop, rtcw, "real", 1); var medio = Sonidos.Leer(coop, rtcw, "real", .5); var clasico = Sonidos.Leer(coop, rtcw, "clasico", 1);
        Ok("los 4 sonidos de RealRTCW se leen y son distintos del clásico", real.Count == 4 && clasico.Count == 4 && !real[Son.Aceptar].SequenceEqual(clasico[Son.Aceptar]));
        Ok("el volumen baja a la mitad", Math.Abs(Pico(medio[Son.Aceptar]) * 2.0 / Pico(real[Son.Aceptar]) - 1) < .02);
        double Fuerza(byte[] w)     // lo más fuerte que se oye en 20 ms
        {
            int d = w.AsSpan().IndexOf("data"u8) + 8, fin = Math.Min(w.Length, d + BitConverter.ToInt32(w, d - 4)); double mejor = 0;
            for (int i = d; i + 882 < fin; i += 882) { double t = 0; for (int k = 0; k < 882; k += 2) { double x = BitConverter.ToInt16(w, i + k); t += x * x; } mejor = Math.Max(mejor, Math.Sqrt(t / 441)); }
            return mejor;
        }
        double rReal = Fuerza(medio[Son.Encima]) / Fuerza(medio[Son.Aceptar]), rCla = Fuerza(clasico[Son.Encima]) / Fuerza(clasico[Son.Aceptar]);
        Ok("pasar por encima se oye claro, pero menos que pulsar", rReal is > .35 and < .75 && rCla is > .35 and < .75, $"{rReal:n2} y {rCla:n2}");
        Ok("aceptar, volver, pasar y denegado son sonidos distintos", real.Values.Select(w => Convert.ToHexString(w)).Distinct().Count() == 4);
        Ok("sin RealRTCW usa el sonido original", Sonidos.Leer(@"C:\no\existe", rtcw, "real", 1).Count == 4);
        Ok("sin juego o apagado, simplemente no suena", Sonidos.Leer("", "", "real", 1).Count == 0 && Sonidos.Leer(coop, rtcw, "no", 1).Count == 0 && !Sonidos.Tocar(Son.Aceptar));
        sinJuegos:;
    }
    Ok("el archivo de perfiles solo guarda lo tuyo", JsonSerializer.Serialize(new Datos { Perfiles = [new Perfil(), mp0()] }) is var js && js.Length < 3000 && !js.Contains("Ayuda"), null);
    static Perfil mp0() => new() { Edicion = "mp" };
    {
        var vdf = Path.Combine(Path.GetTempPath(), "panel_vdf.txt"); File.WriteAllText(vdf, "\"libraryfolders\"\n{\n \"0\"\n {\n  \"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n }\n \"1\" { \"path\" \"D:\\\\Juegos\" }\n}");
        Igual("lee las bibliotecas de Steam", @"C:\Program Files (x86)\Steam|D:\Juegos", string.Join("|", Rutas.LeerBibliotecas(vdf))); File.Delete(vdf);
        Ok("si el juego está en otro disco, la unión va con él", Rutas.Biblioteca(@"Q:\SteamLibrary\steamapps\common\RealRTCW\coop") == @"Q:\SteamLibrary\steamapps\common\RealRTCW\PanelRTCW\biblioteca");
    }
    {
        var x = new Perfil(); x.Valores["g_throwKnives"] = "-1"; var y = new Datos();
        x.Valores[Daga.Opcion] = "0";
        Ok("con cuchillos activos asigna la tecla de lanzar", y.CfgJuego(x).Contains("bind V \"+dropweapon\"") && !y.CfgJuego(new Perfil()).Contains("+dropweapon"));
        x.Valores["sv_cheats"] = "1"; x.AsignarTeclas = true;
        Ok("deja lista la orden de tener cuchillos", y.CfgJuego(x).Contains("set cuchillos \"give knife;") && y.CfgJuego(x).Contains("bind K \"vstr cuchillos\""));
        string T(Perfil q, string? derecho) => string.Join(" | ", y.TeclasCuchillo(q, derecho).Select(z => z.Tecla + "=" + z.Orden));
        x.Valores[Daga.Opcion] = "1";
        Ok("torretas: la lógica se carga por cualquiera de sus motivos", new Perfil { Valores = { [EnVivo.Opcion] = "0", [Daga.Torretas] = "0", [Catalogo.Trucos] = "1" } }.ConLogica && new Perfil { Valores = { [Daga.Torretas] = "1", [Catalogo.Trucos] = "0" } }.ConLogica && !new Perfil { Valores = { [EnVivo.Opcion] = "0", [Daga.Torretas] = "0", [Catalogo.Trucos] = "0" } }.ConLogica && !new Perfil { Edicion = "mp" }.ConLogica);
        Ok("torretas: van en la configuración del coop y en ninguna otra", new Perfil().GenerarCfg().Contains("set g_mg42Always \"1\"") && new Perfil { Valores = { [Daga.Torretas] = "0" } }.GenerarCfg().Contains("set g_mg42Always \"0\"") && !new Perfil { Edicion = "mp" }.GenerarCfg().Contains("g_mg42Always") && !new Perfil().GenerarCfg().Contains("set @"));
        { var c1 = new Perfil(); c1.Normalizar(); var m1 = new Perfil { Edicion = "mp" }; m1.Normalizar(); Ok("armas normales: F10 en el coop, y no aparece en el multijugador", c1.Teclas[Catalogo.ArmasNormales] == "F10" && !m1.Teclas.ContainsKey(Catalogo.ArmasNormales)); }
        Igual("daga: el botón derecho lanza y conserva lo que hacía", "V=+attack2 | MOUSE2=+attack2; +zoom", T(x, "+zoom"));
        Igual("daga: sin nada en el botón derecho deja el disparo alterno", "V=+attack2 | MOUSE2=+attack2; weapalt", T(x, null));
        Igual("daga: no toca el botón si ya lanza", "V=+attack2", T(x, "+attack2; weapalt"));
        Igual("daga: ni si es tu botón de disparar", "V=+attack2", T(x, "+attack"));
        Igual("sin cuchillos no asigna nada", "", T(new Perfil(), "weapalt"));
        x.Valores[Daga.Opcion] = "0"; Igual("daga apagada: la tecla del coop", "V=+dropweapon", T(x, "weapalt"));
        var dir = Path.Combine(Path.GetTempPath(), "PanelCoopDaga"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        string A(string n) => Path.Combine(dir, n); Directory.CreateDirectory(A("juego")); Directory.CreateDirectory(A("panel"));
        File.WriteAllText(A("juego/" + Daga.Dll), "del juego"); Memoria.CreateHardLink(A("panel/" + Daga.Dll), A("juego/" + Daga.Dll), 0);
        Ok("daga: con otra versión del coop no se usa", !Daga.Compatible(A("juego")));
        Daga.Poner(A("panel")); Daga.Poner(A("panel"));
        Ok("daga: pone la suya sin tocar la del juego", File.ReadAllText(A("juego/" + Daga.Dll)) == "del juego" && new FileInfo(A("panel/" + Daga.Dll)).Length > 500_000);
        File.WriteAllText(A("juego/" + Daga.Baneos), "viejo"); File.SetLastWriteTimeUtc(A("juego/" + Daga.Baneos), DateTime.UtcNow.AddHours(-1)); Daga.Igualar(A("juego"), A("panel"));
        Igual("daga: lleva tus baneos", "viejo", File.ReadAllText(A("panel/" + Daga.Baneos)));
        File.WriteAllText(A("panel/" + Daga.Baneos), "nuevo"); Daga.Igualar(A("juego"), A("panel"));
        Igual("daga: y los devuelve", "nuevo", File.ReadAllText(A("juego/" + Daga.Baneos))); Directory.Delete(dir, true);
    }
    {
        string P(double w, double h) { var (v, mw, mh) = Pantalla.Encajar(new(0, 0, w, h), 1180, 850, 980, 620); return FormattableString.Invariant($"{v.X},{v.Y} {v.Ancho}x{v.Alto} min {mw}x{mh}"); }
        Igual("pantalla grande: la ventana de siempre", "370,95 1180x850 min 980x620", P(1920, 1040));
        Igual("portátil de 1366x768: cabe entera", "93,0 1180x728 min 980x620", P(1366, 728));
        Igual("1920x1080 al 150 %: cabe entera", "50,0 1180x680 min 980x620", P(1280, 680));
        Igual("1366x768 al 125 %: baja también el mínimo", "0,0 1093x574 min 980x574", P(1093, 574));
        Igual("800x600: cabe entera", "0,0 800x560 min 800x560", P(800, 560));
        Ok("pantalla de prueba", Pantalla.Leer("1366x728", 0, 0) is { Ancho: 1366, Alto: 728 } && Pantalla.Leer("x", 0, 0) == null && Pantalla.Leer(null, 0, 0) == null);
    }
    {
        var dir = Path.Combine(Path.GetTempPath(), "PanelCoopBloque1"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        string A(string n) => Path.Combine(dir, n); foreach (var x in new[] { "coop/coopmain", "rtcw/Main" }) Directory.CreateDirectory(A(x));
        void Pk(string n) { using var z = System.IO.Compression.ZipFile.Open(A(n), System.IO.Compression.ZipArchiveMode.Create); z.CreateEntry("a"); }
        Pk("rtcw/Main/pak0.pk3"); Pk("rtcw/Main/sp_pak1.pk3"); Pk("coop/coopmain/sp_pak_coop1.pk3");
        Igual("juego completo: ningún aviso", 0, Contenido.Faltas(Edicion.Coop, A("coop"), A("rtcw")).Graves.Count);
        File.Delete(A("coop/coopmain/sp_pak_coop1.pk3")); File.WriteAllText(A("rtcw/Main/sp_pak1.pk3"), "PK roto");
        File.WriteAllText(A("rtcw/Main/z_voces.pk3"), "Rar!\u001a\u0007 lo que sea");
        var (f, otros) = Contenido.Faltas(Edicion.Coop, A("coop"), A("rtcw"));
        Ok("un RAR con nombre de .pk3 se explica aparte", otros is [var rar] && rar.Contains("z_voces.pk3 es un RAR"), string.Join(" | ", otros));
        Ok("avisa del que falta y del dañado", f.Count == 2 && f[0].StartsWith("Falta sp_pak_coop1") && f[1].Contains("sp_pak1.pk3 está dañado"), string.Join(" | ", f));
        Ok("carpeta normal: se puede escribir y no deja restos", Rutas.PuedeEscribir(A("coop/nueva/otra")) && Directory.GetFiles(A("coop")).Length == 0);
        Ok("ruta sin acentos: sirve aunque no exista", Servidor.Admite(A("coop/x/y"), A("coop")) && !Servidor.Admite(A("coop/ñandú"), A("rtcw")));
        var ex = Rutas.Explicar(new UnauthorizedAccessException(@"Access to the path 'D:\juegos\coop\panel_coop.cfg' is denied."));
        Ok("explica en español que falta permiso", ex.StartsWith("Windows no deja") && ex.EndsWith(@"D:\juegos\coop"), ex);
        Directory.Delete(dir, true);
    }
    Igual("destruction solo admite puntos de control", "7", Multijugador.Modo("mp_destruction", "5"));
    Igual("beach no admite puntos de control", "5", Multijugador.Modo("mp_beach", "7"));
    Igual("base admite el modo pedido", "7", Multijugador.Modo("mp_base", "7"));
    var mp = new Perfil { Edicion = "mp", Mapa = "mp_rocket" };
    var rot = Multijugador.CfgRotacion(mp).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    Ok("la rotación pasa por los 15 mapas y vuelve al primero", rot.Length == 16 && Edicion.Mp.Mapas.All(m => rot.Any(l => l.Contains($" map {m.Id};"))) && rot[14].Contains("panel_r0") && rot[15].Contains("vstr panel_r0") && rot.All(l => l.Length < 250));
    Ok("el .cfg del multijugador no permite inyectar líneas", mp.GenerarCfg().Split("\r\n").All(l => l == "" || l.StartsWith("//") || Regex.IsMatch(l, "^set \\w+ \"[^\"]*\"$")));
    d.JuegoMp["cg_fov"] = "111";
    Ok("los ajustes de cada juego no se mezclan", d.CfgJuego(mp).Contains("\"111\"") && !d.CfgJuego(new Perfil()).Contains("\"111\""));
    Ok("33 y 15 mapas sin repetir", Edicion.Mp.Mapas.Length == 15 && Catalogo.Mapas.Length == 33 && Catalogo.Mapas.DistinctBy(m => m.Id).Count() == 33);
    Ok("teclas de trucos sin repetir", Catalogo.Teclas.DistinctBy(t => t.Tecla).Count() == Catalogo.Teclas.Length);
}

await Estres.Contenidos(Ok);
await PruebasEt.Logica(Ok);
Varios.Logica(Ok);
PruebasMapa.Logica(Ok);
PruebasDatos.Logica(Ok);
PruebasNucleo.Logica(Ok);
PruebasIdioma.Logica(Ok);
await PruebasAgente.Logica(Ok);
await PruebasWeb.Logica(Ok);
if (args.Contains("--perfiles")) { detallado = true; foreach (var f in args.Where(File.Exists)) PruebasDatos.Comparar(Ok, f); }
if (args.Contains("--planos")) { detallado = true; PruebasMapa.Planos(Ok, args.SkipWhile(x => x != "--planos").Skip(1).FirstOrDefault(Directory.Exists)); }
if (args.Contains("--vivo")) { detallado = true; Memoria.FreeConsole(); bool todos = !args.Contains("--et") && !args.Contains("--coop") && !args.Contains("--mp"); await PruebasMapa.Motor(Ok, todos || args.Contains("--coop"), todos || args.Contains("--mp"), todos || args.Contains("--et")); return mal == 0 ? 0 : 1; }
if (args.Contains("--varios")) { detallado = true; Memoria.FreeConsole(); await Varios.Motor(Ok); }
if (args.Contains("--et"))
{
    detallado = true;
    if (Process.GetProcessesByName("etlded").Concat(Process.GetProcessesByName("etded")).Any()) Ok("Enemy Territory cerrado", false, "cierra el servidor antes de probar");
    else if (args.Contains("--jugar")) { Memoria.FreeConsole(); if (!args.Contains("--steam")) await PruebasEt.ConJuego(Ok, false); if (!args.Contains("--legacy")) await PruebasEt.ConJuego(Ok, true); }
    else { Memoria.FreeConsole(); if (!args.Contains("--steam")) await PruebasEt.Motor(Ok, false); if (!args.Contains("--legacy")) await PruebasEt.Motor(Ok, true); }
}
if (args.Contains("--estres")) { detallado = true; Console.WriteLine("\nArchivos dañados"); Estres.Archivos(Ok); }
int nm = Math.Max(Array.IndexOf(args, "--mapas"), Array.IndexOf(args, "--anadidos"));
if (args.Contains("--estres") || nm >= 0)
{
    if (Memoria.LibreGB() < MemoriaMinima || Process.GetProcesses().Any(x => x.ProcessName.StartsWith("RTCWCoop") || x.ProcessName.StartsWith("ioWolf"))) Ok("PC libre para probar", false, "cierra los juegos o libera memoria");
    else
    {
        detallado = true; Memoria.FreeConsole(); Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
        foreach (var ed in Edicion.Todas.Where(ed => !ed.EsEt && !(args.Contains("--coop") || args.Contains("--mp")) || args.Contains("--" + ed.Id)))
            if (nm < 0) await Estres.Motor(ed, Ok, args.Contains("--1") ? 1 : args.Contains("--2") ? 2 : 0);
            else await (args.Contains("--anadidos") ? (Func<Edicion, Action<string, bool, string?>, int, int, Task>)Estres.Anadidos : Estres.Mapas)(ed, Ok, args.Length > nm + 1 && int.TryParse(args[nm + 1], out var d0) ? d0 : 0, args.Length > nm + 2 && int.TryParse(args[nm + 2], out var c0) ? c0 : 99);
    }
}

if (conMotor)
{
    double libre = Memoria.LibreGB();
    if (libre < MemoriaMinima) Ok("memoria suficiente", false, $"solo {libre:n1} GB libres; cierra programas y repite");
    // Un servidor de coop abierto no estorba: aquí se usan otra carpeta y otro puerto, y no se cierra nada por nombre.
    else if (Process.GetProcesses().Any(x => x.ProcessName.StartsWith("RTCWCoop") && x.ProcessName != "RTCWCoopDED.x64" || x.ProcessName.StartsWith("ioWolf") || x.ProcessName == "WolfMP")) Ok("juego cerrado", false, "cierra el juego y el servidor antes de probar");
    else foreach (var ed in Edicion.Todas.Where(e => !e.EsEt)) if (!(args.Contains("--coop") || args.Contains("--mp")) || args.Contains("--" + ed.Id)) await ConMotor(ed);
}
Console.WriteLine($"\n{bien} bien, {mal} mal, {reloj.Elapsed.TotalSeconds:n1} s");
return mal == 0 ? 0 : 1;

async Task ConMotor(Edicion ed)
{
    Memoria.FreeConsole();   // para escribir en la consola del servidor no se puede tener otra propia
    Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;   // el servidor la hereda
    detallado = true;
    string coop = "";
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) if (Datos.EsCoop(dir.FullName)) { coop = dir.FullName; break; }
    var rtcw = Path.Combine(Directory.GetParent(coop)!.Parent!.FullName, "Return To Castle Wolfenstein");
    Juego.Ed = ed;
    var origen = ed.PorRcon ? Path.Combine(Path.GetDirectoryName(coop)!, "mp") : coop;
    // Copia con enlaces: no ocupa disco y tus configuraciones no se tocan.
    var raiz = Path.Combine(Path.GetTempPath(), "PanelCoopPruebas"); var falso = Path.Combine(raiz, "coop");
    if (Directory.Exists(raiz)) Directory.Delete(raiz, true);
    foreach (var sub in ed.PorRcon ? new[] { "", "Main", "omnibot", @"omnibot\with_lua" } : ["", "coopmain"])
    {
        Directory.CreateDirectory(Path.Combine(falso, sub));
        foreach (var f in Directory.GetFiles(Path.Combine(origen, sub)).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll" or ".pk3"))
            if (!Memoria.CreateHardLink(Path.Combine(falso, sub, Path.GetFileName(f)), f, 0)) File.Copy(f, Path.Combine(falso, sub, Path.GetFileName(f)));
    }
    if (ed.PorRcon)      // los bots guardan su configuración: van copiados de verdad
        foreach (var f in Directory.GetFiles(Path.Combine(origen, "omni-bot"), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".so")))
        {
            var a = Path.Combine(falso, Path.GetRelativePath(origen, f)); Directory.CreateDirectory(Path.GetDirectoryName(a)!); File.Copy(f, a);
        }
    using var s = new Servidor { CarpetaDatos = ed.PorRcon ? Path.Combine(raiz, "datos") : "" };
    Directory.CreateDirectory(Path.Combine(raiz, "datos", "Main"));
    Servidor.CarpetaBiblioteca = Path.Combine(raiz, "biblioteca");
    var escribe = ed.PorRcon ? Path.Combine(raiz, "datos", "Main") : Path.Combine(falso, "coopmain");
    var lineas = new List<string>(); int caidas = 0;
    s.Linea += l => { lock (lineas) lineas.Add(l); };
    s.Caida += _ => caidas++;
    List<string> Vistas(int desde) { lock (lineas) return lineas.Skip(desde).ToList(); }
    async Task<List<string>> Pedir(string orden, int ms = 500) { int n = Vistas(0).Count; s.Enviar(orden); await Task.Delay(ms + (ed.PorRcon ? 650 : 0)); return Vistas(n); }
    async Task<Dictionary<string, (string Marca, string Valor)>> Variables() =>
        (await Pedir("cvarlist", 1300)).Select(l => Regex.Match(l, Fila)).Where(m => m.Success).GroupBy(m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (g.First().Groups[1].Value, g.First().Groups[3].Value), StringComparer.OrdinalIgnoreCase);
    async Task<List<string>> Rechazadas(Func<string, Task<List<string>>> correr, IEnumerable<Entrada> vars, IReadOnlyDictionary<string, (string Marca, string Valor)> ahora, string archivo)
    {
        // Escribe en cada variable su mismo valor: comprueba que el motor la acepta sin alterar nada.
        File.WriteAllText(Path.Combine(archivo.Contains("juego") ? Path.Combine(falso, ed.Principal) : escribe, archivo), string.Join("\r\n", vars.Where(v => !v.Fija && ahora.ContainsKey(v.Nombre)).Select(v => $"set {v.Nombre} \"{ahora[v.Nombre].Valor}\"")) + "\r\necho FIN_PRUEBA\r\n", Encoding.Latin1);
        return (await correr("exec " + archivo)).Where(l => Regex.IsMatch(l, "read only|write protected|cheat protected|Unknown|FIN_PRUEBA")).ToList();
    }
    try
    {
        Console.WriteLine($"\n{ed.Nombre}: servidor real ({Memoria.LibreGB():n1} GB libres)");
        var p = new Perfil { Edicion = ed.Id, Mapa = ed.Mapas[ed.PorRcon ? 2 : 0].Id };
        p.Valores[Catalogo.Trucos] = "1"; p.Valores[ed.Cupo] = ed.PorRcon ? "12" : "5";
        if (ed.PorRcon) { p.Valores[Multijugador.Bots] = "1"; p.Valores[Multijugador.MaxBots] = "5"; p.Valores["g_userTimeLimit"] = "9"; p.Valores["g_userAxisRespawnTime"] = "3"; }
        var primero = ed.Mapas.First(m => m.Id == p.Mapa);
        p.Valores["net_port"] = "27983"; p.Valores["g_gravity"] = "500"; p.Valores["g_maxlives"] = "3"; if (!ed.PorRcon) { p.Valores["g_reinforce"] = "1"; p.Valores["g_throwKnives"] = "5"; }
        await s.Iniciar(falso, rtcw, p, primero);
        Ok("arranca", s.Estado == Estado.Encendido && s.Mapa == primero.Id, $"{reloj.Elapsed.TotalSeconds:n0} s");
        if (s.Estado != Estado.Encendido) return;
        if (!ed.PorRcon)
        {
            escribe = Path.Combine(Daga.Carpeta(Servidor.CarpetaBiblioteca), "coopmain");
            lock (lineas) Ok("carga el lanzamiento de RealRTCW desde la carpeta del panel", s.ConDaga && lineas.Any(l => l.Contains("Try loading dll file") && l.Contains("_daga")), lineas.FirstOrDefault(l => l.Contains("loading dll")));
            Ok("el archivo del juego sigue intacto", Daga.Compatible(Path.Combine(falso, "coopmain")));
        }

        var v = await Variables();
        var malas = ed.Opciones.Where(o => o.Cvar[0] != '@' && o.Cvar is not "g_gravity" && !(ed.PorRcon && o.Cvar == "rconPassword") && v.GetValueOrDefault(o.Cvar).Valor is var x && x != Perfil.Limpiar(p[o])).Select(o => $"{o.Cvar}={v.GetValueOrDefault(o.Cvar).Valor}").ToList();
        Ok($"las {ed.Opciones.Count(o => o.Cvar[0] != '@')} opciones llegan al motor", malas.Count == 0, malas.Count == 0 ? "" : string.Join(", ", malas.Take(12)));
        var nombres = ed.Entradas.Where(e => e.Servidor && !e.Comando && !e.Nombre.StartsWith("session") && !(ed.PorRcon && e.Nombre is "g_localTeamPref" or "g_podiumDist" or "g_podiumDrop" or "g_quadfactor" or "g_smoothClients" or "g_teamAutoJoin")).ToList();   // sessionN nace cuando alguien juega; las otras seis no existen con bots
        var ausentes = nombres.Where(e => !v.ContainsKey(e.Nombre)).Select(e => e.Nombre).ToList();
        Ok($"las {nombres.Count} variables existen", ausentes.Count == 0, string.Join(", ", ausentes.Take(12)));
        var cmds = (await Pedir("cmdlist", 900)).ToHashSet();
        ausentes = [.. ed.Entradas.Where(e => e.Servidor && e.Comando && e.Nombre != "bot" && !cmds.Contains(e.Nombre)).Select(e => e.Nombre)];
        Ok("los comandos del servidor existen", ausentes.Count == 0, string.Join(", ", ausentes.Take(12)));
        var no = await Rechazadas(o => Pedir(o, 1500), nombres, v, "prueba_vars.cfg");
        Ok("el motor acepta escribir todas las que no son de solo lectura", no is [var u] && u.Contains("FIN_PRUEBA"), string.Join(" | ", no.Take(8)));

        if (!ed.PorRcon)
        {
            async Task<bool> Vale(string c, string v) => (await Pedir(c)).Any(l => l.Contains($"\"{c}\" is:\"{v}\""));
            Ok("las torretas siempre listas llegan al servidor", s.ConLogica && await Vale("g_mg42Always", "1") && await Vale("g_knifeStyle", "1"));
            p.Valores[Daga.Torretas] = "0"; s.AplicarEnMarcha(p); await Task.Delay(600); Ok("y se apagan sin reiniciar", await Vale("g_mg42Always", "0")); p.Valores[Daga.Torretas] = "1"; s.AplicarEnMarcha(p); await Task.Delay(600); Ok("y se vuelven a encender", await Vale("g_mg42Always", "1"));
        }
        await Pedir("set g_password \"Clave 1_x-!\"");
        Ok("contraseña en vivo", (await Pedir("g_needpass")).Any(l => l.Contains("is:\"1\"")));
        Ok("banear IP", (await Pedir("banaddr 10.1.2.3")).Any(l => l.StartsWith("Added ban")) && (await Pedir("listbans")).Any(l => l.StartsWith("Ban #1")));
        Ok("quitar baneo", (await Pedir("bandel 1")).Any(l => l.StartsWith("Deleting ban")));
        Ok("mensaje a todos", (await Pedir("say hola prueba")).Any(l => l.Contains("console: hola prueba")));
        var raras = new List<string>();
        foreach (var o in new[] { "status", "serverinfo", "systeminfo", "path", "meminfo", "vminfo", "cvar_modified", "heartbeat", "dir maps bsp" })
            raras.AddRange((await Pedir(o, 250)).Where(l => l.StartsWith("Unknown command")));
        Ok("comandos de información", raras.Count == 0, raras.Count == 0 ? null : string.Join(", ", raras));
        var (cv, val) = ed.PorRcon ? ("g_gametype", "6") : ("g_gameskill", "3");
        s.Enviar($"set {cv} {val}"); s.Enviar("map_restart 0"); await Task.Delay(ed.PorRcon ? 4500 : 2500);
        bool cambio = false;     // con el PC ocupado, el mapa tarda más en volver
        for (int i = 0; i < 10 && !cambio; i++) { if (i > 0) await Task.Delay(1000); cambio = (await Pedir(cv)).Any(l => l.Contains($"is:\"{val}\"")); }
        Ok($"{cv} cambia al reiniciar el mapa", cambio);
        if (ed.PorRcon)
        {
            Ok("cambio de mapa en vivo", await s.CambiarMapaEnVivo(ed.Mapas.First(m => m.Id == "mp_depot"), p));
            await Task.Delay(1500); s.Enviar("vstr nextmap"); await Task.Delay(6500);
            Igual("la rotación pasa al siguiente", "mp_destruction", s.Mapa);
            Ok("y pone el modo que ese mapa admite", (await Pedir("g_gametype")).Any(l => l.Contains("is:\"7\"")));
            await s.CambiarMapaEnVivo(primero, p); for (int i = 0; i < 24 && s.Jugadores.Count < 5; i++) await Task.Delay(500);
            Ok("entran los bots pedidos", s.Jugadores.Count == 5, $"{s.Jugadores.Count}");
            await Pedir("set rconPassword \"\"");
            Ok("quitar la clave rcon no deja al panel sin control", (await Pedir("echo sigo")).Any(l => l == "sigo"));
        }

        if (conJuego) await ConJuego(falso, raiz, rtcw, s, Pedir, Rechazadas, ed);

        await s.Detener();
        Ok("se detiene sin caerse", s.Estado == Estado.Apagado && caidas == 0);
    }
    finally
    {
        if (s.Estado != Estado.Apagado) await s.Detener();
        await Task.Delay(500);
        try { Directory.Delete(raiz, true); } catch (IOException) { Console.WriteLine("  Quedó sin borrar: " + raiz); }
    }
}

async Task ConJuego(string falso, string raiz, string rtcw, Servidor s, Func<string, int, Task<List<string>>> pedir, Func<Func<string, Task<List<string>>>, IEnumerable<Entrada>, IReadOnlyDictionary<string, (string, string)>, string, Task<List<string>>> rechazadas, Edicion ed)
{
    Console.WriteLine($"\n{ed.Nombre}: tu juego en ventana ({Memoria.LibreGB():n1} GB libres)");
    var datosJuego = Juego.Prueba ?? "";
    if (datosJuego == "") { Ok("carpeta de prueba", false, "define la variable PANELCOOP_PRUEBA con una carpeta vacía"); return; }
    if (Memoria.LibreGB() < MemoriaMinima) { Ok("memoria suficiente", false); return; }
    Directory.CreateDirectory(datosJuego);
    if (ed.PorRcon) await pedir("set g_throwableKnives 5", 400);
    var d = new Datos(); d.AjustesDe(ed)["cg_fov"] = "95"; int antes = s.Jugadores.Count;
    File.WriteAllText(Path.Combine(falso, ed.Principal, Juego.Config), d.CfgJuego(new Perfil { Edicion = ed.Id }), Encoding.ASCII);
    File.WriteAllText(Path.Combine(falso, ed.Principal, Juego.Orden), "");
    var psi = new ProcessStartInfo(Path.Combine(falso, ed.ExeCliente)) { UseShellExecute = true, WorkingDirectory = falso };
    foreach (var a in new[] { "fs_steampath", rtcw, "fs_homepath", datosJuego, "logfile", "2", "r_fullscreen", "0", "r_mode", "3", "s_volume", "0", "s_musicvolume", "0", "in_nograb", "1", "com_maxfps", "30", "password", "Clave 1_x-!", "name", "Probador", "s_alDriver", ed.BibliotecaDeSonido! }.Chunk(2)) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(a[0]); psi.ArgumentList.Add(a[1]); }
    if (s.Mod != "") foreach (var a in new[] { "+set", "fs_game", s.Mod }) psi.ArgumentList.Add(a);
    foreach (var a in new[] { "+exec", Juego.Config, "+connect", "127.0.0.1:27983" }) psi.ArgumentList.Add(a);
    using var c = Process.Start(psi)!;
    try
    {
        List<string>? r = null; var t = Stopwatch.StartNew();
        while (t.Elapsed.TotalSeconds < 90 && !c.HasExited && (r = s.Jugadores.Count <= antes ? null : await Juego.Enviar(falso, ["cg_fov"])) == null) await Task.Delay(1000);
        Ok("entra con contraseña y recibe órdenes", r != null, $"{t.Elapsed.TotalSeconds:n0} s");
        if (r == null) return;
        Ok("aplica los ajustes guardados", r.Any(l => l.Contains("is:\"95\"")));
        var cm = (await Juego.Enviar(falso, ["cmdlist"], 1000) ?? []).ToHashSet();
        var faltan = ed.Entradas.Where(e => !e.Servidor && e.Comando && !cm.Contains(e.Nombre)).Select(e => e.Nombre).ToList();
        Ok("los comandos del juego existen", faltan.Count == 0, string.Join(", ", faltan.Take(12)));
        var v = (await Juego.Enviar(falso, ["cvarlist"], 1800) ?? []).Select(l => Regex.Match(l, Fila)).Where(m => m.Success).GroupBy(m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (g.First().Groups[1].Value, g.First().Groups[3].Value), StringComparer.OrdinalIgnoreCase);
        var vars = ed.Entradas.Where(e => !e.Servidor && !e.Comando).ToList();
        faltan = [.. vars.Where(e => !v.ContainsKey(e.Nombre) && !e.Nombre.StartsWith("s_al") && e.Nombre != "s_useOpenAL" && !e.Detalle.Contains('G')).Select(e => e.Nombre)];
        Ok($"las {vars.Count} variables del juego existen", faltan.Count == 0, string.Join(", ", faltan.Take(60)));
        var no = await rechazadas(async o => await Juego.Enviar(falso, [o], 2000) ?? [], vars, v, "prueba_juego.cfg");
        Ok("tu juego acepta escribir todas las que no son de solo lectura", no is [var u] && u.Contains("FIN_PRUEBA"), string.Join(" | ", no.Take(8)));
        await Juego.Enviar(falso, [ed.PorRcon ? "team red" : "team allies"]);
        // En el multijugador se reaparece por oleadas y los trucos exigen estar vivo.
        bool Dios(string l) => Regex.IsMatch(l, "godmode (ON|ACTIVO)");      // el multijugador lo traduce
        r = [];
        for (int i = 0; i < 12 && !r.Any(l => Dios(l)); i++) { if (i > 0) await Task.Delay(2500); r = await Juego.Enviar(falso, ["god"], 700) ?? []; }
        Ok("truco modo dios", r.Any(Dios), r.Any(Dios) ? null : string.Join(" | ", r.Take(5)));
        var lanzar = ed.PorRcon ? "dropweapon" : "attack2";
        foreach (var x in new[] { "r_toneMap", "r_autoExposure" }) await Juego.Enviar(falso, [x + " 0"]);
        await Juego.Enviar(falso, ["vstr cuchillos"], 9000);
        var lanza = new List<string>();
        for (int i = 0; i < 3; i++) { lanza.AddRange(await Juego.Enviar(falso, ["+" + lanzar], 400) ?? []); lanza.AddRange(await Juego.Enviar(falso, ["-" + lanzar], 1000) ?? []); }
        Ok("lanza cuchillos", lanza.Any(l => l.Contains("Knives left")) || s.ConDaga, string.Join(" | ", lanza.Take(6)));
        r.AddRange(await Juego.Enviar(falso, ["noclip", "notarget", "give all"], 1200) ?? []);
        foreach (var x in new[] { "noclip ON", "notarget ON" }) Ok("truco " + x, r.Any(l => l.Contains(x)), r.Any(l => l.Contains(x)) ? null : string.Join(" | ", r.Take(5)));
        var num = (await pedir("status", 700)).Select(l => Regex.Match(l, @"^\s*(\d+)\s.*Probador")).FirstOrDefault(m => m.Success)?.Groups[1].Value;
        Ok("encuentra el número del jugador", num != null);
        var b = await pedir("banaddr " + num, 1200);
        Ok("banear a un jugador conectado", b.Any(l => l.StartsWith("Added ban")), string.Join(" | ", b.Take(3)));
    }
    finally
    {
        if (!c.HasExited) { c.CloseMainWindow(); if (!c.WaitForExit(6000)) c.Kill(); }
    }
}

static class Memoria
{
    [DllImport("kernel32")] public static extern bool FreeConsole();
    [StructLayout(LayoutKind.Sequential)] struct Estado { public uint Largo, Carga; public ulong Total, Libre, a, b, c, d, e; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Estado e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern bool CreateHardLink(string nuevo, string existente, IntPtr nada);
    public static double LibreGB() { var e = new Estado { Largo = 64 }; GlobalMemoryStatusEx(ref e); return e.Libre / 1073741824.0; }
}
