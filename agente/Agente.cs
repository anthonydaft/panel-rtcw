// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Buffers;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace PanelCoop;

/// <summary>
/// El programa que sigue en marcha cuando se cierra la ventana. Atiende por un canal con nombre que Windows solo deja abrir al mismo
/// usuario: no escucha en ningún puerto, así que ni otro PC ni una página web pueden llegar a él.
/// </summary>
public sealed class Agente : IDisposable
{
    public readonly Gestor Gestor; public readonly Web Web; readonly string canal; readonly CancellationTokenSource fin = new(); readonly List<Conexion> ventanas = [];
    readonly TaskCompletionSource acabado = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Termina cuando alguien pide salir o cuando ya no hace falta.</summary>
    public Task Acabado => acabado.Task;
    /// <summary>Con el agente dentro de la propia ventana no tiene sentido cerrarse solo.</summary>
    public bool SeCierraSolo = true;
    public TimeSpan Gracia = TimeSpan.FromSeconds(4); public int Cada = 5;
    public event Action? Cambio;
    DateTime sobraDesde = DateTime.MaxValue;

    public Agente(Gestor? gestor = null, string? carpeta = null)
    {
        canal = Protocolo.Canal(carpeta ?? Datos.Carpeta); Gestor = gestor ?? new(); Gestor.HayVentana = () => { lock (ventanas) return ventanas.Any(v => v.Guarda); };
        Web = new(Gestor, carpeta ?? Datos.Carpeta); Web.Cambio += () => { Difundir("web", 0); Cambio?.Invoke(); };
        Gestor.Linea += r => Difundir("linea", r); Gestor.Perfil += c => Difundir("perfil", c); Gestor.Historial.Nuevo += s => Difundir("suceso", s);
        Gestor.Cambio += s => { Difundir("estado", s.Ver()); Cambio?.Invoke(); };
    }

    public int Ventanas { get { lock (ventanas) return ventanas.Count; } }
    void Difundir(string que, object dato) { Conexion[] v; lock (ventanas) v = [.. ventanas]; if (v.Length == 0) return; var t = Linea(new Mensaje(0, que, null, dato)); foreach (var c in v) c.Mandar(t); }
    static string Linea(Mensaje m) => JsonSerializer.Serialize(m, Protocolo.Json);

    /// <returns>false si ya hay otro agente con estos mismos datos.</returns>
    public bool Empezar()
    {
        NamedPipeServerStream primero;
        try { primero = Nuevo(PipeOptions.FirstPipeInstance); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        _ = Escuchar(primero); _ = Latir(); _ = Web.Revisar(); return true;
    }
    NamedPipeServerStream Nuevo(PipeOptions mas = 0) => new(canal, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | mas, 65536, 65536);

    async Task Escuchar(NamedPipeServerStream p)
    {
        try
        {
            while (!fin.IsCancellationRequested)
            {
                try { await p.WaitForConnectionAsync(fin.Token); } catch (IOException) { p.Dispose(); p = Nuevo(); continue; }
                var c = new Conexion(p); p = Nuevo(); _ = Atender(c);
            }
        }
        catch (OperationCanceledException) { }
        finally { p.Dispose(); }
    }

    sealed class Conexion(NamedPipeServerStream tubo) : IDisposable
    {
        public readonly NamedPipeServerStream Tubo = tubo; public readonly Papel Papel = Papel.Administrador; public bool Guarda; public string Quien = "ventana";
        readonly Channel<string> sale = Channel.CreateBounded<string>(new BoundedChannelOptions(20000) { SingleReader = true });
        /// <summary>Si la otra parte no lee, se corta: mejor eso que llenar la memoria.</summary>
        public void Mandar(string t) { if (!sale.Writer.TryWrite(t)) { sale.Writer.TryComplete(); Tubo.Dispose(); } }
        public async Task Escribir(CancellationToken tk)
        {
            try { await foreach (var t in sale.Reader.ReadAllAsync(tk)) await Tubo.WriteAsync(Encoding.UTF8.GetBytes(t + "\n"), tk); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException) { }
        }
        public void Dispose() { sale.Writer.TryComplete(); Tubo.Dispose(); }
    }

    async Task Atender(Conexion c)
    {
        var escribe = c.Escribir(fin.Token);
        try
        {
            var lee = new Lector(c.Tubo);
            while (await lee.Linea(fin.Token) is { } t)
            {
                Peticion? p; try { p = JsonSerializer.Deserialize<Peticion>(t, Protocolo.Json); } catch (JsonException) { p = null; }
                if (p?.Que == null) { c.Mandar(Linea(new(p?.Id ?? 0, null, "No se entiende.", null))); continue; }
                // Sin esperar: encender tarda, y mientras tanto se puede pedir otra cosa.
                _ = Responder(c, p);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or InvalidDataException or InvalidOperationException) { }
        finally
        {
            bool era; lock (ventanas) era = ventanas.Remove(c); c.Dispose(); await escribe;
            // Nadie mira ya el mapa: que los servidores dejen de escribir posiciones.
            if (era) Gestor.DejarDeMirar(c);
            Cambio?.Invoke();
        }
    }

    async Task Responder(Conexion c, Peticion p)
    {
        try { c.Mandar(Linea(new(p.Id, null, null, await Cumplir(c, p)))); }
        catch (Exception e) when (e is not OutOfMemoryException) { c.Mandar(Linea(new(p.Id, null, e is InvalidOperationException ? e.Message : Rutas.Explicar(e), null))); }
    }

    /// <summary>Lo que se puede pedir y el permiso que hace falta. Son acciones con nombre: nadie manda un texto para ejecutar, salvo "orden".</summary>
    static readonly Dictionary<string, Papel> permisos = new()
    {
        ["hola"] = Papel.Observador, ["estado"] = Papel.Observador, ["historial"] = Papel.Observador, ["tareas"] = Papel.Observador,
        ["lineas"] = Papel.Operador, ["encender"] = Papel.Operador, ["detener"] = Papel.Operador, ["reiniciar"] = Papel.Operador, ["mapa"] = Papel.Operador, ["mirar"] = Papel.Operador, ["expulsar"] = Papel.Operador,
        ["aplicar"] = Papel.Administrador, ["orden"] = Papel.Administrador, ["consola"] = Papel.Administrador, ["idioma"] = Papel.Administrador, ["avisar"] = Papel.Administrador, ["olvidar"] = Papel.Administrador, ["soltar"] = Papel.Administrador, ["web"] = Papel.Administrador, ["web.poner"] = Papel.Administrador, ["web.codigo"] = Papel.Administrador, ["web.quitar"] = Papel.Administrador, ["salir"] = Papel.Administrador,
    };
    public static bool Puede(Papel quien, string que) => permisos.TryGetValue(que, out var hace) && quien >= hace;

    async Task<object?> Cumplir(Conexion c, Peticion p)
    {
        if (!Puede(c.Papel, p.Que)) throw new InvalidOperationException(permisos.ContainsKey(p.Que) ? Tr("No tienes permiso para eso.") : $"No existe la petición {p.Que}.");
        string Texto(string k) => p.Con is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        bool Si(string k) => p.Con is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        string Id() => Texto("perfil") is { Length: 32 } s && s.All(char.IsAsciiHexDigitLower) ? s : throw new InvalidOperationException(Tr("Ese servidor ya no existe."));
        switch (p.Que)
        {
            case "hola": c.Guarda = Si("guarda"); lock (ventanas) if (!ventanas.Contains(c)) ventanas.Add(c); Cambio?.Invoke(); return new Saludo(Rutas.Version, Protocolo.Api, Environment.ProcessId);
            case "estado": return Gestor.Sitios.Select(s => s.Ver()).ToArray();
            case "lineas": return Gestor.De(Id()).Lineas;
            case "historial": return Gestor.Historial.Leer(100);
            case "tareas": return Gestor.Tareas(Gestor.Vista());
            case "encender": await Gestor.Encender(Id(), c.Quien); return null;
            case "detener": await Gestor.Detener(Id(), c.Quien); return null;
            case "reiniciar": await Gestor.Reiniciar(Id(), c.Quien); return null;
            case "mapa": return await Gestor.CambiarMapa(Id(), Texto("mapa"), Si("reiniciar"), c.Quien);
            case "mirar": Gestor.Mirar(Id(), c, Si("si")); return null;
            case "expulsar": Gestor.Expulsar(Id(), Texto("jugador"), c.Quien); return null;
            case "orden": Gestor.Orden(Id(), Texto("orden"), c.Quien); return null;
            case "aplicar": await Gestor.Aplicar(Id()); return null;
            case "consola": var s = Gestor.De(Id()).Servidor; await Task.Run(s.MostrarConsola); return null;
            case "idioma": Idioma.Poner(Texto("id")); Cambio?.Invoke(); return null;
            case "avisar": return (await Gestor.Avisador.Probar(Gestor.Releer(), Tr("Prueba: los avisos del panel funcionan."))).Select(x => new[] { x.Donde, x.Fallo }).ToArray();
            case "web": return Web.Ver();
            case "web.poner": await Web.Poner(Si("activa"), int.TryParse(Texto("puerto"), out var pw) ? pw : 0); return Web.Ver();
            case "web.codigo": return Web.NuevoCodigo(Texto("papel") == "operador" ? Papel.Operador : Papel.Observador);
            case "web.quitar": Web.Quitar(Texto("id")); return Web.Ver();
            case "soltar": c.Guarda = false; return null;
            case "salir": await Gestor.ApagarTodo(c.Quien); _ = Task.Run(async () => { await Task.Delay(200); acabado.TrySetResult(); }); return null;
            default: return null;
        }
    }

    /// <summary>Cada dos segundos, lo que gasta cada servidor; cada cinco, las tareas; y si ya no hace falta, se acaba.</summary>
    async Task Latir()
    {
        try
        {
            for (int i = 1; !fin.IsCancellationRequested; i++)
            {
                await Task.Delay(1000, fin.Token);
                if (i % 2 == 0 && Ventanas > 0) foreach (var s in Gestor.Sitios.Where(s => s.Servidor.Estado == Estado.Encendido)) Difundir("estado", s.Ver());
                if (i % Cada != 0) continue;
                _ = Task.Run(async () => { try { await Gestor.Pulso(); } catch (Exception e) when (e is InvalidOperationException or IOException) { } });
                if (!SeCierraSolo) continue;
                if (Ventanas > 0 || Gestor.Activos.Length > 0 || Web.Activa || HayTareas()) sobraDesde = DateTime.MaxValue;
                else if (sobraDesde == DateTime.MaxValue) sobraDesde = DateTime.UtcNow;
                else if (DateTime.UtcNow - sobraDesde > Gracia) { acabado.TrySetResult(); return; }
            }
        }
        catch (OperationCanceledException) { }
    }
    bool HayTareas() { try { return Gestor.Vista().Tareas.Any(t => t.Activa && !t.AlInicio); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; } }

    public void Dispose() { fin.Cancel(); Conexion[] v; lock (ventanas) v = [.. ventanas]; foreach (var c in v) c.Dispose(); Web.Dispose(); Gestor.Dispose(); }
}

/// <summary>Lee línea a línea con un tope: una línea sin fin no puede llenar la memoria.</summary>
public sealed class Lector(Stream s, int tope = Protocolo.TopeLinea)
{
    readonly byte[] trozo = new byte[16384]; int hay, va; readonly ArrayBufferWriter<byte> junta = new();
    public async Task<string?> Linea(CancellationToken tk)
    {
        junta.ResetWrittenCount();
        while (true)
        {
            if (va == hay) { hay = await s.ReadAsync(trozo, tk); va = 0; if (hay == 0) return null; }
            int fin = Array.IndexOf(trozo, (byte)'\n', va, hay - va); int hasta = fin < 0 ? hay : fin;
            if (junta.WrittenCount + hasta - va > tope) throw new InvalidDataException("Línea demasiado larga.");
            junta.Write(trozo.AsSpan(va, hasta - va)); va = hasta;
            if (fin >= 0) { va++; return Encoding.UTF8.GetString(junta.WrittenSpan); }
        }
    }
}
