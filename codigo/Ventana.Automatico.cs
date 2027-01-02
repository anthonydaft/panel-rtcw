// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PanelCoop;

/// <summary>Página "Automático": tareas programadas, avisos, lo que pasa al cerrar la ventana y lo último que ocurrió.</summary>
public partial class Ventana
{
    /// <summary>La que se está escribiendo; se crea al pulsar el botón.</summary>
    Tarea borrador = new();

    /// <summary>Al abrir la ventana: si los servidores ya los lleva un agente, se retoman tal como están.</summary>
    async void EscucharAgente()
    {
        agente.Conexion += si => Dispatcher.BeginInvoke(() => { if (si) Retomar(); else SePerdio(); });
        agente.Perfil += c => Dispatcher.BeginInvoke(() =>
        {
            if (datos.Perfiles.FirstOrDefault(p => p.Id == c.Perfil) is not { } p) return;
            c.En(p); Persistir(); if (p == perfil && pagina is "Red" or "Mapas") Dibujar(); PintarEstado();
        });
        agente.Suceso += _ => Dispatcher.BeginInvoke(() => { if (pagina == "Automatico") PintarActividad(); });
        agente.Web += () => Dispatcher.BeginInvoke(() => { if (pagina == "Movil") PedirWeb(); });
        agente.Fallo += t => Dispatcher.BeginInvoke(() => Escribir(t, "Rojo"));
        // Con tareas pendientes o con la página del móvil hace falta aunque no haya nada encendido; si no, se abre al encender el primero.
        try { if (!await agente.Intentar() && (datos.Tareas.Any(t => t.Activa && !t.AlInicio) || PanelCoop.Web.Encendida(Datos.Carpeta))) await agente.Asegurar(); }
        catch (InvalidOperationException ex) { Escribir(ex.Message, "Rojo"); }
    }

    async void Retomar()
    {
        foreach (var p in datos.Perfiles.Where(p => agente.De(p.Id).Estado != Estado.Apagado).ToList())
        {
            var x = De(p); if (x.Renglones.Count > 1) continue;
            try { foreach (var r in await agente.Pedir<Renglones[]>("lineas", new { perfil = p.Id }) ?? []) if (r.Color == null) Pintar(x, r.Texto); else Escribir(r.Texto, r.Color, x); }
            catch (InvalidOperationException) { }
            if (mirado == x) x.Servidor.Mirar(true);
        }
        PintarEstado();
    }
    void SePerdio()
    {
        if (cerrando) return;
        foreach (var x in puestos.Values.Where(x => x.Renglones.Count > 1)) Escribir(Tr("El programa que lleva los servidores se cerró, y con él los que estaban encendidos. Puedes volver a iniciarlos."), "Rojo", x);
        PintarEstado();
    }

    static readonly string[] dias = ["lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo"];
    static string Cuando(Tarea t)
    {
        if (t.AlInicio) return Tr("Al encender el PC");
        var d = t.Dias switch { 127 => Tr("Todos los días"), 31 => Tr("De lunes a viernes"), 96 => Tr("Sábados y domingos"), var b => string.Join(", ", dias.Where((_, i) => (b >> i & 1) != 0).Select(x => Tr(x))) is var s && s != "" ? char.ToUpper(s[0]) + s[1..] : "" };
        return Tr($"{d} a las {t.Hora}");
    }
    static string Proxima(Tarea t)
    {
        if (t.Proxima(DateTime.Now) is not { } p) return ""; int faltan = (p.Date - DateTime.Today).Days;
        return Tr($"próxima: {(faltan == 0 ? Tr("hoy") : faltan == 1 ? Tr("mañana") : Tr(dias[((int)p.DayOfWeek + 6) % 7]))}");
    }
    string Nombre(Tarea t)
    {
        var n = datos.Perfiles.FirstOrDefault(p => p.Id == t.Perfil)?.Nombre ?? "";
        return t.Que switch { Tarea.Encender => Tr($"Encender {n}"), Tarea.Apagar => Tr($"Apagar {n}"), Tarea.Copia => Tr("Copia de seguridad"), _ => Tr($"Reiniciar {n}") };
    }
    static (string, string)[] ConGente => [(Tarea.Avisar, Tr("Avisarles antes")), (Tarea.Esperar, Tr("Esperar a que salgan")), (Tarea.Saltar, Tr("No hacerlo"))];

    void PaginaAutomatico()
    {
        Pagina.Children.Add(Titulo(Tr("Automático")));
        Pagina.Children.Add(Nota(Tr("Lo que el panel hace solo, también con esta ventana cerrada. De eso se encarga un programa pequeño: es el lobo que aparece junto al reloj. Windows suele esconderlo tras la flecha ^.")));
        Pagina.Children.Add(Sub(Tr("Tareas programadas")));
        foreach (var t in datos.Tareas.ToList())
        {
            var on = new CheckBox { Style = E("Llave"), IsChecked = t.Activa, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) }; AutomationProperties.SetName(on, Nombre(t));
            AlCambiar(on, () => { t.Activa = on.IsChecked == true; t.Desde = DateTime.Now; GuardarTareas(); });
            var mas = new[] { Cuando(t), t.Activa ? Proxima(t) : Tr("en pausa"), t.Que is Tarea.Apagar or Tarea.Reiniciar ? Tr($"con jugadores dentro: {ConGente.First(x => x.Item1 == t.SiHayGente).Item2.ToLowerInvariant()}") : "" };
            Pagina.Children.Add(Fila(Nombre(t), string.Join("  ·  ", mas.Where(x => x != "")), new StackPanel { Orientation = Orientation.Horizontal, Children = { on, Boton(Tr("Quitar"), () => { datos.Tareas.Remove(t); GuardarTareas(); }) } }));
        }
        if (datos.Tareas.Count == 0) Pagina.Children.Add(Nota(Tr("Todavía no hay ninguna. Por ejemplo: reiniciar tu servidor cada madrugada, o encenderlo los viernes por la noche.")));
        else if (!Bandeja.ConWindows) Pagina.Children.Add(Nota(Tr("Se cumplen mientras el PC esté encendido. Para que sigan después de reiniciarlo, activa \"Empezar con Windows\", más abajo.")));
        Formulario();

        Pagina.Children.Add(Sub(Tr("Con la ventana cerrada")));
        Pagina.Children.Add(Fila(Tr("Al cerrar con servidores encendidos"), "", Segmentos([("preguntar", Tr("Preguntar")), ("seguir", Tr("Dejarlos encendidos")), ("apagar", Tr("Apagarlos"))], datos.AlCerrar, x => { datos.AlCerrar = x; Guardar(); })));
        var inicio = new CheckBox { Style = E("Llave"), IsChecked = Bandeja.ConWindows };
        AlCambiar(inicio, () => { try { Bandeja.ConWindows = inicio.IsChecked == true; } catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException) { Avisar(ex.Message); } Dispatcher.BeginInvoke(Dibujar); });
        Pagina.Children.Add(Fila(Tr("Empezar con Windows"), Tr("Se abre junto al reloj al iniciar sesión, sin esta ventana. Si no hay tareas ni servidores, se cierra solo."), inicio));
        SeccionAvisos();
        Pagina.Children.Add(Sub(Tr("Actividad reciente"))); Pagina.Children.Add(actividad = new StackPanel()); PintarActividad();
    }

    void GuardarTareas()
    {
        Persistir(); Dispatcher.BeginInvoke(Dibujar);
        if (datos.Tareas.Any(t => t.Activa && !t.AlInicio)) _ = Ocupar(agente.Asegurar);
    }

    void Formulario()
    {
        var t = borrador; if (datos.Perfiles.All(p => p.Id != t.Perfil)) t.Perfil = perfil.Id;
        void Otra() => Dispatcher.BeginInvoke(Dibujar);
        Pagina.Children.Add(Sub(Tr("Nueva tarea")));
        Pagina.Children.Add(Fila(Tr("Qué hacer"), "", Segmentos([(Tarea.Encender, Tr("Encender")), (Tarea.Apagar, Tr("Apagar")), (Tarea.Reiniciar, Tr("Reiniciar")), (Tarea.Copia, Tr("Copia de seguridad"))], t.Que, x => { t.Que = x; if (x != Tarea.Encender && t.AlInicio) t.Hora = "05:00"; Otra(); })));
        if (t.Que != Tarea.Copia)
        {
            var c = new ComboBox { Width = 260, ItemsSource = datos.Perfiles.Select(p => $"{p.Nombre}  ·  {p.Ed.Etiqueta}").ToList(), SelectedIndex = datos.Perfiles.FindIndex(p => p.Id == t.Perfil) };
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) t.Perfil = datos.Perfiles[c.SelectedIndex].Id; };
            Pagina.Children.Add(Fila(Tr("Servidor"), "", c));
        }
        if (t.Que == Tarea.Encender) Pagina.Children.Add(Fila(Tr("Cuándo"), Tr("\"Al encender el PC\" necesita \"Empezar con Windows\"."), Segmentos([("hora", Tr("A una hora")), (Tarea.Inicio, Tr("Al encender el PC"))], t.AlInicio ? Tarea.Inicio : "hora", x => { t.Hora = x == "hora" ? "20:00" : x; Otra(); })));
        if (!t.AlInicio)
        {
            var hora = new TextBox { Text = t.Hora, Width = 80, MaxLength = 5, HorizontalAlignment = HorizontalAlignment.Right };
            hora.TextChanged += (_, _) => t.Hora = hora.Text.Trim();
            Pagina.Children.Add(Fila(Tr("Hora"), Tr("La de este PC, de 00:00 a 23:59."), hora));
            var fila = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            for (int i = 0; i < 7; i++)
            {
                int bit = 1 << i; var b = Boton(Tr(dias[i])[..2].ToUpperInvariant(), () => { t.Dias ^= bit; Otra(); }, (t.Dias & bit) != 0); b.MinWidth = 42; b.Padding = new(8, 5, 8, 5); b.Margin = new(0, 0, 4, 0);
                AutomationProperties.SetName(b, Tr(dias[i])); AutomationProperties.SetItemStatus(b, (t.Dias & bit) != 0 ? Tr("sí") : Tr("no")); fila.Children.Add(b);
            }
            Pagina.Children.Add(Fila(Tr("Días"), "", fila));
        }
        if (t.Que is Tarea.Apagar or Tarea.Reiniciar) Pagina.Children.Add(Fila(Tr("Si hay jugadores dentro"), Tr("\"Avisarles\" lo dice en el chat 5 minutos y 1 minuto antes. \"Esperar\" lo intenta durante tres horas."), Segmentos(ConGente, t.SiHayGente, x => t.SiHayGente = x)));
        var crear = Boton(Tr("Crear tarea"), () =>
        {
            if (!t.Normalizar()) { Avisar(t.Dias == 0 ? Tr("Elige al menos un día.") : Tr("Escribe la hora así: 05:00.")); return; }
            if (datos.Tareas.Any(t.Repite)) { Avisar(Tr("Ya tienes esa misma tarea a esa hora.")); return; }
            t.Desde = DateTime.Now; datos.Tareas.Add(t); borrador = new() { Que = t.Que, Perfil = t.Perfil }; GuardarTareas();
        }, true); crear.HorizontalAlignment = HorizontalAlignment.Right; crear.Margin = new(0, 10, 0, 0); Pagina.Children.Add(crear);
    }

    // ---------- avisos ----------

    void SeccionAvisos()
    {
        var c = datos.Avisos; Pagina.Children.Add(Sub(Tr("Avisos")));
        Pagina.Children.Add(Nota(Tr("Llegan aunque no estés delante. Llevan el nombre del servidor y lo que pasó; nunca contraseñas ni direcciones.")));
        CheckBox Llave(string k) { var x = new CheckBox { Style = E("Llave"), IsChecked = Avisador.Valor(c, k) != "0", HorizontalAlignment = HorizontalAlignment.Right }; AlCambiar(x, () => { c[k] = x.IsChecked == true ? "1" : "0"; Guardar(); }); return x; }
        foreach (var (k, t, a) in new[] { (Avisador.Caida, Tr("Problemas"), Tr("Un servidor se cae, no se puede volver a abrir o una tarea falla.")), (Avisador.Gente, Tr("Entra alguien"), Tr("El primer jugador de un servidor vacío.")), (Avisador.DeTarea, Tr("Tareas hechas"), ""), (Avisador.Marcha, Tr("Encendidos y apagados"), "") })
            Pagina.Children.Add(Fila(t, a, Llave(k)));
        Pagina.Children.Add(Fila(Tr("En este PC"), Tr("Un aviso de Windows, abajo a la derecha."), Llave(Avisador.Windows)));

        FrameworkElement Escribe(string nombre, string boton, Func<string, bool> vale, string mal, string k)
        {
            var x = new TextBox { Width = 250, MaxLength = 250 }; AutomationProperties.SetName(x, nombre);
            void Poner() { var v = x.Text.Trim(); if (v == "") return; if (!vale(v)) { Avisar(mal); return; } c[k] = v; Persistir(); Dibujar(); }
            x.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Poner(); };
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { x, new Border { Width = 8 }, Boton(boton, Poner) } };
        }
        Button Quita(string k) => Boton(Tr("Quitar"), () => { c.Remove(k); Persistir(); Dibujar(); });
        bool dis = Avisador.ValeDiscord(Avisador.Valor(c, Avisador.Discord)), nt = Avisador.ValeTema(Avisador.Valor(c, Avisador.Tema));
        Pagina.Children.Add(dis ? Fila("Discord", Tr("Conectado. La dirección se guarda cifrada."), Quita(Avisador.Discord))
            : Fila("Discord", Tr("En tu canal: Editar canal > Integraciones > Webhooks > Nuevo webhook > Copiar URL. Pégala aquí."), Escribe("Discord", Tr("Guardar"), Avisador.ValeDiscord, Tr("Esa no es la dirección de un webhook de Discord. Empieza por https://discord.com/api/webhooks/"), Avisador.Discord)));
        if (nt)
        {
            var tema = Avisador.Valor(c, Avisador.Tema);
            Pagina.Children.Add(Fila(Tr("Teléfono, con ntfy"), Tr($"Instala la aplicación gratuita ntfy, pulsa + y escribe este tema: {tema}  ·  Es como una contraseña: quien lo conozca puede leer tus avisos."), new StackPanel { Orientation = Orientation.Horizontal, Children = { Boton(Tr("Copiar"), () => Copiar(tema)), Quita(Avisador.Tema) } }));
            Pagina.Children.Add(Fila(Tr("Servidor de ntfy"), Tr("Cámbialo solo si tienes uno propio."), Caja(Avisador.Valor(c, Avisador.Ntfy), 250, false, x => { if (x == Avisador.Valor(c, Avisador.Ntfy)) return; if (!Avisador.ValeNtfy(x)) { Avisar(Tr("Tiene que empezar por https://")); return; } c[Avisador.Ntfy] = x; Guardar(); })));
        }
        else Pagina.Children.Add(Fila(Tr("Teléfono, con ntfy"), Tr("Una aplicación gratuita para Android y iPhone que no pide cuenta. El panel crea un tema secreto para ti."), Boton(Tr("Crear tema"), () => { c[Avisador.Tema] = "panel-" + RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 20); Persistir(); Dibujar(); })));
        Pagina.Children.Add(Fila(Tr("Probarlo"), "", Boton(Tr("Enviar una prueba"), async () =>
        {
            Persistir();
            await Ocupar(async () =>
            {
                var r = await agente.Pedir<string[][]>("avisar") ?? [];
                Avisar(r.Length == 0 ? Tr("No hay ningún sitio al que avisar: activa alguno.") : string.Join("\n", r.Select(x => x[1] == "" ? Tr($"{x[0]}: enviado.") : $"{x[0]}: {x[1]}")));
            });
        })));
    }

    // ---------- actividad ----------

    StackPanel? actividad;
    void PintarActividad()
    {
        if (actividad == null) return;
        actividad.Children.Clear(); var v = new Historial(Datos.Carpeta).Leer(15);
        if (v.Count == 0) actividad.Children.Add(Nota(Tr("Todavía no ha pasado nada.")));
        foreach (var s in v)
        {
            var que = s.Que switch { "encender" => Tr("Encendido"), "detener" => Tr("Apagado"), "reiniciar" => Tr("Reiniciado"), "relanzar" => Tr("Vuelto a abrir"), "mapa" => Tr($"Mapa: {s.Detalle}"), "orden" => Tr($"Orden: {s.Detalle}"), "caida" => Tr("Se cayó"), "copia" => Tr("Copia de seguridad"), "aviso" => Tr("No llegó un aviso"), "expulsar" => Tr($"Expulsó a {s.Detalle}"), "emparejar" => Tr("Teléfono conectado"), var x => x };
            var quien = s.Quien switch { "ventana" => Tr("desde el panel"), "tarea" => Tr("por una tarea"), "bandeja" => Tr("desde el icono junto al reloj"), "windows" => Tr("al apagarse el PC"), ['w', 'e', 'b', ':', .. var movil] => Tr($"desde {movil}"), _ => Tr("el panel solo") };
            var t = string.Join("  ·  ", new[] { s.Hora.ToString(Tr("dd/MM/yyyy  HH:mm")), s.Servidor, que, quien, !s.Bien && s.Que is not ("caida" or "aviso") ? Tr($"falló: {s.Detalle}") : s.Que == "aviso" ? s.Detalle : "" }.Where(x => x != ""));
            actividad.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = R(s.Bien ? "Suave" : "Rojo"), Margin = new(0, 0, 0, 5), FontSize = 12.5 });
        }
    }
}
