// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace PanelCoop;

/// <summary>Un servidor que lleva el agente, visto desde la ventana: su último estado conocido y lo que se le puede pedir.</summary>
public sealed class ServidorRemoto(ClienteAgente agente, string perfil) : IServidor
{
    public readonly string Perfil = perfil; EstadoServidor? e;
    /// <summary>Una línea del servidor o, con color, algo que cuenta el agente.</summary>
    public event Action<string, string?>? Linea; public event Action? Cambio;

    public Estado Estado => e?.Estado ?? Estado.Apagado;
    public Edicion Ed => e == null ? Edicion.Primera : Edicion.De(e.Ed);
    public string Mapa => e?.Mapa ?? ""; public IReadOnlyList<Jugador> Jugadores => e?.Jugadores ?? []; public int Espacio => e?.Espacio ?? 0;
    public int Puerto => e?.Puerto ?? 0; public int PuertoReparto => e?.PuertoReparto ?? 0; public string Anfitrion => e?.Anfitrion ?? ""; public DateTime? Desde => e?.Desde;
    public double Cpu => e?.Cpu ?? 0; public long Memoria => e?.Memoria ?? 0; public string Mod => e?.Mod ?? ""; public string Biblioteca => e?.Biblioteca ?? "";
    public bool ConMapa => e?.ConMapa ?? false; public string ArchivoMapa => e?.ArchivoMapa ?? ""; public bool Tiene(string rasgo) => e?.Rasgos.Contains(rasgo) ?? false;
    /// <summary>El agente está haciendo algo con él.</summary>
    public bool Ocupado => e?.Ocupado ?? false;

    internal void Poner(EstadoServidor? nuevo)
    {
        // A veces servidor y juego son el mismo programa: así la ventana no confunde uno con otro.
        if (e is { Pid: > 0 } a && a.Pid != nuevo?.Pid) Servidor.Propios.TryRemove(a.Pid, out _);
        if (nuevo is { Pid: > 0 }) Servidor.Propios[nuevo.Pid] = 0;
        e = nuevo; Cambio?.Invoke();
    }
    internal void Llega(Renglones r) => Linea?.Invoke(r.Texto, r.Color);

    public Task Encender() => agente.Pedir("encender", new { perfil = Perfil });
    public Task Detener() => agente.Pedir("detener", new { perfil = Perfil });
    public Task Reiniciar() => agente.Pedir("reiniciar", new { perfil = Perfil });
    /// <returns>true si se cambió sin reiniciar el servidor.</returns>
    public async Task<bool> CambiarMapa(string mapa, bool reiniciar) => await agente.Pedir("mapa", new { perfil = Perfil, mapa, reiniciar }) is { ValueKind: JsonValueKind.True };
    public void Enviar(string orden) => agente.Soltar("orden", new { perfil = Perfil, orden });
    public Task Aplicar() => agente.Pedir("aplicar", new { perfil = Perfil });
    public void Mirar(bool si) { if (agente.Conectado) agente.Soltar("mirar", new { perfil = Perfil, si }); }
    public void MostrarConsola() => agente.Soltar("consola", new { perfil = Perfil });
}

/// <summary>La parte de la ventana: encuentra al agente, lo abre si hace falta y le pide cosas.</summary>
public sealed class ClienteAgente(Func<bool> abrir, string? carpeta = null) : IDisposable
{
    readonly string canal = Protocolo.Canal(carpeta ?? Datos.Carpeta); readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement?>> esperan = [];
    readonly Dictionary<string, ServidorRemoto> servidores = []; readonly SemaphoreSlim conecta = new(1), escribe = new(1);
    NamedPipeClientStream? tubo; long cuenta; Agente? propio; volatile bool cerrado;
    public event Action<Cambio>? Perfil; public event Action<Suceso>? Suceso; public event Action? Web;
    /// <summary>Se acaba de conectar, o se perdió el agente sin pedirlo.</summary>
    public event Action<bool>? Conexion;
    public bool Conectado => tubo is { IsConnected: true };
    /// <summary>El agente no pudo abrirse aparte y va dentro de la ventana: al cerrarla se apaga todo.</summary>
    public bool Dentro => propio != null;
    public Saludo? Quien { get; private set; }

    public ServidorRemoto De(string perfil) { lock (servidores) return servidores.TryGetValue(perfil, out var s) ? s : servidores[perfil] = new(this, perfil); }

    /// <summary>Se conecta solo si ya hay un agente en marcha.</summary>
    public async Task<bool> Intentar(int ms = 300)
    {
        if (Conectado) return true;
        await conecta.WaitAsync(); try { return Conectado || await Unir(ms); } finally { conecta.Release(); }
    }

    /// <summary>Se conecta y, si no hay agente, abre uno.</summary>
    public async Task Asegurar()
    {
        if (Conectado) return;
        await conecta.WaitAsync();
        try
        {
            if (Conectado || await Unir(200)) return;
            bool abierto; try { abierto = abrir(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { abierto = false; }
            for (int i = 0; abierto && i < 40; i++) if (await Unir(300)) return;
            // Un antivirus o una política puede impedirlo: se sigue como antes, con todo dentro de la ventana.
            propio = new Agente(carpeta: carpeta) { SeCierraSolo = false }; for (int i = 0; i < 15 && !propio.Empezar(); i++) await Task.Delay(200);
            if (!await Unir(3000)) { propio.Dispose(); propio = null; throw new InvalidOperationException(Tr("No se pudo abrir el programa que lleva los servidores. Cierra el panel, ábrelo de nuevo y prueba otra vez.")); }
        }
        finally { conecta.Release(); }
    }

    async Task<bool> Unir(int ms)
    {
        var t = new NamedPipeClientStream(".", canal, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await t.ConnectAsync(ms); } catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { await t.DisposeAsync(); return false; }
        tubo = t; _ = Leer(t);
        try
        {
            Quien = (await Directo("hola", new { guarda = true }, TimeSpan.FromSeconds(10)))?.Deserialize<Saludo>(Protocolo.Json);
            if (Quien is not { Api: Protocolo.Api }) throw new NotSupportedException(Tr("Hay un agente de otra versión del panel en marcha. Ciérralo desde el lobo que está junto al reloj."));
            foreach (var s in (await Directo("estado", null, TimeSpan.FromSeconds(10)))?.Deserialize<EstadoServidor[]>(Protocolo.Json) ?? []) De(s.Perfil).Poner(s);
            // De una versión anterior y sin nada encendido: que deje paso al nuevo.
            if (Quien.Version != Rutas.Version && propio == null) { ServidorRemoto[] v; lock (servidores) v = [.. servidores.Values]; if (v.All(s => s.Estado == Estado.Apagado)) { await Directo("salir", null, TimeSpan.FromSeconds(10)); for (int i = 0; i < 30 && Conectado; i++) await Task.Delay(100); t.Dispose(); await Task.Delay(300); return false; } }
        }
        // Se estaba cerrando justo ahora: como si no estuviera.
        catch (Exception e) when (e is TimeoutException or InvalidOperationException) { t.Dispose(); return false; }
        catch (NotSupportedException e) { t.Dispose(); throw new InvalidOperationException(e.Message); }
        Conexion?.Invoke(true); return true;
    }

    async Task Leer(NamedPipeClientStream t)
    {
        try
        {
            var lee = new Lector(t, 64 * 1024 * 1024);
            while (await lee.Linea(default) is { } l)
            {
                if (JsonSerializer.Deserialize<MensajeLeido>(l, Protocolo.Json) is not { } m) continue;
                switch (m.Noticia)
                {
                    case null: if (esperan.TryRemove(m.Id, out var f)) { if (m.Fallo != null) f.TrySetException(new InvalidOperationException(m.Fallo)); else f.TrySetResult(m.Datos); } break;
                    case "linea": var r = m.Datos!.Value.Deserialize<Renglones>(Protocolo.Json)!; De(r.Perfil).Llega(r); break;
                    case "estado": var s = m.Datos!.Value.Deserialize<EstadoServidor>(Protocolo.Json)!; De(s.Perfil).Poner(s); break;
                    case "perfil": Perfil?.Invoke(m.Datos!.Value.Deserialize<Cambio>(Protocolo.Json)!); break;
                    case "web": Web?.Invoke(); break;
                    case "suceso": Suceso?.Invoke(m.Datos!.Value.Deserialize<Suceso>(Protocolo.Json)!); break;
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or JsonException or InvalidDataException or InvalidOperationException) { }
        if (tubo == t) tubo = null; t.Dispose();
        foreach (var k in esperan.Keys.ToList()) if (esperan.TryRemove(k, out var f)) f.TrySetException(new InvalidOperationException(Tr("Se perdió la conexión con el programa que lleva los servidores.")));
        ServidorRemoto[] v; lock (servidores) v = [.. servidores.Values]; foreach (var s in v) if (s.Estado != Estado.Apagado) s.Poner(null);
        if (!cerrado) Conexion?.Invoke(false);
    }

    async Task<JsonElement?> Directo(string que, object? con, TimeSpan? limite = null)
    {
        if (tubo is not { IsConnected: true } t) throw new InvalidOperationException(Tr("Se perdió la conexión con el programa que lleva los servidores."));
        var id = Interlocked.Increment(ref cuenta); var f = esperan[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var b = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id, que, con }, Protocolo.Json) + "\n");
        await escribe.WaitAsync();
        try { await t.WriteAsync(b); } catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { esperan.TryRemove(id, out _); throw new InvalidOperationException(Tr("Se perdió la conexión con el programa que lleva los servidores.")); }
        finally { escribe.Release(); }
        return limite is { } l ? await f.Task.WaitAsync(l) : await f.Task;
    }
    /// <summary>Pide algo y espera la respuesta, abriendo el agente si hace falta. Falla con InvalidOperationException y su explicación.</summary>
    public async Task<JsonElement?> Pedir(string que, object? con = null) { await Asegurar(); return await Directo(que, con); }
    public async Task<T?> Pedir<T>(string que, object? con = null) => (await Pedir(que, con)) is { } j ? j.Deserialize<T>(Protocolo.Json) : default;
    /// <summary>Lo pide sin esperar; si falla, el propio servidor lo cuenta en su terminal.</summary>
    public async void Soltar(string que, object? con) { if (!Conectado) return; try { await Directo(que, con); } catch (InvalidOperationException e) { Fallo?.Invoke(e.Message); } }
    public event Action<string>? Fallo;

    public void Dispose() { cerrado = true; tubo?.Dispose(); propio?.Dispose(); }
}
