// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;

namespace PanelCoop;

/// <param name="Casa">Donde guarda su configuración; vacía = Documentos.</param>
/// <param name="Tecla">La que recibe las órdenes del panel, con sus códigos.</param>
public record Cliente(string Carpeta, string Exe, string Casa, string Tecla, int Vk, int Sc);

/// <summary>Cómo abrir el juego para entrar a un servidor.</summary>
/// <param name="Falta">Por qué no se puede; null si se puede.</param>
/// <param name="Obedece">Recibe órdenes, teclas y ajustes del panel.</param>
public record Lanzamiento(string? Falta, string Carpeta = "", string Exe = "", (string, string)[]? Variables = null, bool Obedece = true, string Aviso = "");

/// <summary>Una carpeta que la persona puede indicar en Ajustes.</summary>
public record CarpetaDeJuego(string Nombre, string Clave, Func<string, bool> Vale, string Falta, string SinEncontrar = "Sin encontrar", bool Vigila = false);
/// <summary>Un ajuste de este PC con pocas respuestas posibles. Sin opciones, solo informa.</summary>
public record Eleccion(string Nombre, string Ayuda, (string Valor, string Texto)[] Opciones, string Valor, Action<string> Poner, bool PideReiniciar = false, bool CambiaCliente = false);
/// <summary>Algo que falta y que el panel puede bajar de su web oficial si la persona lo pide.</summary>
/// <param name="Boton">Se traduce al enseñarlo, porque también sirve para reconocerlo.</param>
public record Componente(string Nombre, string Ayuda, string Boton, string Pregunta, bool Instalado, Func<Action<int>, Task> Descargar, Action Usar, string Listo);
/// <summary>Una tecla que el panel asigna para algo que el juego no trae.</summary>
public record TeclaPropia(string Nombre, string Ayuda, string Tecla, Action<string> Poner, string Copiar);
/// <summary>Cómo se banea en cada juego.</summary>
public record Baneo(string Jugador, string Ayuda, string Ip, string AyudaQuitar, string Quitar, string Ver, string Vaciar, bool Delicado);
/// <summary>Lo que hay que hacer cuando la persona cambia una opción.</summary>
/// <param name="DelPanel">No es una variable del motor: no se le envía.</param>
/// <param name="YaVale">El servidor encendido la admite en marcha.</param>
/// <param name="Reiniciar">Hace falta reiniciar el servidor para que cuente.</param>
/// <param name="Aplicar">Hay que mandar las órdenes de EnMarcha.</param>
/// <param name="Teclas">Cambian las teclas que asigna el panel.</param>
public record struct Efecto(bool DelPanel = false, bool YaVale = false, bool Reiniciar = false, bool Aplicar = false, bool Teclas = false);

/// <summary>Lo que un adaptador prepara antes de encender su servidor.</summary>
public sealed class Arranque
{
    public required string Carpeta, Base, Mod, Biblioteca; public required Perfil Perfil; public required Mapa Mapa; public required int Espacio;
    /// <summary>Carpeta donde escribe el servidor. El adaptador puede elegir otra.</summary>
    public required string Datos;
    /// <summary>Carpeta principal de datos del motor: de ahí lee lo que no encuentre en la suya.</summary>
    public required string Motor;
    /// <summary>Carpeta que también necesita el juego para ver el mismo contenido; vacía si no hace falta.</summary>
    public string ParaElJuego = "";
    public readonly List<(string Clave, string Valor)> Variables = [];
    /// <summary>Capacidades que tiene este servidor en concreto, según su instalación y su mapa.</summary>
    public readonly HashSet<string> Rasgos = [];
    /// <summary>Líneas que se añaden al .cfg del servidor.</summary>
    public string Cfg = "";
    /// <summary>El registro lleva la hora delante de cada línea.</summary>
    public bool ConHora;
    /// <summary>Se ejecuta cuando el servidor se apaga.</summary>
    public Action? AlTerminar;
    /// <summary>Archivos que se reparten por web a quien entra; null si no se reparte.</summary>
    public Func<IReadOnlyDictionary<string, string>>? Reparte;
}

/// <summary>
/// Un juego que el panel sabe manejar. El núcleo y la ventana le preguntan todo a esta clase: para añadir un juego se escribe
/// otra, sin tocarlos. Los valores de partida son los de un juego con motor id Tech 3 sin nada especial.
/// </summary>
public abstract class Edicion
{
    // ---------- los juegos que hay ----------

    /// <summary>Los que el programa registró al arrancar, en el orden en que se muestran.</summary>
    public static Edicion[] Todas { get; private set; } = [];
    public static void Registrar(params Edicion[] juegos) => Todas = juegos;
    /// <summary>El que se usa cuando no se dice cuál.</summary>
    public static Edicion Primera => Todas.Length > 0 ? Todas[0] : throw new InvalidOperationException("Falta registrar los juegos al arrancar.");
    public static Edicion De(string id) => Todas.FirstOrDefault(e => e.Id == id) ?? Primera;

    // ---------- datos fijos ----------

    public string Id = "", ExeServidor = "", ExeCliente = "", Principal = "", Docs = "", DocsPrincipal = "", CfgUsuario = "", CfgServidor = "", Cupo = "sv_maxclients";
    public string Nombre { get => Tr(field); set; } = "";
    /// <summary>Texto del botón de arriba.</summary>
    public string Etiqueta { get => Tr(field); set; } = "";
    /// <summary>Mapa de los perfiles nuevos y carpeta de datos del servidor.</summary>
    public string MapaInicial = "", CarpetaServidor = "", Registro = "";
    public Opcion[] Opciones = [], OpcionesDeJuego = [];
    public Mapa[] Mapas = [];
    public Entrada[] Entradas = [];
    public string[] Paginas = [];
    /// <summary>Trucos que cada jugador activa con una tecla.</summary>
    public (string Cmd, string Nombre, string Tecla)[] Trucos { get => [.. field.Select(t => (t.Cmd, Tr(t.Nombre), t.Tecla))]; set; } = [];
    /// <summary>Dónde guarda perfiles.json los ajustes y las teclas de este juego.</summary>
    public string ClaveAjustes = "", ClaveTeclas = "";
    /// <summary>Recibe las órdenes por rcon local; si no, por su consola.</summary>
    public bool PorRcon;
    /// <summary>Jugadores que admite el motor; si se pide más, lo recorta en silencio.</summary>
    public int CupoMaximo = 8;

    Opcion[]? deJuego;
    public Opcion[] DeJuego => deJuego ??= [.. OpcionesDeJuego.Where(o => Entradas.Any(e => !e.Servidor && !e.Comando && e.Nombre == o.Cvar))];
    public string Ajustar(string cvar, string valor) => cvar == "rconPassword" ? Perfil.ValidaRcon(valor) : cvar == Cupo && double.TryParse(valor, CultureInfo.InvariantCulture, out var n) ? Math.Clamp((int)n, 1, CupoMaximo).ToString() : cvar == Reservados && double.TryParse(valor, CultureInfo.InvariantCulture, out var r) ? Math.Clamp((int)Math.Clamp(r, 0, 999), 0, CupoMaximo).ToString() : valor;
    public const string Reservados = "sv_privateClients";

    // ---------- carpetas y archivos ----------

    /// <summary>Donde está el servidor.</summary>
    public abstract string Carpeta(Datos d);
    /// <summary>De dónde salen los mapas: el juego original.</summary>
    public virtual string Base(Datos d) => Carpeta(d);
    public virtual bool ValeBase(string carpeta) => carpeta != "";
    public virtual string FaltaBase => Tr("No encuentro el juego. Elige su carpeta en Ajustes.");
    public virtual string Exe(string carpeta) => ExeServidor;
    public bool Valida(string carpeta) => carpeta != "" && File.Exists(Path.Combine(carpeta, Exe(carpeta)));
    /// <summary>Busca los juegos en el PC y completa lo que falte.</summary>
    public virtual void Detectar(Datos d) { }
    /// <summary>perfiles.json de una versión suelta del panel, para traerlo a la instalada.</summary>
    public virtual string? PerfilesSueltos() => null;
    public virtual IEnumerable<CarpetaDeJuego> Carpetas(Datos d) => [];
    /// <summary>La carpeta junto a la que conviene guardar los enlaces a contenido externo; null si este juego no los usa.</summary>
    public virtual string? JuntoABiblioteca(Datos d) => null;
    /// <summary>Carpeta de datos que se estrena con ese número de espacio.</summary>
    public virtual string CarpetaPropia(string carpeta, int espacio) => Servidor.CarpetaPropia(this, carpeta, espacio);
    /// <summary>Carpeta de datos con la que se empieza a preparar el arranque.</summary>
    public virtual string CarpetaInicial(string carpeta, int espacio) => CarpetaPropia(carpeta, espacio);
    /// <summary>Dónde guarda los baneos cada servidor, con el nombre que llevan en una copia de seguridad.</summary>
    public virtual IEnumerable<(string Nombre, string[] Archivos)> Baneos(Datos d, string carpeta, int espacio) => [];
    /// <summary>Dónde puede estar el archivo de un mapa, en el orden en que lo busca el juego.</summary>
    public abstract IEnumerable<string> CarpetasDeMapas(Mapa m, string carpeta, string juego);
    /// <summary>La carpeta de la que salen los mapas, para el anterior.</summary>
    public virtual string CarpetaDePlanos(Datos d) => Carpeta(d);
    /// <summary>Archivos con las fotos de los mapas de serie.</summary>
    public virtual IEnumerable<string> ArchivosDeFotos(Datos d, string mod) => [];

    // ---------- contenido añadido ----------

    /// <summary>Viene con el juego: no es una novedad.</summary>
    public virtual bool EsDeSerie(string archivo) => false;
    public virtual bool EsCarpetaDelJuego(string nombre) => false;
    /// <summary>Un .cfg que también debe llegar a las carpetas de enlaces.</summary>
    public virtual bool EnlazaTambien(string archivo) => false;
    public virtual IEnumerable<string> Vigiladas(Datos d) => [Carpeta(d), Base(d), Contenido.Descargas(this)];
    public virtual string DondeBuscar(Datos d) => Carpeta(d);
    public abstract void Buscar(Datos d, Buscador b);
    /// <summary>¿Se puede jugar aquí ese mapa? De paso anota los modos que admite.</summary>
    public abstract bool ValeMapa(MapaHallado m);
    /// <summary>Dónde están los archivos del juego y cuáles no pueden faltar.</summary>
    public abstract (string Dir, string Original, string[] Hacen, string[] EnDir) Imprescindibles(string carpeta, string juego);
    public abstract string DestinoContenido(Datos d);

    // ---------- servidor ----------

    public virtual string Mod(Perfil p, Mapa m, string carpeta) => m.Mod;
    /// <summary>El mapa por el que de verdad se empieza.</summary>
    public virtual Mapa Inicio(Mapa m, Perfil p) => m;
    /// <summary>Deja listos los archivos y las variables de arranque.</summary>
    public abstract void Preparar(Arranque a);
    /// <summary>Prepara el servidor para decir dónde está cada jugador. false si esta instalación, este mapa o este mod no lo permiten.</summary>
    public virtual bool PrepararMapa(Arranque a) => false;
    /// <summary>Líneas propias del .cfg del servidor.</summary>
    public virtual string CfgPropio(Perfil p) => "";
    public virtual string OrdenMapa(bool trucos) => trucos ? "devmap" : "map";
    /// <summary>Órdenes que abren un mapa, para reconocerlas si se escriben a mano o vienen en un .cfg.</summary>
    public virtual string OrdenesDeMapa => "devmap|map";
    /// <summary>Lo que se envía cuando el mapa ya cargó.</summary>
    public virtual IEnumerable<string> AlCargar(Perfil p, Mapa m, IReadOnlySet<string> rasgos) => [];
    /// <summary>Lo que se envía al pedir otro mapa en marcha.</summary>
    public virtual IEnumerable<string> AlCambiarMapa(Perfil p, Mapa m) => [OrdenMapa(p.Trucos) + " " + m.Id];
    public virtual int EsperaCambio => 7000;
    /// <summary>Orden de consola de las opciones que no son variables del motor.</summary>
    public virtual string? Orden(string cvar, string valor) => null;
    /// <summary>Órdenes que ponen al día, sin reiniciar, lo que añade el panel. Puede cambiar los rasgos del servidor.</summary>
    public virtual IEnumerable<string> EnMarcha(Perfil p, HashSet<string> rasgos) => [];
    /// <summary>Opción con el puerto de la descarga por web; null si no hay.</summary>
    public virtual string? OpcionPuertoWeb => null;
    public virtual bool ConWeb(Perfil p) => false;
    /// <summary>Una línea del registro que anuncia un mapa recién cargado.</summary>
    public virtual bool EsCargaDeMapa(string linea) => linea.StartsWith("Loading: maps/") && linea.EndsWith(".ents") || linea.StartsWith("InitGame:");
    /// <summary>Variable que delata una partida parada tras cargar un mapa, el valor que tiene entonces y la orden que la pone en marcha; null si no pasa.</summary>
    public virtual (string Variable, string Parada, string Orden)? Desatascar => null;
    /// <summary>¿Es un bot? El servidor los da en la misma lista que a las personas.</summary>
    public virtual bool EsBot(Jugador j) => false;
    public virtual string PatronJugadores => @"^\s*(\d+)\s+-?\d+\s+\S+\s+(.*?)\s+(\S+)\s+\d+\s*$";
    public virtual string PatronVariables => "^([SsU RIALCM?]{6,12}) (\\w+) \"(.*)\"$";
    public virtual Baneo Banear => new("banaddr ", Tr("Por ejemplo 200.10.20.30, o 200.10.20.0/24 para un grupo."), "banaddr ", Tr("Escribe la IP o el número que aparece al ver los baneos."), "bandel ", "listbans", "flushbans", true);

    // ---------- perfiles ----------

    /// <summary>Los que se crean la primera vez, con lo que se añade al nombre si ya existe.</summary>
    public virtual IEnumerable<(Perfil Perfil, string SiExiste)> DeSerie(Datos d) => [];
    /// <summary>Corrige lo que un perfil guardado pueda tener de versiones anteriores.</summary>
    public virtual void Arreglar(Perfil p) { }

    // ---------- el juego de esta persona ----------

    /// <summary>El programa con el que se juega, si no es el único posible.</summary>
    public virtual Cliente? Cliente(Datos d) => null;
    /// <summary>Biblioteca de sonido de su programa. Una configuración guardada por una versión de 32 o de 64 bits distinta pide la otra, y el motor se cierra.</summary>
    public virtual string? BibliotecaDeSonido => null;
    /// <summary>Marca que deja un cierre brusco; con ella, el juego pregunta por el modo seguro en una ventana que queda detrás.</summary>
    public virtual string? MarcaDeCierre => null;
    public virtual string CfgDeUsuario(string documentos) => Path.Combine(documentos, DocsPrincipal, CfgUsuario);
    /// <summary>Donde el juego puede buscar los .cfg del panel; null = junto al juego y en las carpetas de enlaces.</summary>
    public virtual IEnumerable<string>? CarpetasDeOrdenes(string documentos) => null;
    public virtual bool UsaBiblioteca => false;
    public virtual string LineaDeJuego(string linea) => linea;
    /// <summary>Líneas propias de la configuración con la que se entra a jugar.</summary>
    public virtual IEnumerable<string> AlEntrar(Datos d, Perfil p) => [];
    public abstract Lanzamiento Lanzar(Datos d, IServidor s);
    public virtual void PrepararCliente(Datos d, IServidor s) { }
    /// <summary>Copia que se guarda de la configuración del juego antes de tocarla.</summary>
    public virtual string RespaldoDeConfiguracion(Datos d) => $"respaldo_configuracion_{Id}.cfg";
    /// <summary>Revisa una orden que va al juego. Devuelve la que se envía, o null si no debe enviarse.</summary>
    public virtual string? AntesDeEnviar(string orden, Datos d, Perfil p, IServidor s, Action<string, string> cambiar, Action<string, string> decir) => orden;

    // ---------- lo que se ve en la ventana ----------

    public virtual IEnumerable<Eleccion> Elecciones(Datos d) => [];
    public virtual IEnumerable<Eleccion> EleccionesDeJuego(Datos d) => [];
    public virtual Componente? Componente(Datos d) => null;
    /// <summary>Un aviso para la barra de arriba, con lo que hace su botón, que se compara en español: abrir Ajustes o bajar el componente.</summary>
    public virtual (string Texto, string Boton)? AvisoAntesDeEncender(Datos d, Perfil p) => null;
    public virtual IEnumerable<(string Texto, string Color)> AlEncender(Datos d, Perfil p, IServidor s, string carpeta) => [];
    public virtual IEnumerable<string> AvisosDeMapa(Perfil p, Mapa m) => [];
    public virtual Efecto AlCambiar(Opcion o, Perfil p, IServidor s) => default;
    /// <summary>El servidor encendido no puede dar en marcha lo que ahora pide su perfil.</summary>
    public virtual bool Desfasado(Perfil p, IServidor s) => false;
    /// <summary>Tecla que se ofrece justo debajo de una opción.</summary>
    public virtual TeclaPropia? TeclaTras(string cvar, Datos d, Perfil p) => null;
    /// <summary>Teclas que hay que volver a asignar en el juego abierto cuando cambia esa función.</summary>
    public virtual string TeclasEnMarcha(Datos d, Perfil p) => "";
    public virtual bool TeclaOcupada(Datos d, string tecla) => false;
    /// <summary>Lo que hace falta definir antes de las teclas de los trucos.</summary>
    public virtual string AntesDeTeclas => "";
    public virtual (string Texto, string Cmd)[] MasTrucos => [(Tr("Correr sin cansarse"), "nofatigue")];
    public virtual (string Texto, string Cmd)[] BotonesDeJuego => [];
    /// <summary>Admite quitar el efecto que oscurece la imagen.</summary>
    public virtual bool ImagenClara => false;
    /// <summary>Tiene orden para pasar al siguiente mapa; null si se hace eligiéndolo.</summary>
    public virtual bool ConSiguiente => false;
    public virtual string? OrdenSiguiente => "vstr nextmap";
    public virtual string Grupo(Mapa m) => Tr("Mapas del juego");
    public virtual string NotaContenido => Tr(", mods y lo que tu juego baja de otros servidores. También puedes arrastrar un .pk3 o .zip a esta ventana. Quien entre a tu servidor necesita tener el mismo contenido.");
    public virtual string NoSirven(int n) => Tr($"{n} no sirven aquí");
    public virtual string NotaBots => "";
    public virtual string DentroDeLaPartida => Tr("Debes estar dentro de la partida, no en el menú.");
    public virtual string ParaRecibir => Tr("Entra a la partida, cierra");

    // Mapa en vivo.
    public virtual bool PorPisos => false;
    public virtual string Otros => Tr("Bots");
    public virtual (string Color, string Texto)[] Leyenda => [("#5AAFFF", Tr("Aliados")), ("#FF5640", Tr("Eje")), ("#969187", Tr("Caído"))];
    public virtual string SinPosiciones => Tr("Este mapa o tu versión del juego trae otra lógica, que no dice dónde está cada jugador.");
    public virtual string SinNadie => "";
    public virtual string CuentaOtros(Punto[] puntos) => EnVivo.Cuantos(puntos.Count(p => p.Tipo == 'B'), Tr("bot"), Tr("bots"));
    public virtual string Equipo(int equipo) => equipo switch { 1 => Tr("Eje"), 2 => Tr("Aliados"), 3 => Tr("Mirando"), 0 => Tr("Sin equipo"), _ => "" };
    public virtual string Caido => Tr("caído, espera para reaparecer");
    protected virtual string[] Clases => [];
    public string Clase(Punto p) => p.Clase >= 0 && p.Clase < Clases.Length ? Clases[p.Clase] : "";
}
