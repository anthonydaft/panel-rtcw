// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.ComponentModel;

namespace PanelCoop;

/// <summary>Un servidor y todo lo que se recuerda de él mientras el agente está en marcha.</summary>
public sealed class Sitio(string perfil)
{
    public readonly string Perfil = perfil; public readonly Servidor Servidor = new();
    public string Nombre = ""; public Perfil? Usado;
    internal readonly SemaphoreSlim Turno = new(1); internal readonly List<DateTime> Caidas = []; internal int Habia; internal readonly HashSet<object> Miran = [];
    readonly Queue<Renglones> lineas = [];
    public const int Recuerda = 3000;
    public bool Ocupado => Turno.CurrentCount == 0;
    internal void Anadir(Renglones r) { lock (lineas) { lineas.Enqueue(r); if (lineas.Count > Recuerda) lineas.Dequeue(); } }
    public Renglones[] Lineas { get { lock (lineas) return [.. lineas]; } }
    public EstadoServidor Ver()
    {
        var s = Servidor;
        return new(Perfil, s.Estado, s.Mapa, [.. s.Jugadores], s.Espacio, s.Puerto, s.PuertoReparto, s.Anfitrion, s.Desde, s.Cpu, s.Memoria, s.Ed.Id, s.Mod, s.Biblioteca, s.ConMapa, s.ArchivoMapa, s.Rasgos, s.Pid, Ocupado);
    }
}

/// <summary>
/// Lleva los servidores: los enciende, los vigila, los vuelve a abrir si se caen y hace las tareas programadas. Es el único que los
/// toca; la ventana, y más adelante la web, se lo piden.
/// </summary>
public sealed partial class Gestor : IDisposable
{
    readonly Dictionary<string, Sitio> sitios = []; readonly SemaphoreSlim reparto = new(1); readonly Func<DateTime> reloj;
    public readonly Historial Historial; public readonly Avisador Avisador;
    /// <summary>¿Hay una ventana abierta? Entonces es ella quien guarda perfiles.json.</summary>
    public Func<bool> HayVentana = () => false;
    public event Action<Renglones>? Linea; public event Action<Sitio>? Cambio; public event Action<Cambio>? Perfil;

    public Gestor(Avisador? avisador = null, Func<DateTime>? reloj = null)
    {
        Historial = new(Datos.Carpeta); Avisador = avisador ?? new(); this.reloj = reloj ?? (() => DateTime.Now);
        Avisador.Fallo += t => Historial.Anotar("agente", "aviso", "", false, t);
        LeerTareas();
    }

    public Sitio[] Sitios { get { lock (sitios) return [.. sitios.Values]; } }
    public Sitio[] Activos => [.. Sitios.Where(s => s.Servidor.Estado != Estado.Apagado || s.Ocupado)];
    public Sitio De(string perfil)
    {
        lock (sitios)
        {
            if (sitios.TryGetValue(perfil, out var ya)) return ya;
            var s = sitios[perfil] = new(perfil);
            s.Servidor.Linea += l => { s.Anadir(new(perfil, l, null)); Linea?.Invoke(new(perfil, l, null)); if (s.Servidor.Ed.EsCargaDeMapa(l)) _ = ReponerGravedad(s); };
            s.Servidor.Cambio += () => { Entran(s); Cambio?.Invoke(s); };
            s.Servidor.Caida += c => _ = SeCayo(s, c);
            return s;
        }
    }
    void Decir(Sitio s, string texto, string color) { var r = new Renglones(s.Perfil, texto, color); s.Anadir(r); Linea?.Invoke(r); }

    /// <summary>perfiles.json tal como está ahora.</summary>
    public static Datos Releer()
    {
        var d = Datos.Cargar(); Servidor.CarpetaBiblioteca = Rutas.Biblioteca(Edicion.Todas.Select(e => e.JuntoABiblioteca(d)).FirstOrDefault(c => c != null) ?? ""); return d;
    }
    Datos? vista; DateTime vistaDe; readonly Lock ojo = new();
    /// <summary>Lo mismo, sin volver a leerlo si no ha cambiado: se mira cada pocos segundos. No hay que modificarlo.
    /// Recién guardado se lee siempre: dos guardados muy seguidos pueden llevar la misma hora.</summary>
    public Datos Vista() { lock (ojo) { var t = Datos.Escrito; if (vista == null || t != vistaDe || DateTime.UtcNow - t < TimeSpan.FromSeconds(1)) { vista = Releer(); vistaDe = t; } return vista; } }
    static Perfil Buscar(Datos d, string id) => d.Perfiles.FirstOrDefault(p => p.Id == id) ?? throw new InvalidOperationException(Tr("Ese servidor ya no existe."));

    readonly Lock guarda = new();
    /// <summary>Con la ventana abierta guarda ella. Si no, se cambia solo ese perfil sobre lo último guardado: dos servidores a la vez no se pisan.</summary>
    void Guardar(Perfil p)
    {
        var c = PanelCoop.Cambio.De(p); if (HayVentana()) { Perfil?.Invoke(c); return; }
        lock (guarda) { var d = Releer(); if (d.Perfiles.FirstOrDefault(x => x.Id == p.Id) is not { } q) return; c.En(q); d.Guardar(); }
    }

    /// <summary>Una acción a la vez por servidor, y queda anotada.</summary>
    async Task Hacer(string id, string quien, string que, Func<Sitio, Datos, Task<string>> f)
    {
        var s = De(id); if (!await s.Turno.WaitAsync(0)) throw new InvalidOperationException(Tr("Ese servidor está ocupado con otra cosa. Espera un momento."));
        try
        {
            Cambio?.Invoke(s); var d = await Task.Run(Releer); s.Nombre = d.Perfiles.FirstOrDefault(p => p.Id == id)?.Nombre ?? s.Nombre;
            var detalle = await f(s, d); Historial.Anotar(quien, que, s.Nombre, true, detalle);
            if (quien != "tarea" && que is ("encender" or "detener" or "reiniciar")) Avisador.Avisar(d, Avisador.Marcha, que == "detener" ? Tr($"{s.Nombre} se apagó.") : que == "encender" ? Tr($"{s.Nombre} está encendido.") : Tr($"{s.Nombre} se reinició."));
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception) { Historial.Anotar(quien, que, s.Nombre, false, e.Message); throw new InvalidOperationException(Rutas.Explicar(e), e); }
        finally { s.Turno.Release(); Cambio?.Invoke(s); }
    }

    public Task Encender(string id, string quien) => Hacer(id, quien, "encender", async (s, d) => { if (s.Servidor.Estado == Estado.Apagado) await Arrancar(s, d, Buscar(d, id)); return s.Servidor.Mapa; });
    public Task Detener(string id, string quien) => Hacer(id, quien, "detener", async (s, _) => { await s.Servidor.Detener(); return ""; });
    public Task Reiniciar(string id, string quien) => Hacer(id, quien, "reiniciar", async (s, d) => { var p = Buscar(d, id); await s.Servidor.Detener(); await Arrancar(s, d, p); return s.Servidor.Mapa; });

    /// <param name="reiniciar">Hay cambios pendientes que solo cuentan al reiniciar: no vale cambiarlo en marcha.</param>
    /// <returns>true si se cambió sin reiniciar.</returns>
    public async Task<bool> CambiarMapa(string id, string mapa, bool reiniciar, string quien)
    {
        bool vivo = false;
        await Hacer(id, quien, "mapa", async (s, d) =>
        {
            var p = Buscar(d, id); var m = MapaDe(d, p.Ed, mapa); p.Mapa = m.Id;
            if (s.Servidor.Estado == Estado.Apagado) { Guardar(p); return m.Id; }
            Decir(s, Tr($"Cambiando a {m.Nombre} ({m.Id})..."), "Acento"); AvisarDeMapa(s, p, m);
            if (!reiniciar && await s.Servidor.CambiarMapaEnVivo(m, p)) { vivo = true; Guardar(p); return m.Id; }
            await s.Servidor.Detener(); await Arrancar(s, d, p); return m.Id;
        });
        return vivo;
    }

    /// <summary>El mapa de un juego por su nombre, también si es añadido.</summary>
    static Mapa MapaDe(Datos d, Edicion ed, string id)
    {
        var h = Contenido.Buscar(d, ed);      // siempre: de paso anota los modos que admite cada mapa añadido
        return ed.Mapas.FirstOrDefault(m => m.Id == id) ?? h.Mapas.FirstOrDefault(m => m.Id == id) ?? new Mapa(id, id, "");
    }
    void AvisarDeMapa(Sitio s, Perfil p, Mapa m) { foreach (var t in p.Ed.AvisosDeMapa(p, m)) Decir(s, t, "Suave"); }

    async Task Arrancar(Sitio s, Datos d, Perfil p)
    {
        if (p.Perdidas.Any(k => k.Equals("g_password", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Tr("Este servidor tenía contraseña para entrar y en este PC no se puede leer. Escríbela de nuevo en \"Contraseñas y acceso\", o pulsa Quitar si quieres dejarlo abierto."));
        var (ed, carpeta, juego) = (p.Ed, p.Ed.Carpeta(d), p.Ed.Base(d)); Task encendido; var mapa = await Task.Run(() => MapaDe(d, ed, p.Mapa));
        // De uno en uno hasta que el proceso existe: así dos que arrancan a la vez ven el puerto y la carpeta del otro.
        await reparto.WaitAsync();
        try
        {
            foreach (var t in Lugares.Separar(p, d.Perfiles, [.. Sitios.Where(x => x != s && x.Servidor.Estado != Estado.Apagado).Select(x => x.Servidor)])) Decir(s, t, "Acento");
            Guardar(p); s.Usado = p; s.Habia = 0;
            Decir(s, Tr($"Iniciando {mapa.Nombre} ({mapa.Id})..."), "Acento"); AvisarDeMapa(s, p, mapa);
            if (p.Ed.Opciones.Any(o => o.Cvar == Edicion.Reservados) && int.TryParse(p.Valor(Edicion.Reservados), out var r) && int.TryParse(p.Valor(p.Ed.Cupo), out var cupo) && r >= cupo)
                Decir(s, Tr("Todos los lugares están reservados: nadie podrá entrar sin la clave de reserva. Cámbialo en \"Contraseñas y acceso\"."), "Rojo");
            s.Servidor.Anfitrion = Red.Anfitrion(p); encendido = s.Servidor.Iniciar(carpeta, juego, p, mapa);
        }
        finally { reparto.Release(); }
        await encendido;
        var (faltas, ajenos) = await Task.Run(() => Contenido.Faltas(ed, carpeta, juego));
        foreach (var f in ajenos) Decir(s, f, "Suave");
        foreach (var f in faltas) Decir(s, f, "Rojo");
        if (faltas.Count > 0) Decir(s, Tr("El servidor encendió, pero algún mapa puede fallar. En Steam: clic derecho en el juego > Propiedades > Archivos instalados > Verificar."), "Rojo");
        foreach (var (t, color) in ed.AlEncender(d, p, s.Servidor, carpeta)) Decir(s, t, color);
    }

    async Task SeCayo(Sitio s, int codigo)
    {
        try
        {
            if (codigo != -1) Decir(s, Tr($"El servidor se cerró solo (código {codigo})."), "Rojo");      // -1: lo cerró el panel por no responder, y ya lo dijo
            Historial.Anotar("agente", "caida", s.Nombre, false, codigo.ToString());
            var ahora = DateTime.Now; s.Caidas.RemoveAll(c => c < ahora.AddMinutes(-1)); s.Caidas.Add(ahora);
            var d = await Task.Run(Releer); if (d.Perfiles.FirstOrDefault(p => p.Id == s.Perfil) is not { } p || cerrando) return;
            if (!p.Relanzar) { Avisador.Avisar(d, Avisador.Caida, Tr($"{p.Nombre} se cayó y está apagado.")); return; }
            if (s.Caidas.Count > 3)
            {
                Decir(s, Tr("Se cayó varias veces seguidas, así que no lo vuelvo a abrir. Prueba con otro mapa u opciones."), "Rojo");
                Avisador.Avisar(d, Avisador.Caida, Tr($"{p.Nombre} se cayó varias veces seguidas y se queda apagado.")); return;
            }
            var ultimo = s.Servidor.Mapa; Avisador.Avisar(d, Avisador.Caida, Tr($"{p.Nombre} se cayó. Lo estoy volviendo a abrir."));
            await Hacer(s.Perfil, "agente", "relanzar", async (_, d) =>
            {
                var q = Buscar(d, s.Perfil); if (MapaDe(d, q.Ed, ultimo) is var m && (m.Raiz != "" || q.Ed.Mapas.Contains(m))) q.Mapa = m.Id;
                if (s.Servidor.Estado == Estado.Apagado) await Arrancar(s, d, q); return q.Mapa;
            });
        }
        catch (InvalidOperationException e) { Decir(s, e.Message, "Rojo"); Avisador.Avisar(Releer(), Avisador.Caida, Tr($"No pude volver a abrir {s.Nombre}. La explicación está en su terminal.")); }
    }

    /// <summary>Cada mapa vuelve a poner la gravedad en 800 al cargar, así que se reenvía la del perfil.</summary>
    static async Task ReponerGravedad(Sitio s)
    {
        await Task.Delay(2500);
        if (s.Servidor.Estado is Estado.Encendido or Estado.Iniciando && s.Usado is { } p && p.Valor("g_gravity") is var g && g != "800") s.Servidor.Enviar($"set g_gravity \"{PanelCoop.Perfil.Limpiar(g)}\"");
    }

    void Entran(Sitio s)
    {
        var personas = s.Servidor.Jugadores.Where(j => !s.Servidor.Ed.EsBot(j)).ToList(); int hay = personas.Count, habia = s.Habia; if (hay == habia) return;
        s.Habia = hay; if (habia != 0 || s.Servidor.Estado != Estado.Encendido) return;
        var quien = personas[0].Nombre; _ = Task.Run(() => Avisador.Avisar(Releer(), Avisador.Gente, Tr($"{quien} entró a {s.Nombre}.")));
    }

    /// <summary>Una orden libre. Se anota su primera palabra, no lo demás.</summary>
    public void Orden(string id, string orden, string quien)
    {
        var s = De(id); if (s.Servidor.Estado is not (Estado.Encendido or Estado.Iniciando)) throw new InvalidOperationException(Tr("El servidor está apagado."));
        if (orden.Length is 0 or > 1000 || orden.Any(char.IsControl)) throw new InvalidOperationException(Tr("Esa orden no vale."));
        s.Servidor.Enviar(orden); if (!calladas.Contains(orden.Split(' ')[0])) Historial.Anotar(quien, "orden", s.Nombre, true, orden.Split(' ')[0]);
    }
    static readonly HashSet<string> calladas = ["status", "cvarlist", "set", "serverinfo", "say"];

    /// <summary>Alguien empieza o deja de mirar el mapa en vivo. El servidor escribe posiciones mientras quede uno.</summary>
    public void Mirar(string id, object quien, bool si)
    {
        var s = De(id); bool hay; lock (s.Miran) { if (si) s.Miran.Add(quien); else s.Miran.Remove(quien); hay = s.Miran.Count > 0; }
        s.Servidor.Mirar(hay);
    }
    public void DejarDeMirar(object quien) { foreach (var s in Sitios) Mirar(s.Perfil, quien, false); }

    /// <summary>Los mapas que puede abrir un servidor, con los añadidos.</summary>
    public Mapa[] Mapas(string id)
    {
        var d = Releer(); var ed = Buscar(d, id).Ed; Mapa[] m = [.. ed.Mapas, .. Contenido.Buscar(d, ed).Mapas.Where(x => ed.Mapas.All(y => y.Id != x.Id))];
        foreach (var x in m) nombres[(ed.Id, x.Id)] = x.Nombre;
        return m;
    }
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string, string), string> nombres = [];
    /// <summary>El nombre de un mapa sin buscar en el disco: los añadidos se conocen después de pedir la lista.</summary>
    public string NombreDeMapa(Edicion ed, string id) => ed.Mapas.FirstOrDefault(m => m.Id == id)?.Nombre ?? nombres.GetValueOrDefault((ed.Id, id), id);

    /// <summary>Echa a alguien que esté dentro. Solo vale un nombre de la lista, no un texto cualquiera.</summary>
    public void Expulsar(string id, string jugador, string quien)
    {
        var s = De(id); if (s.Servidor.Estado != Estado.Encendido || s.Servidor.Jugadores.All(j => j.Nombre != jugador)) throw new InvalidOperationException(Tr("Ese jugador ya no está."));
        s.Servidor.Enviar($"kick \"{PanelCoop.Perfil.Limpiar(jugador)}\""); Historial.Anotar(quien, "expulsar", s.Nombre, true, jugador);
    }

    /// <summary>Opciones que cambian en marcha: los bots, los cuchillos...</summary>
    public async Task Aplicar(string id)
    {
        var s = De(id); var p = Buscar(await Task.Run(Releer), id); s.Usado = p; s.Servidor.AplicarEnMarcha(p); Cambio?.Invoke(s);
    }

    volatile bool cerrando;
    /// <summary>Apaga todo con cuidado. Después ya no se relanza nada.</summary>
    public async Task ApagarTodo(string quien)
    {
        cerrando = true;
        foreach (var s in Activos) Historial.Anotar(quien, "detener", s.Nombre, true);
        await Task.WhenAll(Sitios.Select(s => s.Servidor.Detener()));
        cerrando = false;
    }
    public void Dispose() { cerrando = true; foreach (var s in Sitios) s.Servidor.Dispose(); Avisador.Dispose(); }
}
