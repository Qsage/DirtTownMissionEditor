using System.Collections;
using System.Globalization;
using System.Text;
using Tomlyn.Model;

namespace Editor.Core.Serialization;

internal static class TomlInlineValue
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static bool IsArray(object? value) => value is TomlArray or TomlTableArray;

    internal static bool Equal(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null) return false;
        if (a is TomlTable at && b is TomlTable bt)
            return at.Count == bt.Count && at.All(kv => bt.TryGetValue(kv.Key, out var v) && Equal(kv.Value, v));
        if (IsArray(a) && IsArray(b))
        {
            var aa = ((IEnumerable)a).Cast<object?>().ToArray();
            var ba = ((IEnumerable)b).Cast<object?>().ToArray();
            return aa.Length == ba.Length && aa.Zip(ba).All(p => Equal(p.First, p.Second));
        }
        if (a is int ai) a = (long)ai;
        if (b is int bi) b = (long)bi;
        if (a is float af) a = (double)af;
        if (b is float bf) b = (double)bf;
        return a.Equals(b);
    }

    internal static TomlTable Without(TomlTable table, params string[] keys)
    {
        var result = new TomlTable();
        foreach (var kv in table) if (!keys.Contains(kv.Key, StringComparer.Ordinal)) result[kv.Key] = kv.Value;
        return result;
    }

    private static string Quote(string value)
    {
        var s = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': s.Append("\\\""); break;
                case '\\': s.Append("\\\\"); break;
                case '\b': s.Append("\\b"); break;
                case '\t': s.Append("\\t"); break;
                case '\n': s.Append("\\n"); break;
                case '\f': s.Append("\\f"); break;
                case '\r': s.Append("\\r"); break;
                default:
                    if (c < 0x20 || c == 0x7F) s.Append("\\u").Append(((int)c).ToString("X4", Inv));
                    else s.Append(c);
                    break;
            }
        }
        return s.Append('"').ToString();
    }

    private static string Key(string key) => key.Length > 0 && key.All(c =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-') ? key : Quote(key);

    private static string Float(double d)
    {
        if (double.IsNaN(d)) return "nan";
        if (double.IsPositiveInfinity(d)) return "inf";
        if (double.IsNegativeInfinity(d)) return "-inf";
        string s = d.ToString("R", Inv);
        return s.Contains('.') || s.Contains('E') || s.Contains('e') ? s : s + ".0";
    }

    internal static string Write(object? value) => value switch
    {
        string s => Quote(s),
        bool b => b ? "true" : "false",
        long l => l.ToString(Inv),
        int i => i.ToString(Inv),
        double d => Float(d),
        float f => Float(f),
        TomlTable t => "{ " + string.Join(", ", t.Select(kv => Key(kv.Key) + " = " + Write(kv.Value))) + " }",
        TomlArray or TomlTableArray => "[" + string.Join(", ", ((IEnumerable)value).Cast<object?>().Select(Write)) + "]",
        DateTimeOffset dt => dt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", Inv),
        DateTime dt => dt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", Inv) + (dt.Kind == DateTimeKind.Utc ? "Z" : ""),
        DateOnly date => date.ToString("yyyy-MM-dd", Inv),
        TimeOnly time => time.ToString("HH:mm:ss.fffffff", Inv),
        _ => throw new InvalidDataException($"Unsupported value in edited recipe: {value?.GetType().Name ?? "null"}. Source not modified.")
    };
}
