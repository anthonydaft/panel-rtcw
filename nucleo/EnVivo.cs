// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <param name="Tipo">J = persona, B = bot, E = personaje del mapa.</param>
/// <param name="Equipo">1 y 2 = los dos bandos, 3 = mirando.</param>
/// <param name="Clase">Clase del jugador, si el juego las tiene; -1 si no.</param>
public record Punto(char Tipo, int Num, int Equipo, int Salud, int Giro, double X, double Y, double Z, int Clase, string Nombre)
{
    public bool Persona => Tipo == 'J';
    public bool Vivo => Salud > 0 && Equipo is 1 or 2 && Salud > 0;
}
public record Escena(string Mapa, int Hora, Punto[] Puntos);

/// <summary>
/// Mapa en vivo. El servidor escribe un texto corto con la posición de todos, cinco veces por segundo y solo mientras alguien
/// mira el mapa. Cómo lo consigue cada juego lo sabe su adaptador.
/// </summary>
public static class EnVivo
{
    public const string Opcion = "@mapa", Archivo = "panel_mapa.txt", Guion = "panel_mapa.lua";
    public static string Orden(bool si) => $"set g_panelMap \"{(si ? 1 : 0)}\"";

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

    public static string Clase(Punto p, Edicion ed) => ed.Clase(p);
    public static string Cuantos(int n, string uno, string varios) => n == 1 ? "1 " + uno : $"{n} {varios}";
}
