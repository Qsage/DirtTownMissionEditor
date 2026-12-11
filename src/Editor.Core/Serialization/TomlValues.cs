using Tomlyn.Model;
namespace Editor.Core.Serialization;
public static class TomlValues
{
    public static string Text(TomlTable t, string key, string fallback = "") => t.TryGetValue(key, out var v) && v is string s ? s : fallback;
    public static double Number(TomlTable t, string key, double fallback = 0) => t.TryGetValue(key, out var v) ? v switch { long l => l, int i => i, double d => d, float f => f, _ => fallback } : fallback;
    public static int Index(TomlTable t, string key, int fallback = 0)
    {
        if (!t.TryGetValue(key, out var v)) return fallback;
        return v switch { long l when l >= 0 && l <= int.MaxValue => (int)l, int i when i >= 0 => i, _ => -1 };
    }
    public static TomlTable Copy(TomlTable t)
    {
        var copy = new TomlTable();
        foreach (var kv in t) copy[kv.Key] = kv.Value;
        return copy;
    }
}
