// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Zona del mapa en unidades del juego: X crece a la derecha, Y hacia arriba.</summary>
public readonly record struct Zona(double X0, double Y0, double X1, double Y1)
{
    public double Ancho => X1 - X0;
    public double Alto => Y1 - Y0;
}

/// <summary>El suelo de un mapa visto desde arriba, sacado de su archivo .bsp. No guarda ni copia nada del juego.</summary>
public sealed class Plano
{
    /// <summary>Triángulos que miran hacia arriba: 9 números cada uno.</summary>
    readonly float[] t;
    public int Triangulos => t.Length / 9;
    public Zona Todo { get; }
    /// <summary>Imagen del mapa que trae Enemy Territory y la zona que cubre.</summary>
    public byte[]? Foto { get; private set; }
    public Zona ZonaFoto { get; private set; }

    Plano(float[] t, Zona z) { this.t = t; Todo = z; }

    /// <summary>Busca el mapa en los .pk3 en el orden en que los mira el juego: primero la carpeta más específica y, en ella, el último nombre.</summary>
    public static Plano? Buscar(string id, IEnumerable<string> carpetas)
    {
        byte[]? bsp = null, foto = null;
        foreach (var f in carpetas.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(c => Directory.GetFiles(c, "*.pk3").OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)))
            try
            {
                using var z = ZipFile.OpenRead(f);
                byte[]? Sacar(string n)
                {
                    var e = z.GetEntry(n) ?? z.Entries.FirstOrDefault(e => e.FullName.Equals(n, StringComparison.OrdinalIgnoreCase));
                    if (e is not { Length: > 0 and < 150_000_000 }) return null;
                    var b = new byte[e.Length]; using var s = e.Open(); s.ReadExactly(b); return b;
                }
                bsp ??= Sacar($"maps/{id}.bsp"); foto ??= Sacar($"levelshots/{id}_cc.tga");
                if (bsp != null && foto != null) break;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { }
        if (bsp == null || Leer(bsp) is not { } p) return null;
        if (foto != null && Coordenadas(bsp) is { } zf) { p.Foto = foto; p.ZonaFoto = zf; }
        return p;
    }

    static (int, int) Parte(byte[] d, int i) => (Ent(d, 8 + 8 * i), Ent(d, 12 + 8 * i));
    static int Ent(byte[] d, int o) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o, 4));
    static float Dec(byte[] d, int o) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(o, 4));

    static Zona? Coordenadas(byte[] d)
    {
        var (o, n) = Parte(d, 0); var s = Encoding.Latin1.GetString(d, o, Math.Min(n, 20000));
        var c = System.Globalization.CultureInfo.InvariantCulture;
        double[]? V(string k) => Regex.Match(s, $"\"{k}\"\\s+\"(-?[\\d.]+)\\s+(-?[\\d.]+)", RegexOptions.IgnoreCase) is { Success: true } m && double.TryParse(m.Groups[1].Value, c, out var a) && double.TryParse(m.Groups[2].Value, c, out var b) ? [a, b] : null;
        if (V("mapcoordsmins") is not { } a || V("mapcoordsmaxs") is not { } b || a[0] == b[0] || a[1] == b[1]) return null;
        return new(Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Max(a[0], b[0]), Math.Max(a[1], b[1]));
    }

    public static Plano? Leer(byte[] d)
    {
        try
        {
            if (d.Length < 200 || Encoding.ASCII.GetString(d, 0, 4) != "IBSP" || Ent(d, 4) is not (46 or 47)) return null;
            var (so, sl) = Parte(d, 1); var (vo, vl) = Parte(d, 10); var (io, il) = Parte(d, 11); var (fo, fl) = Parte(d, 13);
            // Cielo (4) y lo que el juego no dibuja (128).
            var fuera = new bool[sl / 72];
            for (int i = 0; i < fuera.Length; i++) fuera[i] = (Ent(d, so + 72 * i + 64) & 0x84) != 0 || Encoding.ASCII.GetString(d, so + 72 * i, 64).Contains("sky", StringComparison.OrdinalIgnoreCase);
            var l = new List<float>(200_000);
            void Poner(int a, int b, int c)
            {
                if ((uint)a >= vl / 44 || (uint)b >= vl / 44 || (uint)c >= vl / 44) return;
                int A = vo + 44 * a, B = vo + 44 * b, C = vo + 44 * c;
                if (Dec(d, A + 36) + Dec(d, B + 36) + Dec(d, C + 36) < 1.5f) return;      // de promedio, no mira hacia arriba
                foreach (var v in new[] { A, B, C }) { l.Add(Dec(d, v)); l.Add(Dec(d, v + 4)); l.Add(Dec(d, v + 8)); }
            }
            for (int i = 0; i < fl / 104; i++)
            {
                int f = fo + 104 * i, sh = Ent(d, f), tipo = Ent(d, f + 8), v0 = Ent(d, f + 12), i0 = Ent(d, f + 20), ni = Ent(d, f + 24);
                if ((uint)sh < fuera.Length && fuera[sh]) continue;
                if (tipo is 1 or 3)
                    for (int k = i0; k + 2 < i0 + ni && (k + 3) * 4 <= il; k += 3) Poner(v0 + Ent(d, io + 4 * k), v0 + Ent(d, io + 4 * k + 4), v0 + Ent(d, io + 4 * k + 8));
                else if (tipo == 2)
                {
                    // Superficies curvas: bastan sus puntos de control.
                    int w = Ent(d, f + 96), h = Ent(d, f + 100);
                    if (w is < 2 or > 64 || h is < 2 or > 64) continue;
                    for (int y = 0; y + 1 < h; y++) for (int x = 0; x + 1 < w; x++) { int a = v0 + y * w + x; Poner(a, a + 1, a + w); Poner(a + 1, a + w + 1, a + w); }
                }
            }
            if (l.Count == 0) return null;
            var t = l.ToArray(); int n = t.Length / 3; if (t.Any(x => !float.IsFinite(x))) return null;
            // Se descartan los extremos: suelen ser piezas sueltas del decorado lejano.
            double[] E(int eje) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = t[i * 3 + eje]; Array.Sort(a); return [a[(int)(n * .003)], a[Math.Min(n - 1, (int)(n * .997))]]; }
            var (ex, ey) = (E(0), E(1)); return new(t, new(ex[0] - 64, ey[0] - 64, ex[1] + 64, ey[1] + 64));
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException) { return null; }
    }

    /// <summary>Dibuja una zona en BGRA. Con techo, lo que quede por encima se ve tenue, de fondo, y los pisos de abajo se oscurecen.</summary>
    public byte[] Dibujar(Zona z, int w, int h, double? techo)
    {
        var alto = new float[w * h]; Array.Fill(alto, float.MinValue); var encima = techo == null ? null : (float[])alto.Clone();
        double ex = w / z.Ancho, ey = h / z.Alto; float corte = techo is { } c ? (float)c : float.MaxValue;
        for (int i = 0; i < t.Length; i += 9)
        {
            float az = t[i + 2], bz = t[i + 5], cz = t[i + 8];
            double ax = (t[i] - z.X0) * ex, ay = (z.Y1 - t[i + 1]) * ey, bx = (t[i + 3] - z.X0) * ex, by = (z.Y1 - t[i + 4]) * ey, cx = (t[i + 6] - z.X0) * ex, cy = (z.Y1 - t[i + 7]) * ey;
            double area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Math.Abs(area) < 1e-9) continue;
            int x0 = (int)Math.Max(0, Math.Floor(Math.Min(ax, Math.Min(bx, cx)))), x1 = (int)Math.Min(w - 1, Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))));
            int y0 = (int)Math.Max(0, Math.Floor(Math.Min(ay, Math.Min(by, cy)))), y1 = (int)Math.Min(h - 1, Math.Ceiling(Math.Max(ay, Math.Max(by, cy))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double px = x + .5, py = y + .5, u = ((bx - px) * (cy - py) - (cx - px) * (by - py)) / area, v = ((cx - px) * (ay - py) - (ax - px) * (cy - py)) / area, s = 1 - u - v;
                    if (u < -.02 || v < -.02 || s < -.02) continue;
                    var k = (float)(u * az + v * bz + s * cz); int o = y * w + x;
                    if (k > corte) { if (k > encima![o]) encima[o] = k; } else if (k > alto[o]) alto[o] = k;
                }
        }
        double lo = 0, hi = 1;
        if (techo == null)
        {
            var m = alto.Where((k, i) => k > float.MinValue && i % 7 == 0).Order().ToArray();
            if (m.Length > 0) { lo = m[(int)(m.Length * .02)]; hi = Math.Max(lo + 1, m[(int)(m.Length * .98)]); }
        }
        var b = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, o = i * 4; var k = alto[i]; double r = 16, g = 15, a = 14;
                if (k > float.MinValue)
                {
                    // Un escalón de más de 40 unidades es una pared o un borde.
                    bool borde = x > 0 && Math.Abs(alto[i - 1] - k) > 40 || y > 0 && Math.Abs(alto[i - w] - k) > 40 || x < w - 1 && alto[i + 1] == float.MinValue || y < h - 1 && alto[i + w] == float.MinValue;
                    double f = techo is { } q ? Math.Exp(-Math.Max(0, q - 90 - k) / 260) : Math.Clamp((k - lo) / (hi - lo), 0, 1);
                    double luz = techo == null ? 1 : .25 + .75 * f;
                    (r, g, a) = borde ? (205 * luz, 170 * luz, 95 * luz) : techo == null ? (50 + 62 * f, 46 + 55 * f, 42 + 43 * f) : (26 + 84 * f, 24 + 75 * f, 22 + 60 * f);
                }
                else if (encima != null && encima[i] > float.MinValue)
                {
                    bool filo = x > 0 && Math.Abs(encima[i - 1] - encima[i]) > 40 || y > 0 && Math.Abs(encima[i - w] - encima[i]) > 40;
                    (r, g, a) = filo ? (70, 59, 37) : (30, 28, 25);
                }
                b[o] = (byte)a; b[o + 1] = (byte)g; b[o + 2] = (byte)r; b[o + 3] = 255;
            }
        return b;
    }
}
