// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Runtime.InteropServices;
using System.Windows;

namespace PanelCoop;

public partial class App : Application
{
    static Mutex? unico;

    public App()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            Anotar(e.Exception);
            MessageBox.Show(e.Exception.Message + "\n\nQuedó anotado en errores.log.", "Panel RTCW - error");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Anotar(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { Anotar(e.Exception); e.SetObserved(); };
    }

    static void Anotar(object error)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(Rutas.Datos, "errores.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {error}\n\n"); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        System.IO.Directory.CreateDirectory(Rutas.Datos);
        // Dos paneles a la vez se pisarían los perfiles: el segundo trae al frente al primero.
        unico = new Mutex(true, "PanelRTCW-" + Rutas.Datos.ToLowerInvariant().GetHashCodeEstable(), out var primero);
        if (!primero)
        {
            // Si el .exe se actualizó mientras el panel seguía abierto, traerlo al frente mostraría la versión vieja.
            var vieja = System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).Any(EsVieja);
            if (vieja) MessageBox.Show("Tienes abierta una versión anterior del panel.\n\nCiérrala y vuelve a abrir este para usar la nueva.", "Panel RTCW - versión nueva", MessageBoxButton.OK, MessageBoxImage.Information);
            var h = FindWindow(null, "Panel RTCW");
            if (h != 0) { ShowWindow(h, 9); SetForegroundWindow(h); }
            Environment.Exit(0);
        }
        base.OnStartup(e);
    }

    static bool EsVieja(System.Diagnostics.Process p)
    {
        try
        {
            return p.Id != Environment.ProcessId && p.StartTime < System.IO.File.GetLastWriteTime(Environment.ProcessPath!)
                && string.Equals(System.IO.Path.GetDirectoryName(p.MainModule?.FileName), System.IO.Path.GetDirectoryName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? clase, string titulo);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
}

static class Texto
{
    /// <summary>string.GetHashCode cambia en cada ejecución; este no.</summary>
    public static string GetHashCodeEstable(this string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)))[..16];
}
