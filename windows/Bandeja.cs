// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PanelCoop;

/// <summary>El icono junto al reloj. Solo usa funciones de Windows: el agente no carga nada de la ventana y ocupa poca memoria.</summary>
public sealed class Bandeja : IDisposable
{
    const int Aviso = 0x8001, Destruir = 0x10, FinSesion = 0x16, PideFin = 0x11, Refrescar = 0x8002;
    readonly WndProc alma; nint ventana, icono; readonly uint naceBarra = RegisterWindowMessage("TaskbarCreated"); string texto = "Panel RTCW"; readonly Queue<string> globos = [];
    /// <summary>Lo que sale al pulsar con el botón derecho. null es una raya.</summary>
    public Func<(string Texto, Action Hace)?[]> Menu = () => [];
    public Action Abrir = () => { };
    /// <summary>Windows se apaga o se cierra la sesión: hay que terminar antes de volver.</summary>
    public Action AlApagarse = () => { };

    public Bandeja() => alma = Atiende;

    /// <summary>Pone el icono y se queda atendiéndolo hasta que se llame a Cerrar. Va en el hilo principal.</summary>
    public void Correr()
    {
        var exe = Environment.ProcessPath!; var c = new WNDCLASS { Proc = Marshal.GetFunctionPointerForDelegate(alma), Instancia = GetModuleHandle(null), Nombre = "PanelRTCW.Agente" }; RegisterClass(ref c);
        // Ventana normal pero nunca visible: una "solo de mensajes" no se entera de que la barra de tareas volvió a nacer ni del apagado.
        ventana = CreateWindowEx(0x80, c.Nombre, "Panel RTCW - agente", 0, 0, 0, 0, 0, 0, 0, c.Instancia, 0);
        ExtractIconEx(exe, 0, 0, out icono, 1); Poner(0);
        while (GetMessage(out var m, 0, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); }
        Shell_NotifyIcon(2, ref Datos()); if (icono != 0) DestroyIcon(icono);
    }
    public void Cerrar() { if (ventana != 0) PostMessage(ventana, Destruir, 0, 0); }
    public void Decir(string t) { lock (globos) texto = t.Length > 120 ? t[..120] : t; if (ventana != 0) PostMessage(ventana, Refrescar, 0, 0); }
    /// <summary>Un aviso de Windows, abajo a la derecha.</summary>
    public void Globo(string t) { lock (globos) globos.Enqueue(t.Length > 250 ? t[..250] : t); if (ventana != 0) PostMessage(ventana, Refrescar, 1, 0); }

    NOTIFYICONDATA datos;
    ref NOTIFYICONDATA Datos() { datos = new() { Largo = Marshal.SizeOf<NOTIFYICONDATA>(), Ventana = ventana, Id = 1, Marcas = 1 | 2 | 4, Mensaje = Aviso, Icono = icono, Texto = "", Info = "", Titulo = "" }; lock (globos) datos.Texto = texto; return ref datos; }
    void Poner(int que) => Shell_NotifyIcon(que, ref Datos());

    nint Atiende(nint h, uint m, nint w, nint l)
    {
        if (m == naceBarra) { Poner(0); return 0; }      // el explorador se reinició
        switch (m)
        {
            case Refrescar:
                if (w == 0) Poner(1);
                else while (true) { string t; lock (globos) if (!globos.TryDequeue(out t!)) break; ref var d = ref Datos(); d.Marcas |= 0x10; d.Info = t; d.Titulo = "Panel RTCW"; d.InfoMarcas = 1; Shell_NotifyIcon(1, ref d); }
                return 0;
            case Aviso when (int)l is 0x202 or 0x405: Abrir(); return 0;      // clic, o clic en el aviso
            case Aviso when (int)l == 0x205: Mostrar(); return 0;
            case PideFin: return 1;
            case FinSesion: if (w != 0) AlApagarse(); return 0;
            case Destruir: DestroyWindow(h); return 0;
            case 2: PostQuitMessage(0); return 0;
        }
        return DefWindowProc(h, m, w, l);
    }
    void Mostrar()
    {
        var cosas = Menu(); var menu = CreatePopupMenu();
        for (int i = 0; i < cosas.Length; i++) AppendMenu(menu, cosas[i] == null ? 0x800 : 0, i + 1, cosas[i]?.Texto);
        GetCursorPos(out var p); SetForegroundWindow(ventana); int k = TrackPopupMenuEx(menu, 0x100 | 0x80, p.X, p.Y, ventana, 0); DestroyMenu(menu);
        if (k > 0) cosas[k - 1]?.Hace();
    }
    public void Dispose() => Cerrar();

    // ---------- empezar con Windows ----------

    const string Clave = @"Software\Microsoft\Windows\CurrentVersion\Run", Nombre = "PanelRTCW";
    /// <summary>Que el agente se abra al iniciar sesión. Solo para este usuario.</summary>
    public static bool ConWindows
    {
        get { try { using var k = Registry.CurrentUser.OpenSubKey(Clave); return k?.GetValue(Nombre) is string s && s == Linea; } catch (Exception e) when (e is IOException or System.Security.SecurityException or UnauthorizedAccessException) { return false; } }
        set { using var k = Registry.CurrentUser.CreateSubKey(Clave); if (value) k.SetValue(Nombre, Linea); else k.DeleteValue(Nombre, false); }
    }
    static string Linea => $"\"{Environment.ProcessPath}\" --agente --inicio";

    delegate nint WndProc(nint h, uint m, nint w, nint l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint Estilo; public nint Proc; public int A, B; public nint Instancia, Icono, Cursor, Fondo; public string? Menu; public string Nombre; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint H; public uint M; public nint W, L; public uint T; public POINT P; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int Largo; public nint Ventana; public int Id, Marcas, Mensaje; public nint Icono; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Texto; public int Estado, MascaraEstado;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Titulo; public int InfoMarcas; public Guid Guia; public nint IconoGlobo;
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")] static extern bool Shell_NotifyIcon(int que, ref NOTIFYICONDATA d);
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "ExtractIconExW")] static extern int ExtractIconEx(string f, int i, nint grande, out nint chico, int n);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW")] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")] static extern nint CreateWindowEx(int ex, string clase, string titulo, int estilo, int x, int y, int w, int h, nint padre, nint menu, nint inst, nint nada);
    [DllImport("user32", EntryPoint = "DefWindowProcW")] static extern nint DefWindowProc(nint h, uint m, nint w, nint l);
    [DllImport("user32", EntryPoint = "GetMessageW")] static extern int GetMessage(out MSG m, nint h, uint a, uint b);
    [DllImport("user32")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32", EntryPoint = "DispatchMessageW")] static extern nint DispatchMessage(ref MSG m);
    [DllImport("user32", EntryPoint = "PostMessageW")] static extern bool PostMessage(nint h, uint m, nint w, nint l);
    [DllImport("user32")] static extern void PostQuitMessage(int c);
    [DllImport("user32")] static extern bool DestroyWindow(nint h);
    [DllImport("user32")] static extern bool DestroyIcon(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")] static extern uint RegisterWindowMessage(string s);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint m);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")] static extern bool AppendMenu(nint m, int marcas, nint id, string? t);
    [DllImport("user32")] static extern int TrackPopupMenuEx(nint m, int marcas, int x, int y, nint h, nint nada);
    [DllImport("user32")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")] static extern nint GetModuleHandle(string? n);
}
