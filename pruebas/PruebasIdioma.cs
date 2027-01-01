// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Anthonydaft
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PanelCoop;

/// <summary>Ningún texto se queda en español al cambiar de idioma: se lee el propio código con el analizador de C# y se compara con idiomas/*.json.</summary>
static class PruebasIdioma
{
    /// <summary>Quien escribe un texto en la ventana: lo que reciba suelto es un olvido.</summary>
    static readonly HashSet<string> enseñan = ["Titulo", "Sub", "Nota", "Boton", "Fila", "Escribir", "Avisar", "Sino", "Preguntar", "Botonera"];
    static readonly HashSet<string> colores = ["Rojo", "Verde", "Suave", "Acento", "Texto"];
    /// <summary>No se traducen: comentarios dentro de un .cfg, mapas ("id|Nombre"), avisos para quien programa, errores del canal entre la ventana y el agente, nombres de archivo y el propio selector.</summary>
    static readonly Regex aparte = new(@"^(// Generado por Panel Coop|Falta (registrar|elegir) |Español$|\w+\|[\w '!-]+$|Idioma / Language$|automática$|No se entiende\.$|No existe la petición|Línea demasiado larga|Discord$)");
    static readonly Regex español = new(@"[áéíóúñ¿¡]|\b(el|la|los|las|del|que|en|con|para|por|se|tu|un|una|al|sin|ya)\b", RegexOptions.IgnoreCase);
    /// <summary>Nombres propios y siglas: iguales en todos.</summary>
    static readonly HashSet<string> iguales = ["RealRTCW", "RealRTCW Coop", "Coop", "Enemy Territory", "ET: Legacy", "Steam", "Lua", "V-Sync"];

    static string? Clave(SyntaxNode n)
    {
        if (n is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression)) return l.Token.ValueText;
        if (n is not InterpolatedStringExpressionSyntax s) return null;
        int i = 0; return string.Concat(s.Contents.Select(c => c is InterpolatedStringTextSyntax x ? x.TextToken.ValueText : "{" + i++ + ((InterpolationSyntax)c).FormatClause + "}"));
    }
    static string Quien(InvocationExpressionSyntax i) => i.Expression is MemberAccessExpressionSyntax m ? m.Name.Identifier.Text : i.Expression.ToString();
    /// <summary>La función que recibe ese texto, aunque pase por una condición o una suma.</summary>
    static (string Quien, int Lugar) Recibe(SyntaxNode n)
    {
        for (var x = n; x.Parent != null; x = x.Parent)
            if (x.Parent is ArgumentSyntax a) { if (a.Parent?.Parent is InvocationExpressionSyntax i) return (Quien(i), ((ArgumentListSyntax)a.Parent).Arguments.IndexOf(a)); if (a.Parent is not TupleExpressionSyntax) return ("", 0); }
            else if (x.Parent is LambdaExpressionSyntax or StatementSyntax or InterpolationSyntax) return ("", 0);
        return ("", 0);
    }

    public static void Logica(Action<string, bool, string?> ok)
    {
        var en = Idioma.De("en"); static string Corto(string s) => s.Replace("\n", " ") is var t && t.Length > 60 ? t[..60] + "..." : t;
        static string Huecos(string s) => string.Join(" ", Regex.Matches(s, @"\{\d+(:[^}]*)?\}").Select(m => m.Value).Order());
        ok("idiomas: el inglés está cargado", en.Count > 1000, en.Count.ToString());
        var mal = en.Where(x => Huecos(x.Key) != Huecos(x.Value) || x.Value.Trim() == "" || x.Key.StartsWith(' ') != x.Value.StartsWith(' ') || x.Key.EndsWith(' ') != x.Value.EndsWith(' ')).Select(x => Corto(x.Key)).ToList();
        ok("idiomas: cada traducción lleva los mismos datos y espacios", mal.Count == 0, string.Join(" | ", mal));

        // Lo que se declara en español y se lee traducido.
        var datos = new List<string>();
        foreach (var e in Edicion.Todas)
        {
            datos.AddRange([e.Nombre, e.Etiqueta]); datos.AddRange(e.Trucos.Select(t => t.Nombre)); datos.AddRange(e.MasTrucos.Select(t => t.Texto)); datos.AddRange(e.Entradas.Where(x => x.Comando).SelectMany(x => new[] { x.Detalle, x.Uso }));
            foreach (var o in e.Opciones.Concat(e.OpcionesDeJuego)) { datos.AddRange([o.Nombre, o.Ayuda]); datos.AddRange((o.Lista ?? []).Select(x => x.Texto)); if (o.Tipo == Tipo.Texto && español.IsMatch(o.Defecto)) datos.Add(o.Defecto); }
        }
        datos.AddRange(Comunes.RedCliente.Select(r => r.Texto)); datos.AddRange(Sonidos.Fuentes.Select(f => f.Texto)); datos.AddRange([Respaldos.Diaria, Respaldos.Manual, Respaldos.Antes, Respaldos.Restaurada, Respaldos.Programada]);
        var faltan = datos.Where(t => Regex.IsMatch(t, "[a-zA-Z]{2}") && !en.ContainsKey(t) && !iguales.Contains(t) && !Regex.IsMatch(t, @"^[\w ./-]*\d[\w ./-]*$|^(RTCW|OpenGL).*")).Distinct().ToList();
        ok("idiomas: opciones, trucos y comandos, traducidos", Idioma.Actual == "es" && faltan.Count == 0, string.Join(" | ", faltan.Select(Corto)));

        var raiz = new DirectoryInfo(AppContext.BaseDirectory); while (raiz != null && !Directory.Exists(Path.Combine(raiz.FullName, "idiomas"))) raiz = raiz.Parent;
        if (raiz == null) return;
        var vistos = new HashSet<string>(datos.Concat(datos.Select(d => d.Split("##")[0]))); var sueltos = new List<string>(); var sinClave = new List<string>();
        foreach (var f in new[] { "nucleo", "juegos", "agente", "windows", "codigo" }.SelectMany(d => Directory.GetFiles(Path.Combine(raiz.FullName, d), "*.cs")))
        {
            var arbol = CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(LanguageVersion.Preview));
            foreach (var n in arbol.GetRoot().DescendantNodes())
            {
                if (Clave(n) is not { } k || !Regex.IsMatch(k, @"\p{L}{2}|%")) continue;
                vistos.Add(k); var (quien, lugar) = Recibe(n); var sitio = $"{Path.GetFileName(f)}:{n.GetLocation().GetLineSpan().StartLinePosition.Line + 1} {Corto(k)}";
                bool compara = n.Parent is ConstantPatternSyntax or CaseSwitchLabelSyntax or BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } or EqualsValueClauseSyntax { Parent: ParameterSyntax };
                if (compara) continue;
                if (quien is "Tr" or "Luego") { if (!en.ContainsKey(k)) sinClave.Add(sitio); continue; }
                if (aparte.IsMatch(k)) continue;
                bool campo = n.Ancestors().Any(a => a is FieldDeclarationSyntax or ConstructorDeclarationSyntax { Identifier.Text: ['J', 'u', 'e', 'g', 'o', ..] } or AttributeSyntax) && en.ContainsKey(k);
                if (campo) continue;
                // Text = "...", Content = "...": también se ve.
                if (n.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.Text: "Text" or "Content" or "ToolTip" or "Title" or "Header" } } && Regex.IsMatch(k, @"\p{L}{3}") && !Regex.IsMatch(k, @"^(Panel |\\u)")) { sueltos.Add(sitio); continue; }
                if (español.IsMatch(k) && Regex.IsMatch(k, @"\p{L}{3}") && !Regex.IsMatch(k, @"\\[swdb]|[\^$]$")) sueltos.Add(sitio);
                else if (enseñan.Contains(quien) && lugar == 0 && !colores.Contains(k) && !Regex.IsMatch(k, @"^[a-z_\d ""{}\\>*]+$|^Panel RTCW")) sueltos.Add(sitio);
            }
        }
        foreach (var x in Directory.GetFiles(Path.Combine(raiz.FullName, "codigo"), "*.xaml"))
        {
            var t = File.ReadAllText(x); foreach (Match m in Regex.Matches(t, @"p:Textos '([^']*)'")) { vistos.Add(m.Groups[1].Value); if (!en.ContainsKey(m.Groups[1].Value)) sinClave.Add($"{Path.GetFileName(x)} {m.Groups[1].Value}"); }
            foreach (Match m in Regex.Matches(t, @"(?:AutomationProperties\.Name|\bContent|\bText|\bTexto|ToolTip)=""([^""{&]*\p{L}{3}[^""{]*)""|<(?:Button|TextBlock)[^>/]*>([^<]*\p{L}{3}[^<]*)<")) if ((m.Groups[1].Value + m.Groups[2].Value) is var s && s is not ("Panel RTCW" or "Terminal")) sueltos.Add($"{Path.GetFileName(x)} {s}");
        }
        ok("idiomas: ningún texto suelto en el código", sueltos.Count == 0, "\n     " + string.Join("\n     ", sueltos));
        ok("idiomas: todo lo que se enseña tiene su traducción", sinClave.Count == 0, "\n     " + string.Join("\n     ", sinClave));
        var sobran = en.Keys.Where(k => !vistos.Contains(k)).ToList(); ok("idiomas: no sobran traducciones", sobran.Count == 0, string.Join(" | ", sobran.Select(Corto)));

        try
        {
            Idioma.Poner("en"); int a = 3;
            ok("idiomas: cambia sin reiniciar", Tr("Iniciar servidor") == "Start server" && Juegos.Coop.Opciones[0].Nombre == "Server name" && Juegos.Mp.Etiqueta == "Multiplayer" && Tr($"{a} jugadores") == "3 players" && Juegos.Et.Trucos[0].Nombre == "God mode", null);
            ok("idiomas: respeta llaves y formatos", Tr($"{1234.5:n1} GB") == "1,234.5 GB" && Tr($"no existe {{{a}}} {a:00}") == "no existe {3} 03", Tr($"{1234.5:n1} GB"));
            var p = Lugares.Nuevo("X", Juegos.Mp, []); ok("idiomas: un servidor nuevo nace con sus textos", p.Valor("sv_hostname") == "X" && new Perfil { Edicion = "mp" } is var q && Estrena(q).Valor("sv_hostname") == "RTCW Server", null);
            Idioma.Poner("es"); ok("idiomas: y vuelve", Tr("Iniciar servidor") == "Iniciar servidor" && Tr("Alto##volumen") == "Alto" && Tr("Alto") == "Alto", null);
            Idioma.Poner("xx"); ok("idiomas: uno desconocido se ve en inglés", Idioma.Actual == "en", null);
        }
        finally { Idioma.Poner("es"); }

        // Se guarda con lo demás; quien ya usaba el panel sigue en español.
        var antes = Datos.Carpeta; var dir = Path.Combine(Path.GetTempPath(), "PanelIdioma"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); Datos.Carpeta = dir; var sistema = Environment.GetEnvironmentVariable("PANELRTCW_IDIOMA");
        try
        {
            Environment.SetEnvironmentVariable("PANELRTCW_IDIOMA", "fr"); var d = Datos.Cargar(); ok("idiomas: en un Windows en otro idioma empieza en inglés", d.Idioma == "en" && d.Perfiles.Any(p => p.Nombre == "With friends") && d.Perfiles.Any(p => p.Valor("sv_hostname") == "RTCW Server"), string.Join(",", d.Perfiles.Select(p => p.Nombre)));
            d.Guardar(); Environment.SetEnvironmentVariable("PANELRTCW_IDIOMA", "es"); ok("idiomas: recuerda el elegido", Datos.Cargar().Idioma == "en", null);
            var cp = Respaldos.Crear(d, Respaldos.Manual); d.Idioma = "es"; d.Guardar(); ok("idiomas: restaurar una copia no lo cambia", Respaldos.Restaurar(cp, d).Idioma == "es", null);
            File.WriteAllText(Path.Combine(dir, "perfiles.json"), "{\"Perfiles\":[{\"Nombre\":\"a\",\"Edicion\":\"coop\"}]}"); Environment.SetEnvironmentVariable("PANELRTCW_IDIOMA", "en"); ok("idiomas: al actualizar sigue en español", Datos.Cargar().Idioma == "es", null);
        }
        finally { Environment.SetEnvironmentVariable("PANELRTCW_IDIOMA", sistema); Idioma.Poner("es"); Datos.Carpeta = antes; Directory.Delete(dir, true); }
        static Perfil Estrena(Perfil p) { p.Estrenar(); return p; }
    }
}
