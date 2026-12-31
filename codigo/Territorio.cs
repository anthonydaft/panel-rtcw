// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Collections.Concurrent;

namespace PanelCoop;

/// <summary>Opciones, mapas y modos de Wolfenstein: Enemy Territory. Los nombres son los que lista ET: Legacy; el servidor de Steam ignora los que no conoce.</summary>
public static class Territorio
{
    public const string Web = "@web", PuertoWeb = "@webpuerto", Campana = "4";
    const string Rotacion = Multijugador.Rotacion;
    const Aplica V = Aplica.EnVivo, M = Aplica.ReiniciarMapa, S = Aplica.ReiniciarServidor;
    const Tipo I = Tipo.Interruptor, L = Tipo.Lista, T = Tipo.Texto, C = Tipo.Clave, N = Tipo.Numero;

    public static readonly Opcion[] Opciones =
    [
        new("sv_hostname", "Nombre del servidor", "Lo que ven los jugadores en la lista. Los acentos se quitan: el juego no los muestra bien.", T, "Servidor ET", V, "Partida"),
        new("sv_maxclients", "Máximo de jugadores", "De 1 a 64. Cuenta también a los bots.", N, "20", S, "Partida"),
        new("g_gametype", "Modo de juego", "Si un mapa añadido no admite el modo, el panel usa Objetivos.", L, "2", M, "Partida", [("2","Objetivos"),("3","Cronómetro"),("4","Campaña"),("5","Último en pie"),("6","Votar mapa")]),
        new(Rotacion, "Pasar al siguiente mapa al terminar", "Recorre los seis mapas, o las dos campañas. Apagado, repite. No cuenta en \"Votar mapa\".", I, "1", S, "Partida"),
        new("g_userTimeLimit", "Minutos por partida", "0 = el tiempo del mapa.", N, "0", M, "Partida"),
        new("g_doWarmup", "Calentamiento antes de empezar", "", I, "0", V, "Partida"),
        new("g_warmup", "Segundos de calentamiento", "", N, "30", V, "Partida"),
        new("g_autoFireteams", "Crear escuadras solas", "Reúne en una escuadra a quien entra solo.", I, "1", V, "Partida"),

        new("g_friendlyFire", "Fuego amigo", "", I, "1", V, "Reglas"),
        new("g_teamForceBalance", "Equilibrar equipos", "Impide entrar al equipo con más gente.", I, "0", V, "Reglas"),
        new("g_noTeamSwitching", "Prohibir cambiar de equipo", "", I, "0", V, "Reglas"),
        new("g_maxlives", "Vidas por jugador", "0 = vidas ilimitadas.", N, "0", M, "Reglas"),
        new("g_axismaxlives", "Vidas del Eje", "0 = usa el valor general.", N, "0", M, "Reglas"),
        new("g_alliedmaxlives", "Vidas de los Aliados", "0 = usa el valor general.", N, "0", M, "Reglas"),
        new("g_userAxisRespawnTime", "Segundos para reaparecer: Eje", "0 = el tiempo del mapa.", N, "0", M, "Reglas"),
        new("g_userAlliedRespawnTime", "Segundos para reaparecer: Aliados", "0 = el tiempo del mapa.", N, "0", M, "Reglas"),
        new("g_xpSave", "Guardar la experiencia de cada jugador", "Al volver a entrar conserva sus niveles. Solo con ET: Legacy.", I, "0", V, "Reglas"),
        new("g_complaintlimit", "Quejas por fuego amigo antes de expulsar", "0 = nunca expulsa.", N, "6", V, "Reglas"),
        new("g_fastres", "Revivir rápido", "", I, "0", V, "Reglas"),
        new("g_antilag", "Compensar el retraso (antilag)", "Ayuda a quien tiene ping alto.", I, "1", V, "Reglas"),
        new("g_dropHealth", "Soltar botiquines al morir", "Cuántos deja un médico. 0 = ninguno.", N, "0", V, "Reglas"),
        new("g_dropAmmo", "Soltar munición al morir", "Cuánta deja un oficial de campo. 0 = ninguna.", N, "0", V, "Reglas"),
        new("team_maxMortars", "Morteros por equipo", "-1 = sin límite.", N, "-1", V, "Reglas"),
        new("team_maxRockets", "Panzerfaust y bazucas por equipo", "-1 = sin límite.", N, "-1", V, "Reglas"),
        new("team_maxFlamers", "Lanzallamas por equipo", "-1 = sin límite.", N, "-1", V, "Reglas"),
        new("team_maxMachineguns", "Ametralladoras pesadas por equipo", "-1 = sin límite.", N, "-1", V, "Reglas"),
        new("team_maxLandmines", "Minas por equipo", "", N, "10", V, "Reglas"),
        new("g_medicChargeTime", "Recarga del médico (ms)", "Normal: 45000. Menos = más botiquines.", N, "45000", M, "Reglas"),
        new("g_fieldopsChargeTime", "Recarga del oficial de campo (ms)", "Normal: 40000. Bombardeos y munición.", N, "40000", M, "Reglas"),
        new("g_engineerChargeTime", "Recarga del ingeniero (ms)", "Normal: 30000.", N, "30000", M, "Reglas"),
        new("g_covertopsChargeTime", "Recarga del agente encubierto (ms)", "Normal: 30000.", N, "30000", M, "Reglas"),
        new("g_soldierChargeTime", "Recarga del soldado (ms)", "Normal: 20000. Armas pesadas.", N, "20000", M, "Reglas"),

        new(Multijugador.Bots, "Jugar con bots", "Rivales y compañeros controlados por el PC. Necesitan ET: Legacy.", I, "0", S, "Bots"),
        new(Multijugador.MaxBots, "Llenar hasta", "Jugadores en total. Cada persona que entra ocupa el lugar de un bot.", N, "8", V, "Bots"),
        new(Multijugador.Dificultad, "Dificultad de los bots", "", L, "4", V, "Bots", [("0","Muy fácil"),("1","Fácil"),("2","Suave"),("3","Media"),("4","Normal"),("5","Difícil"),("6","Experta")]),

        new(EnVivo.Opcion, "Permitir el mapa en vivo", "Deja que el panel lea dónde está cada jugador. Solo lo ves tú, aquí. Necesita ET: Legacy.", I, "1", S, "EnVivo"),

        new(Catalogo.Trucos, "Permitir trucos en el servidor", "Autoriza modo dios, noclip y give. Cada jugador los escribe en su juego.", I, "0", S, "Trucos"),
        new("g_speed", "Velocidad de los jugadores", "Normal: 320.", N, "320", V, "Trucos"),
        new("g_gravity", "Gravedad", "Normal: 800. Menos = saltos más altos.", N, "800", V, "Trucos"),
        new("g_knockback", "Fuerza de empuje de los golpes", "Normal: 1000.", N, "1000", V, "Trucos"),

        new("dedicated", "Quién lo ve", "En internet el servidor se anuncia en la lista pública.", L, "1", S, "Acceso", [("1","Solo red local"),("2","Lista pública")], true),
        new("g_password", "Contraseña para entrar", "Vacía = cualquiera puede entrar.", C, "", V, "Acceso"),
        new("refereePassword", "Contraseña de árbitro", "Quien la escriba con /ref puede expulsar, silenciar y cambiar el mapa. Vacía = no hay árbitros.", C, "", V, "Acceso"),
        new("rconPassword", "Contraseña de administrador remoto (rcon)", "Vacía = el panel usa una secreta y nueva en cada inicio.", C, "", V, "Acceso"),
        new("sv_privateClients", "Lugares reservados", "Espacios que solo se usan con la clave de reserva.", N, "0", V, "Acceso"),
        new("sv_privatePassword", "Clave de los lugares reservados", "", C, "", V, "Acceso"),

        new("net_port", "Puerto", "Normal: 27960 (UDP).", N, "27960", S, "Red", null, true),
        new("sv_allowDownload", "Permitir descargar archivos del servidor", "Quien entra desde Steam lo necesita la primera vez.", I, "1", V, "Red"),
        new(Web, "Descarga rápida para tus amigos", "El panel comparte por web los .pk3 que usa el servidor, y nada más de tu PC. Sin ella, el primer ingreso puede tardar más de 10 minutos.", I, "1", S, "Red"),
        new(PuertoWeb, "Puerto de la descarga rápida", "TCP. Para jugar por internet, ábrelo también en tu router. Si no se llega a él, el juego usa la descarga lenta.", N, "27960", S, "Red"),
        new("sv_fps", "Actualizaciones por segundo", "20 es lo normal en este juego.", L, "20", V, "Red", [("20","20"),("30","30"),("40","40")]),
        new("sv_maxRate", "Velocidad máxima por jugador", "0 = sin límite.", N, "0", V, "Red"),
        new("sv_minRate", "Velocidad mínima por jugador", "0 = sin mínimo.", N, "0", V, "Red"),
        new("sv_maxPing", "Ping máximo permitido", "0 = sin límite.", N, "0", V, "Red"),
        new("sv_timeout", "Segundos sin respuesta para desconectar", "", N, "240", V, "Red"),
        new("sv_pure", "Exigir archivos idénticos", "Lo normal en este juego: evita ventajas con archivos modificados.", I, "1", S, "Red"),
        new("sv_lanForceRate", "Velocidad máxima en red local", "", I, "1", V, "Red"),
        new("com_hunkMegs", "Memoria principal (MB)", "", L, "256", S, "Red", [("128","128"),("256","256"),("512","512")], true),
        new("com_zoneMegs", "Memoria secundaria (MB)", "", L, "64", S, "Red", [("32","32"),("64","64"),("128","128")], true),
    ];

    /// <summary>Opciones del juego de cada PC. Valen en ET: Legacy y, salvo lo que se indica, en el de Steam.</summary>
    public static readonly Opcion[] DeJuego =
    [
        new("name", "Tu nombre", "", T, "", V, "Jugador"),
        new("sensitivity", "Sensibilidad del ratón", "Normal: 5.", N, "", V, "Jugador"),
        new("cl_mouseAccel", "Aceleración del ratón", "0 = sin aceleración.", N, "", V, "Jugador"),
        new("cl_run", "Correr siempre", "", I, "", V, "Jugador"),
        new("cg_autoReload", "Recargar automáticamente", "", I, "", V, "Jugador"),
        new("cg_autoswitch", "Cambiar de arma al recoger", "", L, "", V, "Jugador", [("0","No"),("1","Si es nueva"),("2","Si es mejor"),("3","Nueva o mejor")]),
        new("cg_popupLimboMenu", "Abrir el menú de equipo al morir", "", I, "", V, "Jugador"),
        new("cg_fov", "Campo de visión", "Normal: 90. De 90 a 120.", N, "", V, "Pantalla"),
        new("com_maxfps", "FPS máximos", "Normal: 125.", N, "", V, "Pantalla"),
        new("cg_drawCrosshair", "Tipo de mira", "0 = sin mira.", N, "", V, "Pantalla"),
        new("cg_crosshairSize", "Tamaño de la mira", "Normal: 48.", N, "", V, "Pantalla"),
        new("cg_crosshairAlpha", "Opacidad de la mira", "De 0 a 1.", N, "", V, "Pantalla"),
        new("cg_drawGun", "Mostrar el arma", "", I, "", V, "Pantalla"),
        new("cg_bobbing", "Balanceo al caminar", "De 0 a 1. Solo en ET: Legacy.", N, "", V, "Pantalla"),
        new("cg_simpleItems", "Objetos del suelo como iconos", "Solo en ET: Legacy.", I, "", V, "Pantalla"),
        new("cg_draw2D", "Mostrar la información en pantalla", "Apágalo para capturas limpias.", I, "", V, "Pantalla"),
        new("r_fullscreen", "Pantalla completa", "", I, "", M, "Gráficos"),
        new("r_mode", "Modo de resolución", "-2 = la de tu escritorio (solo ET: Legacy). -1 = el ancho y alto de abajo. 4 = 800x600.", N, "", M, "Gráficos"),
        new("r_customwidth", "Ancho", "Se usa con el modo -1.", N, "", M, "Gráficos"),
        new("r_customheight", "Alto", "Se usa con el modo -1.", N, "", M, "Gráficos"),
        new("r_gamma", "Brillo", "Normal: 1.3. Más = más claro.", N, "", V, "Gráficos"),
        new("r_swapInterval", "Sincronización vertical", "Evita cortes en la imagen, con algo de retraso.", I, "", M, "Gráficos"),
        new("r_picmip", "Calidad de texturas", "", L, "", M, "Gráficos", [("0","Alta"),("1","Media"),("2","Baja")]),
        new("r_ext_multisample", "Suavizado de bordes", "Solo en ET: Legacy.", L, "", M, "Gráficos", [("0","No"),("2","2x"),("4","4x"),("8","8x")]),
        new("r_dynamiclight", "Luces de disparos y explosiones", "", I, "", V, "Gráficos"),
        new("cg_gibs", "Restos y sangre en explosiones", "", I, "", V, "Gráficos"),
        new("cg_atmosphericEffects", "Lluvia y nieve", "De 0 a 1.", N, "", V, "Gráficos"),
        new("s_volume", "Volumen de efectos", "De 0 a 1.", N, "", V, "Sonido"),
        new("s_musicvolume", "Volumen de la música", "De 0 a 1.", N, "", V, "Sonido"),
        new("cg_hitSounds", "Sonido al acertar", "Solo en ET: Legacy y en servidores que lo usan.", I, "", V, "Sonido"),
        new("cg_announcer", "Voz del locutor", "", I, "", V, "Sonido"),
        new("s_muteWhenUnfocused", "Silenciar al cambiar de ventana", "Solo en ET: Legacy.", I, "", V, "Sonido"),
        new("rate", "Velocidad de conexión (rate)", "Normal: 25000.", N, "", V, "Conexión"),
        new("snaps", "Actualizaciones que pides por segundo", "Normal: 20.", N, "", V, "Conexión"),
        new("cl_maxpackets", "Paquetes que envías por segundo", "Normal: 125.", N, "", V, "Conexión"),
    ];

    /// <summary>Teclas que el juego trae libres: F1 y F2 son para votar, F3 y F4 para avisar que estás listo.</summary>
    public static readonly (string Cmd, string Nombre, string Tecla)[] Trucos =
    [
        ("god", "Modo dios", "F5"), ("noclip", "Atravesar paredes", "F6"), ("notarget", "Invisible para los bots", "F8"), ("give all", "Todas las armas", "F9"), ("give ammo", "Munición", "F10"),
    ];

    // En el orden de las dos campañas: África del Norte y Europa Central.
    public static readonly Mapa[] Mapas = [.. new[] { "oasis|Siwa Oasis", "battery|Seawall Battery", "goldrush|Gold Rush", "radar|Wurzburg Radar", "railgun|Rail Gun", "fueldump|Fuel Dump" }
        .Select(x => x.Split('|')).Select(x => new Mapa(x[0], x[1], ""))];
    static readonly string[] campanas = ["cmpgn_northafrica", "cmpgn_centraleurope"];
    static bool EnAfrica(string mapa) => Array.FindIndex(Mapas, m => m.Id == mapa) < 3;

    /// <summary>Modos que admite cada mapa añadido, según su archivo .arena.</summary>
    public static readonly ConcurrentDictionary<string, string> ModosExtra = new(StringComparer.OrdinalIgnoreCase);
    public static string ModosDe(string tipo) => "26" + (tipo.Contains("wolfsw") ? "3" : "") + (tipo.Contains("wolflms") ? "5" : "");
    /// <summary>Una campaña solo existe para los mapas de serie.</summary>
    public static string Modo(string mapa, string pedido) => Mapas.Any(m => m.Id == mapa) || (ModosExtra.TryGetValue(mapa, out var admite) ? admite : "26").Contains(pedido) ? pedido : "2";

    /// <summary>El juego solo deja empezar una campaña por su primer mapa; con otro, cambia a Objetivos sin avisar.</summary>
    public static Mapa Inicio(Mapa m, string pedido) => pedido == Campana && Mapas.Contains(m) ? Mapas[EnAfrica(m.Id) ? 0 : 3] : m;

    /// <summary>Cadenas de variables que llevan de un mapa o una campaña a la siguiente, como los "cycle" del juego.</summary>
    public static string CfgRotacion(Perfil p)
    {
        var orden = Edicion.Et.OrdenMapa(p.Trucos); var modo = p.Valor("g_gametype"); bool sigue = p.Valor(Rotacion) != "0";
        // ET: Legacy carga una configuración pública que pisaría las opciones elegidas en el panel.
        return "set g_customConfig \"\"\r\n" + string.Concat(Mapas.Select((m, i) => $"set panel_r{i} \"set g_gametype {modo}; {orden} {m.Id}; set nextmap vstr panel_r{(i + 1) % Mapas.Length}\"\r\n"))
            + string.Concat(campanas.Select((c, i) => $"set panel_c{i} \"campaign {c}; set nextcampaign vstr panel_c{(sigue ? 1 - i : i)}\"\r\n"));
    }
    public static string Siguiente(Perfil p, string mapa)
    {
        bool sigue = p.Valor(Rotacion) != "0"; int i = Array.FindIndex(Mapas, m => m.Id == mapa);
        return Modo(mapa, p.Valor("g_gametype")) == Campana ? $"set nextcampaign \"vstr panel_c{(EnAfrica(mapa) == sigue ? 1 : 0)}\""
            : sigue ? $"set nextmap \"vstr panel_r{(i + 1) % Mapas.Length}\"" : "set nextmap \"map_restart 0\"";
    }
    /// <summary>Con el mínimo en cero, los bots dejan su lugar a las personas.</summary>
    public static string? Orden(string cvar, string valor) => cvar == Multijugador.MaxBots ? $"bot minbots 0; bot maxbots {valor}" : Multijugador.Orden(cvar, valor);
}
