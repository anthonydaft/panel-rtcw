// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Un grupo de contenido añadido: una carpeta de mod, una suscripción de una tienda o archivos sueltos.</summary>
public record Paquete(string Nombre, string Carpeta, string Mod, string Raiz, int Mapas, int Individuales, int Archivos, long Bytes, DateTime Fecha, string[] Problemas, (string Valor, string Texto)[] Modos);
public record Hallazgo(List<Mapa> Mapas, List<Paquete> Paquetes, bool EnCurso);

/// <summary>
/// Encuentra lo que el administrador haya descargado por su cuenta: .pk3 sueltos, mods en su carpeta,
/// suscripciones de tiendas y lo que el juego baja de otros servidores. Solo lee índices, no archivos enteros.
/// </summary>
public static class Contenido
{
    sealed record Indice(string[] Mapas, string[] EnMaps, Dictionary<string, string> Fotos, Dictionary<string, (string Nombre, string Tipo)> Arenas, (string, string)[] Modos);
    static readonly ConcurrentDictionary<string, (long, DateTime, Indice?, string?)> leidos = new(StringComparer.OrdinalIgnoreCase);

    // Lo que ya viene con cualquiera de los juegos no es una novedad.
    static bool DeSerie(string archivo) => Edicion.Todas.Any(e => e.EsDeSerie(archivo));
    /// <summary>Lo que el juego baja al entrar a otros servidores.</summary>
    public static string Descargas(Edicion ed) => Juego.Prueba ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ed.Docs);

    /// <summary>Carpetas que conviene vigilar para enterarse de lo nuevo.</summary>
    public static IEnumerable<string> Vigiladas(Datos d, Edicion ed) =>
        ed.Vigiladas(d).Where(c => c != "" && Directory.Exists(c)).Distinct(StringComparer.OrdinalIgnoreCase);

    public static Hallazgo Buscar(Datos d, Edicion ed)
    {
        var donde = ed.DondeBuscar(d);
        if (donde == "" || !Directory.Exists(donde)) return new([], [], false);
        var b = new Buscador(ed); ed.Buscar(d, b); return b.Resultado;
    }

    /// <summary>Reúne lo que hay en unas carpetas; el adaptador dice cuáles y qué mapas sirven.</summary>
    internal static void Reunir(Edicion ed, HashSet<string> vistos, List<Mapa> mapas, List<Paquete> paquetes, ref bool enCurso, string nombre, string mod, string raiz, string mostrar, string[] carpetas)
    {
        var pk = carpetas.Where(Directory.Exists).SelectMany(Archivos).Where(f => !DeSerie(Path.GetFileName(f))).ToList();
        if (pk.Count == 0) return;
        var problemas = new List<string>(); var buenos = new List<(string Ruta, Indice I)>(); long bytes = 0; var fecha = DateTime.MinValue;
        foreach (var f in pk)
        {
            var info = new FileInfo(f); if (!info.Exists) continue;
            bytes += info.Length; if (info.LastWriteTime > fecha) fecha = info.LastWriteTime;
            if (!f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)) { if (info.Length > 0) { problemas.Add(Tr($"{info.Name}: descarga sin terminar")); enCurso |= Reciente(info); } continue; }
            var (i, error) = Leer(info);
            if (i != null) buenos.Add((f, i)); else { problemas.Add($"{info.Name}: {error}"); enCurso |= Reciente(info); }
        }
        var bsp = buenos.SelectMany(b => b.I.Mapas).ToHashSet(StringComparer.OrdinalIgnoreCase); var enMaps = buenos.SelectMany(b => b.I.EnMaps).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int listos = 0, individuales = 0;
        foreach (var id in bsp.Where(id => !vistos.Contains(id)).Order(new Natural()))
        {
            var arena = buenos.Select(b => b.I.Arenas.GetValueOrDefault(id)).LastOrDefault(a => a.Nombre != null);
            if (!ed.ValeMapa(new(id, arena.Tipo ?? "", enMaps))) { individuales++; continue; }
            vistos.Add(id); listos++;
            var foto = buenos.Select(b => b.I.Fotos.GetValueOrDefault(id) is { } e ? b.Ruta + "|" + e : null).LastOrDefault(x => x != null) ?? "";
            mapas.Add(new Mapa(id, arena.Nombre is { Length: > 0 } n ? n : id, mod, raiz, foto, nombre));
        }
        paquetes.Add(new(nombre, mostrar, mod, raiz, listos, individuales, pk.Count, bytes, fecha, [.. problemas], [.. buenos.SelectMany(b => b.I.Modos).Distinct()]));
    }

    /// <summary>Archivos del juego que faltan o están dañados. El motor los salta sin decir nada y luego falla el mapa.</summary>
    /// <returns>Lo que puede impedir jugar, y lo que está mal descargado pero no estorba.</returns>
    public static (List<string> Graves, List<string> Ajenos) Faltas(Edicion ed, string carpeta, string juego)
    {
        List<string> r = [], ajenos = []; var (dir, original, hacen, enDir) = ed.Imprescindibles(carpeta, juego);
        foreach (var f in enDir) if (!File.Exists(Path.Combine(dir, f))) r.Add(Tr($"Falta {f} en {dir}."));
        foreach (var f in hacen) if (!File.Exists(Path.Combine(original, f)) && !File.Exists(Path.Combine(dir, f))) r.Add(Tr($"Falta {f} en {original}."));
        foreach (var f in Archivos(dir).Concat(Archivos(original)).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)))
            try { using var z = ZipFile.OpenRead(f); _ = z.Entries.Count; }
            catch (InvalidDataException) when (Firma(f) is { } otro) { ajenos.Add(Tr($"{Path.GetFileName(f)} es un {otro} con otro nombre y el juego no lo lee. Ábrelo con 7-Zip o WinRAR y saca lo que lleva dentro ({Path.GetDirectoryName(f)}).")); }
            catch (InvalidDataException) { r.Add(Tr($"{Path.GetFileName(f)} está dañado o incompleto ({Path.GetDirectoryName(f)}).")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (r, ajenos);
    }

    static bool Reciente(FileInfo f) => DateTime.Now - f.LastWriteTime < TimeSpan.FromMinutes(3);
    /// <summary>Subcarpetas, o ninguna si no se puede mirar.</summary>
    public static IEnumerable<string> Sub(string c) { try { return c != "" && Directory.Exists(c) ? Directory.GetDirectories(c) : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    /// <summary>Los .pk3 de una carpeta, también los que se están descargando.</summary>
    public static IEnumerable<string> Archivos(string c)
    {
        try { return Directory.GetFiles(c).Where(f => Regex.IsMatch(f, @"\.pk3(\.(tmp|part|crdownload|download))?$", RegexOptions.IgnoreCase)).Order(StringComparer.OrdinalIgnoreCase); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
    /// <summary>El nombre que un mod dice tener, o el de su carpeta.</summary>
    public static string Titulo(string carpeta)
    {
        try
        {
            var b = File.ReadAllBytes(Path.Combine(carpeta, "description.txt")); string todo;
            try { todo = new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch (DecoderFallbackException) { todo = Encoding.Latin1.GetString(b); }
            if (todo.Split('\n')[0].Trim() is { Length: > 1 } t) return Servidor.SinColor(t).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Path.GetFileName(carpeta);
    }

    static (Indice?, string?) Leer(FileInfo f)
    {
        if (leidos.TryGetValue(f.FullName, out var ya) && ya.Item1 == f.Length && ya.Item2 == f.LastWriteTimeUtc) return (ya.Item3, ya.Item4);
        Indice? i = null; string? error = null;
        try { using var z = ZipFile.OpenRead(f.FullName); i = Indexar(z); }
        catch (InvalidDataException) { error = Firma(f.FullName) is { } otro ? Tr($"es un {otro} con otro nombre; el juego no lo lee") : Tr("está dañado o incompleto"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, Tr("en uso; quizá se está descargando")); }
        leidos[f.FullName] = (f.Length, f.LastWriteTimeUtc, i, error);
        return (i, error);
    }
    static string? Firma(string f)
    {
        try { using var s = File.OpenRead(f); var b = new byte[4]; s.ReadExactly(b); return b is [(byte)'R', (byte)'a', (byte)'r', ..] ? "RAR" : b is [(byte)'7', (byte)'z', ..] ? "7z" : null; }
        catch (IOException) { return null; }
    }

    static Indice Indexar(ZipArchive z)
    {
        List<string> bsp = [], enMaps = []; var fotos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var arenas = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase); var modos = new List<(string, string)>();
        foreach (var e in z.Entries)
        {
            var n = e.FullName.Replace('\\', '/').ToLowerInvariant();
            if (n.StartsWith("maps/") && n.IndexOf('/', 5) < 0)
            {
                var r = n[5..]; enMaps.Add(r);
                if (r.EndsWith(".bsp")) bsp.Add(r[..^4]);
            }
            else if (n.StartsWith("levelshots/") && Regex.Match(n, @"^levelshots/(ui_)?([\w\-+]+)\.(jpg|tga)$") is { Success: true } m)
            {
                // La foto "ui_" es la limpia, sin el logotipo encima.
                if (m.Groups[1].Success || !fotos.ContainsKey(m.Groups[2].Value)) fotos[m.Groups[2].Value] = e.FullName;
            }
            else if (e.Length < 1_000_000 && (n.EndsWith(".arena") || n.EndsWith("arenas.txt")))
                foreach (Match b in Regex.Matches(Texto(e), @"\{([^{}]*)\}"))
                {
                    string? V(string k) => Regex.Match(b.Value, $@"(?im)^\s*\{{?\s*{k}\s+(?:""([^""]*)""|(\S+))") is { Success: true } x ? x.Groups[1].Success ? x.Groups[1].Value : x.Groups[2].Value : null;
                    if (V("map") is { } id) arenas[id] = (Servidor.SinColor(V("longname") ?? "").Trim(), (V("type") ?? "").ToLowerInvariant());
                }
            else if (e.Length < 1_000_000 && n.EndsWith("gameinfo.txt") && Regex.Match(Texto(e), @"(?is)\bgametypes\s*\{(.*?)\n\s*\}") is { Success: true } g)
                foreach (Match q in Regex.Matches(g.Groups[1].Value, @"\{\s*""([^""]+)""\s+(\d+)\s*\}")) modos.Add((q.Groups[2].Value, Servidor.SinColor(q.Groups[1].Value)));
        }
        return new([.. bsp], [.. enMaps], fotos, arenas, [.. modos]);
    }
    static string Texto(ZipArchiveEntry e) { using var r = new StreamReader(e.Open(), Encoding.Latin1); return Regex.Replace(r.ReadToEnd(), @"//[^\n]*", ""); }

    /// <summary>manor2 antes que manor10.</summary>
    sealed class Natural : IComparer<string> { public int Compare(string? a, string? b) => Plataforma.Actual.Comparar(a ?? "", b ?? ""); }

    // ---------- unir contenido de fuera ----------

    /// <summary>¿Lleva algún mapa? Los .pk3 de voces, menús o miras no deben entrar en un servidor.</summary>
    public static bool TraeMapas(string archivo) => Leer(new FileInfo(archivo)).Item1 is { Mapas.Length: > 0 };

    /// <summary>Deja en la carpeta exactamente los .pk3 y .dll de los orígenes; si se repiten, gana el último.</summary>
    public static void Enlazar(string destino, string _, params string[] origenes) => Enlazar(destino, _, null, origenes);
    /// <param name="vale">Si se da, solo se enlazan los .pk3 que acepte.</param>
    public static void Enlazar(string destino, string _, Func<string, bool>? vale, params string[] origenes)
    {
        Directory.CreateDirectory(destino);
        var quiero = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in origenes.Where(Directory.Exists))
            foreach (var f in new DirectoryInfo(o).GetFiles())
                if (vale != null ? f.Extension.Equals(".pk3", StringComparison.OrdinalIgnoreCase) && vale(f.FullName) : f.Extension.ToLowerInvariant() is ".pk3" or ".dll" || Edicion.Todas.Any(e => e.EnlazaTambien(f.Name))) quiero[f.Name] = f;
        foreach (var viejo in new DirectoryInfo(destino).GetFiles().Where(f => f.Extension.ToLowerInvariant() is ".pk3" or ".dll"))
            if (quiero.TryGetValue(viejo.Name, out var q) && q.Length == viejo.Length && q.LastWriteTimeUtc == viejo.LastWriteTimeUtc) quiero.Remove(viejo.Name);
            else viejo.Delete();
        foreach (var f in quiero.Values) Enlace(destino, f);
    }

    /// <summary>Añade archivos que falten, sin quitar ni reemplazar ninguno.</summary>
    public static void Sumar(string destino, IEnumerable<string> archivos)
    {
        Directory.CreateDirectory(destino);
        foreach (var f in archivos.Where(f => !File.Exists(Path.Combine(destino, Path.GetFileName(f))))) Enlace(destino, new FileInfo(f));
    }

    static void Enlace(string destino, FileInfo f)
    {
        var a = Path.Combine(destino, f.Name);
        if (f.Extension.Equals(".cfg", StringComparison.OrdinalIgnoreCase)) { f.CopyTo(a, true); return; }
        if (Plataforma.Actual.EnlaceDuro(a, f.FullName)) return;
        // En otro disco no se puede enlazar: se copia, si no es enorme.
        if (f.Length > 1_500_000_000 || new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destino))!).AvailableFreeSpace < f.Length + 500_000_000)
            throw new InvalidOperationException(Tr($"No pude preparar {f.Name}: está en otro disco y es demasiado grande para copiarlo."));
        f.CopyTo(a, true); File.SetLastWriteTimeUtc(a, f.LastWriteTimeUtc);
    }

    // ---------- instalar ----------

    /// <summary>Copia a la carpeta del juego los .pk3 indicados, también los que vengan dentro de un .zip. Nunca instala programas.</summary>
    public static async Task<List<string>> Instalar(IEnumerable<string> archivos, string destino, Func<string, bool> reemplazar)
    {
        var dicho = new List<string>(); Directory.CreateDirectory(destino);
        async Task Poner(string nombre, long largo, Func<Stream> abrir)
        {
            var a = Path.Combine(destino, nombre);
            if (File.Exists(a) && !reemplazar(nombre)) { dicho.Add(Tr($"{nombre}: se dejó el que ya estaba.")); return; }
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destino))!).AvailableFreeSpace < largo + 200_000_000) { dicho.Add(Tr($"{nombre}: no hay espacio en el disco.")); return; }
            var tmp = a + ".tmp";
            try
            {
                await using (var o = abrir()) await using (var w = File.Create(tmp)) await o.CopyToAsync(w);
                using (ZipFile.OpenRead(tmp)) { }      // no se instala algo que el juego no podría abrir
                File.Move(tmp, a, true); dicho.Add(Tr($"{nombre}: añadido."));
            }
            catch (InvalidDataException) { dicho.Add(Tr($"{nombre}: {(Firma(tmp) is { } x ? Tr($"es un {x}, no un .pk3") : Tr("está dañado"))}. No se añadió.")); }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        foreach (var f in archivos)
        {
            var nombre = Path.GetFileName(f);
            try
            {
                switch (Path.GetExtension(f).ToLowerInvariant())
                {
                    case ".pk3": await Poner(nombre, new FileInfo(f).Length, () => File.OpenRead(f)); break;
                    case ".zip":
                        using (var z = ZipFile.OpenRead(f))
                        {
                            var pk = z.Entries.Where(e => e.Name.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)).ToList();
                            if (pk.Count == 0) dicho.Add(Tr($"{nombre}: no trae ningún .pk3."));
                            foreach (var e in pk) await Poner(e.Name, e.Length, e.Open);      // solo el nombre: ignora rutas del zip
                        }
                        break;
                    case ".rar" or ".7z": dicho.Add(Tr($"{nombre}: descomprímelo primero y añade el .pk3.")); break;
                    default: dicho.Add(Tr($"{nombre}: solo se pueden añadir .pk3 o .zip.")); break;
                }
            }
            catch (InvalidDataException) { dicho.Add(Tr($"{nombre}: está dañado.")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { dicho.Add($"{nombre}: {e.Message}"); }
        }
        return dicho;
    }
}

/// <summary>Lo que se sabe de un mapa encontrado, para que el adaptador decida.</summary>
/// <param name="Tipo">Modos que declara su archivo .arena.</param>
public sealed record MapaHallado(string Id, string Tipo, IReadOnlySet<string> EnMaps)
{
    /// <summary>¿Hay un archivo maps/ con ese nombre y este final?</summary>
    public bool Trae(string final) => EnMaps.Contains(Id + final);
}

/// <summary>Va juntando el contenido que le señala el adaptador.</summary>
public sealed class Buscador(Edicion ed)
{
    readonly List<Mapa> mapas = []; readonly List<Paquete> paquetes = []; bool enCurso;
    readonly HashSet<string> vistos = ed.Mapas.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public Hallazgo Resultado => new(mapas, paquetes, enCurso);
    /// <param name="mostrar">La carpeta que se abre desde la ventana.</param>
    public void Grupo(string nombre, string mod, string raiz, string mostrar, params string[] carpetas) => Contenido.Reunir(ed, vistos, mapas, paquetes, ref enCurso, nombre, mod, raiz, mostrar, carpetas);
}
