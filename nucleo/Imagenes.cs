// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PanelCoop;

/// <summary>Escribe una imagen .png sin depender de Windows.</summary>
public static class Png
{
    /// <param name="bgra">Cuatro bytes por punto, como los da Plano.Dibujar. La transparencia no se guarda.</param>
    public static byte[] Crear(byte[] bgra, int ancho, int alto)
    {
        using var m = new MemoryStream(); m.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var c = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(c, ancho); BinaryPrimitives.WriteInt32BigEndian(c.AsSpan(4), alto); c[8] = 8; c[9] = 2; Parte(m, "IHDR", c);
        using var z = new MemoryStream();
        using (var d = new ZLibStream(z, CompressionLevel.Fastest, true))
        {
            var f = new byte[1 + ancho * 3];
            for (int y = 0; y < alto; y++)
            {
                // Cada punto se guarda como la diferencia con el de su izquierda: ocupa bastante menos.
                f[0] = 1; byte r = 0, g = 0, b = 0;
                for (int x = 0, o = y * ancho * 4, k = 1; x < ancho; x++, o += 4) { f[k++] = (byte)(bgra[o + 2] - r); f[k++] = (byte)(bgra[o + 1] - g); f[k++] = (byte)(bgra[o] - b); (r, g, b) = (bgra[o + 2], bgra[o + 1], bgra[o]); }
                d.Write(f);
            }
        }
        Parte(m, "IDAT", z.ToArray()); Parte(m, "IEND", []); return m.ToArray();
    }
    static void Parte(Stream s, string tipo, byte[] datos)
    {
        var n = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(n, datos.Length); s.Write(n); byte[] t = [.. Encoding.ASCII.GetBytes(tipo), .. datos]; s.Write(t);
        uint c = ~0u; foreach (var b in t) c = tabla[(c ^ b) & 255] ^ c >> 8; BinaryPrimitives.WriteUInt32BigEndian(n, ~c); s.Write(n);
    }
    static readonly uint[] tabla = [.. Enumerable.Range(0, 256).Select(i => { var c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; return c; })];
}

/// <summary>Código QR con corrección media, para textos de hasta 106 letras. Sigue la norma ISO/IEC 18004.</summary>
public static class Qr
{
    /// <summary>Por versión: letras de datos y de corrección en cada bloque, y cuántos bloques.</summary>
    static readonly (int Datos, int Ecc, int Bloques)[] medidas = [(16, 10, 1), (28, 16, 1), (44, 26, 1), (32, 18, 2), (43, 24, 2), (27, 16, 4)];

    /// <returns>true = cuadro negro. Sin el margen blanco, que lo pone quien lo dibuja.</returns>
    public static bool[,] Crear(string texto)
    {
        var t = Encoding.UTF8.GetBytes(texto); int v = Array.FindIndex(medidas, m => m.Datos * m.Bloques - 2 >= t.Length) + 1; if (v == 0) throw new ArgumentOutOfRangeException(nameof(texto));
        var (nd, ne, nb) = medidas[v - 1]; int lado = 17 + 4 * v, total = nd * nb;
        // Datos: modo de bytes, longitud, texto y relleno.
        var bits = new List<bool>(); void B(int x, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((x >> i & 1) != 0); }
        B(4, 4); B(t.Length, 8); foreach (var b in t) B(b, 8); B(0, Math.Min(4, total * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false);
        for (int i = 0; bits.Count < total * 8; i++) B(i % 2 == 0 ? 0xEC : 0x11, 8);
        var datos = new byte[total]; for (int i = 0; i < bits.Count; i++) if (bits[i]) datos[i / 8] |= (byte)(128 >> i % 8);
        var bd = Enumerable.Range(0, nb).Select(i => datos[(i * nd)..((i + 1) * nd)]).ToArray(); var be = bd.Select(b => Correccion(b, ne)).ToArray();
        var fila = new List<byte>(); for (int i = 0; i < nd; i++) foreach (var b in bd) fila.Add(b[i]); for (int i = 0; i < ne; i++) foreach (var b in be) fila.Add(b[i]);

        // Lo fijo: tres esquinas, alineación, líneas de puntos y el hueco del formato.
        var m = new bool[lado, lado]; var fijo = new bool[lado, lado]; void P(int f, int c, bool x) { if ((uint)f < lado && (uint)c < lado) { m[f, c] = x; fijo[f, c] = true; } }
        foreach (var (f, c) in new[] { (3, 3), (3, lado - 4), (lado - 4, 3) }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) P(f + y, c + x, Math.Max(Math.Abs(x), Math.Abs(y)) is not (2 or 4));
        if (v > 1) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) P(lado - 7 + y, lado - 7 + x, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
        for (int i = 8; i < lado - 8; i++) { P(6, i, i % 2 == 0); P(i, 6, i % 2 == 0); }
        void Formato(int mascara)
        {
            int d = mascara, r = d; for (int i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; int x = (d << 10 | r) ^ 0x5412; bool K(int i) => (x >> i & 1) != 0;      // nivel M = 00
            for (int i = 0; i <= 5; i++) P(i, 8, K(i)); P(7, 8, K(6)); P(8, 8, K(7)); P(8, 7, K(8)); for (int i = 9; i < 15; i++) P(8, 14 - i, K(i));
            for (int i = 0; i < 8; i++) P(8, lado - 1 - i, K(i)); for (int i = 8; i < 15; i++) P(lado - 15 + i, 8, K(i)); P(lado - 8, 8, true);
        }
        Formato(0);
        // Los datos suben y bajan de dos en dos columnas, desde la esquina de abajo a la derecha.
        int n = 0;
        for (int c = lado - 1; c >= 1; c -= 2)
        {
            if (c == 6) c = 5;
            for (int k = 0; k < lado; k++) for (int j = 0; j < 2; j++) { int x = c - j, y = (c + 1 & 2) == 0 ? lado - 1 - k : k; if (!fijo[y, x] && n < fila.Count * 8) { m[y, x] = (fila[n / 8] >> 7 - n % 8 & 1) != 0; n++; } }
        }
        // De las ocho máscaras, la que deje el dibujo más fácil de leer.
        bool[,]? mejor = null; int menos = int.MaxValue; var limpio = (bool[,])m.Clone();
        for (int q = 0; q < 8; q++)
        {
            m = (bool[,])limpio.Clone(); Formato(q);
            for (int y = 0; y < lado; y++) for (int x = 0; x < lado; x++) if (!fijo[y, x] && Mascara(q, y, x)) m[y, x] ^= true;
            if (Pena(m, lado) is var p && p < menos) (mejor, menos) = (m, p);
        }
        return mejor!;
    }
    static bool Mascara(int q, int y, int x) => q switch { 0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0, 5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0 };
    static int Pena(bool[,] m, int n)
    {
        int p = 0, negros = 0;
        for (int g = 0; g < 2; g++) for (int a = 0; a < n; a++)
            {
                bool En(int b) => g == 0 ? m[a, b] : m[b, a]; int serie = 1, ultimos = 0;
                for (int b = 0; b < n; b++)
                {
                    if (b > 0) { if (En(b) == En(b - 1)) { serie++; if (serie == 5) p += 3; else if (serie > 5) p++; } else serie = 1; }
                    ultimos = (ultimos << 1 | (En(b) ? 1 : 0)) & 0x7FF; if (b >= 10 && ultimos is 0x5D0 or 0x05D) p += 40;
                }
            }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (m[y, x]) negros++; if (y > 0 && x > 0 && m[y, x] == m[y - 1, x] && m[y, x] == m[y, x - 1] && m[y, x] == m[y - 1, x - 1]) p += 3; }
        return p + Math.Abs(negros * 20 - n * n * 10) / (n * n) * 10;
    }
    static byte Por(int a, int b) { int r = 0; for (int i = 7; i >= 0; i--) { r = r << 1 ^ (r >> 7) * 0x11D; r ^= (b >> i & 1) * a; } return (byte)r; }
    static byte[] Correccion(byte[] d, int n)
    {
        var g = new byte[n]; g[^1] = 1; int raiz = 1;
        for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) { g[j] = Por(g[j], raiz); if (j + 1 < n) g[j] ^= g[j + 1]; } raiz = Por(raiz, 2); }
        var r = new byte[n]; foreach (var b in d) { var f = (byte)(b ^ r[0]); Array.Copy(r, 1, r, 0, n - 1); r[^1] = 0; for (int i = 0; i < n; i++) r[i] ^= Por(g[i], f); }
        return r;
    }
}
