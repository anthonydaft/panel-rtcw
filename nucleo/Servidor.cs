// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

public enum Estado { Apagado, Iniciando, Encendido, Deteniendo }
public record Jugador(string Nombre, int Puntos, int Ping);

/// <summary>
/// Un servidor dedicado. Estos motores se caen a menudo si se les redirige la salida, así que se abren con
/// una consola real oculta: las órdenes se escriben en ella, o van por rcon local, y la salida se lee de su registro.
/// </summary>
public sealed class Servidor : IServidor, IDisposable
{
    public event Action<string>? Linea;
    public event Action? Cambio;
    /// <summary>El proceso terminó sin que nadie lo pidiera.</summary>
    public event Action<int>? Caida;

    public Estado Estado { get; private set; }
    public string Mapa { get; private set; } = "";
    public IReadOnlyList<Jugador> Jugadores { get; private set; } = [];
    public string CarpetaDatos = "";      // fs_homepath; vacío = el normal de cada juego
    /// <summary>Procesos de los servidores del panel: a veces servidor y juego son el mismo.</summary>
    public static readonly ConcurrentDictionary<int, byte> Propios = new();
    /// <summary>0 = la carpeta de siempre; de 2 en adelante, una propia para poder estar encendido junto a otros.</summary>
    public int Espacio { get; private set; }
    /// <summary>Puerto del servidor encendido; 0 si está apagado.</summary>
    public int Puerto => Estado == Estado.Apagado ? 0 : puerto;
    public DateTime? Desde { get; private set; }
    double cpu; TimeSpan cpuAntes; long cpuHora;
    /// <summary>Parte de todo el procesador que usa el servidor, de 0 a 100. Se mide entre una consulta y la siguiente.</summary>
    public double Cpu
    {
        get
        {
            if (proc is not { } p) { cpuHora = 0; return cpu = 0; }
            if (cpuHora != 0 && Stopwatch.GetElapsedTime(cpuHora).TotalMilliseconds < 900) return cpu;
            try
            {
                p.Refresh(); if (p.HasExited) return cpu = 0;
                var (t, h) = (p.TotalProcessorTime, Stopwatch.GetTimestamp());
                if (cpuHora != 0 && t >= cpuAntes) cpu = Math.Clamp((t - cpuAntes).TotalMilliseconds / Stopwatch.GetElapsedTime(cpuHora, h).TotalMilliseconds / Environment.ProcessorCount * 100, 0, 100);
                (cpuAntes, cpuHora) = (t, h); return cpu;
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return 0; }
        }
    }
    /// <summary>Memoria que usa el proceso, en bytes.</summary>
    public long Memoria
    {
        get
        {
            if (proc is not { } p) return 0;
            try { p.Refresh(); return p.HasExited ? 0 : p.WorkingSet64; }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return 0; }
        }
    }
    public Edicion Ed { get; private set; } = Edicion.Primera;
    string datos = "", clave = "";

    Process? proc;
    CancellationTokenSource? cts;
    BlockingCollection<string> cola = [];
    int puerto;
    volatile bool cargado;                // llegó a cargar un mapa
    volatile bool pedido;                 // se pidió detener: lo que siga no es una caída
    string mod = "";
    public string Mod => mod;
    string raiz = "";
    /// <summary>Carpeta con los enlaces a contenido externo que usa la partida actual; vacía si no hace falta.</summary>
    public string Biblioteca { get; private set; } = "";
    HashSet<string> rasgos = [];
    /// <summary>Si el servidor encendido tiene una capacidad que depende de su instalación y de su mapa. Los nombres los pone cada adaptador.</summary>
    public bool Tiene(string rasgo) => rasgos.Contains(rasgo);
    public string[] Rasgos => [.. rasgos];
    /// <summary>Número del proceso; 0 si está apagado.</summary>
    public int Pid { get { try { return proc?.Id ?? 0; } catch (InvalidOperationException) { return 0; } } }
    /// <summary>El servidor encendido puede decir dónde está cada jugador, y en qué archivo lo escribe.</summary>
    public bool ConMapa { get; private set; }
    public string ArchivoMapa { get; private set; } = "";
    bool mirando;
    /// <summary>Empieza o deja de pedir las posiciones. Se recuerda si el servidor se reinicia.</summary>
    public void Mirar(bool si)
    {
        if (mirando == si) return;
        mirando = si;
        if (ConMapa && Estado == Estado.Encendido) Enviar(EnVivo.Orden(si));
    }
    /// <summary>Reparte los .pk3 por web mientras el servidor está encendido, si el juego lo admite.</summary>
    Reparto? reparto;
    public int PuertoReparto => reparto?.Puerto ?? 0;
    /// <summary>Dirección con la que los demás llegan a este PC; va en el enlace de la descarga rápida.</summary>
    public string Anfitrion { get; set; } = "127.0.0.1";
    public static string CarpetaBiblioteca = Path.Combine(Rutas.Datos, "biblioteca");
    public static string BibliotecaDe(int espacio) => espacio < 2 ? CarpetaBiblioteca : Path.Combine(CarpetaBiblioteca, "_s" + espacio);
    /// <summary>Carpeta aparte, para no mezclar la configuración del servidor con la de tu juego.</summary>
    public static string CarpetaPropia(Edicion ed, string carpeta, int espacio) =>
        Path.Combine(Rutas.Datos.All(char.IsAscii) ? Rutas.Datos : carpeta, ed.CarpetaServidor) + (espacio < 2 ? "" : "_" + espacio);
    readonly IGrupo grupo = Plataforma.Actual.NuevoGrupo();

    /// <param name="juego">Carpeta del juego original, de donde salen los mapas.</param>
    public async Task Iniciar(string carpeta, string juego, Perfil p, Mapa mapa)
    {
        if (Estado != Estado.Apagado) throw new InvalidOperationException(Tr("El servidor ya está encendido."));
        if (!p.Ed.Valida(carpeta)) throw new InvalidOperationException(Tr($"No encuentro {p.Ed.Exe(carpeta)}. Elige su carpeta en Ajustes."));
        Ed = p.Ed;
        if (!Ed.ValeBase(juego)) throw new InvalidOperationException(Ed.FaltaBase);
        if (!int.TryParse(p.Valor("net_port"), out puerto) || puerto is < 1024 or > 65535) throw new InvalidOperationException(Tr("El puerto debe estar entre 1024 y 65535."));
        if (!UdpLibre(puerto)) throw new InvalidOperationException(Tr($"El puerto {puerto} ya está en uso. ¿Hay otro servidor abierto con tu .bat?"));

        mapa = Ed.Inicio(mapa, p); Espacio = p.Espacio;
        var a = new Arranque
        {
            Carpeta = carpeta, Base = juego, Perfil = p, Mapa = mapa, Espacio = Espacio, Mod = Ed.Mod(p, mapa, carpeta), Biblioteca = BibliotecaDe(Espacio), Motor = carpeta,
            Datos = CarpetaDatos != "" ? CarpetaDatos : Ed.CarpetaInicial(carpeta, Espacio),
        };
        Ed.Preparar(a);
        this.carpeta = carpeta; mod = a.Mod; raiz = mapa.Raiz; datos = a.Datos; Biblioteca = a.ParaElJuego; rasgos = a.Rasgos;
        Directory.CreateDirectory(Path.Combine(datos, Ed.Principal));
        ArchivoMapa = Path.Combine(datos, mod == "" ? Ed.Principal : mod, EnVivo.Archivo);
        if (File.Exists(ArchivoMapa)) File.Delete(ArchivoMapa);
        ConMapa = p.ConMapa && Ed.PrepararMapa(a);
        var cfg = p.GenerarCfg() + a.Cfg;
        if (Ed.PorRcon)
        {
            clave = Perfil.Limpiar(p.Valor("rconPassword"));
            if (clave == "") clave = secreta = System.Security.Cryptography.RandomNumberGenerator.GetHexString(24);
            cfg += $"set rconPassword \"{clave}\"\r\n";
            // Si quedó de un cierre brusco, el motor preguntaría algo en una ventana que está oculta.
            foreach (var m in new[] { Ed.Principal, mod }) { Directory.CreateDirectory(Path.Combine(datos, m)); foreach (var f in Directory.GetFiles(Path.Combine(datos, m), "*.pid")) File.Delete(f); }
        }
        File.WriteAllText(Path.Combine(datos, Ed.Principal, Ed.CfgServidor), cfg, Encoding.ASCII);
        string[] propios = [Path.Combine(datos, Ed.Principal, Ed.CfgServidor), Path.Combine(datos, Ed.Principal, "panel_srv.cfg")];
        var log = Path.Combine(datos, mod == "" ? Ed.Principal : mod, Ed.Registro);
        if (File.Exists(log)) try { File.WriteAllText(log, ""); } catch (IOException) { }

        var psi = new ProcessStartInfo(Path.Combine(carpeta, Ed.Exe(carpeta)))
            { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = carpeta };
        void Set(string k, string v) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(k); psi.ArgumentList.Add(v); }
        Set("fs_basepath", Ruta(a.Motor, carpeta)); Set("fs_homepath", Ruta(datos, carpeta, true));
        foreach (var (k, v) in a.Variables) Set(k, v);
        if (mod != "") Set("fs_game", mod);
        Set("logfile", "2"); Set("com_soundMegs", "32");
        foreach (var o in Ed.Opciones.Where(o => o.Arranque)) Set(o.Cvar, Perfil.Limpiar(p[o]));
        Set(Ed.Cupo, Perfil.Limpiar(p.Valor(Ed.Cupo)));
        foreach (var x in new[] { "+exec", Ed.CfgServidor, "+" + Ed.OrdenMapa(p.Trucos), mapa.Id }) psi.ArgumentList.Add(x);

        AbrirReparto(p, a.Reparte);
        if (reparto != null) { Set("sv_wwwDownload", "1"); Set("sv_wwwBaseURL", $"http://{Anfitrion}:{reparto.Puerto}"); }
        cpu = 0; cpuHora = 0; Mapa = mapa.Id; Jugadores = []; pedido = false; cargado = false; hora = a.ConHora;
        cola = []; cts = new();
        proc = Process.Start(psi) ?? throw new InvalidOperationException(Tr("Windows no pudo abrir el servidor."));
        grupo.Agregar(proc);
        Propios[proc.Id] = 0; Desde = DateTime.Now;
        Poner(Estado.Iniciando);
        var (pr, tk, co) = (proc, cts.Token, cola);
        _ = Task.Run(() => LeerLog(log, pr, tk));
        _ = Ed.PorRcon ? Task.Run(() => EscribirRemoto(co, tk)) : Task.Run(() => Escribir(pr, co, tk));
        if (Ed.PorRcon) _ = Task.Run(async () => { for (int i = 0; i < 200 && !pr.HasExited; i++) { Plataforma.Actual.Ocultar(pr.Id); await Task.Delay(i < 100 ? 40 : 250); } });
        _ = Task.Run(() => Consultar(tk));
        _ = Task.Run(async () =>
        {
            await pr.WaitForExitAsync();
            await Task.Delay(300);        // deja leer las últimas líneas del registro
            int codigo = pr.ExitCode;
            try { a.AlTerminar?.Invoke(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }      // pase lo que pase, debe constar como apagado
            // Llevan las contraseñas como texto, porque el juego las lee así: con el servidor apagado ya no hacen falta.
            if (proc == pr) foreach (var f in propios) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Propios.TryRemove(pr.Id, out _);
            if (proc != pr) return;
            cts?.Cancel(); Desde = null; Jugadores = []; CerrarReparto();
            // En este orden: quien espera a que termine este proceso debe encontrar ya el estado apagado.
            Estado = Estado.Apagado;
            Interlocked.CompareExchange(ref proc, null, pr);
            Cambio?.Invoke();
            if (!pedido && codigo != 0 && cargado) Caida?.Invoke(codigo);      // si ni arrancó, lo explica Iniciar
        });
        string? falta = null, motivo = null;
        void Mirar(string l) { if (Regex.Match(l, @"^ERROR: (.+)") is { Success: true } x) motivo = x.Groups[1].Value; if (l.Contains("Can't find map", StringComparison.OrdinalIgnoreCase)) falta = l; }
        Linea += Mirar;
        for (int i = 0; i < 450 && Estado == Estado.Iniciando && falta == null && motivo == null; i++) await Task.Delay(100);
        Linea -= Mirar;
        if (!cargado && !pedido)
        {
            // Según el fallo, el motor se cierra solo o se queda vivo sin mapa: en ambos casos se detiene y se explica.
            await Detener();
            throw new InvalidOperationException(falta != null ? Tr($"El juego no encuentra el mapa {mapa.Id}. Elige otro.")
                : motivo != null && Regex.IsMatch(motivo, "Hunk_Alloc|Z_Malloc|Z_TagMalloc") ? Tr($"A {mapa.Nombre} no le alcanza la memoria del servidor. Sube \"Memoria principal\" en Red y rendimiento.")
                : motivo != null ? Tr($"No se pudo cargar {mapa.Nombre}. El fallo está en el propio mapa o mod, según el juego:\n{motivo}\nPrueba con otro mapa.")
                : Estado == Estado.Apagado && !pedido ? Tr($"El servidor se cerró al cargar {mapa.Nombre}. Prueba con otro mapa.")
                : Tr($"El servidor no terminó de cargar {mapa.Nombre} en 45 segundos. Prueba otra vez o con otro mapa."));
        }
        if (mirando && ConMapa) Enviar(EnVivo.Orden(true));
        foreach (var o in Ed.AlCargar(p, mapa, rasgos)) Enviar(o);
    }

    string carpeta = "";
    bool hora;      // el motor pone delante de cada línea los milisegundos que lleva encendido

    void AbrirReparto(Perfil p, Func<IReadOnlyDictionary<string, string>>? lista)
    {
        CerrarReparto();
        if (lista == null || Ed.OpcionPuertoWeb is not { } opcion || !Ed.ConWeb(p) || p.Valor("sv_allowDownload") == "0") return;
        try { reparto = new Reparto(int.TryParse(p.Valor(opcion), out var n) && n is >= 1024 and <= 65535 ? n : 27960, lista); }
        catch (SocketException) { Linea?.Invoke(Tr($"[panel] El puerto TCP {p.Valor(opcion)} está ocupado: la descarga rápida queda apagada. Cámbialo en Red y rendimiento.")); }
    }
    void CerrarReparto() { reparto?.Dispose(); reparto = null; }

    public void Enviar(string orden)
    {
        if (Estado is Estado.Iniciando or Estado.Encendido) cola.Add(orden);
    }

    /// <summary>Pone al día, sin reiniciar, lo que añade el panel.</summary>
    public void AplicarEnMarcha(Perfil p)
    {
        if (Estado != Estado.Encendido) return;
        foreach (var o in Ed.EnMarcha(p, rasgos)) Enviar(o);
    }

    public async Task Detener()
    {
        if (proc is not { } p) return;
        pedido = true;
        Poner(Estado.Deteniendo);
        if (Ed.PorRcon) await Remoto("quit"); else try { await Task.Run(() => Plataforma.Actual.EscribirEnConsola(p, "quit")); } catch (Win32Exception) { }
        using var t = new CancellationTokenSource(5000);
        try { await p.WaitForExitAsync(t.Token); } catch (OperationCanceledException) { p.Kill(); }
        // Por proceso y no por estado: otro arranque puede haber empezado ya.
        while (proc == p) await Task.Delay(50);
    }

    /// <summary>Pide el cambio en vivo; devuelve false si el motor lo ignora (pasa mientras g_reloading = 1).</summary>
    public async Task<bool> CambiarMapaEnVivo(Mapa m, Perfil p)
    {
        if (Estado != Estado.Encendido || Ed.Mod(p, m, carpeta) != mod || m.Raiz != raiz) return false;
        m = Ed.Inicio(m, p);
        var visto = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Ver(string l) { if (l.Trim() == "Server: " + m.Id) visto.TrySetResult(true); else if (l.Contains("Can't find map", StringComparison.OrdinalIgnoreCase)) visto.TrySetResult(false); }
        Linea += Ver;
        try
        {
            foreach (var o in Ed.AlCambiarMapa(p, m)) Enviar(o);
            var ok = await Task.WhenAny(visto.Task, Task.Delay(Ed.EsperaCambio)) == visto.Task && visto.Task.Result;
            if (ok) { Mapa = m.Id; Cambio?.Invoke(); }
            return ok;
        }
        finally { Linea -= Ver; }
    }

    /// <summary>¿Podrá escribir el motor en esa ruta, aunque todavía no exista?</summary>
    public static bool Admite(string ruta, string desde)
    {
        var hay = Rutas.Existente(ruta);
        try { return ruta[hay.Length..].All(char.IsAscii) && Ruta(hay, desde, true) != ""; }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>
    /// Los motores confunden los acentos de las rutas y acabarían escribiendo en otra carpeta.
    /// Si los hay, se usa la ruta corta de Windows o, si no existe, la relativa a donde arranca el juego.
    /// </summary>
    public static string Ruta(string ruta, string desde, bool escribe = false)
    {
        if (ruta.All(char.IsAscii)) return ruta;
        if (Plataforma.Actual.RutaCorta(ruta) is { Length: > 0 } s && s.All(char.IsAscii)) return s;
        var relativa = Path.GetRelativePath(desde, ruta);
        // El motor se niega a escribir en rutas con "..".
        if (relativa.All(char.IsAscii) && !(escribe && relativa.StartsWith(".."))) return relativa;
        throw new InvalidOperationException(Tr($"El juego no admite acentos ni letras especiales en esta ruta. Mueve la carpeta a otra sin ellos:\n{ruta}"));
    }

    public void MostrarConsola() { if (proc is { } p) Plataforma.Actual.AlternarConsola(p); }

    void Poner(Estado e) { Estado = e; Cambio?.Invoke(); }

    async Task LeerLog(string ruta, Process pr, CancellationToken tk)
    {
        long pos = 0; var resto = "";
        var buf = new byte[65536];
        while (true)
        {
            bool fin = pr.HasExited;
            try
            {
                using var f = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (f.Length < pos) pos = 0;
                f.Position = pos;
                int n;
                while ((n = f.Read(buf)) > 0)
                {
                    pos += n;
                    var partes = (resto + Encoding.Latin1.GetString(buf, 0, n)).Split('\n');
                    resto = partes[^1];
                    foreach (var l in partes[..^1]) { if (l.Contains("execing panel_srv.cfg")) Interlocked.Increment(ref leidas); else if (Ed.Desatascar is { } x && Ed.EsCargaDeMapa(l)) _ = Desatascar(x, pr, tk); Linea?.Invoke(SinColor(hora ? SinHora(l.TrimEnd('\r')) : l.TrimEnd('\r'))); }
                }
            }
            catch (IOException) { }
            if (fin || tk.IsCancellationRequested) return;
            await Task.Delay(100);
        }
    }

    /// <summary>La hora viene alineada en 8 columnas; una línea que solo empiece por un número corto se respeta.</summary>
    public static string SinHora(string l) => Regex.Match(l, @"^ *\d+ ") is { Success: true, Length: >= 9 } m ? l[m.Length..] : l;

    void Escribir(Process pr, BlockingCollection<string> co, CancellationToken tk)
    {
        try
        {
            foreach (var orden in co.GetConsumingEnumerable(tk))
            {
                while (Estado == Estado.Iniciando) Task.Delay(100, tk).Wait(tk);
                try { Plataforma.Actual.EscribirEnConsola(pr, orden); }
                catch (Win32Exception ex) { if (!pr.HasExited) Linea?.Invoke(Tr("[panel] No se pudo enviar la orden: ") + ex.Message); }
            }
        }
        catch (OperationCanceledException) { }
    }

    string secreta = ""; int leidas;      // veces que el registro dice haber ejecutado las órdenes del panel
    readonly SemaphoreSlim turno = new(1);

    /// <summary>Junta las órdenes que lleguen a la vez, en orden, y las manda en un solo envío.</summary>
    async Task EscribirRemoto(BlockingCollection<string> co, CancellationToken tk)
    {
        try
        {
            while (co.TryTake(out var primera, Timeout.Infinite, tk))
            {
                while (Estado == Estado.Iniciando) await Task.Delay(100, tk);
                await Task.Delay(80, tk);
                var lote = new List<string> { primera };
                while (co.TryTake(out var otra)) lote.Add(otra);
                // El motor descarta sin avisar lo que le llega con prisas, así que se repite. Si ya consta en el registro, es que solo se perdió la respuesta.
                bool hecho = false; for (int i = 0; i < 3 && !hecho && !tk.IsCancellationRequested; i++) { if (i > 0) await Task.Delay(1200, tk); int antes = leidas; hecho = await Remoto([.. lote]) || leidas != antes; }
                if (!hecho && !tk.IsCancellationRequested) Linea?.Invoke(Tr("[panel] El servidor no respondió a la orden."));
                // El motor acepta unas 10 consultas seguidas y luego una por segundo.
                await Task.Delay(700, tk);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Escribe las órdenes en un archivo y pide por rcon que se ejecute: así caben muchas en un envío
    /// y la respuesta sale en el registro, igual que si se teclearan en la consola.
    /// </summary>
    async Task<bool> Remoto(params string[] ordenes)
    {
        await turno.WaitAsync();
        try
        {
            var con = clave;
            for (int i = 0; i < ordenes.Length; i++)
                if (Regex.Match(ordenes[i], "^(?:set[aus]?\\s+)?rconPassword\\s+\"?([^\"]*)\"?$", RegexOptions.IgnoreCase) is { Success: true } m)
                {
                    // Sin contraseña el panel perdería el control: en su lugar pone una secreta.
                    clave = Perfil.ValidaRcon(m.Groups[1].Value) is { Length: > 0 } nueva ? nueva : secreta != "" ? secreta : secreta = System.Security.Cryptography.RandomNumberGenerator.GetHexString(24);
                    ordenes[i] = $"set rconPassword \"{clave}\"";
                }
            await File.WriteAllTextAsync(Path.Combine(datos, Ed.Principal, "panel_srv.cfg"), string.Join("\r\n", ordenes) + "\r\n", Encoding.ASCII);
            using var udp = Propio(3);
            await udp.SendAsync(Encoding.Latin1.GetBytes($"\xff\xff\xff\xffrcon \"{con}\" exec panel_srv.cfg"));
            using var limite = new CancellationTokenSource(ordenes is ["quit"] ? 800 : 6000);
            try { return Encoding.Latin1.GetString((await udp.ReceiveAsync(limite.Token)).Buffer).Contains("execing"); }
            catch (OperationCanceledException) { return false; }
        }
        finally { turno.Release(); }
    }

    static TimeSpan? Gasto(Process p) { try { p.Refresh(); return p.HasExited ? null : p.TotalProcessorTime; } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return null; } }
    /// <summary>
    /// Habla con el servidor desde una dirección de este PC que no usa nadie más (127.0.0.2, 127.0.0.3). El motor limita los mensajes
    /// por dirección: compartiendo la de siempre, otro programa o el propio juego gastarían el cupo y las órdenes se perderían.
    /// </summary>
    UdpClient Propio(byte cual)
    {
        var u = new UdpClient(new IPEndPoint(new IPAddress([127, 0, 0, cual]), 0)); u.Client.IOControl(unchecked((int)0x9800000C), [0], null);      // ignora "puerto cerrado" mientras arranca
        u.Connect(IPAddress.Loopback, puerto); return u;
    }
    /// <summary>Preguntas seguidas sin respuesta, una cada tres segundos, antes de darlo por congelado.</summary>
    public static int Silencio = 25;
    /// <summary>Mira dos veces antes de tocar nada: un instante con ese valor es normal.</summary>
    async Task Desatascar((string Variable, string Parada, string Orden) x, Process pr, CancellationToken tk)
    {
        try
        {
            for (int i = 0; i < 2; i++)
            {
                do await Task.Delay(1500, tk); while (Estado == Estado.Iniciando);
                if (pr != proc || Estado != Estado.Encendido || await Preguntar(x.Variable) != x.Parada) return;
            }
            Enviar(x.Orden);
        }
        catch (OperationCanceledException) { }
    }
    /// <summary>El valor de una variable del servidor, por rcon; null si no contesta.</summary>
    async Task<string?> Preguntar(string variable)
    {
        await turno.WaitAsync();
        try
        {
            using var udp = Propio(3); await udp.SendAsync(Encoding.Latin1.GetBytes($"\xff\xff\xff\xffrcon \"{clave}\" {variable}")); using var limite = new CancellationTokenSource(800);      // mientras tanto esperan las demás órdenes
            return Regex.Match(SinColor(Encoding.Latin1.GetString((await udp.ReceiveAsync(limite.Token)).Buffer)), "is:\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : null;
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException) { return null; }
        finally { turno.Release(); }
    }

    async Task Consultar(CancellationToken tk)
    {
        using var udp = Propio(2);
        var pedir = Encoding.Latin1.GetBytes("\xff\xff\xff\xffgetstatus"); int mudo = 0; var (gastado, desde) = (TimeSpan.Zero, 0L);
        while (!tk.IsCancellationRequested)
        {
            try
            {
                // Descarta respuestas atrasadas (al cargar un mapa tardan): si no, se leería siempre la anterior.
                IPEndPoint? de = null; while (udp.Available > 0) udp.Receive(ref de);
                await udp.SendAsync(pedir, tk);
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(tk);
                limite.CancelAfter(800);
                var texto = Encoding.Latin1.GetString((await udp.ReceiveAsync(limite.Token)).Buffer);
                mudo = 0; var m = Regex.Match(texto, @"\\mapname\\(\w+)");
                if (m.Success && m.Groups[1].Value != "nomap" && !pedido && Estado is Estado.Iniciando or Estado.Encendido)
                {
                    Mapa = m.Groups[1].Value;
                    Jugadores = [.. Regex.Matches(texto, "^(-?\\d+) (-?\\d+) \"(.*)\"", RegexOptions.Multiline)
                        .Select(j => new Jugador(SinColor(j.Groups[3].Value), int.Parse(j.Groups[1].Value), int.Parse(j.Groups[2].Value)))];
                    cargado = true;
                    Poner(Estado.Encendido);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is SocketException or OverflowException) { }
            // Encendido pero congelado: nadie puede entrar y, sin esto, el panel lo daría por bueno para siempre. Cargar un mapa tarda mucho menos.
            if (Estado == Estado.Encendido && !pedido && !tk.IsCancellationRequested && ++mudo is var n && proc is { } p && (n == 2 || n > Silencio) && Gasto(p) is { } ya)
            {
                if (n == 2) { (gastado, desde) = (ya, Stopwatch.GetTimestamp()); continue; }
                // Si alguien lo satura también calla, pero sigue trabajando: ese no se toca. Uno muerto no gasta nada, o gasta un procesador entero.
                var parte = (ya - gastado) / Stopwatch.GetElapsedTime(desde); if (parte is > .0003 and < .85) { mudo = 0; continue; }
                Linea?.Invoke(Tr("[panel] El servidor lleva más de un minuto sin responder. Lo cierro.")); mudo = 0;
                try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
            // El motor limita las consultas por dirección: de ahí la pausa larga.
            try { await Task.Delay(Estado == Estado.Iniciando ? 500 : 2500, tk); } catch (OperationCanceledException) { return; }
        }
    }

    public static string SinColor(string s) => Regex.Replace(s, @"\^[^\^\s]", "");
    public static bool UdpLibre(int p)
    {
        try { using var u = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true }; u.Bind(new IPEndPoint(IPAddress.Any, p)); return true; }
        catch (SocketException) { return false; }
    }

    public void Dispose() { CerrarReparto(); try { proc?.Kill(); } catch (InvalidOperationException) { } grupo.Dispose(); }
}
