// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>El núcleo no conoce Windows ni ningún juego, y añadir uno no obliga a tocarlo.</summary>
static class PruebasNucleo
{
    public static void Logica(Action<string, bool, string?> ok)
    {
        var nucleo = typeof(Edicion).Assembly; var usa = nucleo.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        var llamadas = nucleo.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).Where(m => m.Attributes.HasFlag(MethodAttributes.PinvokeImpl)).Select(m => m.Name).ToList();
        ok("núcleo: sin llamadas a Windows", llamadas.Count == 0 && !usa.Any(a => a == "Microsoft.Win32.Registry" || a.StartsWith("Panel") || a.StartsWith("Presentation")), string.Join(", ", llamadas.Concat(usa)));
        ok("juegos: tampoco dependen de Windows", !typeof(Juegos).Assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("Microsoft.Win32") || a.Name.Contains("Windows")), null);
        // Con el código a mano se mira también que no se cuele el nombre de un juego.
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "nucleo")) && Directory.Exists(Path.Combine(d.FullName, "juegos")))
            {
                var nombres = new Regex(@"realrtcw|rtcwcoop|\bmultijugador|enemy territory|territorio\b|et: legacy|etlegacy|cuchill|torret|coopmain|etmain|omni-bot|qagame", RegexOptions.IgnoreCase);
                var malos = Directory.GetFiles(Path.Combine(d.FullName, "nucleo"), "*.cs").SelectMany(f => File.ReadLines(f).Select((l, i) => (F: Path.GetFileName(f), N: i + 1, L: l))).Where(x => nombres.IsMatch(x.L)).Select(x => $"{x.F}:{x.N}").ToList();
                ok("núcleo: no nombra ningún juego", malos.Count == 0, string.Join(", ", malos)); break;
            }

        var antes = Datos.Carpeta; var dir = Path.Combine(Path.GetTempPath(), "PanelNucleo"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(Path.Combine(dir, "juego", "base")); Datos.Carpeta = dir;
        try
        {
            using (var z = ZipFile.Open(Path.Combine(dir, "juego", "base", "nuevo.pk3"), ZipArchiveMode.Create)) foreach (var n in new[] { "maps/arena9.bsp", "maps/arena9.aas", "maps/sin.bsp" }) z.CreateEntry(n);
            var x = new Inventado(Path.Combine(dir, "juego")); Edicion.Registrar([.. Edicion.Todas, x]);
            var d = Datos.Cargar(); var p = d.Perfiles.FirstOrDefault(p => p.Ed == x);
            ok("un juego nuevo: estrena su perfil y se guarda", p is { Nombre: "Inventado", Mapa: "uno" } && d.Perfiles.Any(p => p.Ed == Juegos.Coop), null);
            d.AjustesDe(x)["cg_algo"] = "1"; d.Guardar(); var otra = Datos.Cargar(); ok("un juego nuevo: sus ajustes viajan con los demás", otra.AjustesDe(x).GetValueOrDefault("cg_algo") == "1" && otra.Perfiles.Count == d.Perfiles.Count, null);
            var h = Contenido.Buscar(d, x); ok("un juego nuevo: decide qué mapas valen", h.Mapas is [{ Id: "arena9" }] && h.Paquetes is [{ Individuales: 1 }], string.Join(",", h.Mapas.Select(m => m.Id)));
            var cfg = p!.GenerarCfg(); ok("un juego nuevo: su .cfg", cfg.Contains("set sv_hostname") && cfg.Contains("set solo_suyo \"1\"") && !cfg.Contains("Knife", StringComparison.OrdinalIgnoreCase), cfg);
            var n2 = Lugares.Nuevo("Otro", x, d.Perfiles); ok("un juego nuevo: un segundo servidor con otro puerto y otra carpeta", n2.Valor("net_port") != p.Valor("net_port") && x.CarpetaPropia(Path.Combine(dir, "juego"), 2) != x.CarpetaPropia(Path.Combine(dir, "juego"), 0), n2.Valor("net_port"));
            var (imp, _) = Compartido.Importar(Compartido.Exportar(p), []); ok("un juego nuevo: se comparte su perfil", imp.Ed == x, null);
            ok("un juego nuevo: copia de seguridad", Respaldos.Abrir(Respaldos.Crear(d, Respaldos.Manual)).Perfiles.Any(p => p.Ed == x), null);
        }
        finally { Juegos.Registrar(); Datos.Carpeta = antes; Directory.Delete(dir, true); }
    }

    /// <summary>Lo mínimo que hay que escribir para un juego.</summary>
    sealed class Inventado : Edicion
    {
        readonly string donde;
        public Inventado(string donde)
        {
            this.donde = donde; Id = "zz"; Nombre = Etiqueta = "Inventado"; ExeServidor = "servidor.exe"; ExeCliente = "juego.exe"; Principal = Docs = DocsPrincipal = "base"; CfgUsuario = "c.cfg"; CfgServidor = "panel.cfg"; Registro = "r.log";
            MapaInicial = "uno"; CarpetaServidor = "servidor_zz"; ClaveAjustes = "JuegoZz"; ClaveTeclas = "TeclasZz"; Mapas = [new("uno", "Uno", "")]; Paginas = ["Servidores", "Partida"];
            Opciones = [.. Juegos.Mp.Opciones.Where(o => o.Cvar is "sv_hostname" or "net_port" or "sv_maxclients" or "g_password" or "rconPassword" or "dedicated")];
        }
        public override string Carpeta(Datos d) => donde;
        public override IEnumerable<string> CarpetasDeMapas(Mapa m, string carpeta, string juego) => [Path.Combine(carpeta, "base")];
        public override void Buscar(Datos d, Buscador b) => b.Grupo("Suyos", "", "", donde, Path.Combine(donde, "base"));
        public override bool ValeMapa(MapaHallado m) => m.Trae(".aas");
        public override (string, string, string[], string[]) Imprescindibles(string carpeta, string juego) => (carpeta, juego, [], []);
        public override string DestinoContenido(Datos d) => Path.Combine(donde, "base");
        public override void Preparar(Arranque a) { }
        public override string CfgPropio(Perfil p) => "set solo_suyo \"1\"\r\n";
        public override Lanzamiento Lanzar(Datos d, IServidor s) => new(null, donde, ExeCliente);
        public override IEnumerable<(Perfil, string)> DeSerie(Datos d) => [(new Perfil { Nombre = "Inventado", Edicion = Id, Mapa = "uno" }, " 2")];
    }
}
