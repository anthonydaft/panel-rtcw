// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <param name="Detalle">En un comando, su explicación; en una variable, sus marcas.</param>
/// <param name="Uso">En un comando, cómo se completa; en una variable, su valor de fábrica.</param>
public record Entrada(bool Servidor, bool Comando, string Nombre, string Detalle, string Uso)
{
    public string Detalle { get => Comando ? Tr(field) : field; init; } = Detalle;
    public string Uso { get => Comando ? Tr(field) : field; init; } = Uso;
    public bool Fija => !Comando && (Detalle.Contains('R') || Detalle.Contains('I'));
    public bool Reinicia => !Comando && Detalle.Contains('L');
    public bool Trampa => !Comando && Detalle.Contains('C');
    /// <summary>Lista completa sacada de cmdlist y cvarlist del propio motor.</summary>
    public static Entrada[] Leer(System.Reflection.Assembly de, string recurso)
    {
        using var r = new StreamReader(de.GetManifestResourceStream(recurso)!);
        return [.. r.ReadToEnd().Replace("\r", "").Split('\n').Select(l => l.Split('|')).Select(p => new Entrada(p[0] == "S", p[1] == "C", p[2], p[3], p[4]))];
    }
}

/// <summary>
/// Envía órdenes al juego abierto: las escribe en panel_orden.cfg y le pulsa F13, tecla que
/// "Entrar a jugar" deja asignada a "exec panel_orden.cfg". Funciona sin foco, pero no en el menú.
/// </summary>
public static class Juego
{
    public const string Orden = "panel_orden.cfg", Config = "panel_juego.cfg", Tecla = "F13";
    /// <summary>El programa con el que se juega, cuando no es el único posible.</summary>
    static Cliente? propio;
    public static string TeclaViva => propio?.Tecla ?? Tecla;
    public static void Preparar(Edicion ed, Datos d) { Ed = ed; propio = ed.Cliente(d); }
    /// <summary>Tras un cierre brusco, el juego pregunta por el modo seguro en una ventana que queda detrás. Se llama con el juego cerrado.</summary>
    public static void OlvidarCierre()
    {
        if (Ed.MarcaDeCierre is not { } marca || !Directory.Exists(Documentos)) return;
        foreach (var f in Directory.GetDirectories(Documentos).SelectMany(c => Directory.GetFiles(c, marca)))
            try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static readonly SemaphoreSlim turno = new(1);
    /// <summary>Juego que se está manejando ahora.</summary>
    public static Edicion Ed { get => ed ??= Edicion.Primera; set => ed = value; }
    static Edicion? ed;

    /// <summary>Solo para pruebas: carpeta de datos alternativa, con el juego en una ventana pequeña y sin sonido.</summary>
    public static readonly string? Prueba = Environment.GetEnvironmentVariable("PANELCOOP_PRUEBA");
    public static string Documentos => Prueba ?? (propio is { Casa.Length: > 0 } ? propio.Casa : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Ed.Docs));
    public static string CfgUsuario => Ed.CfgDeUsuario(Documentos);

    public static bool Abierto
    {
        get { var p = Procesos(); foreach (var x in p) x.Dispose(); return p.Count > 0; }
    }

    /// <summary>A veces servidor y juego son el mismo programa: se descarta el servidor.</summary>
    static List<Process> Procesos() => [.. Process.GetProcessesByName(Path.GetFileNameWithoutExtension(propio?.Exe ?? Ed.ExeCliente)).Where(p => !Servidor.Propios.ContainsKey(p.Id))];

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> abiertas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Donde el juego puede buscar sus .cfg: la carpeta normal y las armadas para contenido externo.</summary>
    public static IEnumerable<string> Carpetas(string juego)
    {
        if (Ed.CarpetasDeOrdenes(Documentos) is { } propias)
        {
            foreach (var c in propias) yield return Directory.CreateDirectory(c).FullName;
            yield break;
        }
        // Si no se puede escribir junto al juego, sirve su carpeta de Documentos: la mira antes que ninguna.
        var junto = Path.Combine(juego, Ed.Principal); var propia = Path.Combine(Documentos, Ed.DocsPrincipal);
        if (!abiertas.TryGetValue(junto, out var si)) abiertas[junto] = si = Rutas.PuedeEscribir(junto);
        if (!si) Directory.CreateDirectory(propia);
        yield return si ? junto : propia;
        if (Ed.UsaBiblioteca && Directory.Exists(Servidor.CarpetaBiblioteca))
            foreach (var b in Directory.GetDirectories(Servidor.CarpetaBiblioteca).SelectMany(b => Regex.IsMatch(Path.GetFileName(b), @"^_s\d+$") ? Directory.GetDirectories(b) : [b])) if (Directory.Exists(Path.Combine(b, Ed.Principal))) yield return Path.Combine(b, Ed.Principal);
    }

    /// <returns>Lo que respondió el juego, o null si no leyó la orden.</returns>
    public static async Task<List<string>?> Enviar(string juego, IEnumerable<string> ordenes, int esperaMs = 500)
    {
        await turno.WaitAsync();
        try
        {
            // Cada mod escribe su registro en su propia carpeta.
            var log = (Directory.Exists(Documentos) ? Directory.GetDirectories(Documentos) : []).Select(d => new FileInfo(Path.Combine(d, Ed.Registro))).Where(f => f.Exists).ToDictionary(f => f.FullName, f => f.Length);
            var fin = "PANEL_FIN_" + Environment.TickCount64;      // así se sabe cuándo terminó, por lento que vaya el disco
            foreach (var c in Carpetas(juego)) await File.WriteAllTextAsync(Path.Combine(c, Orden), string.Join("\r\n", ordenes) + $"\r\necho {fin}\r\n", Encoding.ASCII);
            foreach (var p in Procesos()) using (p) await Plataforma.Actual.Pulsar(p.Id, propio?.Vk ?? 0x7C, propio?.Sc ?? 0x64);
            for (int i = 0; i < 45; i++)      // hasta 7 s: recién cargado un mapa grande, el juego tarda en atender
            {
                await Task.Delay(150);
                if (Nuevo(log) is not { } t || !t.Contains("execing " + Orden)) continue;
                for (int k = 0; k < 80 && Nuevo(log)?.Contains(fin) != true; k++) await Task.Delay(100);
                await Task.Delay(esperaMs);      // lo que contesta el servidor llega un poco después
                t = Nuevo(log)!;
                return [.. t[t.IndexOf("execing " + Orden)..].Split('\n').Skip(1).Select(l => Servidor.SinColor(Ed.LineaDeJuego(l.TrimEnd('\r'))).Replace("[skipnotify]", "")).Where(l => l.Trim() != "" && !l.StartsWith("WARNING: shader") && l.Trim() != fin)];
            }
            return null;
        }
        finally { turno.Release(); }
    }

    static string? Nuevo(Dictionary<string, long> antes)
    {
        foreach (var (ruta, largo) in antes)
        {
            using var f = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length <= largo) continue;
            f.Position = largo;
            using var r = new StreamReader(f, Encoding.Latin1);
            return r.ReadToEnd();
        }
        return null;
    }

    /// <summary>Valores guardados en la configuración del juego.</summary>
    public static Dictionary<string, string> Leer(string patron)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (Match m in Regex.Matches(File.ReadAllText(CfgUsuario, Encoding.Latin1), patron, RegexOptions.Multiline)) d[m.Groups[1].Value] = m.Groups[2].Value; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return d;
    }
    public static Dictionary<string, string> Teclas() => Leer("^bind (\\S+) \"([^\"]*)\"");
    public static Dictionary<string, string> Variables() => Leer("^seta (\\S+) \"([^\"]*)\"");
}
