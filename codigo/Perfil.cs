// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PanelCoop;

public class Perfil
{
    public string Nombre { get; set; } = "Mi servidor";
    public string Edicion { get; set; } = "coop";
    public string Mapa { get; set; } = "escape1";
    public Dictionary<string, string> Valores { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Extras { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Teclas { get; set; } = Catalogo.Teclas.ToDictionary(t => t.Cmd, t => t.Tecla);
    public bool AsignarTeclas { get; set; } = true;
    public string RedCliente { get; set; } = "";
    public string DireccionPublica { get; set; } = "";
    /// <summary>Dirección de este PC para la descarga rápida; vacía = la elige el panel.</summary>
    public string DireccionWeb { get; set; } = "";
    public bool Relanzar { get; set; } = true;
    /// <summary>Carpeta de datos de su servidor; ver Lugares.Separar.</summary>
    public int Espacio { get; set; }

    public string this[Opcion o]
    {
        get => !Valores.TryGetValue(o.Cvar, out var v) ? o.Defecto : o.Cvar == "rconPassword" ? ValidaRcon(v) : o.Tipo is Tipo.Texto or Tipo.Clave ? Valido(v) : v;
        set => Valores[o.Cvar] = value;
    }
    public string Valor(string cvar) => this[Ed.Opciones.First(o => o.Cvar == cvar)];
    [System.Text.Json.Serialization.JsonIgnore] public Edicion Ed => PanelCoop.Edicion.De(Edicion);
    [System.Text.Json.Serialization.JsonIgnore] public bool Bots => Ed.PorRcon && Valor(Multijugador.Bots) == "1";
    [System.Text.Json.Serialization.JsonIgnore] public bool Trucos => Valor(Catalogo.Trucos) == "1";

    [System.Text.Json.Serialization.JsonIgnore] public bool LanzaCuchillos => Ed.EsEt ? false : Ed.EsMp ? Bots && Valor("g_throwableKnives") != "0" : Valor("g_throwKnives") != "0";
    [System.Text.Json.Serialization.JsonIgnore] public bool ConDaga => !Ed.PorRcon && LanzaCuchillos && Valor(Daga.Opcion) == "1";
    [System.Text.Json.Serialization.JsonIgnore] public bool ConTorretas => !Ed.PorRcon && Valor(Daga.Torretas) == "1";
    /// <summary>Hace falta la lógica del panel. Con trucos también, por "Armas normales".</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool ConLogica => !Ed.PorRcon && (ConDaga || ConTorretas || ConMapa || Trucos);
    [System.Text.Json.Serialization.JsonIgnore] public bool ConMapa => Valor(EnVivo.Opcion) == "1";

    public Perfil Copia(string nombre)
    {
        var p = JsonSerializer.Deserialize<Perfil>(JsonSerializer.Serialize(this))!;
        p.Nombre = nombre; p.Espacio = 0;
        p.Normalizar();
        return p;
    }
    /// <summary>El JSON pierde el comparador sin mayúsculas/minúsculas; aquí se repone.</summary>
    public void Normalizar()
    {
        // El archivo puede venir editado a mano o dañado: nunca debe impedir que el panel abra.
        Valores = Sano(Valores); Extras = Sano(Extras);
        Edicion = PanelCoop.Edicion.De(Edicion).Id;
        if (string.IsNullOrWhiteSpace(Nombre)) Nombre = "Sin nombre";
        if (string.IsNullOrWhiteSpace(Mapa)) Mapa = Ed.MapaInicial;
        RedCliente = Catalogo.RedCliente.Any(r => r.Id == RedCliente) ? RedCliente : "";
        if (Espacio is < 2 or > 999) Espacio = 0;
        DireccionPublica ??= ""; DireccionWeb ??= "";
        Teclas = Sano(Teclas);
        // Un perfil de Enemy Territory nace con las teclas del coop, que ahí ya tienen uso.
        if (Ed.EsEt && Teclas.ContainsKey(Catalogo.DarCuchillos)) Teclas.Clear();
        foreach (var t in Ed.Trucos) Teclas.TryAdd(t.Cmd, t.Tecla);
    }
    /// <summary>Quita valores nulos y claves repetidas (gana la última).</summary>
    public static Dictionary<string, string> Sano(Dictionary<string, string>? d)
    {
        var limpio = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in d ?? []) if (v != null) limpio[k] = v;
        return limpio;
    }

    /// <summary>Quita acentos y caracteres que romperían una orden de la consola.</summary>
    public static string Limpiar(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c is >= ' ' and <= '~' and not '"') sb.Append(c);
        return sb.ToString();
    }

    /// <summary>
    /// Para claves y nombres: además quita los símbolos que el motor cambia o rechaza al enviarlos por la red.
    /// Con ellos la clave se guardaría bien, pero nadie podría entrar.
    /// </summary>
    public static string Valido(string s) => string.Concat(Limpiar(s).Where(c => c is not ('%' or ';' or '\\' or '$'))).Trim();

    /// <summary>Al leer una orden rcon, el motor corta la clave en el primer espacio.</summary>
    public static string ValidaRcon(string s) => Valido(s).Replace(" ", "");

    public string GenerarCfg()
    {
        var sb = new StringBuilder("// Generado por Panel Coop. Se reescribe en cada inicio: no lo edites a mano.\r\n");
        foreach (var o in Ed.Opciones.Where(o => !o.Arranque && o.Cvar[0] != '@'))
            sb.Append($"set {o.Cvar} \"{Limpiar(this[o])}\"\r\n");
        foreach (var (k, v) in Extras) sb.Append($"set {k} \"{Limpiar(v)}\"\r\n");
        if (!Ed.PorRcon) foreach (var o in Daga.Ordenes(this)) sb.Append(o + "\r\n");
        if (Ed.PorRcon) sb.Append($"set g_gametype \"{Ed.Modo(Mapa, Valor("g_gametype"))}\"\r\n").Append(Ed.CfgRotacion(this));
        return sb.ToString();
    }

    /// <summary>Lee un server.cfg escrito a mano sin modificarlo.</summary>
    public static Perfil Importar(string texto, string nombre, string edicion = "coop")
    {
        var p = new Perfil { Nombre = nombre, Edicion = edicion };
        p.Mapa = p.Ed.MapaInicial;
        p.Valores["dedicated"] = "2";
        foreach (var linea in texto.Split('\n').Select(l => l.Trim()))
        {
            var m = Regex.Match(linea, @"^set[aus]?\s+(\w+)\s+(?:""([^""]*)""|(\S+))", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string k = m.Groups[1].Value, v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                if (p.Ed.Opciones.FirstOrDefault(o => o.Cvar.Equals(k, StringComparison.OrdinalIgnoreCase)) is { } o) p.Valores[o.Cvar] = v;
                else if (k.ToLowerInvariant() is not ("sv_maxclients" or "sv_cheats" or "com_soundmegs")) p.Extras[k] = v;
                continue;
            }
            m = Regex.Match(linea, @"^(coopdevmap|spdevmap|devmap|coopmap|spmap|map)\s+(\w+)", RegexOptions.IgnoreCase);
            if (m.Success) { p.Mapa = m.Groups[2].Value.ToLowerInvariant(); p.Valores[Catalogo.Trucos] = m.Groups[1].Value.Contains("dev", StringComparison.OrdinalIgnoreCase) ? "1" : "0"; }
        }
        return p;
    }
}

public class Datos
{
    public string CarpetaCoop { get; set; } = "";
    public string CarpetaMp { get; set; } = "";
    public string CarpetaRtcw { get; set; } = "";
    /// <summary>Enemy Territory de Steam y, si está, ET: Legacy.</summary>
    public string CarpetaEt { get; set; } = "";
    public string CarpetaEtl { get; set; } = "";
    /// <summary>Usar el servidor original aunque esté ET: Legacy.</summary>
    public bool EtDeSteam { get; set; }
    /// <summary>Con qué Enemy Territory se entra a jugar: "legacy" o el de Steam.</summary>
    public string EtJuego { get; set; } = "";
    /// <summary>Entrar al multijugador con el WolfMP.exe de 2001 en lugar del moderno.</summary>
    public bool ClienteClasico { get; set; }
    /// <summary>Sonido de los botones: "real", "clasico" o "no".</summary>
    public string Sonido { get; set; } = "real";
    public string Volumen { get; set; } = "0.5";
    public bool SonidoEncima { get; set; } = true;
    /// <summary>Mapas añadidos que ya se mostraron: lo demás sale marcado como nuevo.</summary>
    public HashSet<string> Vistos { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public double NivelVolumen => double.TryParse(Volumen, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0, 1) : .5;
    public string Actual { get; set; } = "";
    public string Edicion { get; set; } = "coop";
    /// <summary>Último perfil usado en cada juego.</summary>
    public Dictionary<string, string> UltimoPerfil { get; set; } = [];
    public List<Perfil> Perfiles { get; set; } = [];
    /// <summary>Ajustes y teclas del juego de este PC; no dependen del perfil del servidor.</summary>
    public Dictionary<string, string> Juego { get; set; } = [];
    public Dictionary<string, string> TeclasJuego { get; set; } = [];
    public Dictionary<string, string> JuegoMp { get; set; } = [];
    public Dictionary<string, string> TeclasMp { get; set; } = [];
    public Dictionary<string, string> JuegoEt { get; set; } = [];
    public Dictionary<string, string> TeclasEt { get; set; } = [];
    public Dictionary<string, string> AjustesDe(Edicion e) => e.EsEt ? JuegoEt : e.EsMp ? JuegoMp : Juego;
    public Dictionary<string, string> TeclasDe(Edicion e) => e.EsEt ? TeclasEt : e.EsMp ? TeclasMp : TeclasJuego;

    /// <summary>Tecla para lanzar el cuchillo; el juego no la trae asignada.</summary>
    public string TeclaCuchillo { get; set; } = "V";

    /// <param name="derecho">Lo que hace ahora el botón derecho en el juego de esta persona.</param>
    public IEnumerable<(string Tecla, string Orden)> TeclasCuchillo(Perfil p, string? derecho)
    {
        if (!p.LanzaCuchillos) yield break;
        yield return (TeclaCuchillo, p.ConDaga ? Daga.Lanzar : Catalogo.Lanzar);
        if (p.ConDaga && Daga.Bind(derecho) is { } b) yield return (Daga.Boton, Perfil.Limpiar(b));
    }

    public string CfgJuego(Perfil p)
    {
        var sb = new StringBuilder("// Generado por Panel Coop al entrar a jugar.\r\n");
        foreach (var (k, v) in AjustesDe(p.Ed)) sb.Append($"seta {k} \"{Perfil.Limpiar(v)}\"\r\n");
        if (p.Trucos && p.AsignarTeclas) foreach (var (c, t) in p.Teclas) sb.Append($"bind {t} \"{Perfil.Limpiar(c)}\"\r\n");
        if (!p.Ed.EsEt) sb.Append($"set cuchillos \"{Catalogo.OrdenCuchillos}\"\r\n");
        foreach (var (t, c) in TeclasCuchillo(p, PanelCoop.Juego.Teclas().GetValueOrDefault(Daga.Boton))) sb.Append($"bind {t} \"{c}\"\r\n");
        foreach (var (t, c) in TeclasDe(p.Ed)) sb.Append($"bind {t} \"{Perfil.Limpiar(c)}\"\r\n");
        return sb.Append($"bind {PanelCoop.Juego.TeclaViva} \"exec {PanelCoop.Juego.Orden}\"\r\n").ToString();
    }

    /// <summary>Carpeta de perfiles.json; las pruebas la cambian.</summary>
    public static string Carpeta = Rutas.Datos;
    static string Ruta => Path.Combine(Carpeta, "perfiles.json");

    public static Datos Cargar()
    {
        Datos d = new();
        // Al pasar de la versión suelta a la instalada, se traen los perfiles que ya tenías.
        if (Rutas.Instalado && !File.Exists(Ruta) && Path.Combine(Rutas.Buscar(@"RealRTCW\coop", EsCoop), "PanelCoop", "perfiles.json") is var antes && File.Exists(antes)) File.Copy(antes, Ruta);
        if (File.Exists(Ruta))
            try { d = JsonSerializer.Deserialize<Datos>(File.ReadAllText(Ruta)) ?? new(); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException) { d = new(); File.Copy(Ruta, Ruta + ".danado", true); }
        d.CarpetaCoop ??= ""; d.CarpetaMp ??= ""; d.CarpetaRtcw ??= ""; d.CarpetaEt ??= ""; d.CarpetaEtl ??= ""; d.Actual ??= "";
        d.Juego = Perfil.Sano(d.Juego); d.JuegoMp = Perfil.Sano(d.JuegoMp); d.TeclasJuego = Perfil.Sano(d.TeclasJuego); d.TeclasMp = Perfil.Sano(d.TeclasMp); d.JuegoEt = Perfil.Sano(d.JuegoEt); d.TeclasEt = Perfil.Sano(d.TeclasEt); d.UltimoPerfil = Perfil.Sano(d.UltimoPerfil);
        d.Edicion = PanelCoop.Edicion.De(d.Edicion).Id;
        d.Vistos = [.. (d.Vistos ?? []).Where(v => v != null)];
        if (!Regex.IsMatch(d.TeclaCuchillo ?? "", "^(F1?[0-9]|[A-Z0-9])$")) d.TeclaCuchillo = "V";
        if (d.Sonido is not ("real" or "clasico" or "no")) d.Sonido = "real";
        if (d.Volumen is not ("0.25" or "0.5" or "0.9")) d.Volumen = "0.5";
        d.Perfiles = [.. (d.Perfiles ?? []).Where(p => p != null)];
        foreach (var p in d.Perfiles) p.Normalizar();
        foreach (var g in d.Perfiles.GroupBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
            foreach (var p in g.Skip(1)) { int i = 2; while (d.Perfiles.Any(x => x.Nombre.Equals($"{g.Key} {i}", StringComparison.OrdinalIgnoreCase))) i++; p.Nombre = $"{g.Key} {i}"; }
        if (!EsCoop(d.CarpetaCoop))
        {
            d.CarpetaCoop = Rutas.Buscar(@"RealRTCW\coop", EsCoop);
        }
        if (!EsRtcw(d.CarpetaRtcw)) d.CarpetaRtcw = BuscarRtcw(d.CarpetaCoop);
        if (!PanelCoop.Edicion.Mp.Valida(d.CarpetaMp))
        {
            var mp = d.CarpetaCoop == "" ? "" : Path.Combine(Path.GetDirectoryName(d.CarpetaCoop.TrimEnd('\\'))!, "mp");
            d.CarpetaMp = PanelCoop.Edicion.Mp.Valida(mp) ? mp : "";
        }
        if (!EtLegacy.EsJuego(d.CarpetaEt)) d.CarpetaEt = Rutas.Buscar("Wolfenstein Enemy Territory", EtLegacy.EsJuego) is { Length: > 0 } et ? et : Rutas.Programas("Wolfenstein - Enemy Territory", EtLegacy.EsJuego);
        if (!EtLegacy.Es(d.CarpetaEtl)) d.CarpetaEtl = EtLegacy.Es(EtLegacy.Carpeta) ? EtLegacy.Carpeta : Rutas.Programas("ETLegacy", EtLegacy.Es);
        if (d.Perfiles.All(p => p.Edicion != "et"))
        {
            var amigos = new Perfil { Nombre = "ET con amigos", Edicion = "et", Mapa = "oasis" }; var bots = new Perfil { Nombre = "ET contra bots", Edicion = "et", Mapa = "oasis" };
            bots.Valores[Multijugador.Bots] = "1";
            foreach (var p in new[] { amigos, bots }) { while (d.Perfiles.Any(x => x.Nombre.Equals(p.Nombre, StringComparison.OrdinalIgnoreCase))) p.Nombre += " 2"; p.Normalizar(); d.Perfiles.Add(p); }
        }
        if (d.Perfiles.All(p => p.Edicion != "mp"))
        {
            var clasico = new Perfil { Nombre = "Clásico", Edicion = "mp", Mapa = "mp_beach" };
            var bots = new Perfil { Nombre = "Contra bots", Edicion = "mp", Mapa = "mp_beach" };
            bots.Valores[Multijugador.Bots] = "1";
            foreach (var p in new[] { clasico, bots })
            {
                while (d.Perfiles.Any(x => x.Nombre.Equals(p.Nombre, StringComparison.OrdinalIgnoreCase))) p.Nombre += " MP";
                d.Perfiles.Add(p);
            }
        }
        if (d.Perfiles.All(p => p.Edicion != "coop"))
        {
            var cfg = Path.Combine(d.CarpetaCoop, "coopmain", "server.cfg");
            if (d.CarpetaCoop != "" && File.Exists(cfg)) d.Perfiles.Add(Perfil.Importar(File.ReadAllText(cfg), "Mi server.cfg"));
            var amigos = new Perfil { Nombre = "Con amigos" };
            amigos.Valores[Catalogo.Trucos] = "0"; amigos.Valores["g_gameskill"] = "2";
            var trucos = new Perfil { Nombre = "Con trucos" };
            trucos.Valores["g_throwKnives"] = "-1";
            foreach (var p in new[] { amigos, trucos })
            {
                while (d.Perfiles.Any(x => x.Nombre.Equals(p.Nombre, StringComparison.OrdinalIgnoreCase))) p.Nombre += " Coop";
                p.Normalizar(); d.Perfiles.Add(p);
            }
            d.Perfiles = [.. d.Perfiles.OrderBy(p => p.Edicion)];
        }
        if (d.Perfiles.All(p => p.Nombre != d.Actual)) d.Actual = d.Perfiles[0].Nombre;
        return d;
    }
    public void Guardar()
    {
        var tmp = Ruta + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, Ruta, true);
    }
    public static bool EsCoop(string d) => d != "" && File.Exists(Path.Combine(d, "RTCWCoopDED.x64.exe"));
    public static bool EsRtcw(string d) => d != "" && File.Exists(Path.Combine(d, "Main", "pak0.pk3"));
    static string BuscarRtcw(string coop)
    {
        for (var dir = coop == "" ? null : new DirectoryInfo(coop); dir != null; dir = dir.Parent)
        {
            var c = Path.Combine(dir.FullName, "Return To Castle Wolfenstein");
            if (EsRtcw(c)) return c;
        }
        return Rutas.Buscar("Return To Castle Wolfenstein", EsRtcw);
    }
}
