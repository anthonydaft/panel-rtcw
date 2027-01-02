// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

/// <summary>El multijugador de Return to Castle Wolfenstein, con el servidor de iortcw que trae RealRTCW.</summary>
public sealed class JuegoMulti : JuegoPorRcon
{
    public JuegoMulti()
    {
        Id = "mp"; Nombre = "RTCW Multijugador"; Etiqueta = "Multijugador"; ExeServidor = "ioWolfMP.x86.exe"; ExeCliente = "ioWolfMP.x86.exe"; Principal = "Main"; Docs = "RTCW"; DocsPrincipal = "main";
        CfgUsuario = "wolfconfig_mp.cfg"; CfgServidor = "panel_mp.cfg"; Registro = "rtcwconsole.log"; Cupo = "sv_maxclients"; MapaInicial = "mp_beach"; CarpetaServidor = "servidor_mp";
        Opciones = Multijugador.Opciones; OpcionesDeJuego = Catalogo.DeJuego; Mapas = Multijugador.Mapas; Trucos = Catalogo.Teclas; Entradas = Entrada.Leer(typeof(Juegos).Assembly, "comandos_mp.txt");
        ClaveAjustes = "JuegoMp"; ClaveTeclas = "TeclasMp";
    }

    // ---------- carpetas ----------

    public override string Carpeta(Datos d) => d.CarpetaMp;
    public override void Detectar(Datos d)
    {
        if (Valida(d.CarpetaMp)) return;
        var mp = d.CarpetaCoop == "" ? "" : Path.Combine(Path.GetDirectoryName(d.CarpetaCoop.TrimEnd('\\'))!, "mp");
        d.CarpetaMp = Valida(mp) ? mp : "";
    }
    public override IEnumerable<CarpetaDeJuego> Carpetas(Datos d) => [new(Tr("Multijugador"), "CarpetaMp", Valida, Tr("Ahí no está ioWolfMP.x86.exe."))];
    public override IEnumerable<(string Nombre, string[] Archivos)> Baneos(Datos d, string carpeta, int espacio)
    {
        var propia = CarpetaPropia(carpeta, espacio);
        return [(Id, [Path.Combine(propia, "Main", Daga.Baneos)]), ("bots_" + Id, [Path.Combine(propia, "omnibot", Daga.Baneos)])];
    }
    public override IEnumerable<string> CarpetasDeMapas(Mapa m, string carpeta, string juego)
    {
        if (m.Raiz != "") foreach (var s in new[] { m.Mod, "coopmain", "main" }) if (s != "") yield return Path.Combine(m.Raiz, s);
        if (m.Mod != "") yield return Path.Combine(carpeta, m.Mod);
        yield return Path.Combine(carpeta, "main"); yield return Path.Combine(juego, "Main");
    }
    public override IEnumerable<string> ArchivosDeFotos(Datos d, string mod) => Enumerable.Range(0, 7).Select(i => $"mp_pakmaps{i}.pk3").Prepend("mp_pak0.pk3").Select(a => Path.Combine(d.CarpetaRtcw, "Main", a));

    // ---------- contenido ----------

    public override void Buscar(Datos d, Buscador b)
    {
        BuscarJuntoAlJuego(d, b, "Main", [Carpeta(d), d.CarpetaRtcw]);
        BuscarFuera(b, Contenido.Descargas(this), Tr("Descargado al entrar a servidores"));
    }
    public override bool ValeMapa(MapaHallado m)
    {
        bool guion = ConGuion(m), puntos = m.Trae("_cp.script"); var t = m.Tipo;
        if (m.Trae(".ai") || m.Trae(".coop.ai") || !guion && !puntos && !t.Contains("wolf")) return false;
        Multijugador.ModosExtra[m.Id] = t.Contains("wolf")
            ? string.Concat(t.Contains("wolfmp") ? "5" : "", t.Contains("wolfsw") ? "6" : "", t.Contains("wolfcp") ? "7" : "")
            : string.Concat(guion ? "56" : "", puntos ? "7" : "");
        return true;
    }
    public override (string, string, string[], string[]) Imprescindibles(string carpeta, string juego) => (Path.Combine(carpeta, Principal), Path.Combine(juego, "Main"), ["mp_pak0.pk3"], []);
    public override string DestinoContenido(Datos d) => Path.Combine(Carpeta(d), "Main");

    // ---------- servidor ----------

    public override string Mod(Perfil p, Mapa m, string carpeta) => m.Mod != "" ? m.Mod : p.Bots ? "omnibot" : "";
    public override string Modo(string mapa, string pedido) => Multijugador.Modo(mapa, pedido);
    public override string Siguiente(Perfil p, string mapa) => Multijugador.Siguiente(p, mapa);
    protected override string CfgRotacion(Perfil p) => Multijugador.CfgRotacion(p);
    public override string? Orden(string cvar, string valor) => Multijugador.Orden(cvar, valor);

    public override void Preparar(Arranque a)
    {
        // Lo descargado de otros servidores se enlaza en la carpeta propia del servidor.
        var raiz = a.Mapa.Raiz; Contenido.Enlazar(Path.Combine(a.Datos, "Main"), "*", raiz == "" ? [] : [Path.Combine(raiz, "main")]);
        if (raiz != "" && a.Mapa.Mod != "") Contenido.Enlazar(Path.Combine(a.Datos, a.Mapa.Mod), "*", Path.Combine(raiz, a.Mapa.Mod));
        QuitarLogica(a.Datos);
        // Servidor y juego son el mismo programa: sin ventana a la vista, sonido ni ratón.
        a.Variables.AddRange([("fs_steampath", Servidor.Ruta(a.Base, a.Carpeta)), ("r_fullscreen", "0"), ("r_mode", "3"), ("s_initsound", "0"), ("in_nograb", "1")]);
        if (a.Perfil.Bots) a.Variables.AddRange([("omnibot_enable", "1"), ("omnibot_path", Servidor.Ruta(Path.Combine(a.Carpeta, "omni-bot"), a.Carpeta))]);
    }

    // Mapa en vivo: sin bots, la lógica de iortcw recompilada (carpeta "multi"); con bots, la variante de Omni-bot con guiones que trae el juego.
    const string DllMulti = "qagame_mp_x86.dll", OriginalMulti = "2bffe8921de03d7d71eda6c4bf8cc0fa07dbd2f258d213dfe1cbdbc18015b5e7", OmniConGuiones = "d6b3d048dbd13e05a7f810f436590e16023fe372115ceb1e1d786cb3cc986689";
    /// <summary>Los archivos del juego no se tocan: todo va en la carpeta del servidor. Solo con las versiones conocidas.</summary>
    public override bool PrepararMapa(Arranque a)
    {
        if (a.Mod == "")
        {
            if (Daga.Huella(Path.Combine(a.Carpeta, "Main", DllMulti)) != OriginalMulti) return false;
            Daga.Poner(Path.Combine(a.Datos, "Main"), "qagame_multi.dll", DllMulti); return true;
        }
        var guiones = Path.Combine(a.Carpeta, "omnibot", "with_lua");
        if (a.Mod != "omnibot" || !a.Perfil.Bots || !File.Exists(Path.Combine(guiones, "lua5.1.dll")) || Daga.Huella(Path.Combine(guiones, DllMulti)) != OmniConGuiones) return false;
        var destino = Path.Combine(a.Datos, a.Mod, DllMulti);
        if (Daga.Huella(destino) != OmniConGuiones) { Directory.CreateDirectory(Path.GetDirectoryName(destino)!); File.Delete(destino); File.Copy(Path.Combine(guiones, DllMulti), destino); }
        // Windows busca lua5.1.dll en el PATH, que el servidor hereda del panel.
        var ruta = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!ruta.Split(';').Contains(guiones, StringComparer.OrdinalIgnoreCase)) Environment.SetEnvironmentVariable("PATH", guiones + ";" + ruta);
        PonerGuion(Path.Combine(a.Datos, a.Mod)); AnadirGuion(a); return true;
    }
    /// <summary>
    /// Sin calentamiento, el juego pide reiniciar la partida al segundo de cargar el mapa y su motor no lo hace: el servidor parece
    /// encendido, pero nadie reaparece al morir ni acaba la partida. Le pasa también sin el panel.
    /// </summary>
    public override (string, string, string)? Desatascar => ("g_restarted", "1", "map_restart 0");
    /// <summary>Con el mapa en vivo apagado, el servidor vuelve a la lógica del juego.</summary>
    static void QuitarLogica(string datos) { foreach (var m in new[] { "Main", "omnibot" }) if (File.Exists(Path.Combine(datos, m, DllMulti))) File.Delete(Path.Combine(datos, m, DllMulti)); }

    // ---------- perfiles y juego ----------

    public override IEnumerable<(Perfil, string)> DeSerie(Datos d) =>
    [
        (new Perfil { Nombre = Tr("Clásico"), Edicion = Id, Mapa = "mp_beach" }, " MP"),
        (new Perfil { Nombre = Tr("Contra bots"), Edicion = Id, Mapa = "mp_beach", Valores = { [Multijugador.Bots] = "1" } }, " MP"),
    ];
    public override string? BibliotecaDeSonido => "OpenAL32.dll";
    public override Lanzamiento Lanzar(Datos d, IServidor s) => d.ClienteClasico ? new(null, d.CarpetaRtcw, "WolfMP.exe", [], Obedece: false) : new(null, d.CarpetaMp, ExeCliente, [("fs_steampath", Servidor.Ruta(d.CarpetaRtcw, d.CarpetaMp))]);

    // ---------- ventana ----------

    public override IEnumerable<Eleccion> Elecciones(Datos d) =>
        [new(Tr("Con qué juego entras"), Tr("El clásico es el WolfMP.exe original: entra al servidor, pero no recibe órdenes ni teclas del panel."), [("0", Tr("Moderno")), ("1", Tr("Clásico"))], d.ClienteClasico ? "1" : "0", x => d.ClienteClasico = x == "1")];
    public override TeclaPropia? TeclaTras(string cvar, Datos d, Perfil p) => cvar == "g_throwableKnives" ? TeclaDelCuchillo(d, p) : null;
    public override string NoSirven(int n) => Tr($"{n} de campaña, no sirven en el multijugador");
    public override string NotaBots => Tr("Los bots y las opciones de esta página usan el mod Omni-bot que trae RealRTCW. Con los bots apagados no tienen efecto.");
    public override string SinPosiciones => Tr("Este mapa o tu versión del multijugador trae otra lógica, que no dice dónde está cada jugador.");
    protected override string[] Clases => [Tr("Soldado"), Tr("Médico"), Tr("Ingeniero"), Tr("Teniente")];
}
