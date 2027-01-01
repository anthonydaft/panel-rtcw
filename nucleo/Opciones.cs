// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

public enum Tipo { Interruptor, Lista, Texto, Clave, Numero }
/// <summary>Cuándo surte efecto un cambio con el servidor encendido.</summary>
public enum Aplica { EnVivo, ReiniciarMapa, ReiniciarServidor }

/// <summary>Se declaran en español y se leen en el idioma elegido.</summary>
public record Opcion(string Cvar, string Nombre, string Ayuda, Tipo Tipo, string Defecto, Aplica Aplica, string Seccion,
    (string Valor, string Texto)[]? Lista = null, bool Arranque = false)
{
    public string Nombre { get => Tr(field); init; } = Nombre;
    public string Ayuda { get => Tr(field); init; } = Ayuda;
    public (string Valor, string Texto)[]? Lista { get => field == null ? null : [.. field.Select(x => (x.Valor, Tr(x.Texto)))]; init; } = Lista;
}

/// <param name="Raiz">Carpeta externa de donde sale (tiendas, descargas); vacía si el juego ya lo ve.</param>
/// <param name="Foto">Archivo .pk3 y entrada de su foto, separados por |.</param>
public record Mapa(string Id, string Nombre, string Mod, string Raiz = "", string Foto = "", string Paquete = "");

/// <summary>Opciones del panel, no del motor, que el núcleo conoce. Un juego que no las tenga simplemente no las declara.</summary>
public static class Comunes
{
    public const string Trucos = "@trucos", Bots = "@bots";

    /// <summary>Ajustes de red del juego de cada persona.</summary>
    public static readonly (string Id, string Texto, string[] Args)[] RedCliente =
    [
        ("", "No tocar", []),
        ("rapida", "Internet rápido", ["rate", "90000", "snaps", "40", "cl_maxpackets", "125"]),
        ("lenta", "Internet lento", ["rate", "12000", "snaps", "20", "cl_maxpackets", "30"]),
    ];
}
