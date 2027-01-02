// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;
using System.Text.Json.Serialization;

namespace PanelCoop;

/// <summary>Algo que el agente hace solo, a una hora o al encender el PC.</summary>
public sealed class Tarea
{
    public const string Encender = "encender", Apagar = "apagar", Reiniciar = "reiniciar", Copia = "copia", Inicio = "inicio";
    public const string Avisar = "avisar", Esperar = "esperar", Saltar = "saltar";
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Que { get; set; } = Reiniciar;
    /// <summary>Identificador del perfil; vacío en las copias.</summary>
    public string Perfil { get; set; } = "";
    /// <summary>"05:00", en hora local, o "inicio".</summary>
    public string Hora { get; set; } = "05:00";
    /// <summary>Un bit por día: 1 = lunes, 2 = martes... 64 = domingo.</summary>
    public int Dias { get; set; } = 127;
    /// <summary>Qué hacer si hay jugadores dentro al apagar o reiniciar.</summary>
    public string SiHayGente { get; set; } = Avisar;
    public bool Activa { get; set; } = true;
    /// <summary>Cuándo se creó o se volvió a activar: lo anterior no cuenta como atrasado.</summary>
    public DateTime Desde { get; set; } = DateTime.Now;

    [JsonIgnore] public bool AlInicio => Hora == Inicio;
    [JsonIgnore] public TimeOnly? Reloj => TimeOnly.TryParseExact(Hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    public static int Bit(DayOfWeek d) => 1 << ((int)d + 6) % 7;
    public bool Toca(DateOnly d) => (Dias & Bit(d.DayOfWeek)) != 0;

    /// <summary>Arregla lo que se pueda de una tarea escrita a mano; false si no tiene arreglo.</summary>
    public bool Normalizar()
    {
        Id = System.Text.RegularExpressions.Regex.IsMatch(Id ?? "", "^[0-9a-f]{32}$") ? Id! : Guid.NewGuid().ToString("N");
        Perfil ??= ""; Hora = (Hora ?? "").Trim(); if (Hora.Length == 4 && Hora[1] == ':') Hora = "0" + Hora;
        Dias &= 127; if (SiHayGente is not (Avisar or Esperar or Saltar)) SiHayGente = Avisar;
        if (Que == Copia) Perfil = "";
        return Que is Encender or Apagar or Reiniciar or Copia && (Reloj != null || AlInicio && Que == Encender) && (AlInicio || Dias != 0) && (Que == Copia || Perfil != "");
    }

    /// <summary>Hace lo mismo, con el mismo servidor y a la misma hora, algún día de la semana: juntas reiniciarían dos veces seguidas.</summary>
    public bool Repite(Tarea t) => Que == t.Que && Perfil == t.Perfil && Hora == t.Hora && (AlInicio || (Dias & t.Dias) != 0);

    /// <summary>La próxima vez que toca; null si es al encender el PC o está apagada.</summary>
    public DateTime? Proxima(DateTime ahora)
    {
        if (!Activa || Reloj is not { } h) return null;
        for (int i = 0; i < 8; i++) { var d = DateOnly.FromDateTime(ahora).AddDays(i); if (Toca(d) && d.ToDateTime(h) is var t && t > ahora) return t; }
        return null;
    }
}
