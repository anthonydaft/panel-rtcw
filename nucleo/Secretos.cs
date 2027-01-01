// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>
/// Contraseñas cifradas en el disco con la protección del sistema: solo las lee el mismo usuario en el mismo PC.
/// En memoria van normales, porque el juego las necesita así.
/// </summary>
public static class Secretos
{
    const string Marca = "cifrado:";
    /// <summary>Variables que guardan una contraseña, también las que la persona añadió a mano. Las de solo aspecto no cuentan.</summary>
    public static bool EsClave(string variable) => Regex.IsMatch(variable, "passw|_pass$|^password$", RegexOptions.IgnoreCase) && !Regex.IsMatch(variable, "needpass|browserShow", RegexOptions.IgnoreCase);

    public static string Cifrar(string texto) => texto == "" ? "" : Marca + Convert.ToBase64String(Plataforma.Actual.Proteger(Encoding.UTF8.GetBytes(texto), true) ?? throw new InvalidOperationException(Tr("Windows no pudo cifrar una contraseña.")));

    /// <returns>null si no se puede leer aquí: viene de otro PC, de otro usuario o está dañada. Lo que no está cifrado vuelve igual.</returns>
    public static string? Descifrar(string guardado)
    {
        if (!guardado.StartsWith(Marca, StringComparison.Ordinal)) return guardado;
        try { return Plataforma.Actual.Proteger(Convert.FromBase64String(guardado[Marca.Length..]), false) is { } b ? Encoding.UTF8.GetString(b) : null; }
        catch (FormatException) { return null; }
    }
}
