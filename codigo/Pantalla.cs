// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
namespace PanelCoop;

/// <summary>Tamaño y sitio de la ventana para que quepa en cualquier pantalla.</summary>
public static class Pantalla
{
    public record Hueco(double X, double Y, double Ancho, double Alto);

    /// <summary>
    /// En un portátil de 1366x768, o con el texto ampliado, la ventana normal no cabe y sus botones quedarían fuera.
    /// Devuelve la ventana centrada y el tamaño mínimo que se puede exigir.
    /// </summary>
    public static (Hueco Ventana, double MinAncho, double MinAlto) Encajar(Hueco util, double ancho, double alto, double minAncho, double minAlto)
    {
        double w = Math.Min(ancho, util.Ancho), h = Math.Min(alto, util.Alto);
        return (new(util.X + (util.Ancho - w) / 2, util.Y + (util.Alto - h) / 2, w, h), Math.Min(minAncho, util.Ancho), Math.Min(minAlto, util.Alto));
    }

    /// <summary>"1366x728" para imitar otra pantalla en las pruebas.</summary>
    public static Hueco? Leer(string? texto, double x, double y) =>
        texto?.Split('x') is [var a, var b] && int.TryParse(a, out var w) && int.TryParse(b, out var h) && w > 0 && h > 0 ? new(x, y, w, h) : null;
}
