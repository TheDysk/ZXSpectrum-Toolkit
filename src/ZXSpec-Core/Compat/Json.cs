using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
namespace ZXSpec.Core;

/// <summary>Reads and writes the suite's settings and project files. Handles public properties holding text, numbers, booleans, lists, text dictionaries and nested objects.</summary>
public static class Json
{
    public static string Write(object o, bool camelCase = false) { var s = new StringBuilder(); Write(s, o, 0, camelCase); return s.ToString(); }
    static void Write(StringBuilder s, object? o, int depth, bool camel)
    {
        string pad = new(' ', depth * 2 + 2), end = "\n" + new string(' ', depth * 2); void Items<T>(IEnumerable<T> l, char a, char b, Action<T> one) { s.Append(a); bool any = false; foreach (var x in l) { s.Append(any ? ",\n" : "\n").Append(pad); any = true; one(x); } if (any) s.Append(end); s.Append(b); }
        switch (o)
        {
            case null: s.Append("null"); break; case string t: Text(s, t); break; case bool b: s.Append(b ? "true" : "false"); break; case Enum e: Text(s, e.ToString()); break; case IFormattable f: s.Append(f.ToString(null, CultureInfo.InvariantCulture)); break;
            case IDictionary d: Items(Entries(d), '{', '}', e => { Text(s, (string)e.Key); s.Append(": "); Write(s, e.Value, depth + 1, camel); }); break; case IEnumerable l: Items(l.Cast<object?>(), '[', ']', x => Write(s, x, depth + 1, camel)); break;
            default: Items(Properties(o.GetType()), '{', '}', p => { Text(s, camel ? char.ToLowerInvariant(p.Name[0]) + p.Name.Substring(1) : p.Name); s.Append(": "); Write(s, p.GetValue(o), depth + 1, camel); }); break;
        }
    }
    static IEnumerable<DictionaryEntry> Entries(IDictionary d) { for (var e = d.GetEnumerator(); e.MoveNext();) yield return e.Entry; }
    static IEnumerable<PropertyInfo> Properties(Type t) => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.CanWrite);
    static void Text(StringBuilder s, string t) { s.Append('"'); foreach (char c in t) _ = c switch { '"' => s.Append("\\\""), '\\' => s.Append("\\\\"), '\n' => s.Append("\\n"), '\r' => s.Append("\\r"), '\t' => s.Append("\\t"), < ' ' => s.Append("\\u").Append(((int)c).ToString("x4")), _ => s.Append(c) }; s.Append('"'); }

    /// <summary>Property names are matched without regard to case, and unknown ones are ignored.</summary>
    public static T Read<T>(string text) where T : new() { var p = new Parser(text); var v = p.Document(); if (v is not Dictionary<string, object?>) throw new FormatException("The file is not a JSON object."); return (T)Convert(v, typeof(T))!; }
    static object? Convert(object? v, Type t)
    {
        var u = Nullable.GetUnderlyingType(t); if (v == null) return u != null || !t.IsValueType ? null : throw Bad(t); t = u ?? t; if (t == typeof(string)) return v as string ?? throw Bad(t); if (t == typeof(bool)) return v is bool ? v : throw Bad(t);
        if (t.IsEnum) { try { return v is string n ? Enum.Parse(t, n, true) : throw Bad(t); } catch (ArgumentException) { throw Bad(t); } } if (t.IsPrimitive) { try { return v is double d ? System.Convert.ChangeType(d, t, CultureInfo.InvariantCulture) : throw Bad(t); } catch (OverflowException) { throw Bad(t); } }
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { var l = (IList)Activator.CreateInstance(t)!; foreach (var x in v as List<object?> ?? throw Bad(t)) l.Add(Convert(x, t.GetGenericArguments()[0])); return l; } var map = v as Dictionary<string, object?> ?? throw Bad(t);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>)) { var d = (IDictionary)Activator.CreateInstance(t)!; foreach (var p in map) d[p.Key] = Convert(p.Value, t.GetGenericArguments()[1]); return d; }
        var o = Activator.CreateInstance(t)!; foreach (var p in Properties(t)) foreach (var m in map) if (m.Key.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) { if (m.Value == null && p.PropertyType.IsClass) continue; p.SetValue(o, Convert(m.Value, p.PropertyType)); } return o;
    }
    static FormatException Bad(Type t) => new($"The file has a value of the wrong kind where a {t.Name} is expected.");
    sealed class Parser
    {
        readonly string _s; int _i; int _depth; public Parser(string s) => _s = s.TrimStart('\uFEFF'); FormatException Err(string m) => new($"{m} at position {_i} of the file."); void Space() { while (_i < _s.Length && _s[_i] is ' ' or '\t' or '\r' or '\n') { if (++_i >= _s.Length) break; } } bool Is(char c) { Space(); if (_i < _s.Length && _s[_i] == c) { _i++; return true; } return false; } void Need(char c) { if (!Is(c)) throw Err($"Expected '{c}'"); }
        public object? Document() { var v = Value(); Space(); return _i == _s.Length ? v : throw Err("Unexpected text"); }
        object? Value()
        {
            if (++_depth > 64) throw Err("Too many levels"); try
            {
                Space(); if (_i >= _s.Length) throw Err("Unexpected end"); if (Is('{')) { var d = new Dictionary<string, object?>(); if (Is('}')) return d; do { Space(); var k = Str(); Need(':'); d[k] = Value(); } while (Is(',')); Need('}'); return d; } if (Is('[')) { var l = new List<object?>(); if (Is(']')) return l; do l.Add(Value()); while (Is(',')); Need(']'); return l; } if (_s[_i] == '"') return Str();
                int st = _i; while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] is '-' or '+' or '.')) _i++; var w = _s.Substring(st, _i - st); return w switch { "true" => true, "false" => false, "null" => null, _ => double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : throw Err("Unexpected text") };
            }
            finally { _depth--; }
        }
        string Str() { if (_i >= _s.Length || _s[_i++] != '"') throw Err("Expected text in quotes"); var b = new StringBuilder(); while (true) { if (_i >= _s.Length) throw Err("Missing closing quote"); char c = _s[_i++]; if (c == '"') return b.ToString(); if (c != '\\') { b.Append(c); continue; } if (_i >= _s.Length) throw Err("Missing closing quote"); c = _s[_i++]; if (c == 'u') { if (_i + 4 > _s.Length || !ushort.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h)) throw Err("Bad character code"); b.Append((char)h); _i += 4; } else b.Append(c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', '"' or '\\' or '/' => c, _ => throw Err("Bad escape") }); } }
    }
}
