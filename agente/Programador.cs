// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.Json;

namespace PanelCoop;

/// <summary>Las tareas programadas: encender, apagar o reiniciar un servidor, y copias de seguridad.</summary>
public sealed partial class Gestor
{
    /// <summary>Si el PC estaba dormido a su hora, se hace al despertar solo si ha pasado poco.</summary>
    static readonly TimeSpan margen = TimeSpan.FromMinutes(60), paciencia = TimeSpan.FromHours(3);
    Dictionary<string, DateTime> ultimas = []; readonly Dictionary<string, (DateTime Desde, DateTime Hasta, int Dicho)> esperan = []; readonly SemaphoreSlim pulso = new(1);
    static string RutaTareas => Path.Combine(Datos.Carpeta, "agente.json");

    void LeerTareas()
    {
        try { if (File.Exists(RutaTareas)) ultimas = JsonSerializer.Deserialize<Dictionary<string, DateTime>>(File.ReadAllText(RutaTareas)) ?? []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { ultimas = []; }
    }
    void Hecha(Datos d, Tarea t, DateTime cuando)
    {
        ultimas[t.Id] = cuando; foreach (var k in ultimas.Keys.Where(k => d.Tareas.All(x => x.Id != k)).ToList()) ultimas.Remove(k);
        try { File.WriteAllText(RutaTareas + ".tmp", JsonSerializer.Serialize(ultimas)); File.Move(RutaTareas + ".tmp", RutaTareas, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    public TareaVista[] Tareas(Datos d) => [.. d.Tareas.Select(t => new TareaVista(t.Id, t.Proxima(reloj()), ultimas.TryGetValue(t.Id, out var u) ? u : null))];

    /// <summary>Las que tocan al encender el PC.</summary>
    public async Task AlInicio()
    {
        var d = Releer();
        foreach (var t in d.Tareas.Where(t => t.Activa && t.AlInicio)) await Ejecutar(d, t, reloj());
    }

    /// <summary>Se llama cada pocos segundos: avisa en el chat de lo que viene y hace lo que toca.</summary>
    public async Task Pulso()
    {
        if (!await pulso.WaitAsync(0)) return;      // la anterior sigue: un encendido puede tardar
        try
        {
            var ahora = reloj(); Datos d;
            try { d = Vista(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
            foreach (var t in d.Tareas.Where(t => t.Activa && !t.AlInicio))
            {
                var toca = DateOnly.FromDateTime(ahora).ToDateTime(t.Reloj!.Value);
                // La de las 00:10 con el PC dormido desde las 23:50 también cuenta.
                if (toca > ahora && ahora - toca.AddDays(-1) < margen) toca = toca.AddDays(-1);
                bool pendiente = t.Toca(DateOnly.FromDateTime(toca)) && toca > t.Desde && (!ultimas.TryGetValue(t.Id, out var u) || u < toca);
                if (!pendiente) { esperan.Remove(t.Id); continue; }
                bool gente = t.Que is Tarea.Apagar or Tarea.Reiniciar && Hay(t) > 0;
                if (toca > ahora)
                {
                    if (gente && t.SiHayGente == Tarea.Avisar) Anunciar(t, toca - ahora, toca, toca);
                    continue;
                }
                if (ahora - toca > margen && !esperan.ContainsKey(t.Id)) continue;
                if (gente)
                {
                    if (t.SiHayGente == Tarea.Saltar) { Hecha(d, t, ahora); Historial.Anotar("tarea", t.Que, Nombre(d, t), false, Tr("Había jugadores dentro: se saltó.")); continue; }
                    if (t.SiHayGente == Tarea.Esperar)
                    {
                        esperan.TryAdd(t.Id, (ahora, toca + paciencia, 0));
                        if (ahora < esperan[t.Id].Hasta) continue;
                        Hecha(d, t, ahora); esperan.Remove(t.Id); Historial.Anotar("tarea", t.Que, Nombre(d, t), false, Tr("No se vació en tres horas: se saltó.")); continue;
                    }
                    // Nadie lo avisó todavía (acaba de entrar, o el PC despertó tarde): un minuto de cortesía.
                    if (!esperan.TryGetValue(t.Id, out var e)) { Anunciar(t, TimeSpan.FromMinutes(1), toca, ahora.AddMinutes(1)); continue; }
                    if (ahora < e.Hasta) continue;
                }
                esperan.Remove(t.Id); Hecha(d, t, ahora); await Ejecutar(d, t, ahora);
            }
        }
        finally { pulso.Release(); }
    }

    /// <summary>Personas dentro, sin contar bots. Las pruebas ponen las suyas.</summary>
    public Func<string, int>? Simulada;
    int Hay(Tarea t) => Simulada != null ? Simulada(t.Perfil) : De(t.Perfil).Servidor is { Estado: Estado.Encendido } s ? s.Jugadores.Count(j => !s.Ed.EsBot(j)) : 0;
    static string Nombre(Datos d, Tarea t) => d.Perfiles.FirstOrDefault(p => p.Id == t.Perfil)?.Nombre ?? "";

    /// <summary>Lo dice en el chat a los 5 minutos y al minuto.</summary>
    void Anunciar(Tarea t, TimeSpan falta, DateTime toca, DateTime hasta)
    {
        int tramo = falta > TimeSpan.FromMinutes(5) ? 0 : falta > TimeSpan.FromMinutes(1) ? 5 : 1; if (tramo == 0) return;
        if (esperan.TryGetValue(t.Id, out var e) && e.Dicho != 0 && e.Dicho <= tramo) return;
        esperan[t.Id] = (toca, hasta, tramo); int min = Math.Max(1, (int)Math.Ceiling(falta.TotalMinutes));
        var texto = (t.Que == Tarea.Reiniciar, min == 1) switch { (true, true) => Tr("El servidor se reinicia en 1 minuto"), (true, _) => Tr($"El servidor se reinicia en {min} minutos"), (_, true) => Tr("El servidor se apaga en 1 minuto"), _ => Tr($"El servidor se apaga en {min} minutos") };
        var s = De(t.Perfil); s.Servidor.Enviar("say " + PanelCoop.Perfil.Limpiar(texto)); Decir(s, texto + ".", "Acento");
    }

    async Task Ejecutar(Datos d, Tarea t, DateTime ahora)
    {
        try
        {
            if (t.Que == Tarea.Copia) { var r = Path.GetFileName(Respaldos.Crear(d, Respaldos.Programada)); Historial.Anotar("tarea", "copia", "", true, r); Avisador.Avisar(d, Avisador.DeTarea, Tr("Copia de seguridad hecha.")); return; }
            var s = De(t.Perfil); bool on = s.Servidor.Estado != Estado.Apagado;
            if (d.Perfiles.All(p => p.Id != t.Perfil) || t.Que == Tarea.Encender == on) return;      // ya no existe, o ya está como se quería
            await (t.Que == Tarea.Encender ? Encender(t.Perfil, "tarea") : t.Que == Tarea.Apagar ? Detener(t.Perfil, "tarea") : Reiniciar(t.Perfil, "tarea"));
            Avisador.Avisar(d, Avisador.DeTarea, t.Que switch { Tarea.Encender => Tr($"Tarea hecha: {s.Nombre} está encendido."), Tarea.Apagar => Tr($"Tarea hecha: {s.Nombre} está apagado."), _ => Tr($"Tarea hecha: {s.Nombre} se reinició.") });
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (t.Que == Tarea.Copia) Historial.Anotar("tarea", "copia", "", false, e.Message); else Decir(De(t.Perfil), e.Message, "Rojo");
            Avisador.Avisar(d, Avisador.Caida, t.Que == Tarea.Copia ? Tr("No se pudo hacer la copia de seguridad programada.") : Tr($"Una tarea falló en {Nombre(d, t)}. La explicación está en su terminal."));
        }
    }
}
