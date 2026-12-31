// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

public enum Estado { Apagado, Iniciando, Encendido, Deteniendo }
public record Jugador(string Nombre, int Puntos, int Ping);

/// <summary>
/// Maneja RTCWCoopDED. El motor se cae a menudo si se le redirige la salida, así que se abre con
/// una consola real oculta: las órdenes se escriben en ella y la salida se lee de rtcwconsole.log.
/// </summary>
public sealed class Servidor : IDisposable
{
    public event Action<string>? Linea;
    public event Action? Cambio;
    /// <summary>El proceso terminó sin que nadie lo pidiera.</summary>
    public event Action<int>? Caida;

    public Estado Estado { get; private set; }
    public string Mapa { get; private set; } = "";
    public IReadOnlyList<Jugador> Jugadores { get; private set; } = [];
    public string CarpetaDatos = "";      // fs_homepath; vacío = el normal de cada juego
    public static int PidActual;
    public Edicion Ed { get; private set; } = Edicion.Coop;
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
    /// <summary>El servidor encendido usa el lanzamiento de RealRTCW.</summary>
    public bool ConDaga { get; private set; }
    public static string CarpetaBiblioteca = Path.Combine(Rutas.Datos, "biblioteca");
    readonly IntPtr trabajo = CrearTrabajo();
    static readonly Lock consola = new();

    public async Task Iniciar(string carpeta, string rtcw, Perfil p, Mapa mapa)
    {
        if (Estado != Estado.Apagado) throw new InvalidOperationException("El servidor ya está encendido.");
        if (!p.Ed.Valida(carpeta)) throw new InvalidOperationException($"No encuentro {p.Ed.ExeServidor}. Elige su carpeta en Ajustes.");
        Ed = p.Ed;
        if (!Datos.EsRtcw(rtcw)) throw new InvalidOperationException("No encuentro el RTCW original (Main\\pak0.pk3). Elige su carpeta en Ajustes.");
        if (!int.TryParse(p.Valor("net_port"), out puerto) || puerto is < 1024 or > 65535) throw new InvalidOperationException("El puerto debe estar entre 1024 y 65535.");
        if (!PuertoLibre(puerto)) throw new InvalidOperationException($"El puerto {puerto} ya está en uso. ¿Hay otro servidor abierto con tu .bat?");

        // El multijugador usa una carpeta propia para no mezclar su configuración con la de tu juego.
        datos = CarpetaDatos != "" ? CarpetaDatos : Ed.PorRcon ? Path.Combine(Rutas.Datos.All(char.IsAscii) ? Rutas.Datos : carpeta, "servidor_mp") : carpeta;
        mod = Ed.Mod(p, mapa); raiz = mapa.Raiz; Biblioteca = "";
        if (Ed.PorRcon)
        {
            // Lo descargado de otros servidores se enlaza en la carpeta propia del servidor.
            Contenido.Enlazar(Path.Combine(datos, "Main"), "*", raiz == "" ? [] : [Path.Combine(raiz, "main")]);
            if (raiz != "" && mapa.Mod != "") Contenido.Enlazar(Path.Combine(datos, mapa.Mod), "*", Path.Combine(raiz, mapa.Mod));
        }
        else if (raiz != "") datos = Biblioteca = Contenido.Unir(CarpetaBiblioteca, carpeta, mapa);
        string mio = Path.Combine(carpeta, Ed.Principal), suyo = "";
        // Si un mapa o un mod trae su propia lógica, manda la suya.
        bool propia = mod != "" && File.Exists(Path.Combine(raiz == "" ? carpeta : raiz, mod, Daga.Dll));
        // Si Windows no deja escribir en la carpeta del juego, también se usa la del panel, sin cambiar nada más.
        bool aparte = !Ed.PorRcon && raiz == "" && !Rutas.PuedeEscribir(mio);
        if (ConDaga = p.ConDaga && !propia && Daga.Compatible(raiz == "" ? mio : Path.Combine(datos, Ed.Principal)))
            aparte |= raiz == "";
        if (aparte)
        {
            datos = Daga.Carpeta(CarpetaBiblioteca); suyo = Path.Combine(datos, Ed.Principal);
            Contenido.Enlazar(suyo, "*", mio); Daga.Traer(mio, suyo);
            if (mod != "") Contenido.Enlazar(Path.Combine(datos, mod), "*", Path.Combine(carpeta, mod));
        }
        if (ConDaga) Daga.Poner(Path.Combine(datos, Ed.Principal));
        Directory.CreateDirectory(Path.Combine(datos, Ed.Principal));
        var cfg = p.GenerarCfg();
        if (Ed.PorRcon)
        {
            clave = Perfil.Limpiar(p.Valor("rconPassword"));
            if (clave == "") clave = secreta = System.Security.Cryptography.RandomNumberGenerator.GetHexString(24);
            cfg += $"set rconPassword \"{clave}\"\r\n";
            // Si quedó de un cierre brusco, el motor preguntaría algo en una ventana que está oculta.
            foreach (var m in new[] { Ed.Principal, mod }) { Directory.CreateDirectory(Path.Combine(datos, m)); File.Delete(Path.Combine(datos, m, "iowolfmp.pid")); }
        }
        File.WriteAllText(Path.Combine(datos, Ed.Principal, Ed.CfgServidor), cfg, Encoding.ASCII);
        var log = Path.Combine(datos, mod == "" ? Ed.Principal : mod, "rtcwconsole.log");
        if (File.Exists(log)) try { File.WriteAllText(log, ""); } catch (IOException) { }

        var psi = new ProcessStartInfo(Path.Combine(carpeta, Ed.ExeServidor))
            { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = carpeta };
        void Set(string k, string v) { psi.ArgumentList.Add("+set"); psi.ArgumentList.Add(k); psi.ArgumentList.Add(v); }
        Set("fs_basepath", Ruta(Ed.PorRcon ? carpeta : rtcw, carpeta)); Set("fs_homepath", Ruta(datos, carpeta, true));
        if (Ed.PorRcon) { Set("fs_steampath", Ruta(rtcw, carpeta)); Set("r_fullscreen", "0"); Set("r_mode", "3"); Set("s_initsound", "0"); Set("in_nograb", "1"); }
        if (p.Bots) { Set("omnibot_enable", "1"); Set("omnibot_path", Ruta(Path.Combine(carpeta, "omni-bot"), carpeta)); }
        if (mod != "") Set("fs_game", mod);
        Set("logfile", "2"); Set("com_soundMegs", "32");
        foreach (var o in Ed.Opciones.Where(o => o.Arranque)) Set(o.Cvar, Perfil.Limpiar(p[o]));
        Set(Ed.Cupo, Perfil.Limpiar(p.Valor(Ed.Cupo)));
        foreach (var a in new[] { "+exec", Ed.CfgServidor, "+" + Ed.OrdenMapa(p.Trucos), mapa.Id }) psi.ArgumentList.Add(a);

        Mapa = mapa.Id; Jugadores = []; pedido = false; cargado = false;
        cola = []; cts = new();
        proc = Process.Start(psi) ?? throw new InvalidOperationException("Windows no pudo abrir el servidor.");
        AssignProcessToJobObject(trabajo, proc.Handle);
        PidActual = proc.Id;
        Poner(Estado.Iniciando);
        var (pr, tk, co) = (proc, cts.Token, cola);
        _ = Task.Run(() => LeerLog(log, pr, tk));
        _ = Ed.PorRcon ? Task.Run(() => EscribirRemoto(co, tk)) : Task.Run(() => Escribir(pr, co, tk));
        if (Ed.PorRcon) _ = Task.Run(async () => { for (int i = 0; i < 200 && !pr.HasExited; i++) { Juego.Ocultar(pr.Id); await Task.Delay(i < 100 ? 40 : 250); } });
        _ = Task.Run(() => Consultar(tk));
        _ = Task.Run(async () =>
        {
            await pr.WaitForExitAsync();
            await Task.Delay(300);        // deja leer las últimas líneas del registro
            int codigo = pr.ExitCode;
            if (suyo != "") Daga.Igualar(mio, suyo);
            if (proc != pr) return;
            cts?.Cancel(); PidActual = 0; Jugadores = [];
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
            throw new InvalidOperationException(falta != null ? $"El juego no encuentra el mapa {mapa.Id}. Elige otro."
                : motivo != null ? $"No se pudo cargar {mapa.Nombre}. El fallo está en el propio mapa o mod, según el juego:\n{motivo}\nPrueba con otro mapa."
                : Estado == Estado.Apagado && !pedido ? $"El servidor se cerró al cargar {mapa.Nombre}. Prueba con otro mapa."
                : $"El servidor no terminó de cargar {mapa.Nombre} en 45 segundos. Prueba otra vez o con otro mapa.");
        }
        if (Ed.PorRcon) Enviar(Multijugador.Siguiente(p, mapa.Id));
        if (p.Bots) foreach (var o in new[] { Multijugador.Dificultad, Multijugador.MaxBots }) Enviar(Multijugador.Orden(o, Perfil.Limpiar(p.Valor(o)))!);
    }

    public void Enviar(string orden)
    {
        if (Estado is Estado.Iniciando or Estado.Encendido) cola.Add(orden);
    }

    public async Task Detener()
    {
        if (proc is not { } p) return;
        pedido = true;
        Poner(Estado.Deteniendo);
        if (Ed.PorRcon) await Remoto("quit"); else try { await Task.Run(() => Teclear(p, "quit")); } catch (Win32Exception) { }
        using var t = new CancellationTokenSource(5000);
        try { await p.WaitForExitAsync(t.Token); } catch (OperationCanceledException) { p.Kill(); }
        // Por proceso y no por estado: otro arranque puede haber empezado ya.
        while (proc == p) await Task.Delay(50);
    }

    /// <summary>Pide el cambio en vivo; devuelve false si el motor lo ignora (pasa mientras g_reloading = 1).</summary>
    public async Task<bool> CambiarMapaEnVivo(Mapa m, Perfil p)
    {
        if (Estado != Estado.Encendido || Ed.Mod(p, m) != mod || m.Raiz != raiz) return false;
        var visto = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Ver(string l) { if (l.Trim() == "Server: " + m.Id) visto.TrySetResult(true); else if (l.Contains("Can't find map", StringComparison.OrdinalIgnoreCase)) visto.TrySetResult(false); }
        Linea += Ver;
        try
        {
            if (Ed.PorRcon) Enviar($"set g_gametype {Multijugador.Modo(m.Id, p.Valor("g_gametype"))}");
            Enviar(Ed.OrdenMapa(p.Trucos) + " " + m.Id);
            // El motor borra nextmap al cargar un mapa: se fija después.
            if (Ed.PorRcon) Enviar(Multijugador.Siguiente(p, m.Id));
            var ok = await Task.WhenAny(visto.Task, Task.Delay(Ed.PorRcon ? 7000 : 1500)) == visto.Task && visto.Task.Result;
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
        var corta = new char[1024]; int n = GetShortPathName(ruta, corta, corta.Length);
        var s = new string(corta, 0, Math.Clamp(n, 0, corta.Length));
        if (n > 0 && s.All(char.IsAscii)) return s;
        var relativa = Path.GetRelativePath(desde, ruta);
        // El motor se niega a escribir en rutas con "..".
        if (relativa.All(char.IsAscii) && !(escribe && relativa.StartsWith(".."))) return relativa;
        throw new InvalidOperationException($"El juego no admite acentos ni letras especiales en esta ruta. Mueve la carpeta a otra sin ellos:\n{ruta}");
    }

    public void MostrarConsola()
    {
        if (proc is not { } p) return;
        lock (consola)
        {
            if (!AttachConsole(p.Id)) return;
            var h = GetConsoleWindow();
            FreeConsole();
            ShowWindow(h, IsWindowVisible(h) ? 0 : 5);
        }
    }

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
                    foreach (var l in partes[..^1]) Linea?.Invoke(SinColor(l.TrimEnd('\r')));
                }
            }
            catch (IOException) { }
            if (fin || tk.IsCancellationRequested) return;
            await Task.Delay(100);
        }
    }

    void Escribir(Process pr, BlockingCollection<string> co, CancellationToken tk)
    {
        try
        {
            foreach (var orden in co.GetConsumingEnumerable(tk))
            {
                while (Estado == Estado.Iniciando) Task.Delay(100, tk).Wait(tk);
                try { Teclear(pr, orden); }
                catch (Win32Exception ex) { if (!pr.HasExited) Linea?.Invoke("[panel] No se pudo enviar la orden: " + ex.Message); }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Escribe la orden y espera a que el motor la lea: si llegan dos juntas, descarta la segunda.</summary>
    static void Teclear(Process p, string orden)
    {
        lock (consola)
        {
            if (!AttachConsole(p.Id)) throw new Win32Exception();
            try
            {
                var h = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == -1) throw new Win32Exception();
                try
                {
                    var texto = orden + "\r";
                    var r = new INPUT_RECORD[texto.Length];
                    for (int i = 0; i < r.Length; i++)
                        r[i] = new() { Tipo = 1, Abajo = 1, Repite = 1, Tecla = (ushort)(texto[i] == '\r' ? 13 : 0), Letra = texto[i] };
                    if (!WriteConsoleInput(h, r, r.Length, out _)) throw new Win32Exception();
                    var t = Stopwatch.StartNew();
                    while (t.ElapsedMilliseconds < 6000 && GetNumberOfConsoleInputEvents(h, out var quedan) && quedan > 0) Thread.Sleep(15);
                    Thread.Sleep(60);
                }
                finally { CloseHandle(h); }
            }
            finally { FreeConsole(); }
        }
    }

    string secreta = "";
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
                if (!await Remoto([.. lote]) && !tk.IsCancellationRequested) Linea?.Invoke("[panel] El servidor no respondió a la orden.");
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
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.IOControl(unchecked((int)0x9800000C), [0], null);
            udp.Connect(IPAddress.Loopback, puerto);
            await udp.SendAsync(Encoding.Latin1.GetBytes($"\xff\xff\xff\xffrcon \"{con}\" exec panel_srv.cfg"));
            using var limite = new CancellationTokenSource(ordenes is ["quit"] ? 800 : 6000);
            try { return Encoding.Latin1.GetString((await udp.ReceiveAsync(limite.Token)).Buffer).Contains("execing"); }
            catch (OperationCanceledException) { return false; }
        }
        finally { turno.Release(); }
    }

    async Task Consultar(CancellationToken tk)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Client.IOControl(unchecked((int)0x9800000C), [0], null);   // ignora "puerto cerrado" mientras arranca
        udp.Connect(IPAddress.Loopback, puerto);
        var pedir = Encoding.Latin1.GetBytes("\xff\xff\xff\xffgetstatus");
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
                var m = Regex.Match(texto, @"\\mapname\\(\w+)");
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
            catch (SocketException) { }
            // El motor limita las consultas por dirección: de ahí la pausa larga.
            try { await Task.Delay(Estado == Estado.Iniciando ? 500 : 2500, tk); } catch (OperationCanceledException) { return; }
        }
    }

    public static string SinColor(string s) => Regex.Replace(s, @"\^[^\^\s]", "");
    static bool PuertoLibre(int p)
    {
        try { using var u = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true }; u.Bind(new IPEndPoint(IPAddress.Any, p)); return true; }
        catch (SocketException) { return false; }
    }

    public void Dispose() { try { proc?.Kill(); } catch (InvalidOperationException) { } CloseHandle(trabajo); }

    // Si el panel se cierra de golpe, Windows cierra también el servidor oculto.
    static IntPtr CrearTrabajo()
    {
        var j = CreateJobObject(IntPtr.Zero, null);
        var info = new byte[144];                       // JOBOBJECT_EXTENDED_LIMIT_INFORMATION (x64)
        BitConverter.GetBytes(0x2000).CopyTo(info, 16); // KILL_ON_JOB_CLOSE
        SetInformationJobObject(j, 9, info, info.Length);
        return j;
    }

    [StructLayout(LayoutKind.Explicit, Size = 20)]
    struct INPUT_RECORD
    {
        [FieldOffset(0)] public ushort Tipo;
        [FieldOffset(4)] public int Abajo;
        [FieldOffset(8)] public ushort Repite;
        [FieldOffset(10)] public ushort Tecla;
        [FieldOffset(12)] public ushort Codigo;
        [FieldOffset(14)] public ushort Letra;
        [FieldOffset(16)] public uint Control;
    }
    [DllImport("kernel32", SetLastError = true)] static extern bool AttachConsole(int pid);
    [DllImport("kernel32", SetLastError = true)] static extern bool FreeConsole();
    [DllImport("kernel32")] static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string n, uint a, uint s, IntPtr p, uint d, uint f, IntPtr t);
    [DllImport("kernel32", EntryPoint = "WriteConsoleInputW", SetLastError = true)] static extern bool WriteConsoleInput(IntPtr h, [In] INPUT_RECORD[] r, int n, out int escritos);
    [DllImport("kernel32", SetLastError = true)] static extern bool GetNumberOfConsoleInputEvents(IntPtr h, out int n);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string? n);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr j, int c, byte[] i, int l);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string larga, [Out] char[] corta, int n);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
}
