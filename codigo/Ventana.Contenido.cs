// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PanelCoop;

/// <summary>Contenido añadido por el administrador: detección automática, página propia e instalación.</summary>
public partial class Ventana
{
    readonly List<FileSystemWatcher> vigias = [];
    readonly DispatcherTimer reposo = new() { Interval = TimeSpan.FromSeconds(2) };
    List<Paquete> paquetes = [];
    HashSet<string> nuevos = [];
    int sinVer;
    Task busqueda = Task.CompletedTask;
    string grupoMapas = "";

    static string Clave(Edicion ed, Mapa m) => $"{ed.Id}|{Path.GetFileName(m.Raiz)}|{m.Mod}|{m.Id}".ToLowerInvariant();

    /// <summary>Revisa las carpetas y vuelve a mirar cada vez que llega, cambia o se borra un .pk3.</summary>
    void VigilarContenido()
    {
        Servidor.CarpetaBiblioteca = Rutas.Biblioteca(Edicion.Todas.Select(e => e.JuntoABiblioteca(datos)).FirstOrDefault(c => c != null) ?? "");
        foreach (var v in vigias) v.Dispose();
        vigias.Clear();
        foreach (var c in Contenido.Vigiladas(datos, Ed))
            try
            {
                var v = new FileSystemWatcher(c) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName };
                void Algo(object s, FileSystemEventArgs e)
                {
                    if (!e.FullPath.Contains(".pk3", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(e.FullPath) || e.FullPath.Contains(@"\PanelCoop\", StringComparison.OrdinalIgnoreCase) || e.FullPath.Contains(@"\PanelRTCW\", StringComparison.OrdinalIgnoreCase)) return;
                    // Espera a que se calme: una descarga grande avisa cientos de veces.
                    Dispatcher.BeginInvoke(() => { reposo.Stop(); reposo.Start(); });
                }
                v.Created += Algo; v.Changed += Algo; v.Deleted += Algo; v.Renamed += (s, e) => Algo(s, e);
                v.EnableRaisingEvents = true; vigias.Add(v);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        busqueda = BuscarContenido(true);
    }

    async Task BuscarContenido(bool primera = false)
    {
        var ed = Ed;
        var h = await Task.Run(() => Contenido.Buscar(datos, ed));
        if (ed != Ed) return;
        var antes = mapas.Select(m => Clave(ed, m)).ToHashSet();
        mapas = [.. ed.Mapas, .. h.Mapas]; paquetes = h.Paquetes;
        var recien = h.Mapas.Where(m => !datos.Vistos.Contains(Clave(ed, m)) && !nuevos.Contains(Clave(ed, m))).ToList();
        foreach (var m in recien) nuevos.Add(Clave(ed, m));
        if (recien.Count > 0)
        {
            sinVer += recien.Count;
            Escribir(Tr($"Contenido nuevo: {(recien.Count == 1 ? Tr("1 mapa") : Tr($"{recien.Count} mapas"))} ({string.Join(", ", recien.Take(4).Select(m => m.Nombre))}{(recien.Count > 4 ? "..." : "")})."), "Verde");
            if (!primera) Sonidos.Tocar(Son.Aceptar);
        }
        PintarEstado();
        if (pagina == "Contenido" || pagina == "Mapas" && !antes.SetEquals(mapas.Select(m => Clave(ed, m)))) Dibujar();
        if (h.EnCurso) { reposo.Interval = TimeSpan.FromSeconds(6); reposo.Start(); } else reposo.Interval = TimeSpan.FromSeconds(2);
    }

    void DarPorVistos()
    {
        foreach (var n in nuevos) datos.Vistos.Add(n);
        sinVer = 0;
    }

    string GrupoDe(Mapa m) => !Ed.Mapas.Contains(m) ? m.Paquete : Ed.Grupo(m);

    void PaginaMapas()
    {
        Pagina.Children.Add(Titulo(Tr("Mapas")));
        Pagina.Children.Add(Nota(Activo ? Tr("Pulsa un mapa para cambiarlo ahora. Si el motor no lo permite en vivo, el panel reinicia el servidor con ese mapa y los jugadores vuelven a entrar.") : Tr("Elige el mapa con el que arranca el servidor.")));
        var grupos = mapas.GroupBy(GrupoDe).ToList();
        if (grupos.Any(g => g.Any(m => nuevos.Contains(Clave(Ed, m))))) { sinVer = 0; Dispatcher.BeginInvoke(PintarAviso); }
        // Con mucho contenido añadido se muestra un grupo a la vez: más fácil de encontrar y menos fotos en memoria.
        if (grupos.Count > 2 || mapas.Count > 45)
        {
            if (grupos.All(g => g.Key != grupoMapas)) grupoMapas = GrupoDe(MapaElegido) is var suyo && grupos.Any(g => g.Key == suyo) ? suyo : grupos[0].Key;
            var filtro = Segmentos([.. grupos.Select(g => (g.Key, $"{(g.Any(m => nuevos.Contains(Clave(Ed, m))) ? "● " : "")}{g.Key} ({g.Count()})"))], grupoMapas, x => { grupoMapas = x; Dispatcher.BeginInvoke(Dibujar); });
            filtro.HorizontalAlignment = HorizontalAlignment.Left; Pagina.Children.Add(filtro);
            grupos = [.. grupos.Where(g => g.Key == grupoMapas)];
        }
        foreach (var grupo in grupos)
        {
            Pagina.Children.Add(Sub(grupo.Key));
            var w = new WrapPanel(); int n = 0;
            foreach (var m in grupo) w.Children.Add(TarjetaMapa(m, ++n, m.Id == perfil.Mapa));
            Pagina.Children.Add(w);
        }
    }

    void PaginaContenido()
    {
        Pagina.Children.Add(Titulo(Tr("Contenido")));
        Pagina.Children.Add(Nota(Tr("Lo que descargues aparece aquí solo, sin reiniciar el panel: archivos .pk3") + Ed.NotaContenido));
        Pagina.Children.Add(new WrapPanel { Children = {
            Boton(Tr("Añadir archivos"), () =>
            {
                var f = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = Tr("Contenido del juego (*.pk3;*.zip)|*.pk3;*.zip") };
                var bajadas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); if (Directory.Exists(bajadas)) f.InitialDirectory = bajadas;
                if (f.ShowDialog(this) == true) _ = Instalar(f.FileNames);
            }, true),
            Boton(Tr("Abrir carpeta"), () => AbrirCarpeta(DestinoContenido)), Boton(Tr("Buscar ahora"), () => { busqueda = BuscarContenido(); }) } });
        if (paquetes.Count == 0) { Pagina.Children.Add(new Border { Height = 14 }); Pagina.Children.Add(Nota(Tr("Todavía no hay contenido añadido."))); }
        foreach (var (titulo, lista) in new[] { (Tr("Listo para jugar"), paquetes.Where(p => p.Mapas > 0)), (Tr("Otros archivos"), paquetes.Where(p => p.Mapas == 0)) })
        {
            if (!lista.Any()) continue;
            Pagina.Children.Add(Sub(titulo));
            foreach (var p in lista.OrderByDescending(p => p.Fecha))
            {
                var partes = new List<string>();
                if (p.Mapas > 0) partes.Add(p.Mapas == 1 ? Tr("1 mapa") : Tr($"{p.Mapas} mapas"));
                if (p.Individuales > 0) partes.Add(Ed.NoSirven(p.Individuales));
                if (p.Mapas + p.Individuales == 0) partes.Add(Tr("sin mapas: voces, texturas u otros"));
                if (p.Modos.Length > 0) partes.Add(Tr("modos: ") + string.Join(", ", p.Modos.Select(m => Tr(m.Texto))));
                partes.Add(Tr($"{p.Archivos} archivos, {(p.Bytes > 1L << 30 ? Tr($"{p.Bytes / 1073741824.0:n1} GB") : Tr($"{p.Bytes / 1048576.0:n0} MB"))}"));
                var botones = new StackPanel { Orientation = Orientation.Horizontal };
                if (p.Mapas > 0) botones.Children.Add(Boton(Tr("Ver mapas"), () => { grupoMapas = p.Nombre; Ir("Mapas"); }, true));
                botones.Children.Add(Boton(Tr("Carpeta"), () => AbrirCarpeta(p.Carpeta)));
                Pagina.Children.Add(Fila(p.Nombre, string.Join("  ·  ", partes) + string.Concat(p.Problemas.Select(x => Tr("\nAtención: ") + x)), botones));
            }
        }
    }

    string DestinoContenido => Ed.DestinoContenido(datos);
    void AbrirCarpeta(string c)
    {
        try { Directory.CreateDirectory(c); Process.Start(new ProcessStartInfo(c) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Avisar(Rutas.Explicar(ex)); }
    }

    /// <summary>Instalado, los documentos están junto al programa; suelto, en la carpeta del proyecto.</summary>
    void AbrirDocumento(string nombre)
    {
        var f = new[] { Path.Combine(Rutas.Programa, nombre), Path.Combine(Rutas.Programa, nombre == "LICENSE.txt" ? "LICENSE" : "codigo") }.FirstOrDefault(Path.Exists);
        if (f == null) { Avisar(Tr("La licencia completa está en https://www.gnu.org/licenses/gpl-3.0.html")); return; }
        try { Process.Start(f.EndsWith("LICENSE") || f.EndsWith(".txt") ? new ProcessStartInfo("notepad.exe", $"\"{f}\"") : new ProcessStartInfo("explorer.exe", $"/select,\"{f}\"")); }
        catch (System.ComponentModel.Win32Exception ex) { Avisar(ex.Message); }
    }

    async Task Instalar(string[] archivos)
    {
        if (Ed.Carpeta(datos) == "") { Avisar(Tr("Primero indica en Ajustes dónde está el juego.")); return; }
        Escribir(Tr($"Añadiendo {archivos.Length} archivo(s)..."), "Acento");
        List<string> r;
        try { r = await Contenido.Instalar(archivos, DestinoContenido, n => Dispatcher.Invoke(() => Sino(Tr($"Ya tienes un archivo {n}. ¿Reemplazarlo?")))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Avisar(Rutas.Explicar(ex)); return; }
        foreach (var l in r) Escribir(l, l.EndsWith(Tr("añadido.")) ? "Verde" : "Rojo");
        if (r.Any(l => !l.EndsWith(Tr("añadido.")))) Avisar(string.Join("\n", r));
        await (busqueda = BuscarContenido());
    }

    protected override void OnDragOver(DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    protected override void OnDrop(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Dispatcher.BeginInvoke(() => { _ = Instalar(f); });
        e.Handled = true;
    }
}
