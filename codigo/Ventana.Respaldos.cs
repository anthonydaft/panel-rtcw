// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Controls;

namespace PanelCoop;

/// <summary>Ajustes: copias de seguridad y perfiles para compartir.</summary>
public partial class Ventana
{
    static bool DeArchivo(Exception e) => e is IOException or UnauthorizedAccessException or InvalidOperationException;

    void PaginaRespaldos()
    {
        var lista = Respaldos.Lista();
        Pagina.Children.Add(Sub(Tr("Copias de seguridad")));
        Pagina.Children.Add(Fila(Tr("Perfiles, ajustes y baneos"), Tr("El panel hace una copia al día y conserva las 10 últimas; las que hagas tú no se borran. Las contraseñas van cifradas: en otro PC se recupera todo menos ellas."), new StackPanel { Orientation = Orientation.Horizontal, Children = {
            Boton(Tr("Hacer copia ahora"), () =>
            {
                try { Persistir(); Escribir(Tr("Copia guardada: ") + Path.GetFileName(Respaldos.Crear(datos, Respaldos.Manual)), "Verde"); Dibujar(); }
                catch (Exception ex) when (DeArchivo(ex)) { Avisar(Rutas.Explicar(ex)); }
            }, true),
            Boton(Tr("Abrir carpeta"), () => AbrirCarpeta(Respaldos.Carpeta)) } }));
        foreach (var c in lista.Take(5)) Pagina.Children.Add(Fila(c.Fecha.ToString(Tr("dd/MM/yyyy  HH:mm")), c.Texto, Boton(Tr("Restaurar"), () => Restaurar(c.Ruta))));
        Pagina.Children.Add(Fila(Tr("Otra copia"), lista.Count > 5 ? Tr($"Hay {lista.Count - 5} más en la carpeta.") : Tr("Por ejemplo, una que guardaste en otro disco."), Boton(Tr("Elegir archivo"), () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = Tr("Copia de seguridad (*.zip)|*.zip") }; if (Directory.Exists(Respaldos.Carpeta)) d.InitialDirectory = Respaldos.Carpeta;
            if (d.ShowDialog(this) == true) Restaurar(d.FileName);
        })));
    }

    void Restaurar(string ruta)
    {
        if (Activos.Any() || puestos.Values.Any(p => p.Ocupado)) { Avisar(Tr("Detén primero todos los servidores.")); return; }
        try
        {
            var c = Respaldos.Abrir(ruta);
            if (!Sino(Tr($"Esta copia tiene {Cuantos(c.Perfiles.Count, Tr("perfil"), Tr("perfiles"))}: {string.Join(", ", c.Perfiles.Take(6).Select(p => p.Nombre))}{(c.Perfiles.Count > 6 ? "..." : "")}.\n\n¿Reemplazar lo que tienes ahora? Antes se guarda una copia de cómo está todo."))) return;
            guardar.Stop(); Persistir(); Recargar(Respaldos.Restaurar(ruta, datos));
            Escribir(Tr("Copia restaurada. Lo que tenías antes quedó en otra copia, \"Antes de restaurar\"."), "Verde"); if (datos.Aviso != "") { Escribir(datos.Aviso, "Rojo"); Avisar(datos.Aviso); }
        }
        catch (Exception ex) when (DeArchivo(ex)) { Avisar(Rutas.Explicar(ex)); }
    }

    /// <summary>Cambia todos los datos sin cerrar la ventana.</summary>
    void Recargar(Datos nuevos)
    {
        mirado = null; SoltarMapa(); foreach (var p in puestos.Values) p.Soltar();
        puestos.Clear(); yo = null!; datos = nuevos; sonidoEncima = datos.SonidoEncima; _ = PrepararSonidos();
        perfil = datos.Perfiles.FirstOrDefault(p => p.Nombre == datos.Actual && p.Edicion == datos.Edicion) ?? datos.Perfiles.FirstOrDefault(p => p.Edicion == datos.Edicion) ?? datos.Perfiles[0];
        ((RadioButton)Ediciones.Children[Array.IndexOf(Edicion.Todas, Ed)]).IsChecked = true;
        PrepararEdicion(); Dibujar(); PintarEstado();
    }

    void ExportarPerfil()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = Tr($"Perfil del panel (*{Compartido.Extension})|*{Compartido.Extension}"), FileName = Regex.Replace(perfil.Nombre, @"[\\/:*?""<>|]", "_") + Compartido.Extension };
        if (d.ShowDialog(this) != true) return;
        try { File.WriteAllText(d.FileName, Compartido.Exportar(perfil), new UTF8Encoding(false)); Escribir(Tr($"\"{perfil.Nombre}\" exportado sin contraseñas ni direcciones: {d.FileName}"), "Verde"); }
        catch (Exception ex) when (DeArchivo(ex)) { Avisar(Rutas.Explicar(ex)); }
    }

    void ImportarPerfil()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = Tr($"Perfil del panel (*{Compartido.Extension})|*{Compartido.Extension}") };
        if (d.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(d.FileName).Length > Compartido.Tope) throw new InvalidOperationException(Tr("Ese archivo no es un perfil exportado por el panel."));
            var (p, fuera) = Compartido.Importar(File.ReadAllText(d.FileName), datos.Perfiles.Select(x => x.Nombre));
            datos.Perfiles.Add(p); VerServidor(p, "Partida");
            Escribir(Tr($"\"{p.Nombre}\" importado para {p.Ed.Nombre}. Llega sin contraseñas y solo para tu red: revísalo en \"Contraseñas y acceso\" antes de abrirlo a internet."), "Verde");
            if (fuera.Count > 0) Escribir(Tr("No se importó, por no ser opciones conocidas o seguras: ") + string.Join(", ", fuera.Take(12).Select(Servidor.SinColor)) + (fuera.Count > 12 ? "..." : ""), "Suave");
        }
        catch (Exception ex) when (DeArchivo(ex)) { Avisar(Rutas.Explicar(ex)); }
    }
}
