// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace PanelCoop;

/// <summary>Un teléfono u otro navegador con permiso. De su llave solo se guarda la huella: con este archivo no se puede entrar.</summary>
public sealed class Dispositivo { public string Id { get; set; } = ""; public string Nombre { get; set; } = ""; public Papel Papel { get; set; } public string Huella { get; set; } = ""; public DateTime Creado { get; set; } public DateTime Visto { get; set; } }
/// <param name="Fuera">Es de una VPN: también sirve lejos de casa.</param>
public record DireccionWeb(string Url, string Red, bool Fuera);
public record DispositivoVista(string Id, string Nombre, Papel Papel, DateTime Creado, DateTime Visto, bool Dentro);
public record WebVista(bool Activa, int Puerto, string Fallo, DireccionWeb[] Direcciones, DispositivoVista[] Dispositivos);
public record CodigoWeb(string Codigo, int Segundos);

/// <summary>
/// La página para el móvil. Apagada de serie. Va cifrada, solo atiende a la red de casa o a una VPN, y cada teléfono entra con una
/// llave propia que se consigue con un código de un solo uso. Hace lo mismo que la ventana, pero solo lo que hay en "acciones".
/// </summary>
public sealed partial class Web(Gestor gestor, string carpeta) : IDisposable
{
    public const int PuertoDeSerie = 47080, MaximoDispositivos = 20, Intentos = 10, PorVisitante = 40; const string Galleta = "__Host-panel";
    sealed class Ficha { public bool Activa { get; set; } public int Puerto { get; set; } = PuertoDeSerie; public string Certificado_pass { get; set; } = ""; public List<Dispositivo> Dispositivos { get; set; } = []; }

    readonly Lock llave = new(); readonly SemaphoreSlim turno = new(1); Ficha? ficha; WebApplication? app; X509Certificate2? cert; CancellationTokenSource corte = new(); string fallo = "";
    /// <summary>Cambió algo que la ventana enseña: un teléfono nuevo, uno que se va...</summary>
    public event Action? Cambio;
    /// <summary>Solo para pruebas: así Windows no pregunta por el cortafuegos.</summary>
    public IPAddress Escucha = Environment.GetEnvironmentVariable("PANELRTCW_WEB_LOCAL") != null ? IPAddress.Loopback : IPAddress.Any;
    public TimeSpan Caduca = TimeSpan.FromMinutes(5);

    // ---------- lo que se guarda ----------

    static string Ruta(string carpeta) => Path.Combine(carpeta, "web.json");
    static Ficha Leer(string carpeta)
    {
        try { if (File.Exists(Ruta(carpeta))) { var f = JsonSerializer.Deserialize<Ficha>(File.ReadAllText(Ruta(carpeta))) ?? new(); f.Dispositivos = [.. (f.Dispositivos ?? []).Where(d => d is { Huella.Length: 64, Nombre: not null, Papel: Papel.Observador or Papel.Operador })]; if (f.Puerto is < 1024 or > 65535) f.Puerto = PuertoDeSerie; f.Certificado_pass ??= ""; return f; } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
    /// <summary>¿La tiene encendida? Para que la ventana sepa si el agente hace falta.</summary>
    public static bool Encendida(string carpeta) => Leer(carpeta).Activa;
    Ficha Mia { get { lock (llave) return ficha ??= Leer(carpeta); } }
    void Guardar()
    {
        lock (llave) Rutas.Guardar(Ruta(carpeta), JsonSerializer.Serialize(Mia, Datos.Bonito));
    }
    public bool Activa => Mia.Activa;

    public WebVista Ver()
    {
        var f = Mia; lock (llave) return new(f.Activa, f.Puerto, fallo, app == null ? [] : [.. Direcciones().Select(d => new DireccionWeb($"https://{d.Ip}:{f.Puerto}/", d.Red, Vpn(IPAddress.Parse(d.Ip))))],
            [.. f.Dispositivos.OrderByDescending(d => d.Visto).Select(d => new DispositivoVista(d.Id, d.Nombre, d.Papel, d.Creado, d.Visto, Abiertas(d.Id) > 0))]);
    }
    /// <summary>Las de este PC por las que puede llegar un teléfono: sin internet directo ni máquinas virtuales.</summary>
    static IEnumerable<(string Ip, string Red)> Direcciones() => Red.Direcciones().Where(d => EsCercana(IPAddress.Parse(d.Ip)) && !Regex.IsMatch(d.Red, "VMware|VirtualBox|Hyper-V|vEthernet|WSL", RegexOptions.IgnoreCase));

    // ---------- encender y apagar ----------

    /// <summary>La pone en marcha si estaba encendida la última vez.</summary>
    public async Task Revisar() { if (Activa) await Poner(true, 0); }

    public async Task Poner(bool si, int puerto)
    {
        await turno.WaitAsync();
        try
        {
            if (puerto != 0 && puerto is < 1024 or > 65535) throw new InvalidOperationException(Tr("El puerto debe estar entre 1024 y 65535."));
            var f = Mia; if (app != null && (!si || puerto != 0 && puerto != f.Puerto)) await Parar();
            lock (llave) { f.Activa = si; if (puerto != 0) f.Puerto = puerto; codigo = null; Guardar(); }
            fallo = ""; if (si && app == null) await Arrancar(f.Puerto);
        }
        finally { turno.Release(); Cambio?.Invoke(); }
    }

    async Task Arrancar(int puerto)
    {
        WebApplication? a = null;
        try
        {
            cert ??= Certificado(); var c = cert; corte = new();
            var b = WebApplication.CreateEmptyBuilder(new() { ApplicationName = "Panel RTCW" });
            b.WebHost.UseKestrelCore().UseKestrelHttpsConfiguration().ConfigureKestrel(k =>
            {
                k.AddServerHeader = false; k.Limits.MaxRequestBodySize = 4096; k.Limits.MaxRequestHeadersTotalSize = 16384; k.Limits.MaxConcurrentConnections = 400; k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
                k.Listen(Escucha, puerto, l => { l.Protocols = HttpProtocols.Http1AndHttp2; l.Use(n => x => Portero(x, n)); l.UseHttps(c, h => { h.SslProtocols = System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13; h.HandshakeTimeout = TimeSpan.FromSeconds(6); }); });
            });
            a = b.Build(); a.Run(Atender); await a.StartAsync(); app = a;
        }
        catch (Exception e) when (e is IOException or SocketException or CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (a != null) await a.DisposeAsync();
            fallo = e is IOException or SocketException ? Tr($"El puerto {puerto} está ocupado. Elige otro.") : Tr("No se pudo encender la página: ") + e.Message;
        }
    }
    readonly ConcurrentDictionary<IPAddress, int> visitas = [];
    /// <summary>Antes de cifrar nada: quien no es de la red no pasa, y uno solo no puede ocupar todas las conexiones y dejar fuera al resto.</summary>
    async Task Portero(ConnectionContext x, ConnectionDelegate sigue)
    {
        if (x.RemoteEndPoint is not IPEndPoint { Address: var ip } || !EsCercana(ip)) { x.Abort(); return; }
        int n = visitas.AddOrUpdate(ip, 1, (_, v) => v + 1);
        try { if (n <= PorVisitante) await sigue(x); else x.Abort(); }
        finally { if (visitas.AddOrUpdate(ip, 0, (_, v) => v - 1) <= 0) visitas.TryRemove(new(ip, 0)); }
    }
    async Task Parar()
    {
        var a = app; app = null; if (a == null) return;
        corte.Cancel(); using var t = new CancellationTokenSource(2000); try { await a.StopAsync(t.Token); } catch (OperationCanceledException) { } await a.DisposeAsync();
    }

    /// <summary>
    /// El navegador avisa la primera vez porque este certificado lo hace el panel y no una empresa. Se guarda cifrado y se conserva:
    /// si cambiara, el teléfono volvería a avisar.
    /// </summary>
    X509Certificate2 Certificado()
    {
        var f = Mia;
        try { if (f.Certificado_pass != "" && Secretos.Descifrar(f.Certificado_pass) is { } s && X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(s), null) is var ya && ya.NotAfter > DateTime.Now.AddDays(30)) return ya; }
        catch (Exception e) when (e is CryptographicException or FormatException) { }
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256); var p = new CertificateRequest("CN=Panel RTCW", k, HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder(); san.AddDnsName("localhost"); san.AddIpAddress(IPAddress.Loopback); foreach (var (ip, _) in Direcciones()) san.AddIpAddress(IPAddress.Parse(ip));
        p.CertificateExtensions.Add(san.Build()); p.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true)); p.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true)); p.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new("1.3.6.1.5.5.7.3.1")], false));
        // Más de 825 días no lo admite un iPhone.
        using var n = p.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(800)); var pfx = n.Export(X509ContentType.Pkcs12);
        lock (llave) { f.Certificado_pass = Secretos.Cifrar(Convert.ToBase64String(pfx)); Guardar(); }
        return X509CertificateLoader.LoadPkcs12(pfx, null);
    }

    // ---------- quién entra ----------

    (string Codigo, Papel Papel, DateTime Hasta, int Fallos)? codigo;
    const string letras = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public CodigoWeb NuevoCodigo(Papel papel)
    {
        if (app == null) throw new InvalidOperationException(Tr("Primero enciende la página."));
        if (papel == Papel.Administrador) throw new InvalidOperationException(Tr("No tienes permiso para eso."));
        var c = RandomNumberGenerator.GetString(letras, 8); lock (llave) { if (Mia.Dispositivos.Count >= MaximoDispositivos) throw new InvalidOperationException(Tr("Hay demasiados teléfonos con permiso. Quita alguno.")); codigo = (c, papel, DateTime.UtcNow + Caduca, 0); }
        return new(c, (int)Caduca.TotalSeconds);
    }

    /// <returns>La llave del teléfono nuevo, o null si el código no vale. Al décimo fallo deja de valer para todos.</returns>
    string? Emparejar(string escrito, string nombre)
    {
        var limpio = new string([.. escrito.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit)]); string token; Dispositivo d;
        lock (llave)
        {
            if (codigo is not { } c) return null;
            if (c.Hasta < DateTime.UtcNow) { codigo = null; return null; }
            if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(limpio), System.Text.Encoding.ASCII.GetBytes(c.Codigo))) { codigo = c.Fallos + 1 >= Intentos ? null : c with { Fallos = c.Fallos + 1 }; return null; }
            codigo = null; token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            nombre = new string([.. nombre.Where(x => char.IsLetterOrDigit(x) || " .-_()".Contains(x))]).Trim(); if (nombre.Length > 30) nombre = nombre[..30]; if (nombre == "") nombre = Tr("Teléfono");
            for (int i = 2, n = nombre.Length; Mia.Dispositivos.Any(x => x.Nombre == nombre); i++) nombre = $"{nombre[..n]} {i}";
            d = new() { Id = Guid.NewGuid().ToString("N"), Nombre = nombre, Papel = c.Papel, Huella = Huella(token), Creado = DateTime.Now, Visto = DateTime.Now }; Mia.Dispositivos.Add(d); Guardar();
        }
        gestor.Historial.Anotar("web:" + d.Nombre, "emparejar", "", true); gestor.Avisador.EnEstePc(Tr($"{d.Nombre} ya puede entrar a la página del panel. Si no has sido tú, quítalo en \"Móvil\".")); Cambio?.Invoke();
        return token;
    }
    static string Huella(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token)));
    Dispositivo? Quien(HttpContext x)
    {
        if (x.Request.Cookies[Galleta] is not { Length: 64 } t) return null; var h = System.Text.Encoding.ASCII.GetBytes(Huella(t));
        lock (llave) return Mia.Dispositivos.FirstOrDefault(d => CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(d.Huella), h));
    }
    /// <summary>Le retira el permiso y le corta lo que tenga abierto.</summary>
    public void Quitar(string id)
    {
        lock (llave) { if (Mia.Dispositivos.RemoveAll(d => d.Id == id) == 0) return; Guardar(); }
        foreach (var (_, v) in abiertas.Where(a => a.Value.Id == id)) try { v.Corte.Cancel(); } catch (ObjectDisposedException) { }
        Cambio?.Invoke();
    }
    readonly ConcurrentDictionary<object, (string Id, CancellationTokenSource Corte)> abiertas = [];
    int Abiertas(string id) => abiertas.Count(a => a.Value.Id == id);

    /// <summary>Redes de casa, VPN como Tailscale y el propio PC. Nada que venga directo de internet.</summary>
    public static bool EsCercana(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4(); if (IPAddress.IsLoopback(ip)) return true;
        return ip.AddressFamily == AddressFamily.InterNetwork && (ip.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _] or [172, >= 16 and <= 31, _, _] || Vpn(ip));
    }
    static bool Vpn(IPAddress ip) => ip.GetAddressBytes() is [100, >= 64 and <= 127, _, _];
    /// <summary>Una web ajena puede hacer que su nombre apunte a este PC; con una IP escrita no hay truco posible.</summary>
    static bool ValeNombre(string h) => h == "localhost" || IPAddress.TryParse(h, out _) || Regex.IsMatch(h, @"^[a-z0-9-]+(\.local|(\.[a-z0-9-]+)?\.ts\.net)$", RegexOptions.IgnoreCase);

    // ---------- lo que responde ----------

    static readonly Dictionary<string, (byte[] Datos, string Tipo, string Marca)> archivos = typeof(Web).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("web/")).ToDictionary(n => n[3..], n =>
    {
        using var s = typeof(Web).Assembly.GetManifestResourceStream(n)!; var b = new byte[s.Length]; s.ReadExactly(b);
        return (b, Path.GetExtension(n) switch { ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8", ".css" => "text/css; charset=utf-8", ".png" => "image/png", ".jpg" => "image/jpeg", ".webmanifest" => "application/manifest+json", _ => "application/octet-stream" }, $"\"{Convert.ToHexString(SHA256.HashData(b))[..16]}\"");
    });

    async Task Atender(HttpContext x)
    {
        var (p, r) = (x.Request, x.Response); var h = r.Headers; var ruta = p.Path.Value ?? "/";
        if (x.Connection.RemoteIpAddress is not { } de || !EsCercana(de) || !ValeNombre(p.Host.Host)) { r.StatusCode = 403; return; }
        h["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' blob:; connect-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        h["X-Content-Type-Options"] = "nosniff"; h["Referrer-Policy"] = "no-referrer"; h["X-Frame-Options"] = "DENY"; h["Cross-Origin-Resource-Policy"] = "same-origin"; h["Cross-Origin-Opener-Policy"] = "same-origin";
        try
        {
            if (!ruta.StartsWith("/v1/"))
            {
                if (!HttpMethods.IsGet(p.Method) && !HttpMethods.IsHead(p.Method)) { r.StatusCode = 405; return; }
                if (!archivos.TryGetValue(ruta == "/" ? "/index.html" : ruta, out var f)) { r.StatusCode = 404; return; }
                h.CacheControl = "no-cache"; h.ETag = f.Marca; if (p.Headers.IfNoneMatch == f.Marca) { r.StatusCode = 304; return; }
                r.ContentType = f.Tipo; r.ContentLength = f.Datos.Length; if (HttpMethods.IsGet(p.Method)) await r.Body.WriteAsync(f.Datos, x.RequestAborted); return;
            }
            h.CacheControl = "no-store"; await Api(x, ruta[4..]);
        }
        catch (InvalidOperationException e) { await Falla(x, 409, e.Message); }
        catch (Exception e) when (e is JsonException or Microsoft.AspNetCore.Http.BadHttpRequestException) { await Falla(x, 400, Tr("No se entiende.")); }
        catch (Exception e) when (e is OperationCanceledException or IOException && (x.RequestAborted.IsCancellationRequested || r.HasStarted)) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Falla(x, 500, Rutas.Explicar(e)); }
    }
    Task Falla(HttpContext x, int codigo, string texto) { if (x.Response.HasStarted) return Task.CompletedTask; x.Response.StatusCode = codigo; return Json(x, new { fallo = Tapar(texto) }); }
    static readonly JsonSerializerOptions forma = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static async Task Json(HttpContext x, object o) { x.Response.ContentType = "application/json; charset=utf-8"; await x.Response.Body.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(o, forma), x.RequestAborted); }

    /// <summary>Lo que se puede hacer desde el móvil y cuál es su permiso en el agente.</summary>
    static readonly Dictionary<string, string> acciones = new() { ["encender"] = "encender", ["detener"] = "detener", ["reiniciar"] = "reiniciar", ["mapa"] = "mapa", ["expulsar"] = "expulsar" };

    async Task Api(HttpContext x, string que)
    {
        var p = x.Request; bool escribe = HttpMethods.IsPost(p.Method);
        if (!escribe && !HttpMethods.IsGet(p.Method)) { x.Response.StatusCode = 405; return; }
        // Otra web abierta en el mismo teléfono no puede pedir nada en su nombre.
        if (p.Headers["Sec-Fetch-Site"].ToString() is not ("" or "same-origin" or "none") || p.Headers.Origin.ToString() is { Length: > 0 } o && (!Uri.TryCreate(o, UriKind.Absolute, out var u) || u.Authority != p.Host.Value) || escribe && (p.Headers["X-Panel"] != "1" || p.ContentType?.StartsWith("application/json") != true)) { await Falla(x, 403, Tr("No tienes permiso para eso.")); return; }
        string Texto(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

        if (que == "textos" && !escribe) { await Json(x, new { idioma = Idioma.Actual, textos = Textos() }); return; }
        if (que == "emparejar" && escribe)
        {
            var c = await JsonSerializer.DeserializeAsync<JsonElement>(p.Body, cancellationToken: x.RequestAborted);
            if (Emparejar(Texto(c, "codigo"), Texto(c, "nombre")) is not { } token) { await Task.Delay(400, x.RequestAborted); await Falla(x, 403, Tr("Ese código no vale o ya caducó. Crea otro en el panel del PC.")); return; }
            if (Quien(x) is { } era) Quitar(era.Id);      // el mismo teléfono con otro permiso: no queda repetido
            x.Response.Cookies.Append(Galleta, token, new() { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromDays(390) }); await Json(x, new { }); return;
        }
        if (Quien(x) is not { } yo) { await Falla(x, 401, Tr("Este teléfono no tiene permiso.")); return; }
        switch (que)
        {
            case "yo" when !escribe: await Json(x, new { nombre = yo.Nombre, operador = yo.Papel >= Papel.Operador, pc = Environment.MachineName, version = Rutas.Version }); return;
            case "salir" when escribe: Quitar(yo.Id); x.Response.Cookies.Delete(Galleta, new() { Secure = true, Path = "/" }); await Json(x, new { }); return;
            case "eventos" when !escribe: await Eventos(x, yo); return;
            case "actividad" when !escribe: await Json(x, Actividad()); return;
        }
        if (Regex.Match(que, "^servidores/([0-9a-f]{32})/([a-z]{3,12})$") is not { Success: true } m || gestor.Vista().Perfiles.FirstOrDefault(q => q.Id == m.Groups[1].Value) is not { } perfil) { await Falla(x, 404, Tr("Ese servidor ya no existe.")); return; }
        var (id, hace, quien) = (perfil.Id, m.Groups[2].Value, "web:" + yo.Nombre);
        if (!escribe)
            switch (hace)
            {
                case "plano": await DarPlano(x, perfil); return;
                case "mapas" when Agente.Puede(yo.Papel, "mapa"): await Json(x, (await Task.Run(() => gestor.Mapas(id))).Select(a => new { id = a.Id, nombre = a.Nombre, grupo = a.Paquete != "" ? a.Paquete : perfil.Ed.Grupo(a) })); return;
                case "registro" when Agente.Puede(yo.Papel, "lineas"): await Json(x, Registro(id)); return;
                case "mapas" or "registro": await Falla(x, 403, Tr("Este teléfono solo puede mirar.")); return;
                default: x.Response.StatusCode = 404; return;
            }
        if (!acciones.TryGetValue(hace, out var permiso)) { x.Response.StatusCode = 404; return; }
        if (!Agente.Puede(yo.Papel, permiso)) { await Falla(x, 403, Tr("Este teléfono solo puede mirar.")); return; }
        var con = await JsonSerializer.DeserializeAsync<JsonElement>(p.Body, cancellationToken: x.RequestAborted);
        switch (hace)
        {
            case "encender": await gestor.Encender(id, quien); break;
            case "detener": await gestor.Detener(id, quien); break;
            case "reiniciar": await gestor.Reiniciar(id, quien); break;
            case "expulsar": gestor.Expulsar(id, Texto(con, "jugador"), quien); break;
            case "mapa":
                var pide = Texto(con, "mapa"); if ((await Task.Run(() => gestor.Mapas(id))).All(a => a.Id != pide)) throw new InvalidOperationException(Tr("Ese mapa no existe."));
                await gestor.CambiarMapa(id, pide, false, quien); break;
        }
        await Json(x, new { });
    }

    public void Dispose() { corte.Cancel(); var a = app; app = null; if (a != null) Task.Run(async () => { using var t = new CancellationTokenSource(1000); try { await a.StopAsync(t.Token); } catch (OperationCanceledException) { } await a.DisposeAsync(); }).Wait(3000); cert?.Dispose(); }
}
