// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PanelCoop;

public class Perfil
{
    /// <summary>No cambia aunque se cambie el nombre.</summary>
    public string Id { get; set; } = "";
    public string Nombre { get; set; } = Tr("Mi servidor");
    public string Edicion { get; set; } = PanelCoop.Edicion.Primera.Id;
    public string Mapa { get; set; } = PanelCoop.Edicion.Primera.MapaInicial;
    public Dictionary<string, string> Valores { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Extras { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Teclas de los trucos; si no se ha dicho nada, las que propone el juego.</summary>
    public Dictionary<string, string> Teclas { get => teclas ??= Ed.Trucos.ToDictionary(t => t.Cmd, t => t.Tecla); set => teclas = value; }
    Dictionary<string, string>? teclas;
    public bool AsignarTeclas { get; set; } = true;
    public string RedCliente { get; set; } = "";
    public string DireccionPublica { get; set; } = "";
    /// <summary>Dirección de este PC para la descarga rápida; vacía = la elige el panel.</summary>
    public string DireccionWeb { get; set; } = "";
    public bool Relanzar { get; set; } = true;
    /// <summary>Carpeta de datos de su servidor; ver Lugares.Separar.</summary>
    public int Espacio { get; set; }
    /// <summary>Contraseñas que había y no se pudieron leer en este PC: hasta reponerlas, el servidor quedaría abierto sin querer.</summary>
    public HashSet<string> Perdidas { get; set; } = [];
    /// <summary>Lo que haya escrito una versión más nueva se conserva.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Otros { get; set; }

    public string this[Opcion o]
    {
        get => !Valores.TryGetValue(o.Cvar, out var v) ? o.Defecto : o.Cvar == "rconPassword" ? Corto(ValidaRcon(v)) : o.Tipo is Tipo.Texto or Tipo.Clave ? Corto(Valido(v)) : o.Cvar == PanelCoop.Edicion.Reservados ? Ed.Ajustar(o.Cvar, v) : v;
        set => Valores[o.Cvar] = value;
    }
    /// <summary>Un texto de 256 letras o más, que puede venir de un .cfg importado, impide al motor cargar cualquier mapa.</summary>
    static string Corto(string s) => s.Length > 200 ? s[..200] : s;
    public string Valor(string cvar) => this[Ed.Opciones.First(o => o.Cvar == cvar)];
    [System.Text.Json.Serialization.JsonIgnore] public Edicion Ed => PanelCoop.Edicion.De(Edicion);
    /// <summary>Una opción que quizá este juego no tenga.</summary>
    public bool Activa(string cvar) => Ed.Opciones.FirstOrDefault(o => o.Cvar == cvar) is { } o && this[o] == "1";
    [JsonIgnore] public bool Bots => Activa(Comunes.Bots);
    [JsonIgnore] public bool Trucos => Activa(Comunes.Trucos);
    [JsonIgnore] public bool ConMapa => Activa(EnVivo.Opcion);

    public Perfil Copia(string nombre)
    {
        var p = JsonSerializer.Deserialize<Perfil>(JsonSerializer.Serialize(this))!;
        p.Nombre = nombre; p.Espacio = 0; p.Id = "";
        p.Normalizar();
        return p;
    }
    /// <summary>El JSON pierde el comparador sin mayúsculas/minúsculas; aquí se repone.</summary>
    public void Normalizar()
    {
        // El archivo puede venir editado a mano o dañado: nunca debe impedir que el panel abra.
        if (!Guid.TryParseExact(Id, "N", out _)) Id = Guid.NewGuid().ToString("N");
        Valores = Sano(Valores); Extras = Sano(Extras); Perdidas = [.. (Perdidas ?? []).Where(v => v != null)];
        // El nombre de una variable se escribe tal cual en el .cfg: uno raro colaría otra orden.
        foreach (var k in Extras.Keys.Where(k => !Regex.IsMatch(k, @"^\w+$")).ToList()) Extras.Remove(k);
        if (Mapa != null && !Regex.IsMatch(Mapa, @"^[\w\-+]+$")) Mapa = "";
        Edicion = PanelCoop.Edicion.De(Edicion).Id;
        if (string.IsNullOrWhiteSpace(Nombre)) Nombre = Tr("Sin nombre");
        if (string.IsNullOrWhiteSpace(Mapa)) Mapa = Ed.MapaInicial;
        RedCliente = Comunes.RedCliente.Any(r => r.Id == RedCliente) ? RedCliente : "";
        if (Espacio is < 2 or > 999) Espacio = 0;
        DireccionPublica ??= ""; DireccionWeb ??= "";
        Teclas = Sano(Teclas);
        Ed.Arreglar(this);
        // Lo que se lee al abrir el motor tiene que ser uno de los valores con los que puede arrancar.
        foreach (var o in Ed.Opciones.Where(o => o.Arranque && o.Lista != null && Valores.TryGetValue(o.Cvar, out var v) && o.Lista.All(x => x.Valor != v))) Valores.Remove(o.Cvar);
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

    /// <summary>Los textos de fábrica que verán los demás (nombre del servidor, mensajes), en el idioma de quien lo crea.</summary>
    public void Estrenar() { foreach (var o in Ed.Opciones.Where(o => o.Tipo == Tipo.Texto && Tr(o.Defecto) != o.Defecto && !Valores.ContainsKey(o.Cvar))) Valores[o.Cvar] = Tr(o.Defecto); }

    public string GenerarCfg()
    {
        var sb = new StringBuilder("// Generado por Panel Coop. Se reescribe en cada inicio: no lo edites a mano.\r\n");
        foreach (var o in Ed.Opciones.Where(o => !o.Arranque && o.Cvar[0] != '@'))
            sb.Append($"set {o.Cvar} \"{Limpiar(this[o])}\"\r\n");
        foreach (var (k, v) in Extras) sb.Append($"set {k} \"{Limpiar(v)}\"\r\n");
        return sb.Append(Ed.CfgPropio(this)).ToString();
    }

    /// <summary>Lee un server.cfg escrito a mano sin modificarlo.</summary>
    public static Perfil Importar(string texto, string nombre, string? edicion = null)
    {
        var p = new Perfil { Nombre = nombre, Edicion = edicion ?? PanelCoop.Edicion.Primera.Id };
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
            m = Regex.Match(linea, $@"^({p.Ed.OrdenesDeMapa})\s+(\w+)", RegexOptions.IgnoreCase);
            if (m.Success) { p.Mapa = m.Groups[2].Value.ToLowerInvariant(); p.Valores[Comunes.Trucos] = m.Groups[1].Value.Contains("dev", StringComparison.OrdinalIgnoreCase) ? "1" : "0"; }
        }
        return p;
    }
}

/// <summary>
/// perfiles.json. Lo que es de un juego concreto (sus carpetas, sus ajustes, sus teclas) no tiene aquí una propiedad: se guarda
/// con el nombre que diga su adaptador, en el mismo archivo y con el mismo formato de siempre.
/// </summary>
public class Datos : IJsonOnSerializing
{
    /// <summary>Versión del formato de perfiles.json. Las publicadas hasta la 2.2.1 no la escribían.</summary>
    public const int EsquemaActual = 2;
    public int Esquema { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Otros { get; set; }
    readonly Dictionary<string, Dictionary<string, string>> tablas = [];

    /// <summary>Un dato de un juego, por su nombre en el archivo.</summary>
    public string Dato(string clave, string defecto = "") => Otros != null && Otros.TryGetValue(clave, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : defecto;
    public bool Si(string clave) => Otros != null && Otros.TryGetValue(clave, out var v) && v.ValueKind == JsonValueKind.True;
    public void Poner(string clave, string valor) => (Otros ??= [])[clave] = JsonSerializer.SerializeToElement(valor);
    public void Poner(string clave, bool valor) => (Otros ??= [])[clave] = JsonSerializer.SerializeToElement(valor);
    /// <summary>Un grupo de valores que se puede modificar: se guarda con lo demás.</summary>
    public Dictionary<string, string> Tabla(string clave)
    {
        if (tablas.TryGetValue(clave, out var t)) return t;
        var d = new Dictionary<string, string>();
        if (Otros != null && Otros.TryGetValue(clave, out var v) && v.ValueKind == JsonValueKind.Object) foreach (var x in v.EnumerateObject()) if (x.Value.ValueKind == JsonValueKind.String) d[x.Name] = x.Value.GetString()!;
        return tablas[clave] = Perfil.Sano(d);
    }
    public void Tabla(string clave, Dictionary<string, string> valores) => tablas[clave] = Perfil.Sano(valores);
    public void OnSerializing() { foreach (var (k, t) in tablas) (Otros ??= [])[k] = JsonSerializer.SerializeToElement(t); }

    /// <summary>Algo que contar a la persona al abrir.</summary>
    [JsonIgnore] public string Aviso = "";
    public static readonly JsonSerializerOptions Bonito = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Donde puede haber contraseñas.</summary>
    IEnumerable<(Perfil? De, Dictionary<string, string> Tabla)> Tablas() =>
        Perfiles.SelectMany(p => new (Perfil?, Dictionary<string, string>)[] { (p, p.Valores), (p, p.Extras) }).Concat(PanelCoop.Edicion.Todas.Select(e => ((Perfil?)null, Tabla(e.ClaveAjustes)))).Append((null, Avisos));

    /// <summary>El contenido de perfiles.json, con las contraseñas cifradas.</summary>
    public string Texto()
    {
        var n = JsonSerializer.SerializeToNode(this, Bonito)!;
        static void Tapar(JsonNode? t) { if (t is JsonObject o) foreach (var k in o.Select(x => x.Key).Where(Secretos.EsClave).ToList()) if (o[k] is JsonValue v && v.TryGetValue(out string? c) && c is { Length: > 0 }) o[k] = Secretos.Cifrar(c); }
        foreach (var p in n[nameof(Perfiles)]!.AsArray()) { Tapar(p![nameof(Perfil.Valores)]); Tapar(p[nameof(Perfil.Extras)]); }
        foreach (var e in PanelCoop.Edicion.Todas) Tapar(n[e.ClaveAjustes]);
        Tapar(n[TablaAvisos]);
        return n.ToJsonString(Bonito);
    }

    /// <summary>Lee un perfiles.json de cualquier versión y descifra sus contraseñas.</summary>
    public static Datos Leer(string texto)
    {
        var d = JsonSerializer.Deserialize<Datos>(texto) ?? new();
        d.Perfiles = [.. (d.Perfiles ?? []).Where(p => p != null)];
        foreach (var p in d.Perfiles) { p.Valores ??= []; p.Extras ??= []; p.Perdidas ??= []; }
        foreach (var (p, t) in d.Tablas())
            foreach (var k in t.Keys.Where(Secretos.EsClave).ToList())
                if (t[k] != null && Secretos.Descifrar(t[k]) is var v && v != t[k]) { t[k] = v ?? ""; if (v == null) p?.Perdidas.Add(k); }
        return d;
    }

    /// <summary>Idioma del panel.</summary>
    public string Idioma { get; set; } = "";
    /// <summary>Sonido de los botones: "real", "clasico" o "no".</summary>
    public string Sonido { get; set; } = "real";
    public string Volumen { get; set; } = "0.5";
    public bool SonidoEncima { get; set; } = true;
    /// <summary>Mapas añadidos que ya se mostraron: lo demás sale marcado como nuevo.</summary>
    public HashSet<string> Vistos { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public double NivelVolumen => double.TryParse(Volumen, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0, 1) : .5;
    public string Actual { get; set; } = "";
    public string Edicion { get; set; } = PanelCoop.Edicion.Primera.Id;
    /// <summary>Último perfil usado en cada juego.</summary>
    public Dictionary<string, string> UltimoPerfil { get; set; } = [];
    public List<Perfil> Perfiles { get; set; } = [];
    /// <summary>Lo que el agente hace solo.</summary>
    public List<Tarea> Tareas { get; set; } = [];
    /// <summary>A dónde y de qué se avisa. Las direcciones que dan acceso acaban en "_pass" y se guardan cifradas.</summary>
    [JsonIgnore] public Dictionary<string, string> Avisos => Tabla(TablaAvisos);
    const string TablaAvisos = "Notificar";
    /// <summary>Al cerrar la ventana con servidores encendidos: "preguntar", "seguir" o "apagar".</summary>
    public string AlCerrar { get; set; } = "preguntar";
    /// <summary>Ajustes y teclas del juego de este PC; no dependen del perfil del servidor.</summary>
    public Dictionary<string, string> AjustesDe(Edicion e) => Tabla(e.ClaveAjustes);
    public Dictionary<string, string> TeclasDe(Edicion e) => Tabla(e.ClaveTeclas);

    public string CfgJuego(Perfil p)
    {
        var sb = new StringBuilder("// Generado por Panel Coop al entrar a jugar.\r\n");
        foreach (var (k, v) in AjustesDe(p.Ed)) sb.Append($"seta {k} \"{Perfil.Limpiar(v)}\"\r\n");
        if (p.Trucos && p.AsignarTeclas) foreach (var (c, t) in p.Teclas) sb.Append($"bind {t} \"{Perfil.Limpiar(c)}\"\r\n");
        foreach (var l in p.Ed.AlEntrar(this, p)) sb.Append(l + "\r\n");
        foreach (var (t, c) in TeclasDe(p.Ed)) sb.Append($"bind {t} \"{Perfil.Limpiar(c)}\"\r\n");
        return sb.Append($"bind {PanelCoop.Juego.TeclaViva} \"exec {PanelCoop.Juego.Orden}\"\r\n").ToString();
    }

    /// <summary>Carpeta de perfiles.json; las pruebas la cambian.</summary>
    public static string Carpeta = Rutas.Datos;
    static string Ruta => Path.Combine(Carpeta, "perfiles.json");
    /// <summary>Cuándo se guardó por última vez, para no volver a leerlo si no ha cambiado.</summary>
    public static DateTime Escrito => File.GetLastWriteTimeUtc(Ruta);

    /// <summary>La ventana y el agente usan el mismo archivo: se lee sin estorbar y, si el otro lo está cambiando, se vuelve a intentar.</summary>
    static string LeerArchivo()
    {
        for (int i = 0; ; i++)
            try { using var f = new FileStream(Ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(f); return r.ReadToEnd(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i >= 20) throw; Thread.Sleep(25); }
    }

    public static Datos Cargar()
    {
        Datos d = new(); PanelCoop.Idioma.Poner(Rutas.IdiomaInstalado ?? PanelCoop.Idioma.Sistema);
        // Al pasar de la versión suelta a la instalada, se traen los perfiles que ya tenías.
        if (Rutas.Instalado && !File.Exists(Ruta) && PanelCoop.Edicion.Todas.Select(e => e.PerfilesSueltos()).FirstOrDefault(File.Exists) is { } antes) File.Copy(antes, Ruta);
        if (File.Exists(Ruta))
            // Quien ya usaba el panel lo tenía en español, salvo que haya elegido otro al instalarlo.
            try { d = Leer(LeerArchivo()); if (!PanelCoop.Idioma.Vale(d.Idioma)) d.Idioma = Rutas.IdiomaInstalado ?? "es"; PanelCoop.Idioma.Poner(d.Idioma); }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
            {
                d = new() { Esquema = EsquemaActual }; File.Copy(Ruta, Ruta + ".danado", true);
                d.Aviso = Tr("El archivo de perfiles estaba dañado y no se pudo leer.") + (Respaldos.Lista().Count > 0 ? Tr(" Puedes recuperarlos en Ajustes, en \"Copias de seguridad\".") : Tr(" Empiezas con los perfiles de serie; el archivo dañado se guardó aparte."));
            }
        else d.Esquema = EsquemaActual;
        int venia = d.Esquema;
        d.Idioma = PanelCoop.Idioma.Actual; d.Actual ??= ""; d.UltimoPerfil = Perfil.Sano(d.UltimoPerfil);
        d.Edicion = PanelCoop.Edicion.De(d.Edicion).Id;
        if (d.AlCerrar is not ("seguir" or "apagar")) d.AlCerrar = "preguntar";
        d.Tareas = [.. (d.Tareas ?? []).Where(t => t != null && t.Normalizar())];
        d.Vistos = [.. (d.Vistos ?? []).Where(v => v != null)];
        if (d.Sonido is not ("real" or "clasico" or "no")) d.Sonido = "real";
        if (d.Volumen is not ("0.25" or "0.5" or "0.9")) d.Volumen = "0.5";
        d.Perfiles = [.. (d.Perfiles ?? []).Where(p => p != null)];
        foreach (var p in d.Perfiles) p.Normalizar();
        foreach (var p in d.Perfiles.GroupBy(p => p.Id).SelectMany(g => g.Skip(1))) p.Id = Guid.NewGuid().ToString("N");
        if (d.Perfiles.Where(p => p.Perdidas.Count > 0).ToList() is { Count: > 0 } sin && d.Aviso == "")
            d.Aviso = Tr($"Estas contraseñas se guardaron en otro PC o con otro usuario de Windows y aquí no se pueden leer: {string.Join(", ", sin.Select(p => p.Nombre))}. Escríbelas de nuevo en \"Contraseñas y acceso\".");
        foreach (var g in d.Perfiles.GroupBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
            foreach (var p in g.Skip(1)) { int i = 2; while (d.Perfiles.Any(x => x.Nombre.Equals($"{g.Key} {i}", StringComparison.OrdinalIgnoreCase))) i++; p.Nombre = $"{g.Key} {i}"; }
        foreach (var e in PanelCoop.Edicion.Todas) e.Detectar(d);
        // De atrás adelante: quien actualiza ve lo suyo primero y los juegos nuevos al final.
        foreach (var e in PanelCoop.Edicion.Todas.Reverse().Where(e => d.Perfiles.All(p => p.Edicion != e.Id)).ToList())
        {
            foreach (var (p, siExiste) in e.DeSerie(d))
            {
                while (d.Perfiles.Any(x => x.Nombre.Equals(p.Nombre, StringComparison.OrdinalIgnoreCase))) p.Nombre += siExiste;
                p.Normalizar(); p.Estrenar(); d.Perfiles.Add(p);
            }
            if (e == PanelCoop.Edicion.Primera) d.Perfiles = [.. d.Perfiles.OrderBy(p => p.Edicion)];
        }
        if (d.Perfiles.All(p => p.Nombre != d.Actual)) d.Actual = d.Perfiles[0].Nombre;
        // Antes de escribir en el formato nuevo queda una copia de cómo estaba todo.
        if (venia < EsquemaActual)
            try { Respaldos.Crear(d, Respaldos.Antes + Rutas.Version); d.Esquema = EsquemaActual; d.Guardar(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { d.Esquema = venia; d.Aviso = Tr("No pude pasar tus perfiles al formato nuevo, así que siguen como estaban. ") + Rutas.Explicar(ex); }
        return d;
    }
    public void Guardar() => Rutas.Guardar(Ruta, Texto());
}
