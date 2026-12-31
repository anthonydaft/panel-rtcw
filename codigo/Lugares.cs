// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace PanelCoop;

/// <summary>Reparte carpetas y puertos para que varios servidores convivan.</summary>
public static class Lugares
{
    /// <summary>
    /// Antes de encender: si otro servidor ya usa la carpeta o el puerto de este perfil, le da los suyos. Quedan guardados en el
    /// perfil, así que la dirección que reciben los amigos no cambia de un día a otro.
    /// </summary>
    /// <returns>Lo que cambió, para decírselo a la persona.</returns>
    public static List<string> Separar(Perfil p, IReadOnlyCollection<Perfil> todos, IReadOnlyCollection<Servidor> encendidos)
    {
        var dicho = new List<string>();
        if (encendidos.Any(s => s.Ed == p.Ed && s.Espacio == p.Espacio))
        {
            p.Espacio = EspacioLibre(p, todos, encendidos);
            dicho.Add($"Este servidor usará su propia carpeta de datos (n.º {p.Espacio}), con sus baneos aparte.");
        }
        if (int.TryParse(p.Valor("net_port"), out var puerto) && encendidos.Any(s => s.Puerto == puerto))
        {
            var otro = PuertoLibre(puerto, p, "net_port", todos, encendidos.Select(s => s.Puerto), Servidor.UdpLibre);
            p.Valores["net_port"] = otro.ToString();
            dicho.Add($"El puerto {puerto} ya lo usa otro de tus servidores: este queda en el {otro}. Para internet, ábrelo también en tu router.");
        }
        if (p.Ed.EsEt && p.Valor(Territorio.Web) != "0" && int.TryParse(p.Valor(Territorio.PuertoWeb), out var web) && encendidos.Any(s => s.PuertoReparto == web))
        {
            var otro = PuertoLibre(web, p, Territorio.PuertoWeb, todos, encendidos.Select(s => s.PuertoReparto), TcpLibre);
            p.Valores[Territorio.PuertoWeb] = otro.ToString();
            dicho.Add($"Su descarga rápida queda en el puerto TCP {otro}.");
        }
        return dicho;
    }

    /// <summary>Un servidor nuevo nace con los trucos apagados y con un puerto que no usa ningún otro perfil.</summary>
    public static Perfil Nuevo(string nombre, Edicion ed, IReadOnlyCollection<Perfil> todos)
    {
        var p = new Perfil { Nombre = nombre, Edicion = ed.Id, Mapa = ed.MapaInicial };
        p.Normalizar(); p.Valores[Catalogo.Trucos] = "0";
        if (Perfil.Valido(nombre) is { Length: > 0 } visible) p.Valores["sv_hostname"] = visible;
        p.Valores["net_port"] = PuertoLibre(27959, p, "net_port", todos, [], Servidor.UdpLibre).ToString();
        if (ed.EsEt) p.Valores[Territorio.PuertoWeb] = PuertoLibre(27959, p, Territorio.PuertoWeb, todos, [], TcpLibre).ToString();
        return p;
    }

    /// <summary>Dónde puede estar el archivo de un mapa, en el orden en que lo busca el juego.</summary>
    /// <param name="carpeta">La del coop, o la de Enemy Territory original.</param>
    public static IEnumerable<string> CarpetasDeMapas(Edicion ed, Mapa m, string carpeta, string juego)
    {
        if (m.Raiz != "") foreach (var s in ed.EsEt ? ["legacy", "etmain"] : new[] { m.Mod, "coopmain", "main" }) if (s != "") yield return Path.Combine(m.Raiz, s);
        if (ed.EsEt) { yield return Path.Combine(carpeta, "etmain"); yield break; }
        if (m.Mod != "") yield return Path.Combine(carpeta, m.Mod);
        if (!ed.EsMp) yield return Path.Combine(carpeta, "coopmain");
        yield return Path.Combine(carpeta, "main"); yield return Path.Combine(juego, "Main");
    }

    static int EspacioLibre(Perfil p, IEnumerable<Perfil> todos, IEnumerable<Servidor> encendidos)
    {
        var usados = todos.Where(x => x != p && x.Ed == p.Ed).Select(x => x.Espacio).Concat(encendidos.Where(s => s.Ed == p.Ed).Select(s => s.Espacio)).ToHashSet();
        int n = 2; while (usados.Contains(n)) n++;
        return n;
    }

    /// <summary>El siguiente que no use ningún otro perfil, para que no choquen tampoco otro día.</summary>
    public static int PuertoLibre(int desde, Perfil p, string cvar, IEnumerable<Perfil> todos, IEnumerable<int> encendidos, Func<int, bool> libre)
    {
        var usados = todos.Where(x => x != p && x.Ed.Opciones.Any(o => o.Cvar == cvar)).Select(x => int.TryParse(x.Valor(cvar), out var n) ? n : 0).Concat(encendidos).ToHashSet();
        for (int i = 1; i < 64000; i++)
        {
            var n = 1024 + (desde - 1024 + i) % (65536 - 1024);
            if (!usados.Contains(n) && libre(n)) return n;
        }
        return desde;
    }

    public static bool TcpLibre(int p)
    {
        try { var t = new TcpListener(IPAddress.Any, p) { ExclusiveAddressUse = true }; t.Start(); t.Stop(); return true; }
        catch (SocketException) { return false; }
    }

    /// <summary>Borra los datos propios de un perfil eliminado. La carpeta de siempre no se toca nunca.</summary>
    public static void Borrar(Perfil p, string juego)
    {
        if (p.Espacio < 2) return;
        var c = p.Ed.PorRcon ? Servidor.CarpetaPropia(p.Ed, juego, p.Espacio) : Servidor.BibliotecaDe(p.Espacio);
        try { if (Directory.Exists(c)) Directory.Delete(c, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
