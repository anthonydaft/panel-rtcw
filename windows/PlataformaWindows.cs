// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PanelCoop;

public sealed class PlataformaWindows : IPlataforma
{
    // ---------- archivos ----------

    public bool EnlaceDuro(string nuevo, string existente) => CreateHardLink(nuevo, existente, 0);
    public string RutaCorta(string ruta) { var corta = new char[1024]; int n = GetShortPathName(ruta, corta, corta.Length); return n > 0 ? new string(corta, 0, Math.Clamp(n, 0, corta.Length)) : ""; }
    public int Comparar(string a, string b) => StrCmpLogicalW(a, b);

    /// <summary>Protección de datos de Windows (DPAPI): solo lo lee el mismo usuario en el mismo PC.</summary>
    public byte[]? Proteger(byte[] datos, bool cifrar)
    {
        var fijo = GCHandle.Alloc(datos, GCHandleType.Pinned); var entra = new Bloque { Largo = datos.Length, Datos = fijo.AddrOfPinnedObject() }; var sale = new Bloque();
        try
        {
            // 1 = sin ventanas: si no se puede, falla y se explica.
            if (!(cifrar ? CryptProtectData(ref entra, "Panel RTCW", 0, 0, 0, 1, ref sale) : CryptUnprotectData(ref entra, 0, 0, 0, 0, 1, ref sale))) return null;
            var r = new byte[sale.Largo]; Marshal.Copy(sale.Datos, r, 0, r.Length); return r;
        }
        finally { fijo.Free(); if (sale.Datos != 0) LocalFree(sale.Datos); }
    }

    // ---------- dónde están los juegos ----------

    public IEnumerable<string> Bibliotecas()
    {
        string? steam = null;
        try { steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string; }
        catch (Exception e) when (e is IOException or System.Security.SecurityException) { }
        if (string.IsNullOrEmpty(steam)) yield break;
        steam = Path.GetFullPath(steam); yield return steam;
        foreach (var b in Rutas.LeerBibliotecas(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))) yield return b;
    }

    public IEnumerable<string> Instalados()
    {
        var r = new List<string>();
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
            foreach (var n in k?.GetSubKeyNames() ?? []) { using var j = k!.OpenSubKey(n); if (j?.GetValue("path") is string p && Path.IsPathRooted(p)) r.Add(p); }
        }
        catch (Exception e) when (e is IOException or System.Security.SecurityException or UnauthorizedAccessException) { }
        return r;
    }

    public IEnumerable<string> CarpetasDeProgramas() => new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(Environment.GetFolderPath);

    // ---------- procesos ----------

    /// <summary>Si el panel se cierra de golpe, Windows cierra también los servidores ocultos.</summary>
    sealed class Trabajo : IGrupo
    {
        readonly IntPtr trabajo;
        public Trabajo()
        {
            trabajo = CreateJobObject(IntPtr.Zero, null);
            var info = new byte[144];                       // JOBOBJECT_EXTENDED_LIMIT_INFORMATION (x64)
            BitConverter.GetBytes(0x2000).CopyTo(info, 16); // KILL_ON_JOB_CLOSE
            SetInformationJobObject(trabajo, 9, info, info.Length);
        }
        public void Agregar(Process p) => AssignProcessToJobObject(trabajo, p.Handle);
        public void Dispose() => CloseHandle(trabajo);
    }
    public IGrupo NuevoGrupo() => new Trabajo();

    static readonly Lock consola = new();

    /// <summary>Escribe la orden y espera a que el motor la lea: si llegan dos juntas, descarta la segunda.</summary>
    public void EscribirEnConsola(Process p, string orden)
    {
        lock (consola)
        {
            if (!AttachConsole(p.Id)) throw new Win32Exception();
            try
            {
                var h = CreateFile("CONIN$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == -1) throw new Win32Exception();
                try
                {
                    var texto = orden + "\r";
                    var r = new INPUT_RECORD[texto.Length];
                    for (int i = 0; i < r.Length; i++)
                        r[i] = new() { Tipo = 1, Abajo = 1, Repite = 1, Tecla = (ushort)(texto[i] == '\r' ? 13 : 0), Letra = texto[i] };
                    if (!WriteConsoleInput(h, r, r.Length, out _)) throw new Win32Exception();
                    var t = Stopwatch.StartNew();
                    while (t.ElapsedMilliseconds < 6000 && GetNumberOfConsoleInputEvents(h, out var quedan) && quedan > 0) Thread.Sleep(15);
                    Thread.Sleep(60);
                }
                finally { CloseHandle(h); }
            }
            finally { FreeConsole(); }
        }
    }

    public void AlternarConsola(Process p)
    {
        lock (consola)
        {
            if (!AttachConsole(p.Id)) return;
            var h = GetConsoleWindow();
            FreeConsole();
            ShowWindow(h, IsWindowVisible(h) ? 0 : 5);
        }
    }

    // ---------- ventanas ----------

    public void Ocultar(int pid) => EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var d); if (d == pid && IsWindowVisible(h)) ShowWindow(h, 0); return true; }, 0);

    public async Task Pulsar(int pid, int tecla, int codigo)
    {
        List<IntPtr> v = [];
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var d); if (d == pid && IsWindowVisible(h)) v.Add(h); return true; }, 0);
        foreach (var h in v) PostMessage(h, 0x100, tecla, 1 | codigo << 16);
        await Task.Delay(60);
        foreach (var h in v) PostMessage(h, 0x101, tecla, unchecked((nint)(int)(0xC0000001 | (uint)codigo << 16)));
    }

    /// <summary>Toca un WAV que ya está en memoria fija, sin esperar; null calla lo que suene.</summary>
    public static bool Tocar(byte[]? wav) => wav == null ? PlaySound(0, 0, 0) : PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(wav, 0), 0, 0x0007);   // memoria, sin esperar, sin pitido de Windows

    // ---------- funciones de Windows ----------

    [StructLayout(LayoutKind.Sequential)] struct Bloque { public int Largo; public nint Datos; }
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    struct INPUT_RECORD
    {
        [FieldOffset(0)] public ushort Tipo;
        [FieldOffset(4)] public int Abajo;
        [FieldOffset(8)] public ushort Repite;
        [FieldOffset(10)] public ushort Tecla;
        [FieldOffset(12)] public ushort Codigo;
        [FieldOffset(14)] public ushort Letra;
        [FieldOffset(16)] public uint Control;
    }
    delegate bool Ver(IntPtr h, IntPtr l);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string nuevo, string existente, IntPtr nada);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string larga, [Out] char[] corta, int n);
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    [DllImport("crypt32", CharSet = CharSet.Unicode)] static extern bool CryptProtectData(ref Bloque entra, string que, nint sal, nint nada, nint aviso, int modo, ref Bloque sale);
    [DllImport("crypt32", CharSet = CharSet.Unicode)] static extern bool CryptUnprotectData(ref Bloque entra, nint que, nint sal, nint nada, nint aviso, int modo, ref Bloque sale);
    [DllImport("kernel32")] static extern nint LocalFree(nint m);
    [DllImport("kernel32", SetLastError = true)] static extern bool AttachConsole(int pid);
    [DllImport("kernel32", SetLastError = true)] static extern bool FreeConsole();
    [DllImport("kernel32")] static extern IntPtr GetConsoleWindow();
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string n, uint a, uint s, IntPtr p, uint d, uint f, IntPtr t);
    [DllImport("kernel32", EntryPoint = "WriteConsoleInputW", SetLastError = true)] static extern bool WriteConsoleInput(IntPtr h, [In] INPUT_RECORD[] r, int n, out int escritos);
    [DllImport("kernel32", SetLastError = true)] static extern bool GetNumberOfConsoleInputEvents(IntPtr h, out int n);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string? n);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr j, int c, byte[] i, int l);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool EnumWindows(Ver f, IntPtr l);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32", EntryPoint = "PostMessageW")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("winmm", EntryPoint = "PlaySoundW")] static extern bool PlaySound(IntPtr sonido, IntPtr modulo, uint como);
}
