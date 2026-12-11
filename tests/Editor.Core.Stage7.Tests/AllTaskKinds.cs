using Editor.App;
using Editor.Core.Models;
using Editor.Core.Registry;
using Editor.Core.Serialization;
using Tomlyn.Model;

internal static partial class Program
{
    private static void AllTaskKinds(string dir)
    {
        var path = Path.Combine(dir, "all-task-kinds.toml");
        Write(path, "name = \"All task kinds\"\nrecipe = [{ tool = \"task_add\", id = \"task:0\", kind = \"todo\" }]\n[site]\ncells = 512\ncell_size = 0.25\n");
        var doc = TomlDocumentLoader.Load(path);
        var defs = TaskRegistry.All;
        Check(defs.Count == 23 && defs.Select(d => d.Kind).Distinct().Count() == 23, "registry contains 23 unique kinds");
        Check(defs.Count(d => d.Geometry == GeometryKind.Rectangle) == 13 &&
              defs.Count(d => d.Geometry == GeometryKind.Circle) == 2 &&
              defs.Count(d => d.Geometry == GeometryKind.None) == 8, "registry geometry distribution");
        var expected = new List<(TaskDefinition Def, string Id, TomlTable Defaults)>();
        foreach (var def in defs)
        {
            var p = TaskDefaults.Create(def.Kind);
            foreach (var key in def.Parameters)
                Check(p.ContainsKey(key), $"{def.Kind}: default for {key}");
            string id = $"task:{expected.Count + 1}";
            p["id"] = id; p["kind"] = def.Kind; p["tool"] = "task_add";
            p["name"] = def.DefaultName;
            if (def.Geometry is GeometryKind.Rectangle or GeometryKind.Circle)
            {
                p["x"] = 64.25d; p["z"] = 63.75d;
            }
            expected.Add((def, id, new TomlTable()));
            foreach (var kv in p) expected[^1].Defaults[kv.Key] = kv.Value;
            doc.Missions[0].Tasks.Add(new MissionTask { Properties = p });
        }
        doc.ReindexMissions();
        TomlMissionWriter.Save(doc, path);
        var loaded = TomlDocumentLoader.Load(path);
        Check(loaded.Missions.Single().Tasks.Count == 24, "all 23 new tasks plus seed persisted");
        foreach (var entry in expected)
        {
            var t = loaded.Missions.Single().Tasks.Single(t => t.Id == entry.Id);
            Check(t.Kind == entry.Def.Kind && t.Geometry == entry.Def.Geometry, $"{entry.Def.Kind}: kind and geometry round-trip");
            foreach (var kv in entry.Defaults)
                Check(t.Properties.TryGetValue(kv.Key, out var value) && EqualValue(value, kv.Value), $"{entry.Def.Kind}: round-trip {kv.Key}");
        }
        Check(!TomlMissionWriter.Save(doc, path).Written, "all-kind repeated save is no-op");
        foreach (var entry in expected)
        {
            var t = doc.Missions[0].Tasks.Single(t => t.Id == entry.Id);
            t.Properties["name"] = "Edited " + entry.Def.Kind;
            if (t.Geometry != GeometryKind.None) { t.Properties["x"] = 60.5d; t.Properties["z"] = 61.5d; }
            if (t.Geometry == GeometryKind.Rectangle) { t.Properties["sx"] = 7.5d; t.Properties["sz"] = 9.5d; t.Properties["yaw_deg"] = 37.5d; }
            if (t.Geometry == GeometryKind.Circle) t.Properties["radius"] = 6.5d;
        }
        TomlMissionWriter.Save(doc, path);
        loaded = TomlDocumentLoader.Load(path);
        foreach (var entry in expected)
        {
            var t = loaded.Missions.Single().Tasks.Single(t => t.Id == entry.Id);
            Check(t.Name == "Edited " + entry.Def.Kind, $"{entry.Def.Kind}: renamed");
            if (t.Geometry != GeometryKind.None)
                Check(TomlValues.Number(t.Properties, "x") == 60.5 && TomlValues.Number(t.Properties, "z") == 61.5, $"{t.Kind}: moved");
            if (t.Geometry == GeometryKind.Rectangle)
                Check(TomlValues.Number(t.Properties, "sx") == 7.5 && TomlValues.Number(t.Properties, "sz") == 9.5 && TomlValues.Number(t.Properties, "yaw_deg") == 37.5, $"{t.Kind}: resized and rotated");
            if (t.Geometry == GeometryKind.Circle)
                Check(TomlValues.Number(t.Properties, "radius") == 6.5, $"{t.Kind}: radius edited");
            foreach (var key in entry.Def.Parameters)
                Check(EqualValue(t.Properties[key], entry.Defaults[key]), $"{t.Kind}: parameter {key} unchanged by geometry edit");
            Console.WriteLine($"PASS task kind: {t.Kind} ({t.Geometry})");
        }
        var valid = Bytes(path);
        foreach (var t in doc.Missions[0].Tasks.Where(t => t.Geometry is GeometryKind.Rectangle or GeometryKind.Circle))
        {
            var key = t.Geometry == GeometryKind.Rectangle ? "sx" : "radius";
            var old = t.Properties[key]; t.Properties[key] = 0L;
            ExpectFailure(() => TomlMissionWriter.Save(doc, path), $"{t.Kind}: invalid {key} rejected");
            Check(Same(valid, Bytes(path)), $"{t.Kind}: invalid edit leaves file unchanged");
            t.Properties[key] = old;
        }
        Check(!TomlMissionWriter.Save(doc, path).Written, "restored valid geometry is no-op");
        Console.WriteLine("PASS all 23 task kinds: defaults, serialization, edits and geometry validation.");
    }
}
