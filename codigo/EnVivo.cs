// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <param name="Tipo">J = persona, B = bot, E = personaje del mapa (enemigos y aliados del coop).</param>
/// <param name="Equipo">1 = Eje, 2 = Aliados, 3 = mirando.</param>
/// <param name="Clase">Clase de Enemy Territory; -1 si no hay.</param>
public record Punto(char Tipo, int Num, int Equipo, int Salud, int Giro, double X, double Y, double Z, int Clase, string Nombre)
{
    public bool Persona => Tipo == 'J';
    public bool Vivo => Salud > 0 && Equipo is 1 or 2 && Salud > 0;
}
public record Escena(string Mapa, int Hora, Punto[] Puntos);

/// <summary>
/// Mapa en vivo. El servidor escribe un texto corto con la posición de todos, cinco veces por segundo y solo mientras alguien
/// mira el mapa: en el coop y en el multijugador sin bots lo hace la lógica del panel; en ET: Legacy y con Omni-bot, un guion Lua.
/// </summary>
public static class EnVivo
{
    public const string Opcion = "@mapa", Archivo = "panel_mapa.txt", Guion = "panel_mapa.lua";
    public static string Orden(bool si) => $"set g_panelMap \"{(si ? 1 : 0)}\"";

    // Multijugador: sin bots, la lógica de iortcw recompilada (carpeta "multi"); con bots, la variante de Omni-bot con guiones que trae el juego.
    const string DllMulti = "qagame_mp_x86.dll", OriginalMulti = "2bffe8921de03d7d71eda6c4bf8cc0fa07dbd2f258d213dfe1cbdbc18015b5e7", OmniConGuiones = "d6b3d048dbd13e05a7f810f436590e16023fe372115ceb1e1d786cb3cc986689";
    /// <summary>Prepara la carpeta del servidor multijugador para dar posiciones; los archivos del juego no se tocan.</summary>
    /// <returns>false si esa instalación, ese mapa o ese mod usan otra lógica.</returns>
    public static bool PrepararMulti(string juego, string datos, string mod, bool bots)
    {
        if (mod == "")
        {
            if (Daga.Huella(Path.Combine(juego, "Main", DllMulti)) != OriginalMulti) return false;
            Daga.Poner(Path.Combine(datos, "Main"), "qagame_multi.dll", DllMulti); return true;
        }
        var guiones = Path.Combine(juego, "omnibot", "with_lua");
        if (mod != "omnibot" || !bots || !File.Exists(Path.Combine(guiones, "lua5.1.dll")) || Daga.Huella(Path.Combine(guiones, DllMulti)) != OmniConGuiones) return false;
        var destino = Path.Combine(datos, mod, DllMulti);
        if (Daga.Huella(destino) != OmniConGuiones) { Directory.CreateDirectory(Path.GetDirectoryName(destino)!); File.Delete(destino); File.Copy(Path.Combine(guiones, DllMulti), destino); }
        // Windows busca lua5.1.dll en el PATH, que el servidor hereda del panel.
        var ruta = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!ruta.Split(';').Contains(guiones, StringComparer.OrdinalIgnoreCase)) Environment.SetEnvironmentVariable("PATH", guiones + ";" + ruta);
        PonerGuion(Path.Combine(datos, mod)); return true;
    }
    /// <summary>Con el mapa en vivo apagado, el servidor vuelve a la lógica del juego.</summary>
    public static void QuitarMulti(string datos) { foreach (var m in new[] { "Main", "omnibot" }) if (File.Exists(Path.Combine(datos, m, DllMulti))) File.Delete(Path.Combine(datos, m, DllMulti)); }

    /// <returns>null si el archivo todavía se estaba escribiendo o no es lo que se espera.</returns>
    public static Escena? Leer(string texto)
    {
        var l = texto.Split('\n');
        var c = Regex.Match(l[0], @"^PANELMAPA ([\w\-+]+) (-?\d+)\r?$");
        if (!c.Success || l.Length < 3 || l[^2].TrimEnd('\r') != "FIN") return null;
        var p = new List<Punto>();
        foreach (var x in l[1..^2])
        {
            var m = Regex.Match(x, @"^([JBE]) (\d{1,4}) (\d) (\d{1,5}) (-?\d{1,6}) (-?\d{1,7}) (-?\d{1,7}) (-?\d{1,7}) (-?\d{1,2}) (.*?)\r?$");
            if (!m.Success) continue;
            int N(int i) => int.Parse(m.Groups[i].Value);
            p.Add(new(m.Groups[1].Value[0], N(2), N(3), N(4), N(5), N(6), N(7), N(8), N(9), Servidor.SinColor(m.Groups[10].Value)));
        }
        return new(c.Groups[1].Value, int.TryParse(c.Groups[2].Value, out var h) ? h : 0, [.. p]);
    }

    /// <summary>El servidor reescribe el archivo cinco veces por segundo: si se pilla a medias, se vuelve a leer enseguida.</summary>
    public static Escena? LeerArchivo(string ruta)
    {
        for (int i = 0; i < 4 && File.Exists(ruta); i++)
        {
            if (i > 0) Thread.Sleep(10);
            try
            {
                using var f = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (f.Length > 100_000) return null;
                using var r = new StreamReader(f, Encoding.Latin1); if (Leer(r.ReadToEnd()) is { } e) return e;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    public static void PonerGuion(string carpeta)
    {
        Directory.CreateDirectory(carpeta);
        using var r = typeof(EnVivo).Assembly.GetManifestResourceStream(Guion)!; using var w = File.Create(Path.Combine(carpeta, Guion)); r.CopyTo(w);
    }

    static readonly string[] clases = ["Soldado", "Médico", "Ingeniero", "Operaciones", "Encubierto"];
    public static string Clase(Punto p, Edicion ed) => p.Clase < 0 || p.Clase >= clases.Length ? "" : ed.EsMp && p.Clase == 3 ? "Teniente" : clases[p.Clase];
}
