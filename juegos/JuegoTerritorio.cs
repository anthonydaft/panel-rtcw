// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Wolfenstein: Enemy Territory, con el servidor de ET: Legacy o con el original de Steam.</summary>
public sealed class JuegoTerritorio : JuegoPorRcon
{
    const string Legacy = "legacy";

    public JuegoTerritorio()
    {
        Id = "et"; Nombre = "Enemy Territory"; Etiqueta = "Enemy Territory"; ExeServidor = EtLegacy.Exe; ExeCliente = "etl.exe"; Principal = "etmain"; Docs = "ETLegacy"; DocsPrincipal = "etmain";
        CfgUsuario = "etconfig.cfg"; CfgServidor = "panel_et.cfg"; Registro = "etconsole.log"; Cupo = "sv_maxclients"; MapaInicial = "oasis"; CarpetaServidor = "servidor_et";
        Opciones = Territorio.Opciones; OpcionesDeJuego = Territorio.DeJuego; Mapas = Territorio.Mapas; Trucos = Territorio.Trucos; Entradas = Entrada.Leer(typeof(Juegos).Assembly, "comandos_et.txt");
        ClaveAjustes = "JuegoEt"; ClaveTeclas = "TeclasEt";
    }

    // ---------- carpetas ----------

    /// <summary>ET: Legacy si lo hay y no se prefirió el de Steam.</summary>
    public override string Carpeta(Datos d) => d.EtDeSteam && Valida(d.CarpetaEt) || !EtLegacy.Es(d.CarpetaEtl) ? d.CarpetaEt : d.CarpetaEtl;
    public override string Base(Datos d) => d.CarpetaEt;
    public override bool ValeBase(string c) => EtLegacy.EsJuego(c);
    public override string FaltaBase => Tr("No encuentro Enemy Territory (etmain\\pak0.pk3). Es gratis en Steam. Elige su carpeta en Ajustes.");
    public override string Exe(string carpeta) => EtLegacy.Es(carpeta) ? ExeServidor : EtLegacy.ExeSteam;
    public override void Detectar(Datos d)
    {
        if (!EtLegacy.EsJuego(d.CarpetaEt)) d.CarpetaEt = Rutas.Buscar("Wolfenstein Enemy Territory", EtLegacy.EsJuego) is { Length: > 0 } et ? et : Rutas.Programas("Wolfenstein - Enemy Territory", EtLegacy.EsJuego);
        if (!EtLegacy.Es(d.CarpetaEtl)) d.CarpetaEtl = EtLegacy.Es(EtLegacy.Carpeta) ? EtLegacy.Carpeta : Rutas.Programas("ETLegacy", EtLegacy.Es);
    }
    public override IEnumerable<CarpetaDeJuego> Carpetas(Datos d)
    {
        yield return new("Enemy Territory", "CarpetaEt", EtLegacy.EsJuego, Tr("Ahí no está etmain\\pak0.pk3."), Tr("Sin encontrar. Es gratis en Steam."), Vigila: true);
        if (EtLegacy.Es(d.CarpetaEtl)) yield return new("ET: Legacy", "CarpetaEtl", EtLegacy.Es, Tr("Ahí no está etlded.exe con su carpeta legacy."));
    }
    public override IEnumerable<(string Nombre, string[] Archivos)> Baneos(Datos d, string carpeta, int espacio) { var propia = CarpetaPropia(carpeta, espacio); return [(Id, [Path.Combine(propia, Legacy, "etconfig_server.cfg"), Path.Combine(propia, "etmain", "etconfig_server.cfg")])]; }
    public override string CarpetaDePlanos(Datos d) => Base(d);
    public override IEnumerable<string> CarpetasDeMapas(Mapa m, string carpeta, string juego) => m.Raiz == "" ? [Path.Combine(carpeta, "etmain")] : [Path.Combine(m.Raiz, Legacy), Path.Combine(m.Raiz, "etmain"), Path.Combine(carpeta, "etmain")];
    public override IEnumerable<string> ArchivosDeFotos(Datos d, string mod) => [Path.Combine(d.CarpetaEt, "etmain", "pak0.pk3")];

    // ---------- contenido ----------

    public override IEnumerable<string> Vigiladas(Datos d) => [Base(d), Contenido.Descargas(this)];
    public override string DondeBuscar(Datos d) => Base(d);
    public override void Buscar(Datos d, Buscador b)
    {
        // Los mods de Enemy Territory cambian las reglas y no llevan mapas propios: solo cuentan los mapas sueltos.
        var suelto = Path.Combine(Base(d), "etmain"); b.Grupo(Tr("Archivos añadidos"), "", "", suelto, suelto);
        var bajado = Contenido.Descargas(this); b.Grupo(Tr("Descargado al entrar a servidores"), "", bajado, bajado, Path.Combine(bajado, "etmain"), Path.Combine(bajado, Legacy));
    }
    public override bool ValeMapa(MapaHallado m)
    {
        if (m.Trae(".coop.ai") || m.Trae("_cp.script") || m.Trae(".ai") || m.Tipo.Contains("wolfcp") || !ConGuion(m) && !m.Tipo.Contains("wolf")) return false;
        Territorio.ModosExtra[m.Id] = Territorio.ModosDe(m.Tipo); return true;
    }
    public override (string, string, string[], string[]) Imprescindibles(string carpeta, string juego) => (Path.Combine(juego, "etmain"), Path.Combine(juego, "etmain"), ["pak0.pk3", "pak1.pk3", "pak2.pk3"], []);
    public override string DestinoContenido(Datos d) => Path.Combine(d.CarpetaEt, "etmain");

    // ---------- servidor ----------

    public override string Mod(Perfil p, Mapa m, string carpeta) => EtLegacy.Es(carpeta) ? Legacy : "";
    public override Mapa Inicio(Mapa m, Perfil p) => Territorio.Inicio(m, p.Valor("g_gametype"));
    public override string Modo(string mapa, string pedido) => Territorio.Modo(mapa, pedido);
    public override string Siguiente(Perfil p, string mapa) => Territorio.Siguiente(p, mapa);
    protected override string CfgRotacion(Perfil p) => Territorio.CfgRotacion(p);
    public override string? Orden(string cvar, string valor) => Territorio.Orden(cvar, valor);
    protected override bool ConBots(IReadOnlySet<string> rasgos) => rasgos.Contains(Legacy);
    public override string? OpcionPuertoWeb => Territorio.PuertoWeb;
    public override bool ConWeb(Perfil p) => p.Valor(Territorio.Web) != "0";
    public override bool EsCargaDeMapa(string linea) => base.EsCargaDeMapa(linea) || linea.StartsWith("Server: ");

    public override void Preparar(Arranque a)
    {
        // ET: Legacy no trae los mapas: se enlazan del juego original, con los añadidos. El servidor de Steam ya ve los suyos.
        // Un archivo oficial repetido en dos carpetas hace que los jugadores no puedan entrar: solo se enlaza lo que no tenga ya.
        bool legacy = EtLegacy.Es(a.Carpeta); var raiz = a.Mapa.Raiz; var original = Path.Combine(a.Base, "etmain"); var suyo = Path.Combine(a.Datos, "etmain");
        if (legacy) EtLegacy.Completar(a.Carpeta, original);
        var de = new List<string>(); if (legacy) de.Add(original); if (raiz != "") de.AddRange([Path.Combine(raiz, "etmain"), Path.Combine(raiz, Legacy)]);
        Contenido.Enlazar(suyo, "*", f => !File.Exists(Path.Combine(a.Carpeta, "etmain", Path.GetFileName(f))) && (EtLegacy.Oficial(f) || Contenido.TraeMapas(f)), [.. de]);
        a.ConHora = legacy;
        if (legacy) { a.Rasgos.Add(Legacy); a.Variables.Add(("omnibot_enable", a.Perfil.Bots ? "1" : "0")); }
        var motor = legacy ? Path.Combine(a.Carpeta, Legacy) : "";
        a.Reparte = () => Repartible((Legacy, motor), ("etmain", Path.Combine(a.Carpeta, "etmain")), ("etmain", suyo));
    }
    /// <summary>Lo que se puede dar a quien entra. Los pak del juego original tienen dueño: nunca se comparten.</summary>
    public static Dictionary<string, string> Repartible(params (string, string)[] carpetas) => Reparto.Lista(f => Regex.IsMatch(f, @"^(pak\d|mp_bin)\.pk3$", RegexOptions.IgnoreCase), carpetas);
    public override bool PrepararMapa(Arranque a)
    {
        if (!a.Rasgos.Contains(Legacy)) return false;
        PonerGuion(Path.Combine(a.Datos, a.Mod)); AnadirGuion(a); return true;
    }
    public override string PatronJugadores => @"^\s*(\d+)\s+-?\d+\s+\S+\s+(.*?)\s+-?\d+\s+\S+\s+\d+\s+\d+(\s.*)?$";
    // ET: Legacy añade el valor de fábrica al final de cada línea.
    public override string PatronVariables => "^([A-Za-z ?]{0,13}?) *(\\w+) +\"(.*?)\"(?: [-!] \".*\")?$";
    public override Baneo Banear => new("ban ", Tr("Por ejemplo 200.10.20.30. Con 0 al final abarca el grupo."), "addip ", Tr("Escribe la misma IP."), "removeip ", "listip", "set g_banIPs \"\"", false);

    // ---------- perfiles y juego ----------

    public override IEnumerable<(Perfil, string)> DeSerie(Datos d) =>
    [
        (new Perfil { Nombre = Tr("ET con amigos"), Edicion = Id, Mapa = "oasis" }, " 2"),
        (new Perfil { Nombre = Tr("ET contra bots"), Edicion = Id, Mapa = "oasis", Valores = { [Multijugador.Bots] = "1" } }, " 2"),
    ];
    // Las primeras versiones guardaban aquí las teclas del coop, que en este juego ya tienen uso.
    public override void Arreglar(Perfil p) { if (p.Teclas.ContainsKey(Catalogo.DarCuchillos)) p.Teclas.Clear(); }

    /// <summary>
    /// Con qué se juega. Por defecto el de Steam, que ya tiene tu nombre y tus teclas. Ese no conoce la tecla F13:
    /// para recibir órdenes usa Pausa. Guarda sus datos junto al programa; ET: Legacy, en Documentos.
    /// </summary>
    public override Cliente? Cliente(Datos d)
    {
        bool steam = d.CarpetaEt != "" && File.Exists(Path.Combine(d.CarpetaEt, "et.exe")), legacy = d.CarpetaEtl != "" && File.Exists(Path.Combine(d.CarpetaEtl, ExeCliente));
        return steam && (d.EtJuego != Legacy || !legacy) ? new(d.CarpetaEt, "et.exe", d.CarpetaEt, "PAUSE", 0x13, 0x45) : legacy ? new(d.CarpetaEtl, ExeCliente, "", "F13", 0x7C, 0x64) : null;
    }
    /// <summary>Guarda una configuración por mod y por perfil de jugador: sirve la última que usó.</summary>
    public override string CfgDeUsuario(string documentos)
    {
        var todas = new[] { Legacy, "etmain" }.Select(m => Path.Combine(documentos, m)).SelectMany(m => new[] { m }.Concat(Directory.Exists(Path.Combine(m, "profiles")) ? Directory.GetDirectories(Path.Combine(m, "profiles")) : []));
        return todas.Select(c => Path.Combine(c, CfgUsuario)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() ?? Path.Combine(documentos, Legacy, CfgUsuario);
    }
    public override IEnumerable<string>? CarpetasDeOrdenes(string documentos) => [Path.Combine(documentos, Legacy), Path.Combine(documentos, "etmain")];
    public override string LineaDeJuego(string linea) => Servidor.SinHora(linea);
    public override string? MarcaDeCierre => null;
    public override IEnumerable<string> AlEntrar(Datos d, Perfil p) => [];
    public override string RespaldoDeConfiguracion(Datos d) => Cliente(d)?.Casa == "" ? "respaldo_configuracion_etl.cfg" : "respaldo_configuracion_et.cfg";
    public override Lanzamiento Lanzar(Datos d, IServidor s) => Cliente(d) is { } c
        ? new(null, c.Carpeta, c.Exe, [("fs_basepath", Servidor.Ruta(c.Carpeta, c.Carpeta))], Aviso: Tr(" Elige equipo y cierra esa pantalla: hasta entonces el juego no recibe órdenes del panel."))
        : new(Tr("No encuentro Enemy Territory para jugar. Instálalo gratis desde Steam o descarga ET: Legacy en Ajustes."));
    public override void PrepararCliente(Datos d, IServidor s)
    {
        if (Cliente(d) is not { } et) return;
        EtLegacy.Completar(d.CarpetaEtl == "" ? et.Carpeta : d.CarpetaEtl, Path.Combine(d.CarpetaEt, "etmain"));
        // El paquete de ET: Legacy ya está en este PC: con él en su sitio, tu propio juego no tiene que descargarlo.
        if (et.Casa != "" && s.Mod == Legacy) Contenido.Sumar(Path.Combine(Juego.Documentos, Legacy), Directory.GetFiles(Path.Combine(d.CarpetaEtl, Legacy), "legacy_v*.pk3"));
    }

    // ---------- ventana ----------

    const string Descargar = "Descargar ET: Legacy";
    public override IEnumerable<Eleccion> Elecciones(Datos d)
    {
        if (EtLegacy.Es(d.CarpetaEtl) && Valida(d.CarpetaEt)) yield return new(Tr("Qué servidor usar"), Tr("ET: Legacy tiene bots y se mantiene. El de Steam es el original."), [("0", "ET: Legacy"), ("1", "Steam")], d.EtDeSteam ? "1" : "0", x => d.EtDeSteam = x == "1", PideReiniciar: true);
    }
    public override IEnumerable<Eleccion> EleccionesDeJuego(Datos d)
    {
        bool steam = File.Exists(Path.Combine(d.CarpetaEt == "" ? "x" : d.CarpetaEt, "et.exe")), legacy = EtLegacy.Es(d.CarpetaEtl); var usa = Cliente(d)?.Exe;
        var ayuda = Tr("El de Steam conserva tu nombre y tus teclas. ET: Legacy es más moderno y guarda los suyos aparte.") + (legacy ? "" : Tr(" Para usarlo, descárgalo en Ajustes."));
        yield return !steam || !legacy ? new(Tr("Con qué juego entras"), ayuda, [], usa == null ? Tr("Sin encontrar") : usa == "et.exe" ? "Steam" : "ET: Legacy", _ => { })
            : new(Tr("Con qué juego entras"), ayuda, [("", "Steam"), (Legacy, "ET: Legacy")], usa == "et.exe" ? "" : Legacy, x => d.EtJuego = x, CambiaCliente: true);
    }
    public override Componente? Componente(Datos d) => new("ET: Legacy", Tr($"El motor libre de Enemy Territory, con bots. Son {EtLegacy.Megas} MB de etlegacy.com, su web oficial. Queda en una carpeta del panel."), Descargar,
        Tr($"¿Descargar ET: Legacy {EtLegacy.Version}?\n\nSon {EtLegacy.Megas} MB de www.etlegacy.com. El panel comprueba que sea el archivo oficial y lo deja en:\n{EtLegacy.Carpeta}"),
        EtLegacy.Es(d.CarpetaEtl), avance => EtLegacy.Descargar(avance), () => { d.CarpetaEtl = EtLegacy.Carpeta; d.EtDeSteam = false; }, Tr("ET: Legacy está listo. Ya puedes usar bots."));
    public override (string, string)? AvisoAntesDeEncender(Datos d, Perfil p) => !p.Bots || EtLegacy.Es(Carpeta(d)) ? null
        : d.EtDeSteam && EtLegacy.Es(d.CarpetaEtl) ? (Tr("Este perfil usa bots, pero elegiste el servidor de Steam, que no los tiene."), Luego("Abrir Ajustes")) : (Tr("Este perfil usa bots y hace falta ET: Legacy."), Luego(Descargar));
    public override IEnumerable<(string, string)> AlEncender(Datos d, Perfil p, IServidor s, string carpeta)
    {
        if (!EtLegacy.Es(carpeta)) yield return (Tr("Usas el servidor original de Steam: no tiene bots ni algunas opciones.") + (EtLegacy.Es(d.CarpetaEtl) ? "" : Tr(" En Ajustes puedes descargar ET: Legacy.")), "Suave");
        if (s.PuertoReparto > 0) yield return (Tr($"Descarga rápida lista en {s.Anfitrion}, puerto TCP {s.PuertoReparto}. Para internet, abre en tu router ese puerto TCP y el {p.Valor("net_port")} UDP."), "Suave");
    }
    public override IEnumerable<string> AvisosDeMapa(Perfil p, Mapa m)
    {
        if (Inicio(m, p) is var i && i != m) yield return Tr($"En modo Campaña se empieza siempre por el primer mapa: {i.Nombre}.");
        if (Modo(m.Id, p.Valor("g_gametype")) != p.Valor("g_gametype")) yield return Tr($"{m.Nombre} no admite el modo elegido: se juega en Objetivos.");
    }
    public override Efecto AlCambiar(Opcion o, Perfil p, IServidor s) => default;
    public override string TeclasEnMarcha(Datos d, Perfil p) => "";
    public override bool TeclaOcupada(Datos d, string tecla) => false;
    public override string AntesDeTeclas => "";
    public override bool ImagenClara => false;
    public override (string Texto, string Cmd)[] MasTrucos => [(Tr("Correr sin cansarse"), "nofatigue"), (Tr("Curarse"), "give health")];
    public override (string Texto, string Cmd)[] BotonesDeJuego => [(Tr("Elegir equipo"), "openlimbomenu"), (Tr("Reaparecer sin médico"), "forcetapout"), (Tr("Ver estadísticas"), "weaponstats")];
    public override string? OrdenSiguiente => null;
    public override string NotaContenido => Tr(" y lo que ET: Legacy baja de otros servidores. En este juego, quien entra recibe solo los mapas que le falten. También puedes arrastrar un .pk3 o .zip a esta ventana.");
    public override string NoSirven(int n) => Tr($"{n} de otro juego, no sirven aquí");
    public override string NotaBots => Tr("Los bots son los Omni-bot que trae ET: Legacy. Juegan solos los seis mapas y muchos de los más conocidos.");
    public override string DentroDeLaPartida => Tr("Debes estar dentro de la partida, no en el menú ni eligiendo equipo.");
    public override string ParaRecibir => Tr("Elige equipo, cierra");
    public override string SinPosiciones => Tr("El servidor original de Steam no dice dónde está cada jugador. Elige ET: Legacy en Ajustes.");
    protected override string[] Clases => [Tr("Soldado"), Tr("Médico"), Tr("Ingeniero"), Tr("Operaciones"), Tr("Encubierto")];
}
