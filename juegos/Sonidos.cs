// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.IO.Compression;

namespace PanelCoop;

public enum Son { Aceptar, Volver, Encima, Denegado }

/// <summary>
/// Sonidos de menú leídos de los .pk3 del propio usuario: no se copian al panel.
/// Se guardan en memoria ya con su volumen, así que sonar no lee el disco.
/// </summary>
public static class Sonidos
{
    static Dictionary<Son, byte[]> listos = [];

    /// <summary>De dónde se pueden tomar.</summary>
    public static readonly (string Id, string Texto)[] Fuentes = [("real", "RealRTCW"), ("clasico", "RTCW original"), ("no", "Sin sonido")];
    public static Task Preparar(Datos d) => Preparar(d.CarpetaCoop, d.CarpetaRtcw, d.Sonido, d.NivelVolumen);

    /// <summary>Estilo "real" (RealRTCW), "clasico" (RTCW original) o "no".</summary>
    public static Dictionary<Son, byte[]> Leer(string coop, string rtcw, string estilo, double volumen)
    {
        var d = new Dictionary<Son, byte[]>();
        if (estilo == "no" || volumen <= 0) return d;
        if (estilo == "real" && coop != "" && Path.GetDirectoryName(coop.TrimEnd('\\')) is { } real)
        {
            Abrir(Path.Combine(real, "EE", "menu.pk3"), d, volumen, (Son.Aceptar, "sound/menu/select.wav"), (Son.Encima, "sound/menu/focus.wav"), (Son.Denegado, "sound/menu/disabled.wav"));
            if (d.Count > 0) Abrir(Path.Combine(real, "EE", "r_menu.pk3"), d, volumen, (Son.Volver, "sound/menu/back.wav"));     // el de menu.pk3 es idéntico al de aceptar
        }
        // El RTCW original solo trae este sonido de menú. También cubre lo que falte de RealRTCW.
        if (d.Count < 4 && rtcw != "")
        {
            var uno = new Dictionary<Son, byte[]>();
            Abrir(Path.Combine(rtcw, "Main", "pak0.pk3"), uno, volumen, (Son.Aceptar, "sound/misc/menu2.wav"), (Son.Encima, "sound/misc/menu2.wav"));
            foreach (var s in Enum.GetValues<Son>()) if (uno.TryGetValue(s == Son.Encima ? s : Son.Aceptar, out var w)) d.TryAdd(s, w);
        }
        return d;
    }

    static void Abrir(string pk3, Dictionary<Son, byte[]> d, double volumen, params (Son, string)[] lista)
    {
        if (!File.Exists(pk3)) return;
        try
        {
            using var z = ZipFile.OpenRead(pk3);
            foreach (var (s, ruta) in lista)
            {
                // focus.wav y menu2.wav vienen grabados cuatro veces más flojos que el resto: se refuerzan para
                // que pasar por encima quede a la mitad de pulsar, que es claro sin cansar.
                var nivel = !ruta.EndsWith("focus.wav") && !ruta.EndsWith("menu2.wav") || ruta.EndsWith("menu2.wav") && s == Son.Encima ? volumen : volumen * 1.9;
                if (z.GetEntry(ruta) is not { Length: > 44 and < 2_000_000 } e) continue;
                using var f = e.Open(); using var m = new MemoryStream(); f.CopyTo(m);
                if (ConVolumen(m.ToArray(), nivel) is { } w) d[s] = w;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
    }

    /// <summary>Baja el volumen de un WAV PCM de 16 bits. Devuelve null si es de otro tipo.</summary>
    static byte[]? ConVolumen(byte[] w, double volumen)
    {
        if (w is not [(byte)'R', (byte)'I', (byte)'F', (byte)'F', ..]) return null;
        bool pcm = false;
        for (int p = 12; p + 8 <= w.Length;)
        {
            int largo = BitConverter.ToInt32(w, p + 4); var id = BitConverter.ToUInt32(w, p); p += 8;
            if (largo < 0) return null;
            if (id == 0x20746D66 && p + 16 <= w.Length) pcm = BitConverter.ToInt16(w, p) == 1 && BitConverter.ToInt16(w, p + 14) == 16;   // "fmt "
            if (id == 0x61746164)                                                                                                        // "data"
            {
                if (!pcm) return null;
                // El sistema lo toca directo de la memoria: el recolector no debe moverlo.
                var fijo = GC.AllocateUninitializedArray<byte>(w.Length, pinned: true); w.CopyTo(fijo, 0);
                for (int i = p; i + 1 < Math.Min(w.Length, p + (long)largo); i += 2) BitConverter.TryWriteBytes(fijo.AsSpan(i), (short)Math.Clamp(BitConverter.ToInt16(w, i) * volumen, short.MinValue, short.MaxValue));
                return fijo;
            }
            p += largo + (largo & 1);
        }
        return null;
    }

    public static async Task Preparar(string coop, string rtcw, string estilo, double volumen)
    {
        var nuevos = await Task.Run(() => Leer(coop, rtcw, estilo, volumen));
        Sonar(null);          // calla lo que suene antes de soltar su memoria
        listos = nuevos;
    }

    static long pulsado = -10000, encima = -10000;

    /// <summary>Suena uno a la vez: el de pasar por encima nunca corta al de pulsar.</summary>
    public static bool Tocar(Son s)
    {
        var ahora = Environment.TickCount64;
        if (s == Son.Encima) { if (ahora - pulsado < 350 || ahora - encima < 45) return false; encima = ahora; } else pulsado = ahora;
        return listos.TryGetValue(s, out var w) && Sonar(w);
    }

    /// <summary>Cómo suena en este sistema: recibe un WAV en memoria fija, o null para callar. Sin poner, no suena.</summary>
    public static Func<byte[]?, bool> Sonar = _ => false;
}
