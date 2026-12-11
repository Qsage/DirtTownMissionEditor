using System.Collections;
using System.Text;
using Editor.Core.Models;
using Editor.Core.Recipe;
using Tomlyn.Model;

namespace Editor.Core.Serialization;

public sealed record MissionSaveReport(string Path, string Mode, string? BackupPath,
    bool Written, int PreservedMapOperations, int Missions, int Tasks);

/// <summary>Edits only supported mission recipe rows; validates before touching the destination.</summary>
public static class TomlMissionWriter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private sealed record Plan(SiteDocument Parsed, string Mode, int Preserved);

    public static MissionSaveReport Save(SiteDocument document, string destination, bool allowOverwrite = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        string source = Path.GetFullPath(document.FilePath);
        string target = Path.GetFullPath(destination);
        bool sameFile = string.Equals(source, target, PathComparison);
        // Relative heightmaps, brushes and other assets are not copied by a mission editor.
        if (!string.Equals(Path.GetDirectoryName(source), Path.GetDirectoryName(target), PathComparison))
            throw new InvalidOperationException("Save As must stay in the original map folder to preserve relative assets. Copy the complete map folder first if you need another location.");
        if (!string.Equals(Path.GetExtension(target), ".toml", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The destination must be a .toml map.");

        byte[] sourceBytes = Encode(document.OriginalText, document.SourceHasUtf8Bom);
        byte[]? previous = File.Exists(target) ? File.ReadAllBytes(target) : null;
        if (sameFile && (previous == null || !previous.AsSpan().SequenceEqual(sourceBytes)))
            throw new IOException("The original map changed on disk or was removed after opening. Reload it, or use Save As with another filename.");
        if (!sameFile && previous != null && !allowOverwrite)
            throw new IOException("Destination already exists. Confirm overwrite or choose another filename.");

        // Parse and validate everything in memory first. No output file exists yet.
        var plan = Build(document, target);
        byte[] next = Encode(plan.Parsed.OriginalText, plan.Parsed.SourceHasUtf8Bom);
        bool unchanged = sameFile && next.AsSpan().SequenceEqual(sourceBytes);
        string? backup = null;
        if (!unchanged)
        {
            string folder = Path.GetDirectoryName(target)!;
            string temp = Path.Combine(folder, ".dirtmission-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(next);
                    stream.Flush(flushToDisk: true);
                }
                // Recheck immediately before replacement; never silently overwrite an
                // externally changed file. This is not a cross-process locking protocol.
                if (previous != null)
                {
                    if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(previous))
                        throw new IOException("Destination changed during saving; no replacement performed.");
                    backup = target + ".bak";
                    if (File.Exists(backup)) backup = target + "." + Guid.NewGuid().ToString("N") + ".bak";
                    // Same-directory atomic replacement on supported file systems.
                    // Do not fall back to truncating the original file.
                    File.Replace(temp, target, backup);
                }
                else
                {
                    File.Move(temp, target, overwrite: false);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { /* Do not hide a save/replace error. */ }
                catch (UnauthorizedAccessException) { }
            }
        }
        // Do not swap the live mission instances: tree selection and properties keep them.
        document.AcceptSavedSource(plan.Parsed);
        return new MissionSaveReport(target, plan.Mode, backup, !unchanged, plan.Preserved,
            document.Missions.Count, document.Missions.Sum(m => m.Tasks.Count));
    }

    private static byte[] Encode(string text, bool bom)
    {
        var bytes = Utf8.GetBytes(text);
        if (!bom) return bytes;
        var result = new byte[bytes.Length + 3];
        result[0] = 0xEF; result[1] = 0xBB; result[2] = 0xBF;
        bytes.CopyTo(result, 3);
        return result;
    }

    private static bool MissionOperation(RecipeOperation op) => op.Tool switch
    {
        "task_add" or "task_delete" or "task_move" => true,
        "mission_set" => op.Kind is "mission" or "road",
        "mission_delete" => op.Kind is "" or "mission" or "name" or "road",
        _ => false
    };
    private static bool MissionLike(RecipeOperation op) => op.Tool.StartsWith("task_", StringComparison.OrdinalIgnoreCase)
        || op.Tool.StartsWith("mission_", StringComparison.OrdinalIgnoreCase);

    private static TomlTable MissionFields(Mission m) => TomlInlineValue.Without(m.Properties, "tool", "kind", "mission");
    private static TomlTable TaskFields(MissionTask t) => TomlInlineValue.Without(t.Properties, "tool", "mission");
    private static TomlTable RoadFields(RoadGuidance r) => TomlInlineValue.Without(r.Properties, "tool", "kind", "mission");
    private static bool Equal(object? a, object? b) => TomlInlineValue.Equal(a, b);

    private static bool SameStructure(SiteDocument a, SiteDocument b)
    {
        if (a.Missions.Count != b.Missions.Count) return false;
        for (int i = 0; i < a.Missions.Count; i++)
        {
            var x = a.Missions[i]; var y = b.Missions[i];
            if ((x.Road == null) != (y.Road == null) || x.Tasks.Count != y.Tasks.Count) return false;
            for (int j = 0; j < x.Tasks.Count; j++)
                if (x.Tasks[j].Id != y.Tasks[j].Id || x.Tasks[j].Kind != y.Tasks[j].Kind) return false;
        }
        return true;
    }

    private static bool SameMissions(SiteDocument a, SiteDocument b)
    {
        if (!SameStructure(a, b)) return false;
        for (int i = 0; i < a.Missions.Count; i++)
        {
            var x = a.Missions[i]; var y = b.Missions[i];
            if (!Equal(MissionFields(x), MissionFields(y))) return false;
            if (x.Road != null && y.Road != null && !Equal(RoadFields(x.Road), RoadFields(y.Road))) return false;
            for (int j = 0; j < x.Tasks.Count; j++)
                if (!Equal(TaskFields(x.Tasks[j]), TaskFields(y.Tasks[j]))) return false;
        }
        return true;
    }

    private static bool RefersToMission(object? value)
    {
        if (value is string s) return s.StartsWith("task:", StringComparison.OrdinalIgnoreCase);
        if (value is TomlTable table)
            return table.Any(kv => kv.Key.Equals("mission", StringComparison.OrdinalIgnoreCase)
                || kv.Key.Equals("mission_id", StringComparison.OrdinalIgnoreCase)
                || kv.Key.Equals("task_id", StringComparison.OrdinalIgnoreCase)
                || kv.Key.Equals("task", StringComparison.OrdinalIgnoreCase)
                || RefersToMission(kv.Value));
        if (value is TomlArray or TomlTableArray)
            return ((IEnumerable)value).Cast<object?>().Any(RefersToMission);
        return false;
    }

    private static void CheckSource(SiteDocument original, bool rebuild)
    {
        if (rebuild && RefersToMission(TomlInlineValue.Without(original.Root, "recipe")))
            throw new InvalidDataException("Map data outside recipe refers to missions; structural save blocked.");
        foreach (var op in original.Operations)
        {
            if (!MissionOperation(op))
            {
                if (MissionLike(op) || RefersToMission(op.Raw))
                    throw new InvalidDataException($"recipe[{op.Position}] has an unsupported mission dependency ({op.Tool}/{op.Kind}). Edited save blocked to avoid data loss.");
                continue;
            }
            if (original.Warnings.Any(w => w.StartsWith($"recipe[{op.Position}]:", StringComparison.Ordinal)))
                throw new InvalidDataException($"recipe[{op.Position}] has an unresolved mission operation. Edited save blocked.");
            // Unknown command parameters could change the history semantics.
            if (op.Tool is "task_move" or "task_delete" or "mission_delete")
            {
                string[] allowed = op.Tool switch
                {
                    "task_move" => ["tool", "id", "pos"],
                    "task_delete" => ["tool", "id"],
                    _ => ["tool", "kind", "mission"]
                };
                if (op.Raw.Any(kv => !allowed.Contains(kv.Key, StringComparer.Ordinal)))
                    throw new InvalidDataException($"recipe[{op.Position}] contains unknown history parameters; edited save blocked.");
            }
        }
    }

    private static void ValidateMissions(SiteDocument edited)
    {
        if (edited.Missions.Count > 10001) throw new InvalidDataException("Too many missions.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < edited.Missions.Count; i++)
        {
            var m = edited.Missions[i];
            if (m.Index != i) throw new InvalidDataException("Mission indices are not contiguous.");
            foreach (var t in m.Tasks)
            {
                string label = $"Mission {i}, {t.Id}";
                if (string.IsNullOrWhiteSpace(t.Id) || !ids.Add(t.Id)) throw new InvalidDataException($"{label}: missing or duplicate task ID.");
                if (string.IsNullOrWhiteSpace(t.Kind)) throw new InvalidDataException($"{label}: missing task kind.");
                var p = t.Properties;
                if (t.Geometry is GeometryKind.Rectangle or GeometryKind.Circle)
                {
                    Number(p, "x", label, required: true); Number(p, "z", label, required: true);
                    if (t.Geometry == GeometryKind.Rectangle)
                    {
                        Number(p, "sx", label, required: true, positive: true);
                        Number(p, "sz", label, required: true, positive: true);
                        Number(p, "yaw_deg", label);
                    }
                    else Number(p, "radius", label, required: true, positive: true);
                }
                foreach (string key in new[] {"pay", "tonnes", "count", "tolerance", "depth", "half_min", "length"})
                    Number(p, key, label, nonnegative: true, integer: key == "count");
                foreach (string key in new[] {"share", "spoiled"}) Number(p, key, label, nonnegative: true, max: 1);
                Number(p, "step", label, positive: true);
                Number(p, "height", label);
            }
            if (m.Road is RoadGuidance road)
            {
                string label = $"Mission {i}, road";
                var p = road.Properties;
                var a = Endpoint(p, "from", label); var b = Endpoint(p, "to", label);
                if (a == b) throw new InvalidDataException($"{label}: FROM and TO must differ.");
                Number(p, "width", label, required: true, positive: true);
                foreach (string key in new[] {"window", "from_reach", "to_reach"}) Number(p, key, label, nonnegative: true);
            }
        }
    }

    private static double AsNumber(object? value) => value switch
    { long l => l, int i => i, double d => d, float f => f, _ => double.NaN };
    private static (double, double) Endpoint(TomlTable p, string key, string label)
    {
        if (p.TryGetValue(key, out var v) && v is TomlArray a && a.Count == 2)
        {
            double x = AsNumber(a[0]), z = AsNumber(a[1]);
            if (double.IsFinite(x) && double.IsFinite(z)) return (x, z);
        }
        throw new InvalidDataException($"{label}: {key} must contain two finite coordinates.");
    }
    private static void Number(TomlTable p, string key, string label, bool required = false,
        bool positive = false, bool nonnegative = false, bool integer = false, double max = double.PositiveInfinity)
    {
        if (!p.TryGetValue(key, out var v))
        {
            if (required) throw new InvalidDataException($"{label}: missing {key}.");
            return;
        }
        double d = AsNumber(v);
        if (!double.IsFinite(d) || positive && d <= 0 || nonnegative && d < 0 || integer && d != Math.Truncate(d) || d > max)
            throw new InvalidDataException($"{label}: invalid {key}.");
    }

    // Preserve the historical mission index for a row replaced in place. It may
    // differ from the final index after earlier mission_delete operations.
    private static TomlTable Row(string tool, string kind, int index, TomlTable payload, TomlTable? old = null)
    {
        var row = new TomlTable { ["tool"] = tool };
        if (old != null)
        {
            if (old.TryGetValue("mission", out var historical)) row["mission"] = historical;
        }
        else if (index != 0) row["mission"] = (long)index;
        row["kind"] = kind;
        foreach (var kv in payload)
            if (kv.Key is not ("tool" or "mission" or "kind")) row[kv.Key] = kv.Value;
        return row;
    }

    private static Plan Build(SiteDocument edited, string target)
    {
        // Reparse the immutable text baseline, not the live shallow-copy tables.
        var original = TomlDocumentLoader.Parse(edited.FilePath, edited.OriginalText, edited.SourceHasUtf8Bom);
        int preserved = original.Operations.Count(op => !MissionOperation(op));
        if (SameMissions(original, edited))
            return new Plan(TomlDocumentLoader.Parse(target, edited.OriginalText, edited.SourceHasUtf8Bom), "Unchanged", preserved);

        ValidateMissions(edited);
        bool structural = !SameStructure(original, edited) || edited.Missions.Select((m,i) => m.BaselineIndex != i).Any(x => x);
        CheckSource(original, rebuild: structural);
        string text = original.OriginalText;
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var layout = original.Root.TryGetValue("recipe", out var raw) && raw is TomlArray array
            ? RecipeTextLayout.Find(text, array) : null;
        var append = new List<TomlTable>();
        var edits = new List<RecipeTextLayout.Edit>();
        var replaced = new HashSet<int>();
        void Replace(int index, TomlTable row)
        {
            if (layout == null || index < 0 || index >= layout.Rows.Count) throw new InvalidDataException("Missing source recipe row.");
            var span = layout.Rows[index];
            if (!replaced.Add(index)) throw new InvalidDataException("Duplicate source edit.");
            edits.Add(new RecipeTextLayout.Edit(span.Start, span.End, TomlInlineValue.Write(row)));
        }

        // A recipe is an ordered event log, not a canonical object list.
        // Existing rows never disappear or move. BaselineIndex identifies the
        // live mission independently of its current UI index.
        var retained = edited.Missions.Where(m => m.BaselineIndex >= 0).ToArray();
        var indices = retained.Select(m => m.BaselineIndex).ToArray();
        if (indices.Any(i => i >= original.Missions.Count) ||
            !indices.SequenceEqual(indices.Distinct().OrderBy(i => i)) ||
            edited.Missions.Skip(retained.Length).Any(m => m.BaselineIndex >= 0))
            throw new InvalidDataException("Mission reorder or insertion between existing missions is not supported by safe save. Move new missions to the end or restore the original order.");
        var historicalIds = original.Operations.Where(o => o.Tool == "task_add")
            .Select(o => TomlValues.Text(o.Raw, "id")).ToHashSet(StringComparer.Ordinal);
        var oldOwners = original.Missions.SelectMany(m => m.Tasks.Select(t => (t.Id, m.Index)))
            .ToDictionary(t => t.Id, t => t.Index, StringComparer.Ordinal);
        foreach (var m in edited.Missions)
        {
            foreach (var t in m.Tasks)
            {
                if (oldOwners.TryGetValue(t.Id, out int owner))
                {
                    if (owner != m.BaselineIndex) throw new InvalidDataException("Moving existing tasks between missions is not yet verified in the game. Save blocked.");
                }
                else if (historicalIds.Contains(t.Id)) throw new InvalidDataException($"Historical task ID {t.Id} cannot be reused.");
            }
        }
        // Delete missions from the end so earlier indices are not shifted prematurely.
        for (int i = original.Missions.Count - 1; i >= 0; i--)
            if (!indices.Contains(i)) append.Add(Row("mission_delete", "name", i, new TomlTable()));
        for (int i = 0; i < edited.Missions.Count; i++)
        {
            var after = edited.Missions[i];
            if (after.BaselineIndex < 0)
            {
                if (after.Tasks.Count == 0) throw new InvalidDataException("Saving a new empty mission is not verified. Add a task first.");
                foreach (var t in after.Tasks) append.Add(Row("task_add", t.Kind, i, TaskFields(t)));
                var metadata = MissionFields(after);
                if (metadata.Count > 0) append.Add(Row("mission_set", "mission", i, metadata));
                if (after.Road != null) append.Add(Row("mission_set", "road", i, RoadFields(after.Road)));
                continue;
            }
            var before = original.Missions[after.BaselineIndex];
            var oldFields = MissionFields(before); var newFields = MissionFields(after);
            if (oldFields.Any(kv => !newFields.ContainsKey(kv.Key)))
                throw new InvalidDataException("Removing a mission metadata key is not supported by safe save.");
            if (!Equal(oldFields, newFields))
            {
                if (before.SourcePosition >= 0)
                {
                    var oldRow = original.Operations[before.SourcePosition].Raw;
                    // Keep the last metadata operation's original fields; add only changed values.
                    var fields = TomlInlineValue.Without(oldRow, "tool", "kind", "mission");
                    foreach (var kv in newFields)
                        if (!oldFields.TryGetValue(kv.Key, out var value) || !Equal(value, kv.Value)) fields[kv.Key] = kv.Value;
                    Replace(before.SourcePosition, Row("mission_set", "mission", i, fields, oldRow));
                }
                else append.Add(Row("mission_set", "mission", i, newFields));
            }
            if (before.Road != null && after.Road == null)
                append.Add(Row("mission_delete", "road", i, new TomlTable()));
            if (after.Road != null)
            {
                if (before.Road == null) append.Add(Row("mission_set", "road", i, RoadFields(after.Road)));
                else if (!Equal(RoadFields(before.Road), RoadFields(after.Road)))
                {
                    if (RoadFields(before.Road).Any(kv => !RoadFields(after.Road).ContainsKey(kv.Key)))
                        throw new InvalidDataException("Removing road parameters is not supported by safe save.");
                    Replace(before.Road.SourcePosition, Row("mission_set", "road", i, RoadFields(after.Road), original.Operations[before.Road.SourcePosition].Raw));
                }
            }
            if (before.Tasks.Count > 0 && after.Tasks.Count == 0)
                throw new InvalidDataException("Removing the last task of a retained mission is not yet verified. Delete the mission instead or add a task.");
            var order = before.Tasks.Select(t => t.Id).ToList();
            foreach (var t in before.Tasks)
            {
                var current = after.Tasks.FirstOrDefault(x => x.Id == t.Id);
                if (current == null)
                {
                    append.Add(new TomlTable { ["tool"] = "task_delete", ["id"] = t.Id });
                    order.Remove(t.Id);
                }
                else
                {
                    if (current.Kind != t.Kind) throw new InvalidDataException("Changing the kind of an existing task is not supported by safe save.");
                    if (TaskFields(t).Any(kv => !TaskFields(current).ContainsKey(kv.Key)))
                        throw new InvalidDataException("Removing task parameters is not supported by safe save.");
                    if (!Equal(TaskFields(t), TaskFields(current)))
                        Replace(t.SourcePosition, Row("task_add", current.Kind, i, TaskFields(current), original.Operations[t.SourcePosition].Raw));
                }
            }
            foreach (var t in after.Tasks.Where(t => !oldOwners.ContainsKey(t.Id)))
            {
                append.Add(Row("task_add", t.Kind, i, TaskFields(t)));
                order.Add(t.Id);
            }
            for (int j = 0; j < after.Tasks.Count; j++)
            {
                string id = after.Tasks[j].Id;
                if (order[j] == id) continue;
                append.Add(new TomlTable { ["tool"] = "task_move", ["id"] = id, ["pos"] = (long)j });
                order.Remove(id); order.Insert(j, id);
            }
        }

        string output;
        string NewRows() => string.Concat(append.Select(row => "  " + TomlInlineValue.Write(row) + "," + newline));
        if (layout == null)
        {
            if (append.Count == 0) throw new InvalidDataException("No recipe array to edit.");
            output = "recipe = [" + newline + NewRows() + "]" + newline + newline + text;
        }
        else
        {
            if (append.Count != 0)
            {
                int last = layout.Rows.Count - 1;
                if (last >= 0 && layout.Rows[last].Comma < 0)
                    edits.Add(new RecipeTextLayout.Edit(layout.Rows[last].End, layout.Rows[last].End, ","));
                edits.Add(new RecipeTextLayout.Edit(layout.Close, layout.Close, newline + NewRows()));
            }
            output = RecipeTextLayout.Apply(text, edits);
        }

        var parsed = TomlDocumentLoader.Parse(target, output, edited.SourceHasUtf8Bom);
        if (!SameMissions(edited, parsed)) throw new InvalidDataException("Round-trip mission comparison failed; source not modified.");
        CheckSource(parsed, rebuild: false);
        if (parsed.Operations.Count != original.Operations.Count + append.Count)
            throw new InvalidDataException("History row count changed unexpectedly.");
        for (int i = 0; i < original.Operations.Count; i++)
        {
            var oldRow = original.Operations[i]; var nextRow = parsed.Operations[i];
            if (oldRow.Tool != nextRow.Tool || oldRow.Kind != nextRow.Kind ||
                (!replaced.Contains(i) && !Equal(oldRow.Raw, nextRow.Raw)))
                throw new InvalidDataException($"Historical recipe row {i} changed unexpectedly.");
        }
        if (!Equal(TomlInlineValue.Without(original.Root, "recipe"), TomlInlineValue.Without(parsed.Root, "recipe")))
            throw new InvalidDataException("Non-recipe map data changed; source not modified.");
        var oldMapRows = original.Operations.Where(op => !MissionOperation(op)).ToArray();
        var newMapRows = parsed.Operations.Where(op => !MissionOperation(op)).ToArray();
        if (oldMapRows.Length != newMapRows.Length || !oldMapRows.Zip(newMapRows).All(p => Equal(p.First.Raw, p.Second.Raw)))
            throw new InvalidDataException("Non-mission recipe operations changed; source not modified.");
        if (layout != null)
        {
            if (!parsed.Root.TryGetValue("recipe", out var candidate) || candidate is not TomlArray candidateArray)
                throw new InvalidDataException("Saved recipe missing.");
            var nextLayout = RecipeTextLayout.Find(output, candidateArray);
            for (int i = 0; i < original.Operations.Count; i++)
                if (!replaced.Contains(i) && !string.Equals(layout.RowText(text, i), nextLayout.RowText(output, i), StringComparison.Ordinal))
                    throw new InvalidDataException($"Untouched historical row {i} changed text.");
            if (!string.Equals(text[..layout.Open], output[..nextLayout.Open], StringComparison.Ordinal)
                || !string.Equals(text[(layout.Close + 1)..], output[(nextLayout.Close + 1)..], StringComparison.Ordinal)
                || !oldMapRows.Zip(newMapRows).All(p => string.Equals(layout.RowText(text, p.First.Position), nextLayout.RowText(output, p.Second.Position), StringComparison.Ordinal)))
                throw new InvalidDataException("Unrelated source text changed; source not modified.");
        }
        return new Plan(parsed, append.Count == 0 ? "In-place mission patch" : "History-preserving append", preserved);
    }
}
