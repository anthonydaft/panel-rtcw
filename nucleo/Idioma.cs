// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace PanelCoop;

/// <summary>
/// Los textos se escriben en español dentro del código, y ese mismo texto es la clave: los demás idiomas son un archivo que lo
/// empareja con su traducción (idiomas/en.json y, para las explicaciones de comandos, idiomas/en.comandos.json).
/// Lo que le falte a un idioma se ve en inglés y, si tampoco está, en español.
/// </summary>
public static class Idioma
{
    /// <summary>Cada uno con su propio nombre: así lo encuentra quien no entiende el actual.</summary>
    public static readonly (string Id, string Nombre)[] Todos = [("es", "Español"), ("en", "English")];
    static readonly Dictionary<string, Dictionary<string, string>> textos = [];
    static Dictionary<string, string>? suyos, reserva;

    public static string Actual { get; private set; } = Sistema;
    /// <summary>El de este PC, si lo hay; si no, inglés.</summary>
    public static string Sistema => (Environment.GetEnvironmentVariable("PANELRTCW_IDIOMA") ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) is var c && Vale(c) ? c : "en";
    public static bool Vale(string id) => Todos.Any(i => i.Id == id);
    public static void Poner(string id) { Actual = Vale(id) ? id : "en"; suyos = textos.GetValueOrDefault(Actual); reserva = Actual == "es" ? null : textos.GetValueOrDefault("en"); }

    /// <summary>Añade los archivos de idioma que van dentro de un programa: "en.json", "en.comandos.json"...</summary>
    public static void Leer(Assembly de)
    {
        foreach (var n in de.GetManifestResourceNames().Where(n => n.EndsWith(".json") && Vale(n.Split('.')[0])))
        {
            using var r = de.GetManifestResourceStream(n)!; var id = n.Split('.')[0];
            if (!textos.TryGetValue(id, out var d)) textos[id] = d = [];
            foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(r)!) d[k] = v;
        }
        Poner(Actual);
    }

    /// <summary>Lo que tiene un idioma, para las pruebas.</summary>
    public static IReadOnlyDictionary<string, string> De(string id) => textos.GetValueOrDefault(id) ?? [];

    /// <summary>Marca un texto que se traducirá después, al enseñarlo: así no se escapa a la prueba de los idiomas.</summary>
    public static string Luego(string texto) => texto;
    /// <summary>Cómo se escriben los números: en español, como diga Windows.</summary>
    public static CultureInfo Cultura => Actual == "es" ? CultureInfo.CurrentCulture : CultureInfo.InvariantCulture;

    /// <summary>El texto en el idioma elegido. Si una palabra necesita dos traducciones, se distingue así: "Alto##volumen".</summary>
    public static string Tr(string texto) => suyos != null && suyos.TryGetValue(texto, out var t) || reserva != null && reserva.TryGetValue(texto, out t) ? t! : texto.Split("##")[0];
    /// <summary>Con datos dentro: la clave es "Cambiando a {0} ({1})...", y cada idioma los pone en su orden.</summary>
    public static string Tr(Frase f) => string.Format(Cultura, Tr(f.Clave), f.Datos);

    /// <summary>Convierte un texto con datos ($"...") en su clave y sus datos.</summary>
    [InterpolatedStringHandler]
    public sealed class Frase(int letras, int huecos)
    {
        readonly StringBuilder clave = new(letras + huecos * 3); readonly List<object?> datos = new(huecos);
        public string Clave => clave.ToString();
        public object?[] Datos => [.. datos];
        public void AppendLiteral(string s) => clave.Append(s.Replace("{", "{{").Replace("}", "}}"));
        public void AppendFormatted<T>(T v) => AppendFormatted(v, null);
        public void AppendFormatted<T>(T v, string? format) { clave.Append('{').Append(datos.Count); if (format != null) clave.Append(':').Append(format); clave.Append('}'); datos.Add(v); }
    }
}
