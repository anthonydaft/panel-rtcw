// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Un grupo de contenido añadido: una carpeta de mod, una suscripción del Workshop o archivos sueltos.</summary>
public record Paquete(string Nombre, string Carpeta, string Mod, string Raiz, int Mapas, int Individuales, int Archivos, long Bytes, DateTime Fecha, string[] Problemas, (string Valor, string Texto)[] Modos);
public record Hallazgo(List<Mapa> Mapas, List<Paquete> Paquetes, bool EnCurso);

/// <summary>
/// Encuentra lo que el administrador haya descargado por su cuenta: .pk3 sueltos, mods en su carpeta,
/// suscripciones del Steam Workshop y lo que el juego baja de otros servidores. Solo lee índices, no archivos enteros.
/// </summary>
public static class Contenido
{
    sealed record Indice(string[] Mapas, string[] Coop, string[] Guiones, string[] GuionesCp, string[] Ia, Dictionary<string, string> Fotos, Dictionary<string, (string Nombre, string Tipo)> Arenas, (string, string)[] Modos);
    static readonly ConcurrentDictionary<string, (long, DateTime, Indice?, string?)> leidos = new(StringComparer.OrdinalIgnoreCase);

    // Lo que ya viene con los juegos no es una novedad.
    static readonly Regex deSerie = new(@"^(bin|sp_pak_coop1|z_realrtcw_textures|z_zrealrtcw_scripts|zz_realrtcw_coop|pak0|sp_pak[1-4]|mp_pak[0-5]|mp_pakmaps[0-6]|mp_bin0?|mp_rend2_shaders0|mp_znewmenu0|pak[12]|legacy_v[\d.]+)\.pk3$", RegexOptions.IgnoreCase);
    static readonly HashSet<string> noMods = new(StringComparer.OrdinalIgnoreCase) { "coopmain", "main", "docs", "extra", "pb", "gl", "omni-bot", "omnibot", "EE", "PanelCoop", "PanelRTCW", "etmain", "legacy" };

    public static string Workshop(Datos d)
    {
        for (var x = d.CarpetaCoop == "" ? null : new DirectoryInfo(d.CarpetaCoop); x != null; x = x.Parent)
            if (x.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase)) return Path.Combine(x.FullName, "workshop", "content", "1379630");
        return "";
    }
    static string Descargas(Edicion ed) => Juego.Prueba ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), ed.Docs);

    /// <summary>Carpetas que conviene vigilar para enterarse de lo nuevo.</summary>
    public static IEnumerable<string> Vigiladas(Datos d, Edicion ed) =>
        new[] { ed.EsEt ? "" : ed.Carpeta(d), ed.Base(d), Descargas(ed), ed.PorRcon ? "" : Workshop(d) }.Where(c => c != "" && Directory.Exists(c)).Distinct(StringComparer.OrdinalIgnoreCase);

    public static Hallazgo Buscar(Datos d, Edicion ed)
    {
        var mapas = new List<Mapa>(); var paquetes = new List<Paquete>(); bool enCurso = false;
        var vistos = ed.Mapas.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string juego = ed.EsEt ? ed.Base(d) : ed.Carpeta(d);

        void Grupo(string nombre, string mod, string raiz, string mostrar, params string[] carpetas)
        {
            var pk = carpetas.Where(Directory.Exists).SelectMany(c => Archivos(c)).Where(f => !deSerie.IsMatch(Path.GetFileName(f))).ToList();
            if (pk.Count == 0) return;
            var problemas = new List<string>(); var buenos = new List<(string Ruta, Indice I)>(); long bytes = 0; var fecha = DateTime.MinValue;
            foreach (var f in pk)
            {
                var info = new FileInfo(f); if (!info.Exists) continue;
                bytes += info.Length; if (info.LastWriteTime > fecha) fecha = info.LastWriteTime;
                if (!f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)) { if (info.Length > 0) { problemas.Add($"{info.Name}: descarga sin terminar"); enCurso |= Reciente(info); } continue; }
                var (i, error) = Leer(info);
                if (i != null) buenos.Add((f, i)); else { problemas.Add($"{info.Name}: {error}"); enCurso |= Reciente(info); }
            }
            HashSet<string> Todo(Func<Indice, IEnumerable<string>> s) => buenos.SelectMany(b => s(b.I)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var bsp = Todo(i => i.Mapas); var coop = Todo(i => i.Coop); var guion = Todo(i => i.Guiones); var cp = Todo(i => i.GuionesCp); var ia = Todo(i => i.Ia);
            int listos = 0, individuales = 0;
            foreach (var id in bsp.Where(id => !vistos.Contains(id)).Order(new Natural()))
            {
                var arena = buenos.Select(b => b.I.Arenas.GetValueOrDefault(id)).LastOrDefault(a => a.Nombre != null);
                var tipo = arena.Tipo ?? "";
                bool vale = ed.EsEt ? !coop.Contains(id) && !cp.Contains(id) && !ia.Contains(id) && !tipo.Contains("wolfcp") && (guion.Contains(id) || tipo.Contains("wolf")) : ed.PorRcon ? !ia.Contains(id) && !coop.Contains(id) && (guion.Contains(id) || cp.Contains(id) || tipo.Contains("wolf")) : coop.Contains(id);
                if (!vale) { individuales++; continue; }
                vistos.Add(id); listos++;
                var foto = buenos.Select(b => b.I.Fotos.GetValueOrDefault(id) is { } e ? b.Ruta + "|" + e : null).LastOrDefault(x => x != null) ?? "";
                if (ed.EsEt) Territorio.ModosExtra[id] = Territorio.ModosDe(tipo);
                else if (ed.PorRcon)
                    Multijugador.ModosExtra[id] = tipo.Contains("wolf")
                        ? string.Concat(tipo.Contains("wolfmp") ? "5" : "", tipo.Contains("wolfsw") ? "6" : "", tipo.Contains("wolfcp") ? "7" : "")
                        : string.Concat(guion.Contains(id) ? "56" : "", cp.Contains(id) ? "7" : "");
                mapas.Add(new Mapa(id, arena.Nombre is { Length: > 0 } n ? n : id, mod, raiz, foto, nombre));
            }
            paquetes.Add(new(nombre, mostrar, mod, raiz, listos, individuales, pk.Count, bytes, fecha, [.. problemas], [.. buenos.SelectMany(b => b.I.Modos).Distinct()]));
        }

        if (juego == "" || !Directory.Exists(juego)) return new([], [], false);
        if (ed.EsEt)
        {
            // Los mods de Enemy Territory cambian las reglas y no llevan mapas propios: solo cuentan los mapas sueltos.
            Grupo("Archivos añadidos", "", "", Path.Combine(juego, "etmain"), Path.Combine(juego, "etmain"));
            var bajado = Descargas(ed); Grupo("Descargado al entrar a servidores", "", bajado, bajado, Path.Combine(bajado, "etmain"), Path.Combine(bajado, "legacy"));
            return new(mapas, paquetes, enCurso);
        }
        Grupo("Archivos añadidos", "", "", Path.Combine(juego, ed.PorRcon ? "Main" : "main"), [.. new[] { Path.Combine(juego, ed.Principal), Path.Combine(juego, "main"), d.CarpetaRtcw == "" ? "" : Path.Combine(d.CarpetaRtcw, "Main") }.Where(c => c != "").Distinct(StringComparer.OrdinalIgnoreCase)]);
        foreach (var baseMods in ed.PorRcon ? new[] { juego, d.CarpetaRtcw } : [juego])
            foreach (var m in Sub(baseMods).Where(m => !noMods.Contains(Path.GetFileName(m)))) Grupo(Titulo(m), Path.GetFileName(m), "", m, m);

        void Raiz(string raiz, string nombre)
        {
            Grupo(nombre, "", raiz, raiz, Path.Combine(raiz, "main"), Path.Combine(raiz, "coopmain"));
            foreach (var m in Sub(raiz).Where(m => !noMods.Contains(Path.GetFileName(m)))) Grupo(Titulo(m), Path.GetFileName(m), raiz, m, m);
        }
        Raiz(Descargas(ed), "Descargado al entrar a servidores");
        if (!ed.PorRcon)
            foreach (var w in Sub(Workshop(d)))
            {
                // El Workshop no guarda el título en el disco: se usan los nombres de sus archivos.
                var piezas = new[] { "coopmain", "main" }.SelectMany(c => Archivos(Path.Combine(w, c))).Where(f => f.EndsWith(".pk3")).Select(f => Regex.Replace(Path.GetFileNameWithoutExtension(f), "^(coop|z+)_", "", RegexOptions.IgnoreCase).Replace('_', ' ')).ToList();
                Raiz(w, piezas.Count == 0 ? "Workshop " + Path.GetFileName(w) : "Workshop: " + string.Join(", ", piezas.Take(2)) + (piezas.Count > 2 ? "..." : ""));
                Grupo(Titulo(w), Path.GetFileName(w), Path.GetDirectoryName(w)!, w, w);      // campañas para un jugador: se listan, no se juegan aquí
            }
        return new(mapas, paquetes, enCurso);
    }

    /// <summary>Archivos del juego que faltan o están dañados. El motor los salta sin decir nada y luego falla el mapa.</summary>
    /// <returns>Lo que puede impedir jugar, y lo que está mal descargado pero no estorba.</returns>
    public static (List<string> Graves, List<string> Ajenos) Faltas(Edicion ed, string carpeta, string rtcw)
    {
        List<string> r = [], ajenos = []; var dir = Path.Combine(ed.EsEt ? rtcw : carpeta, ed.Principal); var original = Path.Combine(rtcw, ed.EsEt ? "etmain" : "Main");
        string[] hacen = ed.EsEt ? ["pak0.pk3", "pak1.pk3", "pak2.pk3"] : ed.PorRcon ? ["mp_pak0.pk3"] : ["pak0.pk3", "sp_pak1.pk3"];
        if (!ed.PorRcon && !File.Exists(Path.Combine(dir, "sp_pak_coop1.pk3"))) r.Add($"Falta sp_pak_coop1.pk3 en {dir}.");
        foreach (var f in hacen) if (!File.Exists(Path.Combine(original, f)) && !File.Exists(Path.Combine(dir, f))) r.Add($"Falta {f} en {original}.");
        foreach (var f in Archivos(dir).Concat(Archivos(original)).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => f.EndsWith(".pk3", StringComparison.OrdinalIgnoreCase)))
            try { using var z = ZipFile.OpenRead(f); _ = z.Entries.Count; }
            catch (InvalidDataException) when (Firma(f) is { } otro) { ajenos.Add($"{Path.GetFileName(f)} es un {otro} con otro nombre y el juego no lo lee. Ábrelo con 7-Zip o WinRAR y saca lo que lleva dentro ({Path.GetDirectoryName(f)})."); }
            catch (InvalidDataException) { r.Add($"{Path.GetFileName(f)} está dañado o incompleto ({Path.GetDirectoryName(f)})."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (r, ajenos);
    }

    static bool Reciente(FileInfo f) => DateTime.Now - f.LastWriteTime < TimeSpan.FromMinutes(3);
    static IEnumerable<string> Sub(string c) { try { return c != "" && Directory.Exists(c) ? Directory.GetDirectories(c) : []; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } }
    static IEnumerable<string> Archivos(string c)
    {
        try { return Directory.GetFiles(c).Where(f => Regex.IsMatch(f, @"\.pk3(\.(tmp|part|crdownload|download))?$", RegexOptions.IgnoreCase)).Order(StringComparer.OrdinalIgnoreCase); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
    static string Titulo(string carpeta)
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
        catch (InvalidDataException) { error = Firma(f.FullName) is { } otro ? $"es un {otro} con otro nombre; el juego no lo lee" : "está dañado o incompleto"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, "en uso; quizá se está descargando"); }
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
        List<string> bsp = [], coop = [], guion = [], cp = [], ia = []; var fotos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var arenas = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase); var modos = new List<(string, string)>();
        foreach (var e in z.Entries)
        {
            var n = e.FullName.Replace('\\', '/').ToLowerInvariant();
            if (n.StartsWith("maps/") && n.IndexOf('/', 5) < 0)
            {
                var r = n[5..];
                if (r.EndsWith(".coop.ai")) coop.Add(r[..^8]); else if (r.EndsWith(".bsp")) bsp.Add(r[..^4]); else if (r.EndsWith(".ai")) ia.Add(r[..^3]);
                else if (r.EndsWith("_cp.script")) cp.Add(r[..^10]); else if (r.EndsWith(".script") && !r.EndsWith(".coop.script")) guion.Add(r[..^7]);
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
            else if (e.Length < 1_000_000 && Path.GetFileName(n) is "gameinfo.txt" or "coopgameinfo.txt" && Regex.Match(Texto(e), @"(?is)\bgametypes\s*\{(.*?)\n\s*\}") is { Success: true } g)
                foreach (Match q in Regex.Matches(g.Groups[1].Value, @"\{\s*""([^""]+)""\s+(\d+)\s*\}")) modos.Add((q.Groups[2].Value, Servidor.SinColor(q.Groups[1].Value)));
        }
        return new([.. bsp], [.. coop], [.. guion], [.. cp], [.. ia], fotos, arenas, [.. modos]);
    }
    static string Texto(ZipArchiveEntry e) { using var r = new StreamReader(e.Open(), Encoding.Latin1); return Regex.Replace(r.ReadToEnd(), @"//[^\n]*", ""); }

    /// <summary>manor2 antes que manor10.</summary>
    sealed class Natural : IComparer<string> { public int Compare(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? ""); }
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);

    // ---------- unir contenido de fuera ----------

    /// <summary>
    /// El servidor solo mira en dos carpetas. Para jugar algo del Workshop se arma una carpeta con enlaces a los
    /// archivos del coop y a los del paquete: no ocupa espacio ni modifica ninguno de los dos.
    /// </summary>
    public static string Unir(string biblioteca, string coop, Mapa m)
    {
        var lib = Path.Combine(biblioteca, Path.GetFileName(m.Raiz.TrimEnd('\\')));
        Enlazar(Path.Combine(lib, "coopmain"), "*", Path.Combine(coop, "coopmain"), Path.Combine(m.Raiz, "main"), Path.Combine(m.Raiz, "coopmain"));
        if (m.Mod != "") Enlazar(Path.Combine(lib, m.Mod), "*", Path.Combine(m.Raiz, m.Mod));
        return lib;
    }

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
                if (vale != null ? f.Extension.Equals(".pk3", StringComparison.OrdinalIgnoreCase) && vale(f.FullName) : f.Extension.ToLowerInvariant() is ".pk3" or ".dll" || f.Name.Equals("autoexec.coop.cfg", StringComparison.OrdinalIgnoreCase)) quiero[f.Name] = f;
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
        if (CreateHardLink(a, f.FullName, 0)) return;
        // En otro disco no se puede enlazar: se copia, si no es enorme.
        if (f.Length > 1_500_000_000 || new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destino))!).AvailableFreeSpace < f.Length + 500_000_000)
            throw new InvalidOperationException($"No pude preparar {f.Name}: está en otro disco y es demasiado grande para copiarlo.");
        f.CopyTo(a, true); File.SetLastWriteTimeUtc(a, f.LastWriteTimeUtc);
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string nuevo, string existente, IntPtr nada);

    // ---------- instalar ----------

    /// <summary>Copia a la carpeta del juego los .pk3 indicados, también los que vengan dentro de un .zip. Nunca instala programas.</summary>
    public static async Task<List<string>> Instalar(IEnumerable<string> archivos, string destino, Func<string, bool> reemplazar)
    {
        var dicho = new List<string>(); Directory.CreateDirectory(destino);
        async Task Poner(string nombre, long largo, Func<Stream> abrir)
        {
            var a = Path.Combine(destino, nombre);
            if (File.Exists(a) && !reemplazar(nombre)) { dicho.Add($"{nombre}: se dejó el que ya estaba."); return; }
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destino))!).AvailableFreeSpace < largo + 200_000_000) { dicho.Add($"{nombre}: no hay espacio en el disco."); return; }
            var tmp = a + ".tmp";
            try
            {
                await using (var o = abrir()) await using (var w = File.Create(tmp)) await o.CopyToAsync(w);
                using (ZipFile.OpenRead(tmp)) { }      // no se instala algo que el juego no podría abrir
                File.Move(tmp, a, true); dicho.Add($"{nombre}: añadido.");
            }
            catch (InvalidDataException) { dicho.Add($"{nombre}: {(Firma(tmp) is { } x ? $"es un {x}, no un .pk3" : "está dañado")}. No se añadió."); }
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
                            if (pk.Count == 0) dicho.Add($"{nombre}: no trae ningún .pk3.");
                            foreach (var e in pk) await Poner(e.Name, e.Length, e.Open);      // solo el nombre: ignora rutas del zip
                        }
                        break;
                    case ".rar" or ".7z": dicho.Add($"{nombre}: descomprímelo primero y añade el .pk3."); break;
                    default: dicho.Add($"{nombre}: solo se pueden añadir .pk3 o .zip."); break;
                }
            }
            catch (InvalidDataException) { dicho.Add($"{nombre}: está dañado."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { dicho.Add($"{nombre}: {e.Message}"); }
        }
        return dicho;
    }
}
