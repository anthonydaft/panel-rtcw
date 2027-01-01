// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PanelCoop;

/// <summary>Un perfil en un archivo para compartir: sin contraseñas, direcciones ni nada de este PC. Al importar solo entra lo que el panel conoce.</summary>
public static class Compartido
{
    public const string Extension = ".perfil-rtcw", Formato = "panel-rtcw-perfil"; public const int Tope = 1_000_000;
    record Hoja(string Formato, int Esquema, string Panel, string Nombre, string Edicion, string Mapa, Dictionary<string, string> Valores, Dictionary<string, string> Extras, Dictionary<string, string> Teclas);

    public static string Exportar(Perfil p)
    {
        static Dictionary<string, string> Sin(Dictionary<string, string> d) => d.Where(x => !Secretos.EsClave(x.Key)).ToDictionary(x => x.Key, x => x.Value);
        return JsonSerializer.Serialize(new Hoja(Formato, Datos.EsquemaActual, Rutas.Version, p.Nombre, p.Edicion, p.Mapa, Sin(p.Valores), Sin(p.Extras), p.Teclas.Where(t => p.Ed.Trucos.Any(x => x.Cmd == t.Key)).ToDictionary(t => t.Key, t => t.Value)), Datos.Bonito);
    }

    /// <returns>El perfil y lo que se dejó fuera, para decirlo.</returns>
    public static (Perfil Perfil, List<string> Fuera) Importar(string texto, IEnumerable<string> nombres)
    {
        Hoja? h;
        try { h = texto.Length > Tope ? null : JsonSerializer.Deserialize<Hoja>(texto); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { h = null; }
        if (h?.Formato != Formato || Edicion.Todas.All(e => e.Id != h.Edicion)) throw new InvalidOperationException(Tr("Ese archivo no es un perfil exportado por el panel."));
        if (h.Esquema > Datos.EsquemaActual) throw new InvalidOperationException(Tr("Ese perfil es de una versión más nueva del panel. Actualízalo para poder usarlo."));
        var ed = Edicion.De(h.Edicion); var fuera = new List<string>();
        var n = Regex.Replace(h.Nombre ?? "", @"[\x00-\x1f]", "").Trim(); if (n == "") n = Tr("Perfil importado"); if (n.Length > 60) n = n[..60];
        var libre = n; for (int i = 2; nombres.Contains(libre, StringComparer.OrdinalIgnoreCase); i++) libre = $"{n} {i}";
        var p = new Perfil { Nombre = libre, Edicion = ed.Id, Mapa = Regex.IsMatch(h.Mapa ?? "", @"^[\w\-+]{1,60}$") ? h.Mapa! : ed.MapaInicial, Teclas = [] };
        // El archivo puede venir de cualquiera: ni variables raras, ni contraseñas ajenas, ni teclas que ejecuten otra cosa.
        foreach (var (k, v) in Perfil.Sano(h.Valores))
            if (!Secretos.EsClave(k) && v.Length <= 200 && ed.Opciones.FirstOrDefault(o => o.Cvar.Equals(k, StringComparison.OrdinalIgnoreCase)) is { } o) p.Valores[o.Cvar] = v; else fuera.Add(k);
        foreach (var (k, v) in Perfil.Sano(h.Extras))
            if (!Secretos.EsClave(k) && v.Length <= 200 && ed.Entradas.Any(e => e.Servidor && !e.Comando && !e.Fija && e.Nombre.Equals(k, StringComparison.OrdinalIgnoreCase)) && !Delicada(k)) p.Extras[k] = v; else fuera.Add(k);
        foreach (var (k, v) in Perfil.Sano(h.Teclas))
            if (ed.Trucos.Any(t => t.Cmd == k) && Regex.IsMatch(v, "^(F1?[0-9]|[A-Z0-9])$")) p.Teclas[k] = v; else fuera.Add(k);
        // Llega sin contraseña: que no aparezca en la lista pública hasta que la persona lo decida.
        if (p.Valores.ContainsKey("dedicated")) p.Valores["dedicated"] = "1";
        p.Normalizar(); return (p, fuera);
    }
    /// <summary>Variables que cargan archivos, mandan a otro sitio a los jugadores o cambian carpetas.</summary>
    static bool Delicada(string k) => Regex.IsMatch(k, @"^(fs_|lua_|vm_|sv_master|sv_dl|sv_www|com_|omnibot_|logfile|net_|nextmap$|activeAction$)", RegexOptions.IgnoreCase);
}
