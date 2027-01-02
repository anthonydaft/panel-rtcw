// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Dónde vive cada cosa. El panel funciona instalado o suelto en una carpeta.</summary>
public static class Rutas
{
    public const string Version = "2.7.1";
    public static readonly string Programa = AppContext.BaseDirectory;
    /// <summary>El instalador deja esta marca; sin ella el panel guarda todo a su lado (modo portátil).</summary>
    public static readonly bool Instalado = File.Exists(Path.Combine(Programa, "instalado.txt"));
    public static readonly string Datos = Environment.GetEnvironmentVariable("PANELRTCW_DATOS")
        ?? (Instalado ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Panel RTCW") : Programa);

    /// <summary>
    /// Los enlaces solo funcionan dentro de un mismo disco: si el juego está en otro, la carpeta de unión va con él.
    /// Además el motor tiene que poder escribir ahí: con acentos y sin nombres cortos solo sirve una carpeta dentro de la del juego.
    /// </summary>
    public static string Biblioteca(string juego)
    {
        var mia = Path.Combine(Datos, "biblioteca");
        if (juego == "") return mia;
        var dentro = Path.Combine(juego, "PanelRTCW", "biblioteca");
        string[] orden = string.Equals(Path.GetPathRoot(juego), Path.GetPathRoot(Datos), StringComparison.OrdinalIgnoreCase)
            ? [mia, dentro] : [Path.Combine(Path.GetDirectoryName(juego.TrimEnd('\\'))!, "PanelRTCW", "biblioteca"), dentro, mia];
        if (!Directory.Exists(juego)) return orden[0];
        return orden.FirstOrDefault(r => Servidor.Admite(r, juego) && PuedeEscribir(r)) ?? orden[0];
    }

    /// <summary>La carpeta que existe más cerca de esa ruta.</summary>
    public static string Existente(string ruta)
    {
        while (!Directory.Exists(ruta) && Path.GetDirectoryName(ruta) is { } p) ruta = p;
        return ruta;
    }

    /// <summary>El que se eligió en el instalador; solo cuenta la primera vez.</summary>
    public static string? IdiomaInstalado
    {
        get { try { return Instalado && File.Exists(Path.Combine(Programa, "idioma.txt")) ? File.ReadAllText(Path.Combine(Programa, "idioma.txt")).Trim() : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    }

    public static bool PuedeEscribir(string carpeta)
    {
        try { using var f = new FileStream(Path.Combine(Existente(carpeta), "panel_" + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Guarda un archivo de forma que siempre quede entero: el nuevo o el de antes. Espera a que esté de verdad en el disco, porque con
    /// un corte de luz Windows puede dejar el nombre nuevo con el contenido vacío. Si otro programa lo está leyendo, lo vuelve a intentar.
    /// </summary>
    public static void Guardar(string ruta, string texto)
    {
        var tmp = ruta + ".tmp"; bool escrito = false;
        lock (guarda)
            for (int i = 0; ; i++)
                try
                {
                    if (!escrito) using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(new System.Text.UTF8Encoding(false).GetBytes(texto)); f.Flush(true); }
                    escrito = true; File.Move(tmp, ruta, true); return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i >= 20) throw; Thread.Sleep(25); }
    }
    static readonly Lock guarda = new();

    /// <summary>Los permisos denegados llegan como un error técnico en el idioma de .NET.</summary>
    public static string Explicar(Exception e) => e is not UnauthorizedAccessException ? e.Message
        : Tr("Windows no deja al panel escribir en esta carpeta. Dale permiso a tu usuario o mueve el juego a otra.")
            + (Regex.Match(e.Message, @"[A-Za-z]:\\[^'""]+") is { Success: true } m ? "\n" + Path.GetDirectoryName(m.Value.TrimEnd('.')) : "");

    /// <summary>Busca una carpeta de juego: primero donde está el panel, luego en las tiendas de juegos.</summary>
    public static string Buscar(string relativa, Func<string, bool> vale)
    {
        for (var d = new DirectoryInfo(Programa); d != null; d = d.Parent) { if (vale(d.FullName)) return d.FullName; var c = Path.Combine(d.FullName, relativa); if (vale(c)) return c; }
        foreach (var b in Plataforma.Actual.Bibliotecas()) { var c = Path.Combine(b, "steamapps", "common", relativa); if (vale(c)) return c; }
        foreach (var g in Plataforma.Actual.Instalados()) foreach (var c in new[] { g, Path.Combine(g, Path.GetFileName(relativa)) }) if (vale(c)) return c;
        return "";
    }

    /// <summary>Lo instalado aparte, sin tienda.</summary>
    public static string Programas(string nombre, Func<string, bool> vale) =>
        Plataforma.Actual.CarpetasDeProgramas().Select(f => Path.Combine(f, nombre)).FirstOrDefault(vale) ?? "";

    public static List<string> LeerBibliotecas(string vdf)
    {
        try { return [.. Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(Path.IsPathRooted)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
}
