// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

public record Entrada(bool Servidor, bool Comando, string Nombre, string Detalle, string Uso)
{
    public bool Fija => !Comando && (Detalle.Contains('R') || Detalle.Contains('I'));
    public bool Reinicia => !Comando && Detalle.Contains('L');
    public bool Trampa => !Comando && Detalle.Contains('C');
    /// <summary>Lista completa sacada de cmdlist y cvarlist del propio motor.</summary>
    public static Entrada[] Leer(string recurso)
    {
        using var r = new StreamReader(typeof(Entrada).Assembly.GetManifestResourceStream(recurso)!);
        return [.. r.ReadToEnd().Split('\n').Select(l => l.Split('|')).Select(p => new Entrada(p[0] == "S", p[1] == "C", p[2], p[3], p[4]))];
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
    /// <summary>
    /// La biblioteca de sonido que corresponde a cada programa. Una configuración guardada por una versión de 32 o de 64 bits
    /// distinta pide la otra, y el motor no lo soporta: se cierra al iniciar el sonido.
    /// </summary>
    public static string? Sonido(Edicion ed) => ed.EsMp ? "OpenAL32.dll" : ed.EsEt ? null : "OpenAL64.dll";

    /// <summary>Tras un cierre brusco, el juego pregunta por el modo seguro en una ventana que queda detrás. Se llama con el juego cerrado.</summary>
    public static void OlvidarCierre()
    {
        if (Ed.EsEt || !Directory.Exists(Documentos)) return;
        foreach (var f in Directory.GetDirectories(Documentos).SelectMany(c => Directory.GetFiles(c, "iowolf*.pid")))
            try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static readonly SemaphoreSlim turno = new(1);
    /// <summary>Juego que se está manejando ahora.</summary>
    public static Edicion Ed = Edicion.Coop;

    /// <summary>Solo para pruebas: carpeta de datos alternativa, con el juego en una ventana pequeña y sin sonido.</summary>
    public static readonly string? Prueba = Environment.GetEnvironmentVariable("PANELCOOP_PRUEBA");
    public static string Documentos => Prueba ?? (propio is { Casa.Length: > 0 } ? propio.Casa : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Ed.Docs));
    public static string CfgUsuario => Ed.EsEt ? CfgDePerfil() : Path.Combine(Documentos, Ed.DocsPrincipal, Ed.CfgUsuario);

    /// <summary>Enemy Territory guarda una configuración por mod y por perfil de jugador: sirve la última que usó.</summary>
    static string CfgDePerfil()
    {
        var todas = new[] { "legacy", "etmain" }.Select(m => Path.Combine(Documentos, m)).SelectMany(m => new[] { m }.Concat(Directory.Exists(Path.Combine(m, "profiles")) ? Directory.GetDirectories(Path.Combine(m, "profiles")) : []));
        return todas.Select(c => Path.Combine(c, Ed.CfgUsuario)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? Path.Combine(Documentos, "legacy", Ed.CfgUsuario);
    }

    public static bool Abierto
    {
        get { var p = Procesos(); foreach (var x in p) x.Dispose(); return p.Count > 0; }
    }

    /// <summary>En el multijugador, servidor y juego son el mismo programa: se descarta el servidor.</summary>
    static List<Process> Procesos() => [.. Process.GetProcessesByName(Path.GetFileNameWithoutExtension(propio?.Exe ?? Ed.ExeCliente)).Where(p => !Servidor.Propios.ContainsKey(p.Id))];

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> abiertas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Donde el juego puede buscar sus .cfg: la carpeta normal y las armadas para contenido externo.</summary>
    public static IEnumerable<string> Carpetas(string coop)
    {
        if (Ed.EsEt)
        {
            foreach (var m in new[] { "legacy", "etmain" }) yield return Directory.CreateDirectory(Path.Combine(Documentos, m)).FullName;
            yield break;
        }
        // Si no se puede escribir junto al juego, sirve su carpeta de Documentos: la mira antes que ninguna.
        var junto = Path.Combine(coop, Ed.Principal); var propia = Path.Combine(Documentos, Ed.DocsPrincipal);
        if (!abiertas.TryGetValue(junto, out var si)) abiertas[junto] = si = Rutas.PuedeEscribir(junto);
        if (!si) Directory.CreateDirectory(propia);
        yield return si ? junto : propia;
        if (!Ed.PorRcon && Directory.Exists(Servidor.CarpetaBiblioteca))
            foreach (var b in Directory.GetDirectories(Servidor.CarpetaBiblioteca).SelectMany(b => Regex.IsMatch(Path.GetFileName(b), @"^_s\d+$") ? Directory.GetDirectories(b) : [b])) if (Directory.Exists(Path.Combine(b, Ed.Principal))) yield return Path.Combine(b, Ed.Principal);
    }

    /// <returns>Lo que respondió el juego, o null si no leyó la orden.</returns>
    public static async Task<List<string>?> Enviar(string coop, IEnumerable<string> ordenes, int esperaMs = 500)
    {
        await turno.WaitAsync();
        try
        {
            // Cada mod escribe su registro en su propia carpeta.
            var log = (Directory.Exists(Documentos) ? Directory.GetDirectories(Documentos) : []).Select(d => new FileInfo(Path.Combine(d, Ed.Registro))).Where(f => f.Exists).ToDictionary(f => f.FullName, f => f.Length);
            var fin = "PANEL_FIN_" + Environment.TickCount64;      // así se sabe cuándo terminó, por lento que vaya el disco
            foreach (var c in Carpetas(coop)) await File.WriteAllTextAsync(Path.Combine(c, Orden), string.Join("\r\n", ordenes) + $"\r\necho {fin}\r\n", Encoding.ASCII);
            foreach (var p in Procesos()) using (p) await Pulsar(p.Id);
            for (int i = 0; i < 45; i++)      // hasta 7 s: recién cargado un mapa grande, el juego tarda en atender
            {
                await Task.Delay(150);
                if (Nuevo(log) is not { } t || !t.Contains("execing " + Orden)) continue;
                for (int k = 0; k < 80 && Nuevo(log)?.Contains(fin) != true; k++) await Task.Delay(100);
                await Task.Delay(esperaMs);      // lo que contesta el servidor llega un poco después
                t = Nuevo(log)!;
                return [.. t[t.IndexOf("execing " + Orden)..].Split('\n').Skip(1).Select(l => Servidor.SinColor(Ed.EsEt ? Servidor.SinHora(l.TrimEnd('\r')) : l.TrimEnd('\r')).Replace("[skipnotify]", "")).Where(l => l.Trim() != "" && !l.StartsWith("WARNING: shader") && l.Trim() != fin)];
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

    static async Task Pulsar(int pid)
    {
        List<IntPtr> v = [];
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var d); if (d == pid && IsWindowVisible(h)) v.Add(h); return true; }, 0);
        int vk = propio?.Vk ?? 0x7C, sc = propio?.Sc ?? 0x64;
        foreach (var h in v) PostMessage(h, 0x100, vk, 1 | sc << 16);
        await Task.Delay(60);
        foreach (var h in v) PostMessage(h, 0x101, vk, unchecked((nint)(int)(0xC0000001 | (uint)sc << 16)));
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

    /// <summary>Esconde las ventanas de un proceso (el servidor multijugador abre una vacía).</summary>
    public static void Ocultar(int pid) => EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var d); if (d == pid && IsWindowVisible(h)) ShowWindow(h, 0); return true; }, 0);

    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    delegate bool Ver(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(Ver f, IntPtr l);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32", EntryPoint = "PostMessageW")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
}
