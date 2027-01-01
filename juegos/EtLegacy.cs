// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>
/// ET: Legacy, el motor libre de Enemy Territory que trae los bots. Se descarga de su web oficial solo si la persona lo pide,
/// se comprueba con la huella publicada allí y queda en una carpeta del panel.
/// </summary>
public static class EtLegacy
{
    public const string Version = "2.86.2", Exe = "etlded.exe", ExeSteam = "etded.exe";
    public const string Pagina = "https://www.etlegacy.com/download", Archivo = "etlegacy-v2.86.2-x86.zip";
    const string Enlace = "https://www.etlegacy.com/download/file/791", Huella = "9cb1f33a52042531eb612fb6fb246e1e3162fbab045ee7703ae18eed5ef983e3";
    public const int Megas = 71;

    public static string Carpeta => Path.Combine(Rutas.Datos, "etlegacy", "etlegacy-v2.86.2-x86");
    public static bool Es(string c) => c != "" && File.Exists(Path.Combine(c, Exe)) && File.Exists(Path.Combine(c, "legacy", "qagame_mp_x86.dll"));
    /// <summary>El juego original, de Steam o instalado aparte: de ahí salen los mapas.</summary>
    public static bool EsJuego(string c) => c != "" && File.Exists(Path.Combine(c, "etmain", "pak0.pk3"));

    public static bool Oficial(string f) => Regex.IsMatch(Path.GetFileName(f), @"^pak\d\.pk3$", RegexOptions.IgnoreCase);

    /// <summary>
    /// Pone en ET: Legacy los archivos del juego original que le falten, para que se pueda jugar con él. Solo añade: no quita ni reemplaza nada.
    /// En la copia del panel suma también los mapas; en una instalada por la persona, solo lo imprescindible.
    /// </summary>
    public static void Completar(string legacy, string etmain)
    {
        var destino = Path.Combine(legacy, "etmain"); bool mia = Path.GetFullPath(legacy).Equals(Path.GetFullPath(Carpeta), StringComparison.OrdinalIgnoreCase);
        if (!mia && File.Exists(Path.Combine(destino, "pak0.pk3")) || !Directory.Exists(etmain) || !Rutas.PuedeEscribir(destino)) return;
        Contenido.Sumar(destino, Directory.GetFiles(etmain, "*.pk3").Where(f => Oficial(f) || mia && Contenido.TraeMapas(f)));
    }

    public static async Task Descargar(Action<int> avance, CancellationToken tk = default)
    {
        var raiz = Path.GetDirectoryName(Carpeta)!; Directory.CreateDirectory(raiz);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(raiz))!).AvailableFreeSpace < 400_000_000) throw new InvalidOperationException(Tr("Hacen falta 400 MB libres en el disco para ET: Legacy."));
        var zip = Path.Combine(raiz, Archivo + ".tmp");
        try
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("PanelRTCW/" + Rutas.Version);
                using var r = await http.GetAsync(Enlace, HttpCompletionOption.ResponseHeadersRead, tk);
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException(Tr($"etlegacy.com respondió con el error {(int)r.StatusCode}. Prueba más tarde."));
                await using var de = await r.Content.ReadAsStreamAsync(tk); await using var a = File.Create(zip);
                var b = new byte[131072]; long van = 0, total = r.Content.Headers.ContentLength ?? Megas * 1_000_000L; int n, antes = -1;
                while ((n = await de.ReadAsync(b, tk)) > 0) { await a.WriteAsync(b.AsMemory(0, n), tk); van += n; if ((int)(van * 100 / total) is var p && p != antes) avance(Math.Min(antes = p, 100)); }
            }
            await Instalar(zip, tk);
        }
        catch (HttpRequestException e) { throw new InvalidOperationException(Tr("No se pudo descargar ET: Legacy. Revisa tu conexión a internet.\n") + e.Message); }
        catch (TaskCanceledException) when (!tk.IsCancellationRequested) { throw new InvalidOperationException(Tr("La descarga de ET: Legacy tardó demasiado. Prueba otra vez.")); }
        finally { if (File.Exists(zip)) File.Delete(zip); }
    }

    /// <summary>Comprueba la huella y recién entonces abre el archivo.</summary>
    public static async Task Instalar(string zip, CancellationToken tk = default)
    {
        await using (var s = File.OpenRead(zip))
            if (Convert.ToHexStringLower(await SHA256.HashDataAsync(s, tk)) != Huella) throw new InvalidOperationException(Tr("El archivo descargado no coincide con el oficial de ET: Legacy, así que no se usó. Puede haberse cortado: prueba otra vez."));
        var raiz = Path.GetDirectoryName(Carpeta)!; var tmp = Path.Combine(raiz, "nuevo");
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        await Task.Run(() => ZipFile.ExtractToDirectory(zip, tmp), tk);
        if (Directory.Exists(Carpeta)) Directory.Delete(Carpeta, true);
        Directory.Move(Path.Combine(tmp, Path.GetFileName(Carpeta)), Carpeta); Directory.Delete(tmp, true);
    }
}
