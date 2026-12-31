// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

public enum Tipo { Interruptor, Lista, Texto, Clave, Numero }
/// <summary>Cuándo surte efecto un cambio con el servidor encendido.</summary>
public enum Aplica { EnVivo, ReiniciarMapa, ReiniciarServidor }

public record Opcion(string Cvar, string Nombre, string Ayuda, Tipo Tipo, string Defecto, Aplica Aplica, string Seccion,
    (string Valor, string Texto)[]? Lista = null, bool Arranque = false);

/// <param name="Raiz">Carpeta externa de donde sale (Workshop, descargas); vacía si el juego ya lo ve.</param>
/// <param name="Foto">Archivo .pk3 y entrada de su foto, separados por |.</param>
public record Mapa(string Id, string Nombre, string Mod, string Raiz = "", string Foto = "", string Paquete = "");

public static class Catalogo
{
    public const string Trucos = "@trucos";
    const Aplica V = Aplica.EnVivo, M = Aplica.ReiniciarMapa, S = Aplica.ReiniciarServidor;
    const Tipo I = Tipo.Interruptor, L = Tipo.Lista, T = Tipo.Texto, C = Tipo.Clave, N = Tipo.Numero;

    public static readonly Opcion[] Todas =
    [
        // Partida
        new("sv_hostname", "Nombre del servidor", "Lo que ven los jugadores en la lista. Los acentos se quitan: el juego no los muestra bien.", T, "Servidor Coop", V, "Partida"),
        new("sv_maxcoopclients", "Máximo de jugadores", "De 1 a 8: el coop no admite más.", N, "8", S, "Partida"),
        new("g_gametype", "Modo de juego", "", L, "2", S, "Partida", [("2","Cooperativo"),("0","Batalla"),("1","Contrarreloj")]),
        new("g_gameskill", "Dificultad", "", L, "1", M, "Partida", [("0","Muy fácil"),("1","Fácil"),("2","Normal"),("3","Difícil")]),
        new("g_reinforce", "Cantidad de enemigos", "Añade refuerzos a los enemigos originales del mapa.", L, "0", M, "Partida", [("0","Original"),("1","Más"),("2","Máxima")]),
        new("g_airespawn", "Reaparición de enemigos", "0 = no reaparecen al morir.", N, "0", M, "Partida"),

        // Reglas
        new("g_friendlyFire", "Fuego amigo", "Daño entre compañeros.", L, "0", V, "Reglas", [("0","No"),("1","Sí"),("2","Sí, con castigo")]),
        new("g_maxlives", "Vidas por jugador", "0 = vidas ilimitadas.", N, "0", M, "Reglas"),
        new("g_sharedlives", "Vidas compartidas", "El equipo gasta las mismas vidas. Solo cuenta si hay límite de vidas.", I, "0", M, "Reglas"),
        new("g_spawnpoints", "Dónde reaparecen los jugadores", "", L, "0", M, "Reglas", [("0","Autoguardado"),("1","Punto manual"),("2","Banderas")]),
        new("g_maxspawnpoints", "Puntos manuales por mapa", "0 = sin límite. Solo con puntos manuales.", N, "0", M, "Reglas"),
        new("g_spawnInvul", "Segundos invulnerable al reaparecer", "", N, "5", V, "Reglas"),
        new("g_throwKnives", "Lanzar cuchillos", "Cuántos lleva cada jugador al aparecer. Se pueden recoger del suelo.", L, "0", V, "Reglas", [("0","No"),("1","1"),("5","5"),("10","10"),("-1","Sin límite")]),
        new(Daga.Opcion, "Lanzarlos como en RealRTCW", "Con el disparo alterno: sale recto, girando como una daga, y mata de uno a la tropa normal. Apagado: el del coop, más lento y débil.", I, "1", V, "Reglas"),
        new(Daga.Torretas, "Torretas MG42 siempre listas", "No se rompen con explosiones y se pueden usar también con un arma de mira. Apagado: como en el juego.", I, "1", V, "Reglas"),
        new("g_shove", "Empujar compañeros", "", I, "0", V, "Reglas"),
        new("g_doWarmup", "Calentamiento antes de empezar", "", I, "0", V, "Reglas"),
        new("g_allowVote", "Permitir votaciones", "", I, "1", V, "Reglas"),

        // Mapa en vivo
        new(EnVivo.Opcion, "Permitir el mapa en vivo", "Deja que el panel lea dónde está cada jugador. Solo lo ves tú, aquí; tus amigos no instalan nada.", I, "1", S, "EnVivo"),

        // Trucos
        new(Trucos, "Permitir trucos en el servidor", "Autoriza modo dios, noclip y give. Cada jugador los usa desde su juego.", I, "1", S, "Trucos"),
        new("g_speed", "Velocidad de los jugadores", "Normal: 320.", N, "320", V, "Trucos"),
        new("g_gravity", "Gravedad", "Normal: 800. Menos = saltos más altos.", N, "800", V, "Trucos"),
        new("g_knockback", "Fuerza de empuje de los golpes", "Normal: 1000.", N, "1000", V, "Trucos"),

        // Acceso
        new("dedicated", "Quién lo ve", "En internet el servidor se anuncia en la lista pública.", L, "1", S, "Acceso", [("1","Solo red local"),("2","Lista pública")], true),
        new("g_password", "Contraseña para entrar", "Vacía = cualquiera puede entrar.", C, "", V, "Acceso"),
        new("rconPassword", "Contraseña de administrador remoto (rcon)", "Vacía = nadie administra a distancia. Este panel no la necesita.", C, "", V, "Acceso"),
        new("sv_privateClients", "Lugares reservados", "Espacios que solo se usan con la clave de reserva.", N, "0", V, "Acceso"),
        new("sv_privatePassword", "Clave de los lugares reservados", "", C, "", V, "Acceso"),
        new("g_bannedMSG", "Mensaje a los expulsados", "", T, "Estas expulsado de este servidor", V, "Acceso"),
        new("a3_pass", "Clave de administrador en el juego", "\"none\" = desactivada. En el juego: /login clave", C, "none", V, "Acceso"),
        new("a3_allowAll", "Ese administrador puede usar todo", "", I, "0", V, "Acceso"),

        // Red
        new("net_port", "Puerto", "Normal: 27960 (UDP).", N, "27960", S, "Red", null, true),
        new("sv_fps", "Actualizaciones por segundo", "Más = más fluido, pero usa más red y procesador.", L, "40", V, "Red", [("20","20"),("30","30"),("40","40")]),
        new("sv_maxRate", "Velocidad máxima por jugador", "0 = sin límite.", N, "90000", V, "Red"),
        new("sv_minRate", "Velocidad mínima por jugador", "Ponla en 0 si alguien tiene internet lento.", N, "25000", V, "Red"),
        new("sv_maxPing", "Ping máximo permitido", "0 = sin límite.", N, "0", V, "Red"),
        new("sv_timeout", "Segundos sin respuesta para desconectar", "", N, "120", V, "Red"),
        new("sv_allowDownload", "Permitir descargar archivos del servidor", "", I, "1", V, "Red"),
        new("sv_pure", "Exigir archivos idénticos", "Déjalo apagado: tus archivos en español no son los originales.", I, "0", S, "Red"),
        new("sv_floodProtect", "Protección contra saturación", "", I, "0", V, "Red"),
        new("sv_lanForceRate", "Velocidad máxima en red local", "", I, "1", V, "Red"),
        new("com_hunkMegs", "Memoria principal (MB)", "", L, "512", S, "Red", [("256","256"),("512","512"),("1024","1024")], true),
        new("com_zoneMegs", "Memoria secundaria (MB)", "", L, "64", S, "Red", [("64","64"),("128","128"),("256","256")], true),
    ];

    /// <summary>Opciones del juego de este PC. ReiniciarMapa significa aquí "reiniciar gráficos o sonido".</summary>
    public static readonly Opcion[] DeJuego =
    [
        new("name", "Tu nombre", "", T, "", V, "Jugador"),
        new("sensitivity", "Sensibilidad del ratón", "", N, "", V, "Jugador"),
        new("cl_mouseAccel", "Aceleración del ratón", "", I, "", V, "Jugador"),
        new("cl_run", "Correr siempre", "", I, "", V, "Jugador"),
        new("cg_autoReload", "Recargar automáticamente", "", I, "", V, "Jugador"),
        new("cg_autoswitch", "Cambio automático de arma", "0 = nunca.", N, "", V, "Jugador"),
        new("cg_fov", "Campo de visión", "Normal: 90.", N, "", V, "Pantalla"),
        new("com_maxfps", "FPS máximos", "0 = sin límite.", N, "", V, "Pantalla"),
        new("cg_drawFPS", "Mostrar FPS", "", I, "", V, "Pantalla"),
        new("cg_lagometer", "Mostrar gráfico de conexión", "", I, "", V, "Pantalla"),
        new("cg_drawCrosshair", "Tipo de mira", "0 = sin mira.", N, "", V, "Pantalla"),
        new("cg_crosshairSize", "Tamaño de la mira", "", N, "", V, "Pantalla"),
        new("cg_crosshairAlpha", "Opacidad de la mira", "De 0 a 1.", N, "", V, "Pantalla"),
        new("cg_crosshairHealth", "Color de la mira según tu salud", "", I, "", V, "Pantalla"),
        new("cg_drawGun", "Mostrar el arma", "", I, "", V, "Pantalla"),
        new("cg_drawCompass", "Mostrar brújula", "", I, "", V, "Pantalla"),
        new("cg_drawTimer", "Mostrar tiempo", "", I, "", V, "Pantalla"),
        new("cg_hudAlpha", "Opacidad del HUD", "De 0 a 1.", N, "", V, "Pantalla"),
        new("cg_draw2D", "Mostrar todo el HUD", "Apágalo para capturas limpias.", I, "", V, "Pantalla"),
        new("cl_renderer", "Motor gráfico", "El moderno añade luces y sombras, pero oscurece y exige más.", L, "", M, "Gráficos", [("opengl1","Clásico"),("rend2","Moderno")]),
        new("r_fullscreen", "Pantalla completa", "", I, "", M, "Gráficos"),
        new("r_mode", "Modo de resolución", "22 = 1440x900 y 3 = 640x480.", N, "", M, "Gráficos"),
        new("r_gamma", "Brillo", "Normal: 1.", N, "", V, "Gráficos"),
        new("r_swapInterval", "Sincronización vertical", "", I, "", M, "Gráficos"),
        new("r_picmip", "Reducir calidad de texturas", "0 = máxima calidad.", N, "", M, "Gráficos"),
        new("r_ext_multisample", "Suavizado de bordes", "", L, "", M, "Gráficos", [("0","No"),("2","2x"),("4","4x"),("8","8x")]),
        new("r_dynamiclight", "Luces dinámicas", "", I, "", V, "Gráficos"),
        new("r_bloom", "Resplandor (bloom)", "", I, "", M, "Gráficos"),
        new("cg_gibs", "Restos y sangre", "", I, "", V, "Gráficos"),
        new("s_volume", "Volumen de efectos", "De 0 a 1.", N, "", V, "Sonido"),
        new("s_musicvolume", "Volumen de la música", "De 0 a 1.", N, "", V, "Sonido"),
        new("s_muteWhenUnfocused", "Silenciar al cambiar de ventana", "", I, "", V, "Sonido"),
        new("cl_voip", "Chat de voz", "", I, "", V, "Sonido"),
        new("rate", "Velocidad de conexión (rate)", "", N, "", V, "Conexión"),
        new("snaps", "Actualizaciones que pides por segundo", "", N, "", V, "Conexión"),
        new("cl_maxpackets", "Paquetes que envías por segundo", "", N, "", V, "Conexión"),
    ];

    public static readonly Mapa[] Mapas =
    [
        ..new[] { "escape1|Escape!","escape2|Castle Keep","tram|Tram Ride","village1|Village","crypt1|Catacombs","crypt2|Crypt",
            "church|The Defiled Church","boss1|Tomb","forest|Forest Compound","rocket|Rocket Base","baseout|Radar Installation",
            "assault|Air Base Assault","sfm|Kugelstadt","factory|The Bombed Factory","trainyard|The Trainyards",
            "swf|Secret Weapons Facility","norway|Ice Station Norway","xlabs|X-Labs","boss2|Super Soldier","dam|Bramburg Dam",
            "village2|Paderborn Village","chateau|Chateau Schufstaffel","dark|Unhallowed Ground","dig|The Dig",
            "castle|Return to Castle Wolfenstein","end|Heinrich" }.Select(x => x.Split('|')).Select(x => new Mapa(x[0], x[1], "")),
        ..new[] { "ee1|Ras el-Hadid","ee2|Inner City","ee3|Headquarters","ee4|Ruins","ee5|Burial Chamber","ee6|Tombs","ee7|Lower Tombs" }
            .Select(x => x.Split('|')).Select(x => new Mapa(x[0], x[1], "EE")),
    ];

    /// <summary>
    /// El juego no trae una orden para tener cuchillos: "give knife" da uno y "give ammo" suma munición al arma en la mano.
    /// Las esperas son lo que tarda el servidor en darlo y el jugador en sacarlo.
    /// </summary>
    public const string DarCuchillos = "vstr cuchillos", OrdenCuchillos = "give knife; wait 80; weaponbank 1; wait 120; give ammo 50";
    public const string Lanzar = "+dropweapon";

    /// <summary>Trucos que cada jugador activa con una tecla.</summary>
    public static readonly (string Cmd, string Nombre, string Tecla)[] Teclas =
    [
        ("god", "Modo dios", "F1"), ("noclip", "Atravesar paredes", "F2"), ("notarget", "Invisible para enemigos", "F3"),
        ("give all", "Todas las armas y munición", "F6"), ("give health", "Curarse", "F7"), ("give ammo", "Solo munición", "F8"),
        (DarCuchillos, "Darme cuchillos", "K"),
    ];

    /// <summary>En el coop hay uno más, que añade la lógica del panel: armas y munición sin miras, explosivos ni objetos de misión.</summary>
    public const string ArmasNormales = "give normal";
    public static readonly (string Cmd, string Nombre, string Tecla)[] TeclasCoop = [.. Teclas[..3], (ArmasNormales, "Armas normales", "F10"), .. Teclas[3..]];

    public static readonly (string Id, string Texto, string[] Args)[] RedCliente =
    [
        ("", "No tocar", []),
        ("rapida", "Internet rápido", ["rate", "90000", "snaps", "40", "cl_maxpackets", "125"]),
        ("lenta", "Internet lento", ["rate", "12000", "snaps", "20", "cl_maxpackets", "30"]),
    ];
}
