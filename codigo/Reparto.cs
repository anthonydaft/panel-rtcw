// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>
/// Servidor web mínimo para la descarga rápida de Enemy Territory. Solo entrega los .pk3 de la lista que se le da:
/// no busca en el disco, no lista carpetas y no acepta nada más que leer.
/// </summary>
public sealed class Reparto : IDisposable
{
    const int Conexiones = 24;
    readonly TcpListener oye; readonly Func<IReadOnlyDictionary<string, string>> lista; readonly CancellationTokenSource fin = new(); int abiertas;
    public int Puerto { get; }

    /// <param name="lista">"legacy/archivo.pk3" → ruta real. Se consulta en cada pedido porque el contenido puede cambiar.</param>
    public Reparto(int puerto, Func<IReadOnlyDictionary<string, string>> lista)
    {
        this.lista = lista; oye = new TcpListener(IPAddress.Any, puerto) { ExclusiveAddressUse = true };
        oye.Start(Conexiones); Puerto = ((IPEndPoint)oye.LocalEndpoint).Port;
        _ = Task.Run(Atender);
    }

    /// <summary>Lo que se puede repartir. Los pak del juego original tienen dueño: nunca se comparten.</summary>
    public static Dictionary<string, string> Lista(params (string Nombre, string Carpeta)[] carpetas)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (n, c) in carpetas.Where(x => Directory.Exists(x.Carpeta)))
            foreach (var f in Directory.GetFiles(c, "*.pk3").Where(f => !Regex.IsMatch(Path.GetFileName(f), @"^(pak\d|mp_bin)\.pk3$", RegexOptions.IgnoreCase))) d[$"{n}/{Path.GetFileName(f)}"] = f;
        return d;
    }

    async Task Atender()
    {
        while (!fin.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await oye.AcceptTcpClientAsync(fin.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) { continue; }
            if (Interlocked.Increment(ref abiertas) > Conexiones) { Interlocked.Decrement(ref abiertas); c.Dispose(); continue; }
            _ = Task.Run(async () => { try { await Servir(c); } catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException or UnauthorizedAccessException) { } finally { c.Dispose(); Interlocked.Decrement(ref abiertas); } });
        }
    }

    async Task Servir(TcpClient c)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(fin.Token); limite.CancelAfter(TimeSpan.FromSeconds(10));
        await using var s = c.GetStream(); var b = new byte[4096]; int n = 0;
        while (n < b.Length && !Encoding.ASCII.GetString(b, 0, n).Contains("\r\n\r\n")) { var k = await s.ReadAsync(b.AsMemory(n), limite.Token); if (k == 0) return; n += k; }
        var pide = Encoding.ASCII.GetString(b, 0, n); var m = Regex.Match(pide, @"^(GET|HEAD) /+([^ ?]+)[^ ]* HTTP/1\.[01]\r\n");
        Task Fallo(string t) => s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {t}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), limite.Token).AsTask();
        if (!m.Success) { await Fallo("400 Bad Request"); return; }
        if (!lista().TryGetValue(Uri.UnescapeDataString(m.Groups[2].Value), out var ruta) || !File.Exists(ruta)) { await Fallo("404 Not Found"); return; }

        await using var f = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true);
        // Algunos juegos continúan una descarga cortada.
        long desde = Regex.Match(pide, @"\r\nRange: *bytes=(\d{1,15})-\r\n", RegexOptions.IgnoreCase) is { Success: true } r && long.Parse(r.Groups[1].Value) is var x && x < f.Length ? x : 0;
        f.Position = desde;
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {(desde > 0 ? "206 Partial Content" : "200 OK")}\r\nContent-Type: application/octet-stream\r\nContent-Length: {f.Length - desde}\r\n"
            + (desde > 0 ? $"Content-Range: bytes {desde}-{f.Length - 1}/{f.Length}\r\n" : "") + "Connection: close\r\n\r\n"), limite.Token);
        if (m.Groups[1].Value == "HEAD") return;
        // Sin límite total, pero quien deje de recibir 30 segundos libera su lugar.
        using var sigue = CancellationTokenSource.CreateLinkedTokenSource(fin.Token); var t = new byte[65536]; int q;
        while ((q = await f.ReadAsync(t, sigue.Token)) > 0) { sigue.CancelAfter(TimeSpan.FromSeconds(30)); await s.WriteAsync(t.AsMemory(0, q), sigue.Token); }
    }

    public void Dispose() { fin.Cancel(); oye.Stop(); }
}
