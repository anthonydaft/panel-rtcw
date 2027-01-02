// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.IO;

namespace PanelCoop;

/// <summary>El mismo .exe es la ventana o, con --agente, el programa que lleva los servidores y se queda junto al reloj.</summary>
static class Programa
{
    [STAThread]
    static void Main(string[] args)
    {
        // El núcleo no conoce Windows ni los juegos: se los da el programa, antes que nada.
        Plataforma.Actual = new PlataformaWindows(); Juegos.Registrar(); Sonidos.Sonar = PlataformaWindows.Tocar;
        if (args.Contains("--agente")) { LlevarAgente(args.Contains("--inicio")); return; }
        var app = new App(); app.InitializeComponent(); app.Run();
    }

    public static void Anotar(object error)
    {
        // Un fallo que se repite sin parar no debe llenar el disco.
        try { var f = Path.Combine(Rutas.Datos, "errores.log"); if (File.Exists(f) && new FileInfo(f).Length > 1_000_000) File.Move(f, f + ".1", true); File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {error}\n\n"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Abre el agente en su propio proceso; sigue aunque la ventana se cierre.</summary>
    public static bool AbrirAgente()
    {
        // Solo para pruebas: fuerza el camino de quien no puede abrir otro proceso.
        if (Environment.GetEnvironmentVariable("PANELRTCW_SIN_AGENTE") != null) return false;
        using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--agente") { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory }); return p != null;
    }
    static void AbrirVentana() { try { using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory }); } catch (System.ComponentModel.Win32Exception e) { Anotar(e); } }

    static void LlevarAgente(bool inicio)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Anotar(e.ExceptionObject); TaskScheduler.UnobservedTaskException += (_, e) => { Anotar(e.Exception); e.SetObserved(); };
        Directory.CreateDirectory(Rutas.Datos); Gestor.Releer();
        using var a = new Agente();
        // El anterior puede estar terminando de cerrarse. Si de verdad hay otro, este sobra.
        for (int i = 0; !a.Empezar(); i++) { if (i >= 15) return; Thread.Sleep(200); }
        var b = new Bandeja { Abrir = AbrirVentana };
        string Resumen() { var n = a.Gestor.Activos.Length; return n == 0 ? Tr("Panel RTCW: ningún servidor encendido") : n == 1 ? Tr("Panel RTCW: 1 servidor encendido") : Tr($"Panel RTCW: {n} servidores encendidos"); }
        a.Cambio += () => b.Decir(Resumen()); a.Gestor.Avisador.Globo += b.Globo; b.Decir(Resumen());
        b.Menu = () =>
        {
            var v = new List<(string, Action)?> { (Tr("Abrir el panel"), AbrirVentana), null };
            foreach (var s in a.Gestor.Activos) v.Add((Tr($"Detener {s.Nombre}"), () => _ = Callado(() => a.Gestor.Detener(s.Perfil, "bandeja"))));
            if (a.Gestor.Activos.Length > 0) v.Add(null);
            v.Add((a.Gestor.Activos.Length > 0 ? Tr("Detener todo y salir") : Tr("Salir"), () => _ = Task.Run(async () => { await Callado(() => a.Gestor.ApagarTodo("bandeja")); b.Cerrar(); }))); return [.. v];
        };
        // Windows da unos segundos: los servidores se cierran bien en vez de cortarse.
        b.AlApagarse = () => Task.Run(() => a.Gestor.ApagarTodo("windows")).Wait(4000);
        int antes = 0; a.Cambio += () => { int n = a.Ventanas, era = Interlocked.Exchange(ref antes, n); if (era > 0 && n == 0 && a.Gestor.Activos.Length > 0) b.Globo(Tr("Tus servidores siguen encendidos. Para volver al panel, pulsa el lobo que está junto al reloj (quizá tras la flecha ^).")); };
        _ = a.Acabado.ContinueWith(_ => b.Cerrar());
        if (inicio) _ = Task.Run(() => Callado(a.Gestor.AlInicio));
        b.Correr();
        // Si lo cierran por las buenas desde fuera, los servidores terminan bien igualmente.
        if (a.Gestor.Activos.Length > 0) Task.Run(() => a.Gestor.ApagarTodo("windows")).Wait(8000);
    }
    static async Task Callado(Func<Task> f) { try { await f(); } catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException) { } }
}
