// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;

namespace PanelCoop;

/// <summary>Todo lo que cambia entre los juegos que maneja el panel.</summary>
public sealed class Edicion
{
    public required string Id, Nombre, ExeServidor, ExeCliente, Principal, Docs, DocsPrincipal, CfgUsuario, CfgServidor, Cupo;
    public required Opcion[] Opciones;
    public required Mapa[] Mapas;
    public required Entrada[] Entradas;
    public required string[] Paginas, Mods;
    /// <summary>Texto del botón de arriba, mapa de los perfiles nuevos y carpeta de datos del servidor.</summary>
    public string Etiqueta = "Coop", MapaInicial = "escape1", CarpetaServidor = "", Registro = "rtcwconsole.log";
    /// <summary>El multijugador y Enemy Territory reciben las órdenes por rcon local; el coop, por su consola.</summary>
    public bool PorRcon;
    public bool EsMp => Id == "mp";
    public bool EsEt => Id == "et";
    /// <summary>Jugadores que admite el motor; si se pide más, lo recorta en silencio.</summary>
    public int CupoMaximo = 8;
    public string Ajustar(string cvar, string valor) => cvar == "rconPassword" ? Perfil.ValidaRcon(valor) : cvar == Cupo && double.TryParse(valor, System.Globalization.CultureInfo.InvariantCulture, out var n) ? Math.Clamp((int)n, 1, CupoMaximo).ToString() : valor;
    Opcion[]? deJuego;
    public Opcion[] DeJuego => deJuego ??= [.. (EsEt ? Territorio.DeJuego : Catalogo.DeJuego).Where(o => Entradas.Any(e => !e.Servidor && !e.Comando && e.Nombre == o.Cvar))];

    /// <summary>Donde está el servidor. En Enemy Territory, ET: Legacy si lo hay y no se prefirió el de Steam.</summary>
    public (string Cmd, string Nombre, string Tecla)[] Trucos => EsEt ? Territorio.Trucos : EsMp ? Catalogo.Teclas : Catalogo.TeclasCoop;
    /// <summary>
    /// Con qué se juega Enemy Territory. Por defecto el de Steam, que ya tiene tu nombre y tus teclas. Ese no conoce la tecla F13:
    /// para recibir órdenes usa Pausa. Guarda sus datos junto al programa; ET: Legacy, en Documentos.
    /// </summary>
    public Cliente? Cliente(Datos d)
    {
        if (!EsEt) return null;
        bool steam = d.CarpetaEt != "" && File.Exists(Path.Combine(d.CarpetaEt, "et.exe")), legacy = d.CarpetaEtl != "" && File.Exists(Path.Combine(d.CarpetaEtl, ExeCliente));
        return steam && (d.EtJuego != "legacy" || !legacy) ? new(d.CarpetaEt, "et.exe", d.CarpetaEt, "PAUSE", 0x13, 0x45) : legacy ? new(d.CarpetaEtl, ExeCliente, "", "F13", 0x7C, 0x64) : null;
    }
    public string Carpeta(Datos d) => EsEt ? (d.EtDeSteam && Valida(d.CarpetaEt) || !EtLegacy.Es(d.CarpetaEtl) ? d.CarpetaEt : d.CarpetaEtl) : EsMp ? d.CarpetaMp : d.CarpetaCoop;
    /// <summary>De dónde salen los mapas: el juego original.</summary>
    public string Base(Datos d) => EsEt ? d.CarpetaEt : d.CarpetaRtcw;
    public bool ValeBase(string c) => EsEt ? EtLegacy.EsJuego(c) : Datos.EsRtcw(c);
    public string FaltaBase => EsEt ? "No encuentro Enemy Territory (etmain\\pak0.pk3). Es gratis en Steam. Elige su carpeta en Ajustes." : "No encuentro el RTCW original (Main\\pak0.pk3). Elige su carpeta en Ajustes.";
    public string Exe(string carpeta) => EsEt && !EtLegacy.Es(carpeta) ? EtLegacy.ExeSteam : ExeServidor;
    public bool Valida(string carpeta) => carpeta != "" && File.Exists(Path.Combine(carpeta, Exe(carpeta)));
    public string Mod(Perfil p, Mapa m, string carpeta) => EsEt ? (EtLegacy.Es(carpeta) ? "legacy" : "") : EsMp && m.Mod == "" ? (p.Bots ? "omnibot" : "") : m.Mod;
    public string Modo(string mapa, string pedido) => EsEt ? Territorio.Modo(mapa, pedido) : Multijugador.Modo(mapa, pedido);
    public string Siguiente(Perfil p, string mapa) => EsEt ? Territorio.Siguiente(p, mapa) : Multijugador.Siguiente(p, mapa);
    public string CfgRotacion(Perfil p) => EsEt ? Territorio.CfgRotacion(p) : Multijugador.CfgRotacion(p);
    /// <summary>Orden de consola de las opciones que no son variables del motor.</summary>
    public string? Orden(string cvar, string valor) => EsEt ? Territorio.Orden(cvar, valor) : Multijugador.Orden(cvar, valor);
    public string OrdenMapa(bool trucos) => PorRcon ? (trucos ? "devmap" : "map") : trucos ? "coopdevmap" : "coopmap";

    static readonly string[] comunes = ["Servidores", "EnVivo", "Partida", "Mapas", "Contenido", "Reglas", "Trucos", "Acceso", "Red", "Jugadores", "MiJuego", "Avanzado", "Ajustes"];
    public static readonly Edicion Coop = new()
    {
        Id = "coop", Nombre = "RealRTCW Coop", ExeServidor = "RTCWCoopDED.x64.exe", ExeCliente = "RTCWCoop.x64.exe", Principal = "coopmain", Docs = "RealRTCWCoop", DocsPrincipal = "coopmain",
        CfgUsuario = "realwolfconfig.coop.cfg", CfgServidor = "panel_coop.cfg", Cupo = "sv_maxcoopclients", Opciones = Catalogo.Todas, Mapas = Catalogo.Mapas, Entradas = Entrada.Leer("comandos.txt"), Paginas = comunes, Mods = ["EE"],
    };
    public static readonly Edicion Mp = new()
    {
        Id = "mp", Nombre = "RTCW Multijugador", ExeServidor = "ioWolfMP.x86.exe", ExeCliente = "ioWolfMP.x86.exe", Principal = "Main", Docs = "RTCW", DocsPrincipal = "main", PorRcon = true, CupoMaximo = 64,
        Etiqueta = "Multijugador", MapaInicial = "mp_beach", CarpetaServidor = "servidor_mp",
        CfgUsuario = "wolfconfig_mp.cfg", CfgServidor = "panel_mp.cfg", Cupo = "sv_maxclients", Opciones = Multijugador.Opciones, Mapas = Multijugador.Mapas, Entradas = Entrada.Leer("comandos_mp.txt"),
        Paginas = [.. comunes[..6], "Bots", .. comunes[6..]], Mods = ["omnibot"],
    };
    public static readonly Edicion Et = new()
    {
        Id = "et", Nombre = "Enemy Territory", ExeServidor = EtLegacy.Exe, ExeCliente = "etl.exe", Principal = "etmain", Docs = "ETLegacy", DocsPrincipal = "etmain", PorRcon = true, CupoMaximo = 64,
        Etiqueta = "Enemy Territory", MapaInicial = "oasis", CarpetaServidor = "servidor_et", Registro = "etconsole.log",
        CfgUsuario = "etconfig.cfg", CfgServidor = "panel_et.cfg", Cupo = "sv_maxclients", Opciones = Territorio.Opciones, Mapas = Territorio.Mapas, Entradas = Entrada.Leer("comandos_et.txt"),
        Paginas = [.. comunes[..6], "Bots", .. comunes[6..]], Mods = [],
    };
    public static readonly Edicion[] Todas = [Coop, Mp, Et];
    public static Edicion De(string id) => Todas.FirstOrDefault(e => e.Id == id) ?? Coop;
}

/// <param name="Casa">Donde guarda su configuración; vacía = Documentos.</param>
/// <param name="Tecla">La que recibe las órdenes del panel, con sus códigos de Windows.</param>
public record Cliente(string Carpeta, string Exe, string Casa, string Tecla, int Vk, int Sc);

/// <summary>Opciones y mapas del multijugador del RTCW original.</summary>
public static class Multijugador
{
    public const string Bots = "@bots", MaxBots = "@maxbots", Dificultad = "@botdif", Rotacion = "@rotacion";
    const Aplica V = Aplica.EnVivo, M = Aplica.ReiniciarMapa, S = Aplica.ReiniciarServidor;
    const Tipo I = Tipo.Interruptor, L = Tipo.Lista, T = Tipo.Texto, C = Tipo.Clave, N = Tipo.Numero;

    public static readonly Opcion[] Opciones =
    [
        new("sv_hostname", "Nombre del servidor", "Lo que ven los jugadores en la lista. Los acentos se quitan: el juego no los muestra bien.", T, "Servidor RTCW", V, "Partida"),
        new("sv_maxclients", "Máximo de jugadores", "De 1 a 64. Cuenta también a los bots.", N, "20", S, "Partida"),
        new("g_gametype", "Modo de juego", "Si el mapa no admite el modo, el panel usa el que corresponde.", L, "5", M, "Partida", [("5","Objetivos"),("6","Cronómetro"),("7","Puntos de control")]),
        new(Rotacion, "Pasar al siguiente mapa al terminar", "Recorre los 15 mapas en orden. Apagado, repite el mismo.", I, "1", S, "Partida"),
        new("g_doWarmup", "Calentamiento antes de empezar", "", I, "1", V, "Partida"),
        new("g_warmup", "Segundos de calentamiento", "", N, "20", V, "Partida"),

        new("g_friendlyFire", "Fuego amigo", "", I, "1", V, "Reglas"),
        new("g_teamForceBalance", "Equilibrar equipos", "Impide entrar al equipo con más gente.", I, "0", V, "Reglas"),
        new("g_noTeamSwitching", "Prohibir cambiar de equipo", "", I, "0", V, "Reglas"),
        new("g_maxlives", "Vidas por jugador", "0 = vidas ilimitadas.", N, "0", M, "Reglas"),
        new("g_axismaxlives", "Vidas del Eje", "0 = usa el valor general.", N, "0", M, "Reglas"),
        new("g_alliedmaxlives", "Vidas de los Aliados", "0 = usa el valor general.", N, "0", M, "Reglas"),
        new("g_userAxisRespawnTime", "Segundos para reaparecer: Eje", "0 = el tiempo del mapa.", N, "0", M, "Reglas"),
        new("g_userAlliedRespawnTime", "Segundos para reaparecer: Aliados", "0 = el tiempo del mapa.", N, "0", M, "Reglas"),
        new("g_userTimeLimit", "Minutos por partida", "0 = el tiempo del mapa.", N, "0", M, "Reglas"),
        new("g_complaintlimit", "Quejas por fuego amigo antes de expulsar", "0 = nunca expulsa.", N, "3", V, "Reglas"),
        new("g_fastres", "Revivir rápido", "", I, "0", V, "Reglas"),
        new("g_antilag", "Compensar el retraso (antilag)", "Ayuda a quien tiene ping alto.", I, "1", V, "Reglas"),
        new("g_medicChargeTime", "Recarga del médico (ms)", "Normal: 45000. Menos = más botiquines.", N, "45000", M, "Reglas"),
        new("g_LTChargeTime", "Recarga del teniente (ms)", "Normal: 40000. Bombardeos y munición.", N, "40000", M, "Reglas"),
        new("g_engineerChargeTime", "Recarga del ingeniero (ms)", "Normal: 30000.", N, "30000", M, "Reglas"),
        new("g_soldierChargeTime", "Recarga del soldado (ms)", "Normal: 20000. Armas pesadas.", N, "20000", M, "Reglas"),

        new(Bots, "Jugar con bots", "Rivales y compañeros controlados por el PC. Tienen rutas para los 15 mapas.", I, "0", S, "Bots"),
        new(MaxBots, "Cantidad de bots", "Deja lugar para las personas: cuentan dentro del máximo de jugadores.", N, "8", V, "Bots"),
        new(Dificultad, "Dificultad de los bots", "", L, "3", V, "Bots", [("0","Muy fácil"),("1","Fácil"),("2","Suave"),("3","Normal"),("4","Difícil"),("5","Experta")]),
        new("g_deathmatch", "Todos contra todos", "", I, "0", S, "Bots"),
        new("g_instaGib", "Un disparo mata", "", I, "0", V, "Bots"),
        new("g_throwableKnives", "Cuchillos para lanzar", "0 = no se pueden lanzar.", N, "0", V, "Bots"),
        new("g_unlockWeapons", "Todas las armas para todos", "", I, "0", V, "Bots"),
        new("g_shove", "Empujar compañeros", "", I, "0", V, "Bots"),

        new(EnVivo.Opcion, "Permitir el mapa en vivo", "Deja que el panel lea dónde está cada jugador. Solo lo ves tú, aquí; tus amigos no instalan nada.", I, "1", S, "EnVivo"),

        new(Catalogo.Trucos, "Permitir trucos en el servidor", "Autoriza modo dios, noclip y give. Cada jugador los usa desde su juego.", I, "0", S, "Trucos"),
        new("g_speed", "Velocidad de los jugadores", "Normal: 320.", N, "320", V, "Trucos"),
        new("g_gravity", "Gravedad", "Normal: 800. Menos = saltos más altos.", N, "800", V, "Trucos"),
        new("g_knockback", "Fuerza de empuje de los golpes", "Normal: 1000.", N, "1000", V, "Trucos"),

        new("dedicated", "Quién lo ve", "En internet el servidor se anuncia en la lista pública.", L, "1", S, "Acceso", [("1","Solo red local"),("2","Lista pública")], true),
        new("g_password", "Contraseña para entrar", "Vacía = cualquiera puede entrar.", C, "", V, "Acceso"),
        new("rconPassword", "Contraseña de administrador remoto (rcon)", "Vacía = el panel usa una secreta y nueva en cada inicio.", C, "", V, "Acceso"),
        new("sv_privateClients", "Lugares reservados", "Espacios que solo se usan con la clave de reserva.", N, "0", V, "Acceso"),
        new("sv_privatePassword", "Clave de los lugares reservados", "", C, "", V, "Acceso"),

        new("net_port", "Puerto", "Normal: 27960 (UDP).", N, "27960", S, "Red", null, true),
        new("sv_fps", "Actualizaciones por segundo", "20 es lo normal en este juego.", L, "20", V, "Red", [("20","20"),("30","30"),("40","40")]),
        new("sv_maxRate", "Velocidad máxima por jugador", "0 = sin límite.", N, "0", V, "Red"),
        new("sv_minRate", "Velocidad mínima por jugador", "0 = sin mínimo.", N, "0", V, "Red"),
        new("sv_maxPing", "Ping máximo permitido", "0 = sin límite.", N, "0", V, "Red"),
        new("sv_timeout", "Segundos sin respuesta para desconectar", "", N, "240", V, "Red"),
        new("sv_allowDownload", "Permitir descargar archivos del servidor", "", I, "1", V, "Red"),
        new("sv_pure", "Exigir archivos idénticos", "Déjalo apagado: así entran el juego moderno y el clásico.", I, "0", S, "Red"),
        new("sv_floodProtect", "Protección contra saturación", "", I, "1", V, "Red"),
        new("sv_lanForceRate", "Velocidad máxima en red local", "", I, "1", V, "Red"),
        new("com_hunkMegs", "Memoria principal (MB)", "", L, "256", S, "Red", [("128","128"),("256","256"),("512","512")], true),
        new("com_zoneMegs", "Memoria secundaria (MB)", "", L, "64", S, "Red", [("32","32"),("64","64"),("128","128")], true),
    ];

    public static readonly Mapa[] Mapas = [.. new[] { "mp_assault|Assault","mp_base|Base","mp_beach|Beach Invasion","mp_castle|Castle","mp_depot|Depot","mp_destruction|Destruction","mp_sub|Submarine","mp_village|Village",
        "mp_trenchtoast|Trench Toast","mp_ice|Ice","mp_keep|Keep","mp_chateau|Chateau","mp_tram|Tram","mp_dam|Dam","mp_rocket|Rocket" }.Select(x => x.Split('|')).Select(x => new Mapa(x[0], x[1], ""))];

    // Según los scripts que trae cada mapa: con "_cp" admite puntos de control; estos dos no traen el de objetivos.
    static readonly HashSet<string> conPuntos = ["mp_assault", "mp_base", "mp_dam", "mp_depot", "mp_destruction", "mp_ice", "mp_sub", "mp_trenchtoast", "mp_village"];
    static readonly HashSet<string> soloPuntos = ["mp_destruction", "mp_trenchtoast"];
    /// <summary>Modos que admite cada mapa añadido, según su archivo .arena o sus guiones.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> ModosExtra = new(StringComparer.OrdinalIgnoreCase);
    public static string Modo(string mapa, string pedido) => ModosExtra.TryGetValue(mapa, out var admite) && admite != "" && pedido is "5" or "6" or "7" ? (admite!.Contains(pedido) ? pedido : admite[..1]) : ModoDeSerie(mapa, pedido);
    static string ModoDeSerie(string mapa, string pedido) => soloPuntos.Contains(mapa) ? "7" : pedido == "7" && !conPuntos.Contains(mapa) && Mapas.Any(m => m.Id == mapa) ? "5" : pedido;

    /// <summary>Cadena de variables que lleva de un mapa al siguiente, como el rotate.cfg original.</summary>
    public static string CfgRotacion(Perfil p)
    {
        if (p.Valor(Rotacion) == "0") return "set nextmap \"map_restart 0\"\r\n";
        var orden = Edicion.Mp.OrdenMapa(p.Trucos);
        return string.Concat(Mapas.Select((m, i) => $"set panel_r{i} \"set g_gametype {Modo(m.Id, p.Valor("g_gametype"))}; {orden} {m.Id}; set nextmap vstr panel_r{(i + 1) % Mapas.Length}\"\r\n")) + Siguiente(p, p.Mapa) + "\r\n";
    }
    public static string Siguiente(Perfil p, string mapa) => p.Valor(Rotacion) == "0" ? "set nextmap \"map_restart 0\"" : $"set nextmap \"vstr panel_r{(Array.FindIndex(Mapas, m => m.Id == mapa) + 1) % Mapas.Length}\"";
    /// <summary>Orden de consola de las opciones que no son variables del motor.</summary>
    public static string? Orden(string cvar, string valor) => cvar switch { MaxBots => "bot maxbots " + valor, Dificultad => "bot difficulty " + valor, _ => null };
}
