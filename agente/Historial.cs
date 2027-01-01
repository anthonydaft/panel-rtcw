// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text;
using System.Text.Json;

namespace PanelCoop;

/// <param name="Quien">"ventana", "tarea" o "agente".</param>
/// <param name="Que">Nombre de la acción, sin lo que llevara escrito: una orden puede contener una contraseña.</param>
public record Suceso(DateTime Hora, string Quien, string Que, string Servidor, bool Bien, string Detalle = "");

/// <summary>Registro de lo que pasó y quién lo pidió. Un renglón por suceso; al llegar a 1 MB se empieza otro y se guarda el anterior.</summary>
public sealed class Historial(string carpeta)
{
    readonly Lock llave = new(); const long Tope = 1_000_000;
    string Ruta => Path.Combine(carpeta, "historial.jsonl");
    public event Action<Suceso>? Nuevo;

    public void Anotar(string quien, string que, string servidor, bool bien, string detalle = "")
    {
        var s = new Suceso(DateTime.Now, quien, que, servidor, bien, detalle.Replace('\n', ' ').Trim() is var t && t.Length > 300 ? t[..300] : t);
        lock (llave)
            try
            {
                if (File.Exists(Ruta) && new FileInfo(Ruta).Length > Tope) File.Move(Ruta, Ruta + ".1", true);
                File.AppendAllText(Ruta, JsonSerializer.Serialize(s, Protocolo.Json) + "\n", new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }      // sin registro se sigue trabajando
        Nuevo?.Invoke(s);
    }

    /// <summary>Los últimos, del más nuevo al más viejo.</summary>
    public List<Suceso> Leer(int cuantos)
    {
        var r = new List<Suceso>();
        lock (llave)
            foreach (var f in new[] { Ruta, Ruta + ".1" })
            {
                if (r.Count >= cuantos || !File.Exists(f)) continue;
                try { foreach (var l in File.ReadLines(f).Reverse()) { if (r.Count >= cuantos) break; try { if (JsonSerializer.Deserialize<Suceso>(l, Protocolo.Json) is { } s) r.Add(s); } catch (JsonException) { } } }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        return r;
    }
}
