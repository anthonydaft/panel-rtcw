// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
// Se compila con el csc.exe que trae Windows (C# 5) para que el instalador funcione sin instalar nada antes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

[assembly: AssemblyTitle("Panel RTCW - Instalador")]
[assembly: AssemblyProduct("Panel RTCW")]
[assembly: AssemblyCompany("Anthonydaft")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Anthonydaft. GPL-3.0-or-later")]
[assembly: AssemblyVersion("2.7.0.0")]
[assembly: AssemblyFileVersion("2.7.0.0")]

class Problema : Exception { public Problema(string m) : base(m) { } }

/// <summary>Instala, actualiza y quita el panel. Solo para el usuario actual: no necesita permisos de administrador.</summary>
static class Motor
{
    public const string Version = "2.7.0", Nombre = "Panel RTCW", Exe = "PanelRTCW.exe", Quitador = "Desinstalar.exe", Marca = "instalado.txt", Lista = "archivos.txt", Habla = "idioma.txt";
    const string Clave = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PanelRTCW";

    /// <summary>El idioma con el que se instaló; si no, el de Windows. El panel empieza con el mismo.</summary>
    public static bool Ingles = Elegido() != "es";
    static string Elegido()
    {
        var ya = Instalado();
        foreach (var d in new[] { Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), ya == null ? null : ya[0] }.Where(d => d != null))
            try { var f = Path.Combine(d, Habla); if (File.Exists(f)) return File.ReadAllText(f).Trim(); } catch (Exception) { }
        if (ya != null) return "es";      // las versiones anteriores solo estaban en español
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    }
    public static string T(string es, string en) { return Ingles ? en : es; }

    static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
    public static string Datos { get { return Path.Combine(Local, Nombre); } }
    static string AccesoMenu { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Nombre + ".lnk"); } }
    static string AccesoEscritorio { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Nombre + ".lnk"); } }

    public static Stream Recurso(string n) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(n); }
    public static bool EsInstalador { get { return Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("carga.zip"); } }

    /// <summary>Carpeta y versión ya instaladas, o null.</summary>
    public static string[] Instalado()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Clave))
        {
            var d = k == null ? null : k.GetValue("InstallLocation") as string;
            return d != null && File.Exists(Path.Combine(d, Marca)) ? new[] { d, k.GetValue("DisplayVersion") as string ?? "" } : null;
        }
    }
    public static string CarpetaPorDefecto() { var i = Instalado(); return i != null ? i[0] : Path.Combine(Local, "Programs", Nombre); }

    public static long Tamano()
    {
        using (var s = Recurso("carga.zip")) using (var z = new ZipArchive(s)) return z.Entries.Sum(e => e.Length);
    }

    /// <summary>Comprueba la carpeta elegida y devuelve la que se usará de verdad.</summary>
    public static string Validar(string dir)
    {
        dir = (dir ?? "").Trim().Trim('"');
        try { if (!Path.IsPathRooted(dir) || dir.StartsWith(@"\\")) throw new Problema(T("Elige una carpeta de tu PC, por ejemplo C:\\Programas\\Panel RTCW.", "Choose a folder on your PC, for example C:\\Programs\\Panel RTCW.")); dir = Path.GetFullPath(dir).TrimEnd('\\'); }
        catch (ArgumentException) { throw new Problema(T("Esa ruta tiene símbolos que Windows no admite.", "That path has characters Windows does not allow.")); }
        catch (NotSupportedException) { throw new Problema(T("Esa ruta tiene símbolos que Windows no admite.", "That path has characters Windows does not allow.")); }
        catch (PathTooLongException) { throw new Problema(T("Esa ruta es demasiado larga.", "That path is too long.")); }
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if ((dir + "\\").StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase)) throw new Problema(T("No se puede instalar dentro de la carpeta de Windows.", "It cannot be installed inside the Windows folder."));
        // En una carpeta con otras cosas dentro se crea una propia: así desinstalar nunca toca lo que no es suyo.
        bool raiz = Path.GetPathRoot(dir + "\\").TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase);
        if (raiz || Directory.Exists(dir) && !File.Exists(Path.Combine(dir, Marca)) && Directory.EnumerateFileSystemEntries(dir).Any())
        {
            dir = Path.Combine(raiz ? dir + "\\" : dir, Nombre);
            if (Directory.Exists(dir) && !File.Exists(Path.Combine(dir, Marca)) && Directory.EnumerateFileSystemEntries(dir).Any()) throw new Problema(T("Ya existe una carpeta \"", "There is already a folder \"") + dir + T("\" con otras cosas dentro. Elige otra.", "\" with other things inside. Choose another one."));
        }
        return dir;
    }

    public static string Instalar(string dir, bool escritorio, Action<int, string> avance)
    {
        dir = Validar(dir);
        AvisarSiAbierto(dir);
        var puestos = new List<string>();
        try
        {
            Directory.CreateDirectory(dir);
            var disco = new DriveInfo(Path.GetPathRoot(dir));
            if (disco.AvailableFreeSpace < Tamano() + 100000000L) throw new Problema(T("No hay espacio suficiente en el disco ", "Not enough space on disk ") + disco.Name + ".");
            using (var s = Recurso("carga.zip")) using (var z = new ZipArchive(s))
            {
                long total = Math.Max(1, z.Entries.Sum(e => e.Length)), van = 0;
                foreach (var e in z.Entries)
                {
                    avance((int)(van * 90 / total), T("Copiando ", "Copying ") + e.Name);
                    // Primero con otro nombre: si algo falla a mitad, la versión anterior sigue entera.
                    using (var o = e.Open()) using (var f = File.Create(Path.Combine(dir, e.Name + ".nuevo")))
                    {
                        puestos.Add(e.Name);
                        var b = new byte[1 << 20]; int n; while ((n = o.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, n); van += n; avance((int)(van * 90 / total), T("Copiando ", "Copying ") + e.Name); }
                    }
                }
            }
            foreach (var n in puestos) { var a = Path.Combine(dir, n); Borrar(a); File.Move(a + ".nuevo", a); }
            File.WriteAllText(Path.Combine(dir, Marca), Nombre + " " + Version + "\r\n" + T("Esta marca indica que el programa se instaló: sus datos están en", "This mark means the program was installed: its data is in") + " %LOCALAPPDATA%\\" + Nombre + "\r\n", Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, Habla), Ingles ? "en" : "es"); puestos.Add(Habla);
            File.WriteAllLines(Path.Combine(dir, Lista), puestos.ToArray(), Encoding.UTF8);

            avance(93, T("Creando accesos directos", "Creating shortcuts"));
            Directory.CreateDirectory(Datos);
            Acceso(AccesoMenu, dir);
            if (escritorio) Acceso(AccesoEscritorio, dir); else if (File.Exists(AccesoEscritorio)) File.Delete(AccesoEscritorio);

            avance(97, T("Registrando el programa", "Registering the program"));
            using (var k = Registry.CurrentUser.CreateSubKey(Clave))
            {
                k.SetValue("DisplayName", Nombre); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Anthonydaft");
                k.SetValue("InstallLocation", dir); k.SetValue("DisplayIcon", Path.Combine(dir, Exe)); k.SetValue("Comments", T("Software libre (GPL-3.0-or-later)", "Free software (GPL-3.0-or-later)"));
                k.SetValue("UninstallString", "\"" + Path.Combine(dir, Quitador) + "\""); k.SetValue("QuietUninstallString", "\"" + Path.Combine(dir, Quitador) + "\" /silencioso");
                k.SetValue("EstimatedSize", (int)(puestos.Sum(n => new FileInfo(Path.Combine(dir, n)).Length) / 1024), RegistryValueKind.DWord); k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            avance(100, T("Listo", "Done"));
            return dir;
        }
        catch (UnauthorizedAccessException) { throw new Problema(T("Windows no permite escribir en esa carpeta. Elige otra, como la que se propone al empezar.", "Windows does not allow writing to that folder. Choose another one, such as the one suggested at the start.")); }
        catch (IOException e) { throw new Problema(T("No se pudo copiar: ", "Could not copy: ") + e.Message); }
        finally { foreach (var n in puestos) try { File.Delete(Path.Combine(dir, n + ".nuevo")); } catch (Exception) { } }
    }

    static void AvisarSiAbierto(string dir)
    {
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)))
            using (p)
            {
                string ruta = null; try { ruta = p.MainModule.FileName; } catch (Exception) { }
                if (ruta == null || ruta.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) 
                {
                    // Sin ventana es el programa que lleva los servidores: si no tiene nada que hacer, se cierra solo en unos segundos.
                    if (p.MainWindowHandle != IntPtr.Zero) throw new Problema(T("El panel está abierto. Ciérralo y vuelve a intentarlo.", "The panel is open. Close it and try again."));
                    if (!p.WaitForExit(12000)) throw new Problema(T("El panel sigue en marcha junto al reloj, con servidores encendidos o tareas programadas. Pulsa el lobo con el botón derecho, elige Salir y vuelve a intentarlo.", "The panel is still running next to the clock, with servers on or scheduled tasks. Right-click the wolf, choose Exit and try again."));
                }
            }
        // Recién cerrado, Windows (o el antivirus) retiene el archivo unos segundos. Se comprueba antes de tocar nada.
        var exe = Path.Combine(dir, Exe);
        for (int i = 0; File.Exists(exe); i++)
            try { using (File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) break; }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                if (i >= 40) throw new Problema(T("Otro programa está usando el panel. Espera un momento y vuelve a intentarlo.", "Another program is using the panel. Wait a moment and try again."));
                System.Threading.Thread.Sleep(300);
            }
    }

    static void Acceso(string lnk, string dir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnk));
        var t = Type.GetTypeFromProgID("WScript.Shell"); var sh = Activator.CreateInstance(t);
        var a = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
        Action<string, object> pon = (n, v) => a.GetType().InvokeMember(n, BindingFlags.SetProperty, null, a, new[] { v });
        pon("TargetPath", Path.Combine(dir, Exe)); pon("WorkingDirectory", dir); pon("Description", T("Administra tus servidores de RealRTCW, RTCW y Enemy Territory", "Manage your RealRTCW, RTCW and Enemy Territory servers"));
        a.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, a, null);
    }

    // ---------- quitar ----------

    public static void Quitar(string dir, bool todo, Action<int, string> avance)
    {
        dir = Path.GetFullPath(dir).TrimEnd('\\');
        if (!File.Exists(Path.Combine(dir, Marca)) || !File.Exists(Path.Combine(dir, Lista))) throw new Problema(T("No encuentro una instalación de ", "I cannot find an installation of ") + Nombre + T(" en ", " in ") + dir + ".");
        AvisarSiAbierto(dir);
        try
        {
            avance(10, T("Quitando el programa", "Removing the program"));
            // Solo se borra lo que puso el instalador, por su nombre.
            // El desinstalador y sus listas van al final: si algo falla, se puede volver a intentar.
            var suyos = File.ReadAllLines(Path.Combine(dir, Lista)).Select(x => Path.GetFileName(x.Trim())).Where(x => x != "" && x != Quitador);
            foreach (var n in suyos.Concat(new[] { Quitador, Lista, Marca })) Borrar(Path.Combine(dir, n));
            if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);

            avance(50, T("Quitando accesos directos", "Removing shortcuts"));
            Borrar(AccesoMenu); Borrar(AccesoEscritorio);
            Registry.CurrentUser.DeleteSubKeyTree(Clave, false);
            using (var r = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) if (r != null) r.DeleteValue("PanelRTCW", false);

            avance(70, T("Quitando archivos temporales del servidor", "Removing temporary server files"));
            string coop = "", mp = "", et = "", json = Path.Combine(Datos, "perfiles.json");
            if (File.Exists(json)) { var t = File.ReadAllText(json); coop = DeJson(t, "CarpetaCoop"); mp = DeJson(t, "CarpetaMp"); et = DeJson(t, "CarpetaEt"); }
            Carpeta(Path.Combine(Datos, "biblioteca")); Carpeta(Path.Combine(Datos, "etlegacy"));
            // Cada servidor extra tiene su carpeta: servidor_mp_2, servidor_mp_3...
            foreach (var r in new[] { Datos, mp }.Where(r => r != "" && Path.IsPathRooted(r) && Directory.Exists(r)))
                foreach (var c in Directory.GetDirectories(r, "servidor_*").Where(c => Regex.IsMatch(Path.GetFileName(c), @"^servidor_(mp|et)(_\d+)?$"))) Carpeta(c);
            if (coop != "") { var b = Path.Combine(Path.GetDirectoryName(coop.TrimEnd('\\')) ?? "", "PanelRTCW"); if (Path.IsPathRooted(b)) Carpeta(b); if (Path.IsPathRooted(coop)) Carpeta(Path.Combine(coop, "PanelRTCW")); }
            foreach (var c in new[] { coop == "" ? "" : Path.Combine(coop, "coopmain"), mp == "" ? "" : Path.Combine(mp, "Main"), et == "" ? "" : Path.Combine(et, "etmain"), et == "" ? "" : Path.Combine(et, "legacy") }.Where(c => c != ""))
                foreach (var n in new[] { "panel_coop.cfg", "panel_juego.cfg", "panel_orden.cfg" }) Borrar(Path.Combine(c, n));
            if (todo) Carpeta(Datos); else if (Directory.Exists(Datos) && !Directory.EnumerateFileSystemEntries(Datos).Any()) Directory.Delete(Datos);
            avance(100, T("Listo", "Done"));
        }
        catch (UnauthorizedAccessException e) { throw new Problema(T("Windows no dejó borrar un archivo: ", "Windows did not allow deleting a file: ") + e.Message); }
        catch (IOException e) { throw new Problema(T("Un archivo está en uso: ", "A file is in use: ") + e.Message); }
    }
    static string DeJson(string t, string k) { var m = Regex.Match(t, "\"" + k + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); return m.Success ? Regex.Unescape(m.Groups[1].Value) : ""; }
    static void Borrar(string f)
    {
        for (int i = 0; File.Exists(f); i++)
            try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); return; }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException) || i >= 20) throw; System.Threading.Thread.Sleep(250); }
    }
    /// <summary>Borra una carpeta sin seguir accesos directos a otras: quita el acceso, no lo que hay al otro lado.</summary>
    static void Carpeta(string c)
    {
        if (!Directory.Exists(c)) return;
        if ((File.GetAttributes(c) & FileAttributes.ReparsePoint) != 0) { Directory.Delete(c, false); return; }
        foreach (var f in Directory.GetFiles(c)) Borrar(f);
        foreach (var d in Directory.GetDirectories(c)) Carpeta(d);
        Directory.Delete(c, false);
    }

    // ---------- juegos ----------

    /// <summary>Dónde está cada juego según Steam, para tranquilizar antes de instalar. null si no aparece.</summary>
    public static string BuscarJuego(string relativa, string prueba)
    {
        try
        {
            var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; if (string.IsNullOrEmpty(steam)) return null;
            var bases = new List<string> { Path.GetFullPath(steam) }; var vdf = Path.Combine(bases[0], "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf)) bases.AddRange(Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
            return bases.Select(b => Path.Combine(b, "steamapps", "common", relativa)).FirstOrDefault(d => File.Exists(Path.Combine(d, prueba)));
        }
        catch (Exception) { return null; }
    }
}
