using Editor.Core.Serialization;
using Tomlyn.Model;

namespace Editor.Core.Models;

// Only mission state is copied. The source text, recipe, and terrain stay untouched.
public sealed class MissionHistory
{
    private readonly List<Mission[]> _states = new();
    private int _cursor;
    private object? _group;
    public const int Limit = 200;
    public bool CanUndo => _cursor > 0;
    public bool CanRedo => _cursor + 1 < _states.Count;
    public bool IsDirty(SiteDocument doc) => !Same(_saved, doc.Missions);
    private Mission[] _saved = Array.Empty<Mission>();

    public void Reset(SiteDocument doc)
    {
        _saved = Clone(doc.Missions);
        _states.Clear(); _states.Add(Clone(doc.Missions)); _cursor = 0; _group = null;
    }
    // Keep only the contiguous history segment that can be saved using the
    // existing writer without resurrecting IDs or removing persisted keys.
    public void MarkSaved(SiteDocument doc)
    {
        EndGroup();
        if (_states.Count == 0 || !Same(_states[_cursor], doc.Missions))
        {
            Reset(doc);
            return;
        }
        int first = _cursor, last = _cursor;
        while (first > 0 && Compatible(_states[first - 1], doc.Missions)) first--;
        while (last + 1 < _states.Count && Compatible(_states[last + 1], doc.Missions)) last++;
        var retained = _states.GetRange(first, last - first + 1);
        _cursor -= first;
        _states.Clear(); _states.AddRange(retained);
        _states[_cursor] = Clone(doc.Missions);
        _saved = Clone(doc.Missions);
    }

    private static bool Compatible(IReadOnlyList<Mission> a, IReadOnlyList<Mission> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            var x = a[i]; var y = b[i];
            if (x.BaselineIndex != y.BaselineIndex || x.SourcePosition != y.SourcePosition ||
                x.Tasks.Count != y.Tasks.Count || (x.Road == null) != (y.Road == null) ||
                !SameKeys(x.Properties, y.Properties, true)) return false;
            if (x.Road != null && !SameKeys(x.Road.Properties, y.Road!.Properties, true)) return false;
            for (int j = 0; j < x.Tasks.Count; j++)
                if (x.Tasks[j].Id != y.Tasks[j].Id || x.Tasks[j].Kind != y.Tasks[j].Kind ||
                    !SameKeys(x.Tasks[j].Properties, y.Tasks[j].Properties, false)) return false;
        }
        return true;
    }
    private static bool SameKeys(TomlTable a, TomlTable b, bool ignoreKind)
    {
        var ignored = ignoreKind ? new[] { "tool", "kind", "mission" } : new[] { "tool", "mission" };
        return new HashSet<string>(a.Keys.Where(k => !ignored.Contains(k)), StringComparer.Ordinal)
            .SetEquals(b.Keys.Where(k => !ignored.Contains(k)));
    }
    public void EndGroup() => _group = null;
    public void Record(SiteDocument doc, object? group = null)
    {
        if (_states.Count == 0) throw new InvalidOperationException("History must be initialized.");
        if (Same(_states[_cursor], doc.Missions)) { if (group == null) EndGroup(); return; }
        bool merge = group != null && ReferenceEquals(group, _group) && _cursor > 0 && !CanRedo;
        if (CanRedo) _states.RemoveRange(_cursor + 1, _states.Count - _cursor - 1);
        var next = Clone(doc.Missions);
        if (merge)
        {
            if (Same(_states[_cursor - 1], next)) { _states.RemoveAt(_cursor--); _group = null; return; }
            _states[_cursor] = next;
        }
        else { _states.Add(next); _cursor++; }
        if (_states.Count > Limit + 1) { _states.RemoveAt(0); _cursor--; }
        _group = group;
    }
    public bool Undo(SiteDocument doc) => Step(doc, -1);
    public bool Redo(SiteDocument doc) => Step(doc, 1);
    private bool Step(SiteDocument doc, int delta)
    {
        EndGroup(); int next = _cursor + delta;
        if (next < 0 || next >= _states.Count) return false;
        var copy = Clone(_states[next]);
        doc.Missions.Clear(); doc.Missions.AddRange(copy); _cursor = next;
        return true;
    }
    private static Mission[] Clone(IEnumerable<Mission> missions) => missions.Select(m =>
    {
        var copy = new Mission { Index = m.Index, BaselineIndex = m.BaselineIndex, SourcePosition = m.SourcePosition };
        foreach (var kv in m.Properties) copy.Properties[kv.Key] = CloneValue(kv.Value);
        foreach (var t in m.Tasks) copy.Tasks.Add(new MissionTask { SourcePosition = t.SourcePosition, Properties = CloneTable(t.Properties) });
        if (m.Road != null) copy.Road = new RoadGuidance(CloneTable(m.Road.Properties)) { SourcePosition = m.Road.SourcePosition };
        return copy;
    }).ToArray();
    private static TomlTable CloneTable(TomlTable t)
    {
        var copy = new TomlTable(); foreach (var kv in t) copy[kv.Key] = CloneValue(kv.Value); return copy;
    }
    private static object CloneValue(object value)
    {
        if (value is TomlTable t) return CloneTable(t);
        if (value is TomlArray a) { var copy = new TomlArray(); foreach (var v in a) copy.Add(CloneValue(v!)); return copy; }
        if (value is TomlTableArray ta) { var copy = new TomlTableArray(); foreach (var v in ta) copy.Add(CloneTable(v)); return copy; }
        return value;
    }
    private static bool Same(IReadOnlyList<Mission> a, IReadOnlyList<Mission> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            var x = a[i]; var y = b[i];
            if (x.BaselineIndex != y.BaselineIndex || !Fields(x.Properties, y.Properties, true) || x.Tasks.Count != y.Tasks.Count || (x.Road == null) != (y.Road == null)) return false;
            if (x.Road != null && !Fields(x.Road.Properties, y.Road!.Properties, true)) return false;
            for (int j = 0; j < x.Tasks.Count; j++) if (!Fields(x.Tasks[j].Properties, y.Tasks[j].Properties, false)) return false;
        }
        return true;
    }
    private static bool Fields(TomlTable a, TomlTable b, bool ignoreKind) => TomlInlineValue.Equal(
        TomlInlineValue.Without(a, ignoreKind ? new[] { "tool", "kind", "mission" } : new[] { "tool", "mission" }),
        TomlInlineValue.Without(b, ignoreKind ? new[] { "tool", "kind", "mission" } : new[] { "tool", "mission" }));
}
