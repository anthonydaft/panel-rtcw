// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <param name="Motivo">Va en el nombre del archivo, siempre en español.</param>
public record Copia(string Ruta, DateTime Fecha, string Motivo)
{
    public string Texto { get { var t = Motivo.StartsWith(Respaldos.Antes) ? Tr(Respaldos.Antes) + Motivo[Respaldos.Antes.Length..] : Tr(Motivo); return char.ToUpper(t[0]) + t[1..]; } }
}

/// <summary>Copias de seguridad: perfiles, ajustes y baneos en un .zip. Las contraseñas van cifradas, como en el disco.</summary>
public static class Respaldos
{
    public const string Diaria = "automática", Manual = "manual", Antes = "antes de la ", Restaurada = "antes de restaurar", Programada = "programada"; const int Guardar = 10; const long Tope = 20_000_000;
    public static string Carpeta => Path.Combine(Datos.Carpeta, "respaldos");

    /// <summary>De la más nueva a la más vieja.</summary>
    public static List<Copia> Lista()
    {
        if (!Directory.Exists(Carpeta)) return [];
        return [.. Directory.GetFiles(Carpeta, "*.zip").Select(f => (f, m: Regex.Match(Path.GetFileName(f), @"^(\d{4}-\d\d-\d\d \d\d\.\d\d\.\d\d)(?: \d+)? (.+)\.zip$")))
            .Where(x => x.m.Success && DateTime.TryParseExact(x.m.Groups[1].Value, "yyyy-MM-dd HH.mm.ss", null, 0, out _))
            .Select(x => new Copia(x.f, DateTime.ParseExact(x.m.Groups[1].Value, "yyyy-MM-dd HH.mm.ss", null), x.m.Groups[2].Value)).OrderByDescending(c => c.Ruta, StringComparer.Ordinal)];
    }

    public static string Crear(Datos d, string motivo)
    {
        Directory.CreateDirectory(Carpeta); var ahora = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"); var ruta = Path.Combine(Carpeta, $"{ahora} {motivo}.zip");
        for (int i = 2; File.Exists(ruta); i++) ruta = Path.Combine(Carpeta, $"{ahora} {i} {motivo}.zip");
        var tmp = ruta + ".tmp";
        using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            void Poner(string n, string t) { using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write(t); }
            Poner("perfiles.json", d.Texto());
            foreach (var (nombre, archivos) in Baneos(d))
                // Si hay dos copias de los mismos baneos, manda la más reciente.
                if (archivos.Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() is { } f && new FileInfo(f).Length < Tope && Leer(f) is { Length: > 0 } t) Poner("baneos/" + nombre, t);
        }
        File.Move(tmp, ruta);
        foreach (var vieja in Lista().GroupBy(c => c.Motivo).Where(g => g.Key is Diaria or Programada).SelectMany(g => g.Skip(Guardar))) File.Delete(vieja.Ruta);
        return ruta;
    }

    /// <summary>Una al día, al abrir el panel.</summary>
    public static void Hoy(Datos d) { if (Lista().All(c => c.Motivo != Diaria || c.Fecha.Date != DateTime.Today)) Crear(d, Diaria); }

    /// <summary>Lee una copia sin aplicarla; explica por qué no vale.</summary>
    public static Datos Abrir(string ruta)
    {
        try
        {
            using var z = ZipFile.OpenRead(ruta);
            var e = z.GetEntry("perfiles.json"); if (e == null || e.Length > Tope) throw new InvalidOperationException(Tr("Ese archivo no es una copia de seguridad del panel."));
            using var r = new StreamReader(e.Open()); return Datos.Leer(r.ReadToEnd());
        }
        catch (Exception x) when (x is InvalidDataException or JsonException or NotSupportedException or ArgumentException) { throw new InvalidOperationException(Tr("La copia de seguridad está dañada o no es del panel.")); }
    }

    /// <summary>Repone perfiles y baneos. Antes guarda cómo estaba todo. Los servidores deben estar apagados.</summary>
    public static Datos Restaurar(string ruta, Datos actual)
    {
        var d = Abrir(ruta); Crear(actual, Restaurada); d.Idioma = actual.Idioma; d.Guardar();
        using var z = ZipFile.OpenRead(ruta);
        foreach (var (nombre, archivos) in Baneos(Datos.Cargar()))
            if (z.GetEntry("baneos/" + nombre) is { } e && e.Length < Tope)
            {
                using var r = new StreamReader(e.Open()); var t = r.ReadToEnd();
                // En todas las carpetas del servidor: así no gana después una más nueva.
                foreach (var a in archivos.Where((a, i) => i == 0 || File.Exists(a)).Where(a => Directory.Exists(Path.GetDirectoryName(a)))) Escribir(a, t);
            }
        return Datos.Cargar();
    }

    /// <summary>Los de cada servidor. Algunos juegos los guardan dentro de su configuración.</summary>
    static IEnumerable<(string Nombre, string[] Archivos)> Baneos(Datos d)
    {
        foreach (var (ed, n) in d.Perfiles.Select(p => (p.Ed, p.Espacio)).Distinct())
        {
            var carpeta = ed.Carpeta(d); if (carpeta == "") continue;
            foreach (var b in ed.Baneos(d, carpeta, n)) yield return (b.Nombre + (n < 2 ? "" : "_" + n) + ".txt", b.Archivos);
        }
    }
    const string EnCfg = "(?m)^seta? g_banIPs \"([^\"]*)\"";
    static string Leer(string f) { var t = File.ReadAllText(f, Encoding.Latin1); return f.EndsWith(".cfg") ? Regex.Match(t, EnCfg).Groups[1].Value : t; }
    static void Escribir(string f, string t)
    {
        if (!f.EndsWith(".cfg")) { File.WriteAllText(f, t, Encoding.Latin1); return; }
        if (!Regex.IsMatch(t, @"^[\d.\s*!-]*$")) return;      // solo direcciones: una copia ajena no debe colar órdenes
        var linea = $"seta g_banIPs \"{t}\""; var ya = File.Exists(f) ? File.ReadAllText(f, Encoding.Latin1) : "";
        File.WriteAllText(f, Regex.IsMatch(ya, EnCfg) ? Regex.Replace(ya, EnCfg, linea) : ya + linea + "\r\n", Encoding.Latin1);
    }
}
