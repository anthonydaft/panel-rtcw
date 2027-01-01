// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.Json;

namespace PanelCoop;

/// <summary>Quién puede pedir qué. Por el canal local solo entra el mismo usuario de Windows, con todos los permisos.</summary>
public enum Papel { Observador, Operador, Administrador }

/// <summary>Lo que se envían la ventana y el agente: un objeto JSON por línea.</summary>
public static class Protocolo
{
    public const int Api = 1, TopeLinea = 256 * 1024;
    public static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, PropertyNameCaseInsensitive = true };
    /// <summary>Distinto en cada carpeta de datos: dos paneles con datos distintos no se mezclan.</summary>
    public static string Canal(string carpeta) => "PanelRTCW-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(carpeta).TrimEnd('\\', '/').ToLowerInvariant())))[..24];
}

public record Peticion(long Id, string Que, JsonElement? Con = null);
/// <summary>Respuesta a una petición (Id) o noticia (Noticia).</summary>
public record Mensaje(long Id, string? Noticia, string? Fallo, object? Datos);
public record MensajeLeido(long Id, string? Noticia, string? Fallo, JsonElement? Datos);

public record Saludo(string Version, int Api, int Pid);
public record EstadoServidor(string Perfil, Estado Estado, string Mapa, Jugador[] Jugadores, int Espacio, int Puerto, int PuertoReparto, string Anfitrion, DateTime? Desde, double Cpu, long Memoria, string Ed, string Mod, string Biblioteca, bool ConMapa, string ArchivoMapa, string[] Rasgos, int Pid, bool Ocupado);
/// <param name="Color">null si es una línea del propio servidor.</param>
public record Renglones(string Perfil, string Texto, string? Color);

/// <summary>Lo que el agente cambió en un perfil al encenderlo o al relanzarlo.</summary>
public record Cambio(string Perfil, int Espacio, string Mapa, Dictionary<string, string> Valores)
{
    public static Cambio De(Perfil p) => new(p.Id, p.Espacio, p.Mapa, new[] { "net_port", p.Ed.OpcionPuertoWeb }.Where(k => k != null && p.Valores.ContainsKey(k)).ToDictionary(k => k!, k => p.Valores[k!]));
    public void En(Perfil p) { p.Espacio = Espacio; p.Mapa = Mapa; foreach (var (k, v) in Valores) p.Valores[k] = v; }
}
public record TareaVista(string Id, DateTime? Proxima, DateTime? Ultima);
