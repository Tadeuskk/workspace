using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Workspace;
using Xunit;

namespace Workspace.Tests
{
    /// <summary>
    /// Cada texto visible tiene que tener su traducción al inglés en Strings.cs.
    /// Antes, si se escapaba una, nadie se enteraba (se veía en español con la app en inglés).
    /// </summary>
    public class LocTests
    {
        // Nombres propios o textos que son iguales en los dos idiomas: no hace falta traducirlos.
        static readonly HashSet<string> SameInBothLanguages = new HashSet<string>
        {
            "Microsoft Edge", "Google Chrome", "Firefox", "Brave", "PDF", "Word", "Excel", "English", "Español",
            "Windows Terminal", "GitHub", "YouTube", "Gmail", "Google Classroom", "Discord", "Epic Games", "Workspace",
        };

        internal static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "Workspace", "Workspace.csproj"))) dir = dir.Parent;
            Assert.True(dir != null, "No se encontró la carpeta del repositorio.");
            return dir.FullName;
        }

        static IEnumerable<string> SourceTexts()
        {
            var src = Path.Combine(RepoRoot(), "src", "Workspace");
            foreach (var file in Directory.GetFiles(src, "*.cs"))
            {
                if (Path.GetFileName(file) == "Strings.cs") continue;
                var code = File.ReadAllText(file, Encoding.UTF8);
                foreach (var t in LocCallTexts(code)) yield return t;
                foreach (Match m in Regex.Matches(code, @"new Option\([^,""]*(?:""[^""]*"")?[^,]*,\s*""((?:[^""\\]|\\.)*)""")) yield return Unescape(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(code, @"new LayoutDef\(""[^""]*"",\s*""((?:[^""\\]|\\.)*)""")) yield return Unescape(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(code, @"new Example\(""((?:[^""\\]|\\.)*)""")) yield return Unescape(m.Groups[1].Value);
            }
            foreach (var file in Directory.GetFiles(src, "*.xaml"))
            {
                var xaml = File.ReadAllText(file, Encoding.UTF8);
                foreach (Match m in Regex.Matches(xaml, @"\{local:T '((?:[^'])*)'\}")) yield return m.Groups[1].Value;
            }
        }

        /// <summary>
        /// Textos dentro del primer argumento de Loc.T(...) y Loc.F(...), incluidos los de un "condición ? a : b".
        /// </summary>
        static IEnumerable<string> LocCallTexts(string code)
        {
            foreach (Match m in Regex.Matches(code, @"Loc\.[TF]\("))
            {
                int i = m.Index + m.Length, depth = 1;
                while (i < code.Length && depth > 0)
                {
                    char c = code[i];
                    if (c == '"')
                    {
                        bool interpolated = i > 0 && code[i - 1] == '$';
                        int start = ++i;
                        var sb = new StringBuilder();
                        while (i < code.Length && code[i] != '"') { if (code[i] == '\\') { sb.Append(code[i]); i++; } sb.Append(code[i]); i++; }
                        if (!interpolated && depth == 1) yield return Unescape(sb.ToString());
                        i++;
                        continue;
                    }
                    if (c == '(') depth++;
                    else if (c == ')') depth--;
                    else if (c == ',' && depth == 1) break; // en Loc.F, lo que sigue son los valores
                    i++;
                }
            }
        }

        static string Unescape(string s) => Regex.Unescape(s);

        [Fact]
        public void TodosLosTextosTienenTraduccion()
        {
            var missing = SourceTexts()
                .Where(t => t.Any(char.IsLetter))
                .Where(t => !SameInBothLanguages.Contains(t) && !Strings.En.ContainsKey(t))
                .Distinct()
                .OrderBy(t => t)
                .ToList();
            Assert.True(missing.Count == 0, "Faltan traducciones en Strings.cs:\n" + string.Join("\n", missing));
        }

        [Fact]
        public void NoQuedanTraduccionesSinUso()
        {
            var used = new HashSet<string>(SourceTexts());
            var unused = Strings.En.Keys.Where(k => !used.Contains(k)).OrderBy(k => k).ToList();
            Assert.True(unused.Count == 0, "Traducciones que ya no se usan (borrarlas de Strings.cs):\n" + string.Join("\n", unused));
        }

        [Fact]
        public void LasTraduccionesTienenLosMismosHuecos()
        {
            var bad = new List<string>();
            foreach (var kv in Strings.En)
            {
                var es = Regex.Matches(kv.Key, @"\{\d+\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x);
                var en = Regex.Matches(kv.Value, @"\{\d+\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x);
                if (!es.SequenceEqual(en)) bad.Add(kv.Key);
            }
            Assert.True(bad.Count == 0, "Estas traducciones no tienen los mismos {0}, {1}...:\n" + string.Join("\n", bad));
        }

        [Fact]
        public void SinIdiomaIngles_SeMuestraEnEspanol()
        {
            Loc.SetLanguage("es");
            Assert.Equal("Salir", Loc.T("Salir"));
            Loc.SetLanguage("en");
            try { Assert.Equal("Exit", Loc.T("Salir")); }
            finally { Loc.SetLanguage("es"); }
        }
    }
}
