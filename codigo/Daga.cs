// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Security.Cryptography;

namespace PanelCoop;

/// <summary>
/// Lanzamiento de cuchillos de RealRTCW en el coop. Es la lógica del servidor (qagame) recompilada con ese cambio; su código está
/// en la carpeta "daga". Va en una carpeta del panel que el servidor mira antes que la del juego: ningún archivo del juego se toca
/// y los jugadores no instalan nada.
/// </summary>
public static class Daga
{
    public const string Opcion = "@daga", Dll = "qagame_coop_x64.dll", Baneos = "serverbans.dat";
    /// <summary>La versión del coop de la que parte el cambio. Con otra podría faltar algo, así que no se usa.</summary>
    const string Original = "26e068e47c588604835ed77ec1ba2b8721e359ad0eb3a5c7386577fa0d833f28";
    /// <summary>Botón de disparo alterno: "+attack2" lanza y lo que ya hacía el botón se conserva para las demás armas.</summary>
    public const string Boton = "MOUSE2", Lanzar = "+attack2";

    public static bool Compatible(string coopmain) => Huella(Path.Combine(coopmain, Dll)) == Original;

    public static string Carpeta(string biblioteca) => Path.Combine(biblioteca, "_daga");

    public static void Poner(string coopmain)
    {
        Directory.CreateDirectory(coopmain);
        using var r = typeof(Daga).Assembly.GetManifestResourceStream("qagame_daga.dll")!;
        var datos = new byte[r.Length]; r.ReadExactly(datos);
        var destino = Path.Combine(coopmain, Dll);
        if (Huella(destino) == Convert.ToHexStringLower(SHA256.HashData(datos))) return;
        // Puede ser un enlace al archivo del juego: se quita y se crea otro, nunca se escribe encima.
        File.Delete(destino);
        using var w = new FileStream(destino, FileMode.CreateNew); w.Write(datos);
    }

    /// <summary>Copia los .cfg del usuario, por si los ejecuta desde la terminal, y sus baneos.</summary>
    public static void Traer(string juego, string panel)
    {
        foreach (var f in new DirectoryInfo(juego).GetFiles("*.cfg").Where(f => !f.Name.StartsWith("panel_", StringComparison.OrdinalIgnoreCase)))
            if (new FileInfo(Path.Combine(panel, f.Name)) is var y && (!y.Exists || f.LastWriteTimeUtc > y.LastWriteTimeUtc)) f.CopyTo(y.FullName, true);
        Igualar(juego, panel);
    }

    /// <summary>Los baneos se guardan en la carpeta del servidor: se copia el archivo más nuevo a la otra.</summary>
    public static void Igualar(string a, string b)
    {
        var (x, y) = (new FileInfo(Path.Combine(a, Baneos)), new FileInfo(Path.Combine(b, Baneos)));
        if (!x.Exists && !y.Exists) return;
        try
        {
            if (!y.Exists || x.Exists && x.LastWriteTimeUtc > y.LastWriteTimeUtc) x.CopyTo(y.FullName, true);
            else if (!x.Exists || y.LastWriteTimeUtc > x.LastWriteTimeUtc) y.CopyTo(x.FullName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // carpeta de solo lectura: quedan en la otra
    }

    static string Huella(string f)
    {
        if (!File.Exists(f)) return "";
        using var s = File.OpenRead(f); return Convert.ToHexStringLower(SHA256.HashData(s));
    }

    /// <summary>Lo que se asigna al botón derecho; null si ya lanza o si es tu botón de disparar.</summary>
    public static string? Bind(string? actual) => actual == null || actual == "" ? $"{Lanzar}; weapalt"
        : actual.Contains("+attack", StringComparison.OrdinalIgnoreCase) ? null : $"{Lanzar}; {actual}";
}
