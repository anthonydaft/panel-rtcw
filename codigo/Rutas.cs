// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PanelCoop;

/// <summary>Dónde vive cada cosa. El panel funciona instalado o suelto en una carpeta.</summary>
public static class Rutas
{
    public const string Version = "2.2.0";
    public static readonly string Programa = AppContext.BaseDirectory;
    /// <summary>El instalador deja esta marca; sin ella el panel guarda todo a su lado (modo portátil).</summary>
    public static readonly bool Instalado = File.Exists(Path.Combine(Programa, "instalado.txt"));
    public static readonly string Datos = Environment.GetEnvironmentVariable("PANELRTCW_DATOS")
        ?? (Instalado ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Panel RTCW") : Programa);

    /// <summary>
    /// Los enlaces solo funcionan dentro de un mismo disco: si el juego está en otro, la carpeta de unión va con él.
    /// Además el motor tiene que poder escribir ahí: con acentos y sin nombres cortos solo sirve una carpeta dentro de la del juego.
    /// </summary>
    public static string Biblioteca(string coop)
    {
        var mia = Path.Combine(Datos, "biblioteca");
        if (coop == "") return mia;
        var dentro = Path.Combine(coop, "PanelRTCW", "biblioteca");
        string[] orden = string.Equals(Path.GetPathRoot(coop), Path.GetPathRoot(Datos), StringComparison.OrdinalIgnoreCase)
            ? [mia, dentro] : [Path.Combine(Path.GetDirectoryName(coop.TrimEnd('\\'))!, "PanelRTCW", "biblioteca"), dentro, mia];
        if (!Directory.Exists(coop)) return orden[0];
        return orden.FirstOrDefault(r => Servidor.Admite(r, coop) && PuedeEscribir(r)) ?? orden[0];
    }

    /// <summary>La carpeta que existe más cerca de esa ruta.</summary>
    public static string Existente(string ruta)
    {
        while (!Directory.Exists(ruta) && Path.GetDirectoryName(ruta) is { } p) ruta = p;
        return ruta;
    }

    public static bool PuedeEscribir(string carpeta)
    {
        try { using var f = new FileStream(Path.Combine(Existente(carpeta), "panel_" + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Los permisos denegados llegan como un error técnico en el idioma de .NET.</summary>
    public static string Explicar(Exception e) => e is not UnauthorizedAccessException ? e.Message
        : "Windows no deja al panel escribir en esta carpeta. Dale permiso a tu usuario o mueve el juego a otra."
            + (Regex.Match(e.Message, @"[A-Za-z]:\\[^'""]+") is { Success: true } m ? "\n" + Path.GetDirectoryName(m.Value.TrimEnd('.')) : "");

    /// <summary>Busca una carpeta de juego: primero donde está el panel, luego en las bibliotecas de Steam y en GOG.</summary>
    public static string Buscar(string relativa, Func<string, bool> vale)
    {
        for (var d = new DirectoryInfo(Programa); d != null; d = d.Parent) { if (vale(d.FullName)) return d.FullName; var c = Path.Combine(d.FullName, relativa); if (vale(c)) return c; }
        foreach (var b in Bibliotecas()) { var c = Path.Combine(b, "steamapps", "common", relativa); if (vale(c)) return c; }
        foreach (var g in Gog()) foreach (var c in new[] { g, Path.Combine(g, Path.GetFileName(relativa)) }) if (vale(c)) return c;
        return "";
    }

    /// <summary>Lo instalado aparte, sin Steam.</summary>
    public static string Programas(string nombre, Func<string, bool> vale) =>
        new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(f => Path.Combine(Environment.GetFolderPath(f), nombre)).FirstOrDefault(vale) ?? "";

    static IEnumerable<string> Bibliotecas()
    {
        string? steam = null;
        try { steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string; }
        catch (Exception e) when (e is IOException or System.Security.SecurityException) { }
        if (string.IsNullOrEmpty(steam)) yield break;
        steam = Path.GetFullPath(steam); yield return steam;
        foreach (var b in LeerBibliotecas(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))) yield return b;
    }
    public static List<string> LeerBibliotecas(string vdf)
    {
        try { return [.. Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(Path.IsPathRooted)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
    static List<string> Gog()
    {
        var r = new List<string>();
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            foreach (var n in k?.GetSubKeyNames() ?? []) { using var j = k!.OpenSubKey(n); if (j?.GetValue("path") is string p && Path.IsPathRooted(p)) r.Add(p); }
        }
        catch (Exception e) when (e is IOException or System.Security.SecurityException or UnauthorizedAccessException) { }
        return r;
    }
}
