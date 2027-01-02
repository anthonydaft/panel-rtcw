// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>La página para el móvil, atacada desde fuera: quién entra, qué puede hacer y qué no debe salir nunca.</summary>
static class PruebasWeb
{
    /// <summary>Un navegador: guarda su galleta y acepta el certificado del panel.</summary>
    public sealed class Movil : IDisposable
    {
        public readonly CookieContainer Galletas = new(); readonly HttpClient c; public string Huella = ""; readonly string raiz;
        public Movil(int puerto) { raiz = $"https://127.0.0.1:{puerto}"; c = new(new SocketsHttpHandler { CookieContainer = Galletas, AllowAutoRedirect = false, MaxConnectionsPerServer = 12, SslOptions = { RemoteCertificateValidationCallback = (_, x, _, _) => { Huella = x!.GetCertHashString(); return true; } } }) { Timeout = TimeSpan.FromSeconds(20) }; }
        public async Task<(int Codigo, string Texto, HttpResponseMessage R)> Pide(string ruta, object? con = null, Action<HttpRequestMessage>? mas = null, HttpMethod? metodo = null)
        {
            using var p = new HttpRequestMessage(metodo ?? (con == null ? HttpMethod.Get : HttpMethod.Post), raiz + ruta); if (con != null) { p.Content = new StringContent(con as string ?? JsonSerializer.Serialize(con), Encoding.UTF8, "application/json"); p.Headers.Add("X-Panel", "1"); } mas?.Invoke(p);
            var r = await c.SendAsync(p); return ((int)r.StatusCode, await r.Content.ReadAsStringAsync(), r);
        }
        public async Task<bool> Empareja(Web w, Papel papel, string nombre) => (await Pide("/v1/emparejar", new { codigo = w.NuevoCodigo(papel).Codigo, nombre })).Codigo == 200;
        public async Task<StreamReader> Eventos(string mas = "") => new(await c.GetStreamAsync(raiz + "/v1/eventos" + mas));
        public Task<byte[]> Bytes(string ruta) => c.GetByteArrayAsync(raiz + ruta);
        public void Dispose() => c.Dispose();
    }
    public static int PuertoLibre() { using var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return ((IPEndPoint)l.LocalEndpoint).Port; }

    public static async Task Logica(Action<string, bool, string?> ok)
    {
        // ---------- QR: se lee con un lector escrito aparte, siguiendo la norma ----------
        foreach (var t in new[] { "HOLA", "https://192.168.1.50:47080/#ABCD2345", "https://100.101.102.103:47080/#WXYZ9876", new string('a', 60), new string('b', 84), new string('c', 106) }) ok($"qr: se lee el de {t.Length} letras", LeerQr(Qr.Crear(t)) == t, LeerQr(Qr.Crear(t)));
        var png = Png.Crear([0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 9, 9, 9, 255], 2, 2); using (var z = new ZLibStream(new MemoryStream(png, 41, png.Length - 41 - 16), CompressionMode.Decompress)) { var m = new MemoryStream(); z.CopyTo(m); ok("png: guarda los colores", m.ToArray() is [1, 255, 0, 0, 1, 255, 0, 1, 0, 0, 255, 9, 9, 10] && png[16..24] is [0, 0, 0, 2, 0, 0, 0, 2], Convert.ToHexString(m.ToArray())); }
        bool C(string ip) => Web.EsCercana(IPAddress.Parse(ip)); ok("web: atiende a casa y a la VPN, no a internet", C("192.168.1.9") && C("10.0.0.4") && C("172.20.1.1") && C("100.100.1.1") && C("127.0.0.1") && C("::ffff:192.168.1.9") && !C("8.8.8.8") && !C("172.32.0.1") && !C("100.128.0.1") && !C("192.169.1.1") && !C("2001:db8::1") && !C("::ffff:8.8.8.8"), null);

        var dir = Path.Combine(Path.GetTempPath(), "PanelWeb" + Environment.ProcessId); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
        var (antes, antesB) = (Datos.Carpeta, Servidor.CarpetaBiblioteca); Datos.Carpeta = dir; Servidor.CarpetaBiblioteca = Path.Combine(dir, "b");
        try
        {
            var d = Datos.Cargar(); var id = d.Perfiles[0].Id; d.Perfiles[0].Valores["g_password"] = "MiClaveSecreta"; d.Perfiles[0].Valores["rconPassword"] = "ab"; d.Guardar(); int puerto = PuertoLibre();
            string huella;
            using (var g = new Gestor()) using (var w = new Web(g, dir) { Escucha = IPAddress.Loopback })
            {
                ok("web: apagada de serie, sin archivo ni puerto", !w.Activa && !Web.Encendida(dir) && !File.Exists(Path.Combine(dir, "web.json")), null);
                string Falla(Action f) { try { f(); return ""; } catch (InvalidOperationException e) { return e.Message; } }
                ok("web: sin encenderla no da códigos", Falla(() => w.NuevoCodigo(Papel.Operador)) != "", null);
                await w.Poner(true, puerto); ok("web: se enciende", w.Activa && w.Ver().Fallo == "" && Web.Encendida(dir), w.Ver().Fallo); ok("web: nadie es administrador desde fuera", Falla(() => w.NuevoCodigo(Papel.Administrador)) != "", null);
                using (var otro = new Web(g, Directory.CreateDirectory(Path.Combine(dir, "otro")).FullName) { Escucha = IPAddress.Loopback }) { await otro.Poner(true, puerto); ok("web: si el puerto está ocupado lo dice", otro.Ver().Fallo.Contains(puerto.ToString()) && otro.Ver().Direcciones.Length == 0, otro.Ver().Fallo); var q = PuertoLibre(); await otro.Poner(true, q); ok("web: y con otro puerto funciona", otro.Ver() is { Fallo: "" } v0 && v0.Puerto == q, otro.Ver().Fallo); }

                using var ana = new Movil(puerto); var (c0, pag, r0) = await ana.Pide("/");
                ok("web: entrega la página, protegida", c0 == 200 && pag.Contains("panel.js") && r0.Headers.GetValues("Content-Security-Policy").First() is var csp && csp.Contains("default-src 'none'") && !csp.Contains("unsafe") && r0.Headers.GetValues("X-Frame-Options").First() == "DENY" && !r0.Headers.Contains("Server"), null);
                ok("web: la página no lleva código suelto, que la protección impediría", !Regex.IsMatch(pag, @"<script>|\son\w+=|style=") && !Regex.IsMatch(pag, @"(src|href)=""(?!/)"), null);
                foreach (var f in new[] { "/panel.js", "/panel.css", "/lobo.png", "/muro.jpg", "/losa.jpg", "/rojo.jpg", "/panel.webmanifest" }) { var x = await ana.Pide(f); var e = x.R.Headers.ETag!.ToString(); var y = await ana.Pide(f, mas: p => p.Headers.TryAddWithoutValidation("If-None-Match", e)); ok("web: entrega " + f + " y no lo repite", x.Codigo == 200 && x.R.Content.Headers.ContentLength > 50 && y.Codigo == 304, $"{x.Codigo} {y.Codigo}"); }
                var js = (await ana.Pide("/panel.js")).Texto; var tx = JsonDocument.Parse((await ana.Pide("/v1/textos")).Texto).RootElement.GetProperty("textos").EnumerateObject().Select(x => x.Name).ToHashSet();
                var usados = Regex.Matches(js, @"\bT\('((?:[^'\\]|\\.)*)'").Select(m => m.Groups[1].Value).Concat(Regex.Matches(js, @"(?:llave\(|\], |: |, )'([A-ZÁÉÍÓÚ¿][^']{2,})'").Select(m => m.Groups[1].Value)).Where(t => t is not ("POST" or "Content-Type" or "X-Panel")).ToHashSet();
                ok("web: todo texto de la página tiene traducción, y no sobra ninguno", usados.IsSubsetOf(tx) && tx.IsSubsetOf(usados) && usados.Count > 50, "faltan: " + string.Join(" | ", usados.Except(tx)) + "  sobran: " + string.Join(" | ", tx.Except(usados)));

                // ---------- sin permiso ----------
                foreach (var q in new[] { "yo", "eventos", "actividad", $"servidores/{id}/plano", $"servidores/{id}/registro", $"servidores/{id}/mapas" }) ok("web: sin permiso no da " + q.Split('/')[^1], (await ana.Pide("/v1/" + q)).Codigo == 401, null);
                ok("web: ni deja hacer nada", (await ana.Pide($"/v1/servidores/{id}/detener", new { })).Codigo == 401, null);
                foreach (var q in new[] { "/perfiles.json", "/web.json", "/../web.json", "/%2e%2e/web.json", "/..%5cweb.json", "/web/index.html", "/v1/", "/v1/loquesea", "//etc" }) ok("web: no existe " + q, (await ana.Pide(q)).Codigo is 404 or 401, null);
                ok("web: inventarse una galleta no sirve", await Con("__Host-panel=" + new string('A', 64)) == 401 && await Con("__Host-panel=x") == 401, null);
                async Task<int> Con(string galleta) { using var o = new Movil(puerto); return (await o.Pide("/v1/yo", mas: p => p.Headers.Add("Cookie", galleta))).Codigo; }

                // ---------- códigos ----------
                var k = w.NuevoCodigo(Papel.Operador).Codigo; var malos = await Task.WhenAll(Enumerable.Range(0, Web.Intentos).Select(i => ana.Pide("/v1/emparejar", new { codigo = "AAAAAAA" + "BCDEFGHJKM"[i], nombre = "x" })));
                ok("web: diez fallos anulan el código, aunque luego se acierte", malos.All(m => m.Codigo == 403) && (await ana.Pide("/v1/emparejar", new { codigo = k, nombre = "x" })).Codigo == 403 && w.Ver().Dispositivos.Length == 0, null);
                w.Caduca = TimeSpan.FromMilliseconds(50); k = w.NuevoCodigo(Papel.Operador).Codigo; await Task.Delay(120); ok("web: un código caducado no vale", (await ana.Pide("/v1/emparejar", new { codigo = k, nombre = "x" })).Codigo == 403, null); w.Caduca = TimeSpan.FromMinutes(5);
                k = w.NuevoCodigo(Papel.Operador).Codigo; var entra = await ana.Pide("/v1/emparejar", new { codigo = k[..4].ToLowerInvariant() + " " + k[4..], nombre = "Ana <b>\n\"x" }); var gal = entra.R.Headers.TryGetValues("Set-Cookie", out var sc) ? sc.First().ToLowerInvariant() : "";
                ok("web: con el código entra, y su llave va protegida", entra.Codigo == 200 && gal.Contains("secure") && gal.Contains("httponly") && gal.Contains("samesite=strict") && gal.Contains("path=/") && !gal.Contains("domain"), gal.Length > 90 ? gal[90..] : gal);
                ok("web: el nombre se limpia", w.Ver().Dispositivos is [{ Nombre: "Ana bx", Papel: Papel.Operador }], w.Ver().Dispositivos.FirstOrDefault()?.Nombre);
                using var beto = new Movil(puerto); ok("web: un código sirve una sola vez", (await beto.Pide("/v1/emparejar", new { codigo = k, nombre = "x" })).Codigo == 403, null);
                var token = ana.Galletas.GetAllCookies()[0].Value; var guardado = File.ReadAllText(Path.Combine(dir, "web.json")); ok("web: en el disco no queda la llave, y el certificado va cifrado", token.Length == 64 && !guardado.Contains(token) && guardado.Contains("\"cifrado:") && !w.Ver().ToString()!.Contains(token), null);

                // ---------- otra web o un nombre falso ----------
                var det = $"/v1/servidores/{id}/detener"; ok("web: con permiso, obedece", (await ana.Pide(det, new { })).Codigo == 200 && g.Historial.Leer(1) is [{ Quien: "web:Ana bx", Que: "detener", Bien: true }], null);
                ok("web: rechaza lo que pide otra página", (await ana.Pide(det, new { }, p => p.Headers.Add("Origin", "https://malo.com"))).Codigo == 403 && (await ana.Pide(det, new { }, p => p.Headers.Add("Sec-Fetch-Site", "cross-site"))).Codigo == 403 && (await ana.Pide(det, new { }, p => p.Headers.Remove("X-Panel"))).Codigo == 403 && (await ana.Pide(det, new { }, p => p.Content = new StringContent("{}", Encoding.UTF8, "text/plain"))).Codigo == 403 && (await ana.Pide(det, new { }, p => p.Headers.Add("Origin", "null"))).Codigo == 403, null);
                ok("web: y acepta la suya", (await ana.Pide(det, new { }, p => { p.Headers.Add("Origin", $"https://127.0.0.1:{puerto}"); p.Headers.Add("Sec-Fetch-Site", "same-origin"); })).Codigo == 200, null);
                ok("web: un nombre de internet que apunte aquí no vale", (await ana.Pide("/", mas: p => p.Headers.Host = "malo.com")).Codigo == 403 && (await ana.Pide("/", mas: p => p.Headers.Host = "mipc.local:1")).Codigo == 200 && (await ana.Pide("/", mas: p => p.Headers.Host = "mipc.red.ts.net")).Codigo == 200, null);
                ok("web: no traga cualquier cosa", (await ana.Pide(det, new string('x', 9000))).Codigo is 400 or 413 && (await ana.Pide(det, "{roto")).Codigo == 400 && (await ana.Pide("/v1/yo", metodo: HttpMethod.Delete)).Codigo == 405 && (await ana.Pide("/", metodo: HttpMethod.Put)).Codigo == 405, null);
                ok("web: no hay consola ni opciones a distancia", (await Task.WhenAll(new[] { "orden", "aplicar", "consola", "idioma", "salir", "olvidar" }.Select(a => ana.Pide($"/v1/servidores/{id}/{a}", new { orden = "quit" })))).All(x => x.Codigo == 404), null);

                // ---------- lo que se ve ----------
                var mapas = await ana.Pide($"/v1/servidores/{id}/mapas"); ok("web: da la lista de mapas", mapas.Codigo == 200 && mapas.Texto.Contains("\"escape1\""), null);
                ok("web: no cambia a un mapa inventado", (await ana.Pide($"/v1/servidores/{id}/mapa", new { mapa = "x; quit" })) is { Codigo: 409 } mm && mm.Texto.Contains("no existe"), null);
                ok("web: cambia el mapa de uno apagado", (await ana.Pide($"/v1/servidores/{id}/mapa", new { mapa = "tram" })).Codigo == 200 && Datos.Cargar().Perfiles.First(p => p.Id == id).Mapa == "tram", null);
                ok("web: solo expulsa a quien está", (await ana.Pide($"/v1/servidores/{id}/expulsar", new { jugador = "x\"; quit" })).Codigo == 409, null);
                ok("web: tapa contraseñas y el usuario de Windows", w.Tapar("g_password is:\"otraClave\" y MiClaveSecreta, ab abc C:\\Users\\Pepe Pérez\\x") is var tp && !tp.Contains("MiClaveSecreta") && !tp.Contains("otraClave") && !tp.Contains("Pepe") && !tp.Contains("Pérez") && tp.Contains("••• abc") && tp.EndsWith("\\x"), w.Tapar("g_password is:\"otraClave\" y MiClaveSecreta, ab abc C:\\Users\\Pepe Pérez\\x"));
                async Task<string> Evento(StreamReader s) { using var t = new CancellationTokenSource(8000); while (await s.ReadLineAsync(t.Token) is { } l) if (l.StartsWith("data: ")) return l[6..]; return ""; }
                using (var s = await ana.Eventos("?mapa=" + id))
                {
                    var e1 = await Evento(s); ok("web: cuenta el estado, sin contraseñas", e1.Contains(id) && e1.Contains("\"apagado\"") && !e1.Contains("MiClaveSecreta") && JsonDocument.Parse(e1).RootElement.GetArrayLength() == d.Perfiles.Count, null);
                    await ana.Pide($"/v1/servidores/{id}/mapa", new { mapa = "dam" }); ok("web: y avisa al momento de lo que cambia", (await Evento(s)).Contains("\"dam\""), null); ok("web: se ve quién está conectado", w.Ver().Dispositivos[0].Dentro, null);

                    // ---------- solo mirar, y quitar el permiso ----------
                    ok("web: otro teléfono, solo para mirar", await beto.Empareja(w, Papel.Observador, "Beto") && (await beto.Pide("/v1/yo")).Texto.Contains("\"operador\":false"), null);
                    ok("web: quien mira no maneja ni lee el registro", (await Task.WhenAll(new[] { "encender", "detener", "reiniciar", "mapa", "expulsar" }.Select(a => beto.Pide($"/v1/servidores/{id}/{a}", new { mapa = "tram" })))).All(x => x.Codigo == 403) && (await beto.Pide($"/v1/servidores/{id}/registro")).Codigo == 403 && (await beto.Pide($"/v1/servidores/{id}/mapas")).Codigo == 403 && (await beto.Pide("/v1/actividad")).Codigo == 200, null);
                    w.Quitar(w.Ver().Dispositivos.First(x => x.Nombre == "Ana bx").Id); var fin = Evento(s); ok("web: al quitarle el permiso se le corta al momento", await Task.WhenAny(fin, Task.Delay(4000)) == fin && await Seguro(fin) == "" && (await ana.Pide("/v1/yo")).Codigo == 401 && (await ana.Pide(det, new { })).Codigo == 401, null);
                }
                using (var h2 = new HttpClient(new SocketsHttpHandler { CookieContainer = beto.Galletas, SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true } }) { DefaultRequestVersion = HttpVersion.Version20, DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact }) using (var r2 = await h2.GetAsync($"https://127.0.0.1:{puerto}/v1/eventos", HttpCompletionOption.ResponseHeadersRead)) using (var s2 = new StreamReader(await r2.Content.ReadAsStreamAsync())) ok("web: también por HTTP/2, como los navegadores", r2.Version.Major == 2 && (await Evento(s2)).Contains(id), null);
                var antesDe = w.Ver().Dispositivos.Length; ok("web: el mismo teléfono con otro código no queda repetido", await beto.Empareja(w, Papel.Observador, "Beto") && w.Ver().Dispositivos.Length == antesDe && w.Ver().Dispositivos.Any(x => x.Nombre.StartsWith("Beto")), null);
                var muchas = await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => beto.Pide("/v1/yo"))); ok("web: 200 peticiones a la vez", muchas.All(m => m.Codigo == 200), null);
                var abiertas = new List<StreamReader>(); for (int i = 0; i < 6; i++) abiertas.Add(await beto.Eventos()); ok("web: un teléfono no puede abrir páginas sin fin", (await beto.Pide("/v1/eventos")).Codigo == 429, null); foreach (var a in abiertas) a.Dispose(); await PruebasAgente.Hasta(() => !w.Ver().Dispositivos[0].Dentro); ok("web: al cerrarlas quedan libres", !w.Ver().Dispositivos[0].Dentro, null);
                var mudas = new List<TcpClient>(); for (int i = 0; i < 300; i++) { var m = new TcpClient(new IPEndPoint(IPAddress.Parse("127.0.0.9"), 0)); mudas.Add(m); try { await m.ConnectAsync("127.0.0.1", puerto).WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception e) when (e is SocketException or TimeoutException) { } }
                using (var otro = new Movil(puerto)) { var (cm, _, _) = await otro.Pide("/"); ok("web: un visitante con 300 conexiones mudas no deja fuera a los demás", cm == 200, cm.ToString()); } foreach (var m in mudas) m.Dispose();
                using (var bruto = new TcpClient("127.0.0.1", puerto)) { await bruto.GetStream().WriteAsync("GET / HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"u8.ToArray()); var b = new byte[200]; int n = 0; try { n = await bruto.GetStream().ReadAsync(b).AsTask().WaitAsync(TimeSpan.FromSeconds(12)); } catch (Exception e) when (e is IOException or TimeoutException) { } ok("web: sin cifrar no contesta", !Encoding.ASCII.GetString(b, 0, n).Contains("200 OK"), null); }
                await beto.Pide("/"); huella = beto.Huella;
                var agua = Datos.Cargar(); Idioma.Poner("en"); ok("web: la página sigue el idioma del panel", (await beto.Pide("/v1/textos")).Texto.Contains("\"Servers\""), null); Idioma.Poner("es");
                await w.Poner(false, 0); bool cerrada = false; try { await beto.Pide("/"); } catch (HttpRequestException) { cerrada = true; } ok("web: al apagarla deja de escuchar", cerrada && !Web.Encendida(dir), null);
                await w.Poner(true, 0); ok("web: al volver, el teléfono sigue teniendo permiso", (await beto.Pide("/v1/yo")).Codigo == 200, null);

                // ---------- tras reiniciar el PC ----------
                w.Dispose(); using var w2 = new Web(g, dir) { Escucha = IPAddress.Loopback }; await w2.Revisar();
                ok("web: tras reiniciar, mismo certificado y mismos permisos", (await beto.Pide("/v1/yo")).Codigo == 200 && beto.Huella == huella, null);
            }
            File.WriteAllText(Path.Combine(dir, "web.json"), "{roto"); using (var g = new Gestor()) using (var w = new Web(g, dir)) ok("web: un archivo dañado la deja apagada", !w.Activa, null);
            File.WriteAllText(Path.Combine(dir, "web.json"), "{\"Activa\":false,\"Dispositivos\":[{\"Id\":\"x\",\"Nombre\":\"jefe\",\"Papel\":2,\"Huella\":\"" + new string('A', 64) + "\"},null]}"); using (var g = new Gestor()) using (var w = new Web(g, dir)) ok("web: nadie se hace administrador editando el archivo", w.Ver().Dispositivos.Length == 0, null);

            // ---------- con el agente ----------
            d.Tareas = []; d.Guardar(); File.Delete(Path.Combine(dir, "web.json"));
            using (var a = new Agente() { Gracia = TimeSpan.Zero, Cada = 1 })
            {
                a.Web.Escucha = IPAddress.Loopback; a.Empezar(); bool dijo = false;
                using (var c = new ClienteAgente(() => false)) { c.Web += () => dijo = true; var v = await c.Pedir<WebVista>("web.poner", new { activa = true, puerto = puerto.ToString() }); var n = await c.Pedir<CodigoWeb>("web.codigo", new { papel = "operador" }); ok("web: la ventana la enciende y pide un código", v is { Activa: true, Fallo: "" } && n is { Codigo.Length: 8 } && dijo, v?.Fallo); }
                ok("web: encendida, el agente no se va aunque se cierre la ventana", await Task.WhenAny(a.Acabado, Task.Delay(3500)) != a.Acabado, null); await a.Web.Poner(false, 0); ok("web: apagada, sí", await Task.WhenAny(a.Acabado, Task.Delay(6000)) == a.Acabado, null);
            }
        }
        finally { Idioma.Poner("es"); Datos.Carpeta = antes; Servidor.CarpetaBiblioteca = antesB; try { Directory.Delete(dir, true); } catch (IOException) { } }
        static async Task<string> Seguro(Task<string> t) { try { return await t; } catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException) { return ""; } }
    }

    /// <summary>Lee un QR por el camino contrario: formato, máscara, recorrido, bloques, comprobación de errores y texto.</summary>
    static string LeerQr(bool[,] m)
    {
        int n = m.GetLength(0), v = (n - 17) / 4; int[] formatos = [0b101010000010010, 0b101000100100101, 0b101111001111100, 0b101101101001011, 0b100010111111001, 0b100000011001110, 0b100111110010111, 0b100101010100000];      // nivel M, de la tabla de la norma
        int f = 0; foreach (var (y, x) in new[] { (8, 0), (8, 1), (8, 2), (8, 3), (8, 4), (8, 5), (8, 7), (8, 8), (7, 8), (5, 8), (4, 8), (3, 8), (2, 8), (1, 8), (0, 8) }) f = f << 1 | (m[y, x] ? 1 : 0);
        int q = Array.IndexOf(formatos, f); if (q < 0) return "formato " + Convert.ToString(f, 2);
        int g = 0; for (int i = 0; i < 7; i++) g = g << 1 | (m[n - 1 - i, 8] ? 1 : 0); for (int i = 0; i < 8; i++) g = g << 1 | (m[8, n - 8 + i] ? 1 : 0); if (g != f) return "las dos copias del formato no coinciden"; if (!m[n - 8, 8]) return "falta el punto negro";
        bool Fijo(int y, int x) => y < 9 && x < 9 || y < 9 && x >= n - 8 || y >= n - 8 && x < 9 || y == 6 || x == 6 || v > 1 && y >= n - 9 && y <= n - 5 && x >= n - 9 && x <= n - 5;
        bool Tapa(int i, int j) => q switch { 0 => (i + j) % 2 == 0, 1 => i % 2 == 0, 2 => j % 3 == 0, 3 => (i + j) % 3 == 0, 4 => (i / 2 + j / 3) % 2 == 0, 5 => i * j % 2 + i * j % 3 == 0, 6 => (i * j % 2 + i * j % 3) % 2 == 0, _ => ((i + j) % 2 + i * j % 3) % 2 == 0 };
        var bits = new List<bool>(); bool sube = true; for (int x = n - 1; x > 0; x -= 2) { if (x == 6) x--; for (int i = 0; i < n; i++) { int y = sube ? n - 1 - i : i; foreach (var c in new[] { x, x - 1 }) if (!Fijo(y, c)) bits.Add(m[y, c] ^ Tapa(y, c)); } sube = !sube; }
        var b = Enumerable.Range(0, bits.Count / 8).Select(i => { int r = 0; for (int j = 0; j < 8; j++) r = r << 1 | (bits[i * 8 + j] ? 1 : 0); return (byte)r; }).ToArray();
        var (nd, ne, nb) = new[] { (16, 10, 1), (28, 16, 1), (44, 26, 1), (32, 18, 2), (43, 24, 2), (27, 16, 4) }[v - 1]; if (b.Length != (nd + ne) * nb) return $"caben {b.Length}"; var datos = new List<byte>();
        var exp = new int[512]; var log = new int[256]; for (int i = 0, x = 1; i < 255; i++) { exp[i] = exp[i + 255] = x; log[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; }
        for (int k = 0; k < nb; k++) { var bl = Enumerable.Range(0, nd + ne).Select(i => b[i * nb + k]).ToArray(); for (int e = 0; e < ne; e++) { int s = 0; foreach (var c in bl) s = (s == 0 ? 0 : exp[log[s] + e]) ^ c; if (s != 0) return "la corrección de errores no cuadra"; } datos.AddRange(bl[..nd]); }
        int At(int bit, int cuantos) { int r = 0; for (int i = 0; i < cuantos; i++) r = r << 1 | datos[(bit + i) / 8] >> 7 - (bit + i) % 8 & 1; return r; } if (At(0, 4) != 4) return "no es modo de bytes"; int largo = At(4, 8); return Encoding.UTF8.GetString([.. Enumerable.Range(0, largo).Select(i => (byte)At(12 + 8 * i, 8))]);
    }
}
