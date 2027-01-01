// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

/// <summary>Lo que se puede saber de un servidor, esté en este proceso o lo lleve el agente.</summary>
public interface IServidor
{
    Estado Estado { get; }
    Edicion Ed { get; }
    string Mapa { get; }
    IReadOnlyList<Jugador> Jugadores { get; }
    int Espacio { get; }
    int Puerto { get; }
    int PuertoReparto { get; }
    string Anfitrion { get; }
    DateTime? Desde { get; }
    double Cpu { get; }
    long Memoria { get; }
    string Mod { get; }
    string Biblioteca { get; }
    bool ConMapa { get; }
    string ArchivoMapa { get; }
    bool Tiene(string rasgo);
}
