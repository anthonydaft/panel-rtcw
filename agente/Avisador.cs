// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace PanelCoop;

/// <summary>
/// Manda avisos a donde la persona haya dicho: Discord, ntfy o el propio Windows. Van de uno en uno, con reintentos y con un tope,
/// para que un servidor que se cae sin parar no llene el teléfono.
/// </summary>
public sealed class Avisador : IDisposable
{
    public const string Discord = "discord_pass", Tema = "ntfy_pass", Ntfy = "ntfy_servidor", Windows = "windows";
    public const string Caida = "caida", Gente = "gente", DeTarea = "tarea", Marcha = "marcha", NtfyDeSerie = "https://ntfy.sh";
    /// <summary>De qué se avisa si no se ha dicho nada.</summary>
    static readonly Dictionary<string, string> deSerie = new() { [Caida] = "1", [Gente] = "0", [DeTarea] = "0", [Marcha] = "0", [Windows] = "1", [Ntfy] = NtfyDeSerie };
    public static string Valor(IReadOnlyDictionary<string, string> c, string k) => c.TryGetValue(k, out var v) && v != "" ? v : deSerie.GetValueOrDefault(k, "");

    /// <summary>Solo direcciones de Discord: quien llegue a cambiar la configuración no puede mandar los avisos a cualquier sitio con ese nombre.</summary>
    public static bool ValeDiscord(string u) => Regex.IsMatch(u, @"^https://(?:(?:canary|ptb)\.)?discord(?:app)?\.com/api/webhooks/\d{5,25}/[\w-]{20,120}$");
    public static bool ValeTema(string t) => Regex.IsMatch(t, @"^[A-Za-z0-9_-]{6,64}$");
    /// <summary>Un servidor propio puede ir sin cifrar solo si está en la misma red.</summary>
    public static bool ValeNtfy(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) && x.UserInfo == "" && x.Query == "" && x.Fragment == "" && (x.Scheme == "https" || x.Scheme == "http" && Local(x.Host));
    static bool Local(string h) => h == "localhost" || IPAddress.TryParse(h, out var ip) && (IPAddress.IsLoopback(ip) || ip.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _] or [100, >= 64 and <= 127, _, _]);

    /// <summary>Un aviso para la bandeja de Windows.</summary>
    public event Action<string>? Globo;
    /// <summary>No llegó: se anota para que se pueda ver.</summary>
    public event Action<string>? Fallo;
    readonly HttpClient http; readonly TimeSpan[] esperas; readonly int tope;
    readonly Channel<(Dictionary<string, string> Cfg, string Texto)> cola = Channel.CreateBounded<(Dictionary<string, string>, string)>(new BoundedChannelOptions(50) { FullMode = BoundedChannelFullMode.DropOldest });
    readonly Queue<DateTime> enviados = []; readonly CancellationTokenSource fin = new(); readonly Task trabajo; bool callado;

    public Avisador(HttpMessageHandler? red = null, TimeSpan[]? esperas = null, int tope = 12)
    {
        http = new(red ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(12) }; http.DefaultRequestHeaders.UserAgent.ParseAdd("PanelRTCW/" + Rutas.Version);
        this.esperas = esperas ?? [TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(3)]; this.tope = tope;
        trabajo = Task.Run(Trabajar);
    }

    /// <summary>Lo deja en la cola si esa clase de aviso está activa. No espera.</summary>
    public void Avisar(Datos d, string clase, string texto)
    {
        if (Valor(d.Avisos, clase) == "0") return;
        // Como mucho "tope" cada diez minutos; el último lo dice.
        lock (enviados)
        {
            while (enviados.TryPeek(out var t) && t < DateTime.UtcNow.AddMinutes(-10)) { enviados.Dequeue(); callado = false; }
            if (enviados.Count >= tope) { if (callado) return; callado = true; texto += " " + Tr("Hay demasiados avisos seguidos: los próximos esperan unos minutos."); }
            else enviados.Enqueue(DateTime.UtcNow);
        }
        if (Valor(d.Avisos, Windows) != "0") Globo?.Invoke(texto);
        cola.Writer.TryWrite((new(d.Avisos), texto));
    }

    /// <summary>Solo un aviso de Windows, se hayan elegido o no los demás: por ejemplo, que se conectó un teléfono nuevo.</summary>
    public void EnEstePc(string texto) => Globo?.Invoke(texto);

    /// <summary>Lo manda ahora y dice cómo fue en cada sitio. Para el botón de prueba.</summary>
    public async Task<List<(string Donde, string Fallo)>> Probar(Datos d, string texto)
    {
        var r = new List<(string, string)>();
        if (Valor(d.Avisos, Windows) != "0") { Globo?.Invoke(texto); r.Add(("Windows", "")); }
        foreach (var (donde, peticion) in Peticiones(d.Avisos, texto)) r.Add((donde, await Mandar(peticion) ?? ""));
        return r;
    }

    static IEnumerable<(string Donde, Func<HttpRequestMessage> Peticion)> Peticiones(Dictionary<string, string> c, string texto)
    {
        // allowed_mentions vacío: un nombre de servidor con @everyone no molesta a nadie.
        if (Valor(c, Discord) is { Length: > 0 } u && ValeDiscord(u)) yield return ("Discord", () => new(HttpMethod.Post, u) { Content = JsonContent.Create(new { username = "Panel RTCW", content = texto.Length > 1800 ? texto[..1800] : texto, allowed_mentions = new { parse = Array.Empty<string>() } }) });
        if (Valor(c, Tema) is { Length: > 0 } t && ValeTema(t) && Valor(c, Ntfy) is var s && ValeNtfy(s)) yield return ("ntfy", () => new(HttpMethod.Post, s) { Content = JsonContent.Create(new { topic = t, title = "Panel RTCW", message = texto.Length > 1800 ? texto[..1800] : texto, priority = 4 }) });
    }

    /// <returns>null si llegó; si no, por qué. Nunca incluye la dirección, que es secreta.</returns>
    async Task<string?> Mandar(Func<HttpRequestMessage> peticion)
    {
        try
        {
            using var p = peticion(); using var r = await http.SendAsync(p, fin.Token);
            return r.IsSuccessStatusCode ? null : r.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? Tr("La dirección ya no vale. Crea otra y cámbiala.") : Tr($"Respondió con el error {(int)r.StatusCode}.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException) { return Tr("No se pudo conectar."); }
    }

    async Task Trabajar()
    {
        try
        {
            await foreach (var (cfg, texto) in cola.Reader.ReadAllAsync(fin.Token))
                foreach (var (donde, peticion) in Peticiones(cfg, texto))
                {
                    string? mal = null;
                    for (int i = 0; i <= esperas.Length; i++) { mal = await Mandar(peticion); if (mal == null || i == esperas.Length) break; await Task.Delay(esperas[i], fin.Token); }
                    if (mal != null) Fallo?.Invoke($"{donde}: {mal}");
                }
        }
        catch (OperationCanceledException) { }
    }
    /// <summary>Espera un poco a que salga lo que quede, por ejemplo al apagarse el PC.</summary>
    public async Task Vaciar(TimeSpan cuanto) { cola.Writer.TryComplete(); await Task.WhenAny(trabajo, Task.Delay(cuanto)); }
    public void Dispose() { fin.Cancel(); http.Dispose(); }
}
