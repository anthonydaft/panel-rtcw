// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Los juegos que trae el panel. Para añadir uno: una clase nueva y una línea aquí.</summary>
public static class Juegos
{
    public static readonly Edicion Coop = new JuegoCoop(), Mp = new JuegoMulti(), Et = new JuegoTerritorio();
    /// <summary>Se llama una vez, al arrancar el programa.</summary>
    public static void Registrar() { Idioma.Leer(typeof(Juegos).Assembly); Edicion.Registrar(Coop, Mp, Et); }
}

/// <summary>Los datos de estos juegos con nombre propio. En perfiles.json se llaman igual que siempre.</summary>
public static class DatosDeLosJuegos
{
    extension(Datos d)
    {
        public string CarpetaCoop { get => d.Dato("CarpetaCoop"); set => d.Poner("CarpetaCoop", value); }
        public string CarpetaMp { get => d.Dato("CarpetaMp"); set => d.Poner("CarpetaMp", value); }
        public string CarpetaRtcw { get => d.Dato("CarpetaRtcw"); set => d.Poner("CarpetaRtcw", value); }
        /// <summary>Enemy Territory de Steam y, si está, ET: Legacy.</summary>
        public string CarpetaEt { get => d.Dato("CarpetaEt"); set => d.Poner("CarpetaEt", value); }
        public string CarpetaEtl { get => d.Dato("CarpetaEtl"); set => d.Poner("CarpetaEtl", value); }
        /// <summary>Usar el servidor original aunque esté ET: Legacy.</summary>
        public bool EtDeSteam { get => d.Si("EtDeSteam"); set => d.Poner("EtDeSteam", value); }
        /// <summary>Con qué Enemy Territory se entra a jugar: "legacy" o el de Steam.</summary>
        public string EtJuego { get => d.Dato("EtJuego"); set => d.Poner("EtJuego", value); }
        /// <summary>Entrar al multijugador con el WolfMP.exe de 2001 en lugar del moderno.</summary>
        public bool ClienteClasico { get => d.Si("ClienteClasico"); set => d.Poner("ClienteClasico", value); }
        /// <summary>Tecla para lanzar el cuchillo; el juego no la trae asignada.</summary>
        public string TeclaCuchillo { get => d.Dato("TeclaCuchillo", "V"); set => d.Poner("TeclaCuchillo", value); }

        /// <param name="derecho">Lo que hace ahora el botón derecho en el juego de esta persona.</param>
        public IEnumerable<(string Tecla, string Orden)> TeclasCuchillo(Perfil p, string? derecho)
        {
            if (!p.LanzaCuchillos) yield break;
            yield return (d.TeclaCuchillo, p.ConDaga ? Daga.Lanzar : Catalogo.Lanzar);
            if (p.ConDaga && Daga.Bind(derecho) is { } b) yield return (Daga.Boton, Perfil.Limpiar(b));
        }

        public static bool EsCoop(string c) => c != "" && File.Exists(Path.Combine(c, "RTCWCoopDED.x64.exe"));
        public static bool EsRtcw(string c) => c != "" && File.Exists(Path.Combine(c, "Main", "pak0.pk3"));
    }

    extension(Perfil p)
    {
        public bool LanzaCuchillos => p.Ed == Juegos.Mp ? p.Bots && p.Valor("g_throwableKnives") != "0" : p.Ed == Juegos.Coop && p.Valor("g_throwKnives") != "0";
        public bool ConDaga => p.LanzaCuchillos && p.Activa(Daga.Opcion);
        public bool ConTorretas => p.Activa(Daga.Torretas);
        /// <summary>Hace falta la lógica del panel. Con trucos también, por "Armas normales".</summary>
        public bool ConLogica => p.Ed == Juegos.Coop && (p.ConDaga || p.ConTorretas || p.ConMapa || p.Trucos);
    }

    extension(IServidor s)
    {
        /// <summary>El servidor encendido usa el lanzamiento de RealRTCW.</summary>
        public bool ConDaga => s.Tiene(JuegoCoop.Cuchillos);
        /// <summary>El servidor encendido usa la lógica del panel, así que sus opciones cambian en marcha.</summary>
        public bool ConLogica => s.Tiene(JuegoCoop.Logica);
    }
}

/// <summary>Lo común a los tres: comparten motor, tipo de archivos y casi todas las órdenes.</summary>
public abstract class JuegoClasico : Edicion
{
    protected static readonly string[] Comun = ["Servidores", "EnVivo", "Automatico", "Movil", "Partida", "Mapas", "Contenido", "Reglas", "Trucos", "Acceso", "Red", "Jugadores", "MiJuego", "Avanzado", "Ajustes"];
    static readonly Regex deSerie = new(@"^(bin|sp_pak_coop1|z_realrtcw_textures|z_zrealrtcw_scripts|zz_realrtcw_coop|pak0|sp_pak[1-4]|mp_pak[0-5]|mp_pakmaps[0-6]|mp_bin0?|mp_rend2_shaders0|mp_znewmenu0|pak[12]|legacy_v[\d.]+)\.pk3$", RegexOptions.IgnoreCase);
    static readonly HashSet<string> noMods = new(StringComparer.OrdinalIgnoreCase) { "coopmain", "main", "docs", "extra", "pb", "gl", "omni-bot", "omnibot", "EE", "PanelCoop", "PanelRTCW", "etmain", "legacy" };
    public override bool EsDeSerie(string archivo) => deSerie.IsMatch(archivo);
    public override bool EsCarpetaDelJuego(string nombre) => noMods.Contains(nombre);
    public override string OrdenesDeMapa => "coopdevmap|spdevmap|devmap|coopmap|spmap|map";

    public override string Base(Datos d) => d.CarpetaRtcw;
    public override bool ValeBase(string c) => Datos.EsRtcw(c);
    public override string FaltaBase => Tr("No encuentro el RTCW original (Main\\pak0.pk3). Elige su carpeta en Ajustes.");

    /// <summary>Guion del modo normal del mapa, sin contar el de puntos de control.</summary>
    protected static bool ConGuion(MapaHallado m) => !m.Id.EndsWith("_cp") && m.Trae(".script");

    /// <summary>Lo suelto en la carpeta del juego y cada mod que haya junto a él.</summary>
    protected void BuscarJuntoAlJuego(Datos d, Buscador b, string principal, IEnumerable<string> conMods)
    {
        var juego = Carpeta(d);
        b.Grupo(Tr("Archivos añadidos"), "", "", Path.Combine(juego, principal), [.. new[] { Path.Combine(juego, Principal), Path.Combine(juego, "main"), d.CarpetaRtcw == "" ? "" : Path.Combine(d.CarpetaRtcw, "Main") }.Where(c => c != "").Distinct(StringComparer.OrdinalIgnoreCase)]);
        foreach (var c in conMods) foreach (var m in Contenido.Sub(c).Where(m => !EsCarpetaDelJuego(Path.GetFileName(m)))) b.Grupo(Contenido.Titulo(m), Path.GetFileName(m), "", m, m);
    }
    protected void BuscarFuera(Buscador b, string raiz, string nombre)
    {
        b.Grupo(nombre, "", raiz, raiz, Path.Combine(raiz, "main"), Path.Combine(raiz, "coopmain"));
        foreach (var m in Contenido.Sub(raiz).Where(m => !EsCarpetaDelJuego(Path.GetFileName(m)))) b.Grupo(Contenido.Titulo(m), Path.GetFileName(m), raiz, m, m);
    }

    // ---------- cuchillos ----------

    public override IEnumerable<string> AlEntrar(Datos d, Perfil p)
    {
        yield return $"set cuchillos \"{Catalogo.OrdenCuchillos}\"";
        foreach (var (t, c) in d.TeclasCuchillo(p, Juego.Teclas().GetValueOrDefault(Daga.Boton))) yield return $"bind {t} \"{c}\"";
    }
    public override string AntesDeTeclas => $"set cuchillos \"{Catalogo.OrdenCuchillos}\"; ";
    public override string TeclasEnMarcha(Datos d, Perfil p) => string.Join("; ", d.TeclasCuchillo(p, Juego.Teclas().GetValueOrDefault(Daga.Boton)).Select(x => $"bind {x.Tecla} \"{x.Orden}\""));
    public override bool TeclaOcupada(Datos d, string tecla) => tecla == d.TeclaCuchillo;
    public override (string Texto, string Cmd)[] MasTrucos => [(Tr("Correr sin cansarse"), "nofatigue"), (Tr("Blindaje"), "give armor")];
    public override bool ImagenClara => true;
    public override string? MarcaDeCierre => "iowolf*.pid";

    protected static TeclaPropia TeclaDelCuchillo(Datos d, Perfil p)
    {
        var t = d.TeclaCuchillo; var otro = Juego.Teclas().GetValueOrDefault(t); bool daga = p.ConDaga;
        var ojo = otro != null && otro != Catalogo.Lanzar && !(daga && otro == Daga.Lanzar) ? Tr($" Ojo: {t} ya hace \"{otro}\" en tu juego y se reemplazará.") : "";
        return daga
            ? new(Tr("Botón derecho del ratón y otra tecla"), Tr($"Saca el cuchillo (tecla 1) y pulsa el botón derecho o {t}. Se asignan al entrar a jugar; tus amigos deben pegar una vez la orden en su consola.") + ojo, t, q => d.TeclaCuchillo = q, $"bind {Daga.Boton} \"{Daga.Bind(null)}\"")
            : new(Tr("Tecla para lanzar el cuchillo"), Tr("El juego no trae ninguna. Saca el cuchillo (tecla 1) y púlsala; con otra arma en la mano, la suelta al suelo. Cada jugador necesita la suya.") + ojo, t, q => d.TeclaCuchillo = q, $"bind {t} \"{Catalogo.Lanzar}\"");
    }

    public override string? AntesDeEnviar(string orden, Datos d, Perfil p, IServidor s, Action<string, string> cambiar, Action<string, string> decir)
    {
        if (Regex.IsMatch(orden, @"^(vstr cuchillos|(give|dar) (cuchillos?|knives))$", RegexOptions.IgnoreCase))
        {
            // Tener cuchillos no sirve si el servidor no deja lanzarlos.
            if (!PorRcon && !p.LanzaCuchillos && s.Estado == Estado.Encendido) { cambiar("g_throwKnives", "-1"); decir(Tr("Activé \"Lanzar cuchillos\" en el servidor."), "Suave"); }
            decir(p.LanzaCuchillos ? (p.ConDaga ? Tr("Para lanzarlos: saca el cuchillo y pulsa el botón derecho del ratón.") : Tr($"Para lanzarlos: saca el cuchillo y pulsa {d.TeclaCuchillo}.")) : PorRcon ? Tr("Para poder lanzarlos, activa los bots y pon \"Cuchillos para lanzar\" en 5 o más (página Bots).") : Tr("Para poder lanzarlos, activa \"Lanzar cuchillos\" en Reglas."), "Suave");
            orden = Catalogo.OrdenCuchillos;
        }
        if (orden == Catalogo.ArmasNormales && s.Estado == Estado.Encendido && !s.ConLogica) { decir(Tr("\"Armas normales\" no existe en este servidor. Reinícialo con los trucos permitidos; si sigue igual, este mapa o tu versión del coop trae otra lógica."), "Rojo"); return null; }
        return orden;
    }

    public override Efecto AlCambiar(Opcion o, Perfil p, IServidor s) =>
        o.Cvar is Daga.Opcion or Daga.Torretas ? new(DelPanel: true, YaVale: s.ConLogica, Reiniciar: !s.ConLogica && p.ConLogica, Aplicar: true, Teclas: o.Cvar == Daga.Opcion)
        : o.Cvar == "g_throwKnives" ? new(Aplicar: true, Teclas: true) : o.Cvar == "g_throwableKnives" ? new(Teclas: true) : default;
    public override bool Desfasado(Perfil p, IServidor s) => p.ConDaga != s.ConDaga;
}

/// <summary>Los que reciben órdenes por rcon: comparten bots (Omni-bot), modos y rotación de mapas.</summary>
public abstract class JuegoPorRcon : JuegoClasico
{
    protected JuegoPorRcon() { PorRcon = true; CupoMaximo = 64; Paginas = [.. Comun[..8], "Bots", .. Comun[8..]]; }
    public abstract string Modo(string mapa, string pedido);
    public abstract string Siguiente(Perfil p, string mapa);
    protected abstract string CfgRotacion(Perfil p);

    public override string CfgPropio(Perfil p) => $"set g_gametype \"{Modo(p.Mapa, p.Valor("g_gametype"))}\"\r\n" + CfgRotacion(p);
    protected virtual bool ConBots(IReadOnlySet<string> rasgos) => true;
    public override IEnumerable<string> AlCargar(Perfil p, Mapa m, IReadOnlySet<string> rasgos)
    {
        yield return Siguiente(p, m.Id);
        if (p.Bots && ConBots(rasgos)) foreach (var o in new[] { Multijugador.Dificultad, Multijugador.MaxBots }) yield return Orden(o, Perfil.Limpiar(p.Valor(o)))!;
    }
    // El motor borra nextmap al cargar un mapa: se fija después.
    public override IEnumerable<string> AlCambiarMapa(Perfil p, Mapa m) => [$"set g_gametype {Modo(m.Id, p.Valor("g_gametype"))}", OrdenMapa(p.Trucos) + " " + m.Id, Siguiente(p, m.Id)];
    public override bool ConSiguiente => true;
    public override bool EsBot(Jugador j) => j.Nombre.StartsWith("[BOT]", StringComparison.OrdinalIgnoreCase);      // así los nombra Omni-bot

    /// <summary>El guion que escribe las posiciones, junto a los que la persona haya añadido.</summary>
    protected static void AnadirGuion(Arranque a) => a.Cfg += $"set lua_modules \"{(Perfil.Limpiar(a.Perfil.Extras.GetValueOrDefault("lua_modules", "")) + " " + EnVivo.Guion).Trim()}\"\r\n";
    protected static void PonerGuion(string carpeta)
    {
        Directory.CreateDirectory(carpeta);
        using var r = typeof(Juegos).Assembly.GetManifestResourceStream(EnVivo.Guion)!; using var w = File.Create(Path.Combine(carpeta, EnVivo.Guion)); r.CopyTo(w);
    }
}
