using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Workspace
{
    /// <summary>
    /// Lector y escritor de JSON mínimo, sin dependencias externas.
    /// Reemplaza a System.Text.Json (7 DLL que había que cargar desde memoria, algo que los antivirus miran con sospecha).
    /// Lee: objetos → Dictionary&lt;string, object&gt; (sin distinguir mayúsculas), listas → List&lt;object&gt;,
    /// textos → string, números → double, true/false → bool, null → null.
    /// Acepta comentarios (// y /* */) y comas sobrantes, igual que antes.
    /// </summary>
    public static class Json
    {
        public sealed class ParseException : FormatException
        {
            public ParseException(string message, int pos) : base($"{message} (posición {pos})") { }
        }

        // ---------------- Lectura ----------------

        public static object Parse(string text)
        {
            if (text == null) throw new ParseException("Texto vacío", 0);
            int i = 0;
            if (text.Length > 0 && text[0] == '﻿') i = 1; // BOM
            var value = ReadValue(text, ref i, 0);
            SkipWs(text, ref i);
            if (i < text.Length) throw new ParseException("Sobra texto al final", i);
            return value;
        }

        const int MaxDepth = 64;

        static object ReadValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new ParseException("Demasiados niveles", i);
            SkipWs(s, ref i);
            if (i >= s.Length) throw new ParseException("Fin inesperado", i);
            char c = s[i];
            switch (c)
            {
                case '{': return ReadObject(s, ref i, depth);
                case '[': return ReadArray(s, ref i, depth);
                case '"': return ReadString(s, ref i);
                case 't': Expect(s, ref i, "true"); return true;
                case 'f': Expect(s, ref i, "false"); return false;
                case 'n': Expect(s, ref i, "null"); return null;
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber(s, ref i);
                    throw new ParseException($"Carácter inesperado '{c}'", i);
            }
        }

        static Dictionary<string, object> ReadObject(string s, ref int i, int depth)
        {
            var obj = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new ParseException("Objeto sin cerrar", i);
                if (s[i] == '}') { i++; return obj; }
                if (s[i] != '"') throw new ParseException("Se esperaba un nombre entre comillas", i);
                var key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new ParseException("Se esperaba ':'", i);
                i++;
                obj[key] = ReadValue(s, ref i, depth + 1);
                SkipWs(s, ref i);
                if (i >= s.Length) throw new ParseException("Objeto sin cerrar", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return obj; }
                throw new ParseException("Se esperaba ',' o '}'", i);
            }
        }

        static List<object> ReadArray(string s, ref int i, int depth)
        {
            var list = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new ParseException("Lista sin cerrar", i);
                if (s[i] == ']') { i++; return list; }
                list.Add(ReadValue(s, ref i, depth + 1));
                SkipWs(s, ref i);
                if (i >= s.Length) throw new ParseException("Lista sin cerrar", i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return list; }
                throw new ParseException("Se esperaba ',' o ']'", i);
            }
        }

        static string ReadString(string s, ref int i)
        {
            i++; // "
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            throw new ParseException("Escape \\u inválido", i);
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: throw new ParseException($"Escape inválido '\\{e}'", i);
                }
            }
            throw new ParseException("Texto sin cerrar", i);
        }

        static double ReadNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && "0123456789.eE+-".IndexOf(s[i]) >= 0) i++;
            var t = s.Substring(start, i - start);
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                throw new ParseException($"Número inválido '{t}'", start);
            return d;
        }

        static void Expect(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw new ParseException($"Se esperaba '{word}'", i);
            i += word.Length;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0) throw new ParseException("Comentario sin cerrar", i);
                    i = end + 2;
                    continue;
                }
                return;
            }
        }

        // ---------------- Acceso cómodo a valores leídos ----------------

        public static Dictionary<string, object> Obj(this Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;

        public static List<object> Arr(this Dictionary<string, object> o, string key) =>
            o != null && o.TryGetValue(key, out var v) ? v as List<object> : null;

        public static bool Has(this Dictionary<string, object> o, string key) => o != null && o.ContainsKey(key);

        /// <summary>Texto; si el valor es un número o booleano lo convierte. null si no está o es null.</summary>
        public static string Str(this Dictionary<string, object> o, string key)
        {
            if (o == null || !o.TryGetValue(key, out var v) || v == null) return null;
            switch (v)
            {
                case string s: return s;
                case double d: return d.ToString(CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                default: return null;
            }
        }

        public static bool? Bool(this Dictionary<string, object> o, string key)
        {
            if (o == null || !o.TryGetValue(key, out var v)) return null;
            if (v is bool b) return b;
            if (v is string s && bool.TryParse(s.Trim(), out var p)) return p;
            if (v is double d) return d != 0;
            return null;
        }

        /// <summary>Número; acepta también números escritos como texto ("15").</summary>
        public static double? Num(this Dictionary<string, object> o, string key)
        {
            if (o == null || !o.TryGetValue(key, out var v)) return null;
            if (v is double d) return d;
            if (v is string s && double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) return p;
            return null;
        }

        // ---------------- Escritura ----------------

        /// <summary>Escribe JSON con sangría de 2 espacios (mismo aspecto que el archivo de versiones anteriores).</summary>
        public sealed class Writer
        {
            readonly StringBuilder sb = new StringBuilder();
            readonly Stack<bool> first = new Stack<bool>();
            int depth;
            bool afterName;

            public override string ToString() => sb.ToString();

            void BeforeValue()
            {
                if (afterName) { afterName = false; return; }
                if (first.Count == 0) return;
                if (!first.Peek()) sb.Append(',');
                first.Pop(); first.Push(false);
                NewLine();
            }

            void NewLine()
            {
                sb.Append("\r\n");
                sb.Append(' ', depth * 2);
            }

            public Writer BeginObject() { BeforeValue(); sb.Append('{'); first.Push(true); depth++; return this; }
            public Writer BeginArray() { BeforeValue(); sb.Append('['); first.Push(true); depth++; return this; }

            public Writer EndObject() => End('}');
            public Writer EndArray() => End(']');

            Writer End(char c)
            {
                depth--;
                bool empty = first.Pop();
                if (!empty) NewLine();
                sb.Append(c);
                return this;
            }

            public Writer Name(string name)
            {
                BeforeValue();
                WriteString(name);
                sb.Append(": ");
                afterName = true;
                return this;
            }

            public Writer Value(string v) { BeforeValue(); if (v == null) sb.Append("null"); else WriteString(v); return this; }
            public Writer Value(bool v) { BeforeValue(); sb.Append(v ? "true" : "false"); return this; }
            public Writer Value(long v) { BeforeValue(); sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }

            public Writer Prop(string name, string v) => Name(name).Value(v);
            public Writer Prop(string name, bool v) => Name(name).Value(v);
            public Writer Prop(string name, long v) => Name(name).Value(v);

            /// <summary>Solo escribe la propiedad si el valor no es null (igual que antes: los null no se guardaban).</summary>
            public Writer PropIfNotNull(string name, string v) => v == null ? this : Prop(name, v);

            void WriteString(string s)
            {
                sb.Append('"');
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        default:
                            if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else sb.Append(c);
                            break;
                    }
                }
                sb.Append('"');
            }
        }
    }
}
