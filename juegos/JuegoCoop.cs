// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>RealRTCW Coop. Recibe las órdenes por su consola y puede llevar la lógica del panel: cuchillos, torretas, armas normales y mapa en vivo.</summary>
public sealed class JuegoCoop : JuegoClasico
{
    /// <summary>Capacidades del servidor encendido.</summary>
    public const string Logica = "logica", Cuchillos = "cuchillos";

    public JuegoCoop()
    {
        Id = "coop"; Nombre = "RealRTCW Coop"; Etiqueta = "Coop"; ExeServidor = "RTCWCoopDED.x64.exe"; ExeCliente = "RTCWCoop.x64.exe"; Principal = "coopmain"; Docs = "RealRTCWCoop"; DocsPrincipal = "coopmain";
        CfgUsuario = "realwolfconfig.coop.cfg"; CfgServidor = "panel_coop.cfg"; Registro = "rtcwconsole.log"; Cupo = "sv_maxcoopclients"; CupoMaximo = 8; MapaInicial = "escape1";
        Opciones = Catalogo.Todas; OpcionesDeJuego = Catalogo.DeJuego; Mapas = Catalogo.Mapas; Trucos = Catalogo.TeclasCoop; Entradas = Entrada.Leer(typeof(Juegos).Assembly, "comandos.txt"); Paginas = Comun;
        ClaveAjustes = "Juego"; ClaveTeclas = "TeclasJuego";
    }

    // ---------- carpetas ----------

    public override string Carpeta(Datos d) => d.CarpetaCoop;
    public override string? JuntoABiblioteca(Datos d) => d.CarpetaCoop;
    public override bool UsaBiblioteca => true;
    const string Relativa = @"RealRTCW\coop";
    public override string? PerfilesSueltos() => Path.Combine(Rutas.Buscar(Relativa, Datos.EsCoop), "PanelCoop", "perfiles.json");
    public override void Detectar(Datos d)
    {
        if (!Regex.IsMatch(d.TeclaCuchillo, "^(F1?[0-9]|[A-Z0-9])$")) d.TeclaCuchillo = "V";
        if (!Datos.EsCoop(d.CarpetaCoop)) d.CarpetaCoop = Rutas.Buscar(Relativa, Datos.EsCoop);
        if (!Datos.EsRtcw(d.CarpetaRtcw)) d.CarpetaRtcw = BuscarRtcw(d.CarpetaCoop);
    }
    static string BuscarRtcw(string coop)
    {
        for (var dir = coop == "" ? null : new DirectoryInfo(coop); dir != null; dir = dir.Parent)
        {
            var c = Path.Combine(dir.FullName, "Return To Castle Wolfenstein");
            if (Datos.EsRtcw(c)) return c;
        }
        return Rutas.Buscar("Return To Castle Wolfenstein", Datos.EsRtcw);
    }
    public override IEnumerable<CarpetaDeJuego> Carpetas(Datos d) =>
    [
        new(Tr("Carpeta coop"), "CarpetaCoop", Datos.EsCoop, Tr("Ahí no está RTCWCoopDED.x64.exe."), Vigila: true),
        new(Tr("RTCW original"), "CarpetaRtcw", Datos.EsRtcw, Tr("Ahí no está Main\\pak0.pk3.")),
    ];
    // El servidor empieza en la carpeta del juego; solo si hace falta pasa a una del panel.
    public override string CarpetaInicial(string carpeta, int espacio) => carpeta;
    public override string CarpetaPropia(string carpeta, int espacio) => Servidor.BibliotecaDe(espacio);
    public override IEnumerable<(string Nombre, string[] Archivos)> Baneos(Datos d, string carpeta, int espacio)
    {
        var panel = Path.Combine(Daga.Carpeta(Servidor.BibliotecaDe(espacio)), Principal, Daga.Baneos);
        yield return (Id, espacio < 2 ? [Path.Combine(carpeta, Principal, Daga.Baneos), panel] : [panel]);
    }
    public override IEnumerable<string> CarpetasDeMapas(Mapa m, string carpeta, string juego)
    {
        if (m.Raiz != "") foreach (var s in new[] { m.Mod, "coopmain", "main" }) if (s != "") yield return Path.Combine(m.Raiz, s);
        if (m.Mod != "") yield return Path.Combine(carpeta, m.Mod);
        yield return Path.Combine(carpeta, "coopmain"); yield return Path.Combine(carpeta, "main"); yield return Path.Combine(juego, "Main");
    }
    public override IEnumerable<string> ArchivosDeFotos(Datos d, string mod) => (mod == "EE" ? new[] { @"EE\ee_assets_coop.pk3", @"EE\ee_assets.pk3" } : [@"coopmain\sp_pak_coop1.pk3"]).Select(a => Path.Combine(d.CarpetaCoop, a));

    // ---------- contenido ----------

    static string Workshop(Datos d)
    {
        for (var x = d.CarpetaCoop == "" ? null : new DirectoryInfo(d.CarpetaCoop); x != null; x = x.Parent)
            if (x.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase)) return Path.Combine(x.FullName, "workshop", "content", "1379630");
        return "";
    }
    public override IEnumerable<string> Vigiladas(Datos d) => [.. base.Vigiladas(d), Workshop(d)];
    public override bool EnlazaTambien(string archivo) => archivo.Equals("autoexec.coop.cfg", StringComparison.OrdinalIgnoreCase);
    public override void Buscar(Datos d, Buscador b)
    {
        BuscarJuntoAlJuego(d, b, "main", [Carpeta(d)]);
        BuscarFuera(b, Contenido.Descargas(this), Tr("Descargado al entrar a servidores"));
        foreach (var w in Contenido.Sub(Workshop(d)))
        {
            // El Workshop no guarda el título en el disco: se usan los nombres de sus archivos.
            var piezas = new[] { "coopmain", "main" }.SelectMany(c => Contenido.Archivos(Path.Combine(w, c))).Where(f => f.EndsWith(".pk3")).Select(f => Regex.Replace(Path.GetFileNameWithoutExtension(f), "^(coop|z+)_", "", RegexOptions.IgnoreCase).Replace('_', ' ')).ToList();
            BuscarFuera(b, w, piezas.Count == 0 ? "Workshop " + Path.GetFileName(w) : "Workshop: " + string.Join(", ", piezas.Take(2)) + (piezas.Count > 2 ? "..." : ""));
            b.Grupo(Contenido.Titulo(w), Path.GetFileName(w), Path.GetDirectoryName(w)!, w, w);      // campañas para un jugador: se listan, no se juegan aquí
        }
    }
    public override bool ValeMapa(MapaHallado m) => m.Trae(".coop.ai");
    public override (string, string, string[], string[]) Imprescindibles(string carpeta, string juego) => (Path.Combine(carpeta, Principal), Path.Combine(juego, "Main"), ["pak0.pk3", "sp_pak1.pk3"], ["sp_pak_coop1.pk3"]);
    public override string DestinoContenido(Datos d) => Path.Combine(Carpeta(d), "main");

    // ---------- servidor ----------

    public override string OrdenMapa(bool trucos) => trucos ? "coopdevmap" : "coopmap";
    public override int EsperaCambio => 1500;
    public override string CfgPropio(Perfil p) => string.Concat(Daga.Ordenes(p).Select(o => o + "\r\n"));

    public override void Preparar(Arranque a)
    {
        var p = a.Perfil; string raiz = a.Mapa.Raiz, mio = Path.Combine(a.Carpeta, Principal), suyo = ""; bool otro = a.Espacio >= 2;
        a.Motor = a.Base;
        if (raiz != "") a.Datos = a.ParaElJuego = Unir(a.Biblioteca, a.Carpeta, a.Mapa);
        // Si un mapa o un mod trae su propia lógica, manda la suya.
        bool propia = a.Mod != "" && File.Exists(Path.Combine(raiz == "" ? a.Carpeta : raiz, a.Mod, Daga.Dll));
        // Si Windows no deja escribir en la carpeta del juego, también se usa la del panel, sin cambiar nada más.
        bool aparte = raiz == "" && !Rutas.PuedeEscribir(mio);
        bool logica = p.ConLogica && !propia && Daga.Compatible(raiz == "" ? mio : Path.Combine(a.Datos, Principal));
        if (logica) { a.Rasgos.Add(Logica); if (p.ConDaga) a.Rasgos.Add(Cuchillos); }
        // Dos servidores no pueden escribir en la misma carpeta: del segundo en adelante, nunca en la del juego.
        aparte |= raiz == "" && (logica || otro);
        if (aparte)
        {
            a.Datos = Daga.Carpeta(a.Biblioteca); suyo = Path.Combine(a.Datos, Principal);
            Contenido.Enlazar(suyo, "*", mio); Daga.Traer(mio, suyo, !otro);
            if (a.Mod != "") Contenido.Enlazar(Path.Combine(a.Datos, a.Mod), "*", Path.Combine(a.Carpeta, a.Mod));
        }
        if (logica) Daga.Poner(Path.Combine(a.Datos, Principal));
        if (suyo != "" && !otro) a.AlTerminar = () => Daga.Igualar(mio, suyo);
    }
    /// <summary>
    /// El servidor solo mira en dos carpetas. Para jugar algo del Workshop se arma una carpeta con enlaces a los
    /// archivos del coop y a los del paquete: no ocupa espacio ni modifica ninguno de los dos.
    /// </summary>
    public static string Unir(string biblioteca, string coop, Mapa m)
    {
        var lib = Path.Combine(biblioteca, Path.GetFileName(m.Raiz.TrimEnd('\\')));
        Contenido.Enlazar(Path.Combine(lib, "coopmain"), "*", Path.Combine(coop, "coopmain"), Path.Combine(m.Raiz, "main"), Path.Combine(m.Raiz, "coopmain"));
        if (m.Mod != "") Contenido.Enlazar(Path.Combine(lib, m.Mod), "*", Path.Combine(m.Raiz, m.Mod));
        return lib;
    }
    public override bool PrepararMapa(Arranque a) => a.Rasgos.Contains(Logica);
    public override IEnumerable<string> EnMarcha(Perfil p, HashSet<string> rasgos)
    {
        if (!rasgos.Contains(Logica)) return [];
        if (p.ConDaga) rasgos.Add(Cuchillos); else rasgos.Remove(Cuchillos);
        return Daga.Ordenes(p);
    }

    // ---------- perfiles y juego ----------

    public override IEnumerable<(Perfil, string)> DeSerie(Datos d)
    {
        var cfg = Path.Combine(d.CarpetaCoop, "coopmain", "server.cfg");
        if (d.CarpetaCoop != "" && File.Exists(cfg)) yield return (Perfil.Importar(File.ReadAllText(cfg), Tr("Mi server.cfg"), Id), " Coop");
        yield return (new Perfil { Nombre = Tr("Con amigos"), Edicion = Id, Valores = { [Catalogo.Trucos] = "0", ["g_gameskill"] = "2" } }, " Coop");
        yield return (new Perfil { Nombre = Tr("Con trucos"), Edicion = Id, Valores = { ["g_throwKnives"] = "-1" } }, " Coop");
    }
    public override string? BibliotecaDeSonido => "OpenAL64.dll";
    public override string RespaldoDeConfiguracion(Datos d) => "respaldo_configuracion_juego.cfg";
    public override Lanzamiento Lanzar(Datos d, IServidor s) => new(null, d.CarpetaCoop, ExeCliente, [("fs_steampath", Servidor.Ruta(d.CarpetaRtcw, d.CarpetaCoop))]);

    // ---------- ventana ----------

    public override IEnumerable<(string, string)> AlEncender(Datos d, Perfil p, IServidor s, string carpeta)
    {
        if (p.ConLogica && !s.ConLogica) yield return (Tr("Este mapa o tu versión del coop trae otra lógica: ahí no valen las torretas siempre listas ni \"Armas normales\"") + (p.ConDaga ? Tr(", y los cuchillos se lanzan como en el coop, con ") + d.TeclaCuchillo + "." : "."), "Acento");
    }
    public override TeclaPropia? TeclaTras(string cvar, Datos d, Perfil p) => cvar == Daga.Opcion ? TeclaDelCuchillo(d, p) : null;
    public override string Grupo(Mapa m) => m.Mod == "EE" ? "Cursed Sands" : Tr("Campaña");
    public override string NotaContenido => Tr(", mods, suscripciones del Steam Workshop y lo que tu juego baja de otros servidores. También puedes arrastrar un .pk3 o .zip a esta ventana. Quien entre a tu servidor necesita tener el mismo contenido.");
    public override string NoSirven(int n) => Tr($"{n} solo para un jugador: sin guion cooperativo, cerrarían el servidor");

    public override bool PorPisos => true;      // casi todo pasa bajo techo
    public override string Otros => Tr("Enemigos");
    public override (string, string)[] Leyenda => [("#6EFF82", Tr("Jugadores")), ("#FF5640", Tr("Enemigos")), ("#5AAFFF", Tr("Aliados del mapa")), ("#969187", Tr("Caído"))];
    public override string SinPosiciones => Tr("Este mapa o tu versión del coop trae otra lógica, que no dice dónde está cada jugador.");
    public override string SinNadie => Tr("Todavía no hay nadie: los enemigos aparecen cuando entra el primer jugador.");
    public override string CuentaOtros(Punto[] puntos) => EnVivo.Cuantos(puntos.Count(p => p.Tipo == 'E' && p.Equipo == 1), Tr("enemigo despierto"), Tr("enemigos despiertos"));
    public override string Equipo(int equipo) => equipo == 2 ? "" : base.Equipo(equipo);
    public override string Caido => Tr("caído");
}
