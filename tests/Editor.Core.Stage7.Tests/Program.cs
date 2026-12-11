using System.Text;
using Editor.Core.Models;
using Editor.Core.Serialization;
using Tomlyn.Model;

// Standalone regression runner; no test framework or WPF dependency.
// All writes happen in a temporary directory, including real-map tests.
internal static partial class Program
{
    private static int _checks;
    private const string TerrainRow = "{ tool = \"future_terrain\", data = [{ a = [1, 2], b = \"brace } # comma , [\" }], note = 'literal } # [,' }";
    private static readonly string Fixture = ("""
name = "stage7 fixture"
# Keep this exact comment.
recipe = [
  { tool = "site_set", kind = "weather", season = "summer", wetness = 0 },
  { tool = "task_add", id = "task:0", kind = "todo", name = "old mission" },
  { tool = "task_add", mission = 1, id = "task:1", kind = "fill", name = "Deliver", x = 20, z = 30, sx = 4, sz = 6, material = "space_gravel", tonnes = 10, extra = { tags = ["a", "b"], rank = 7 } },
  { tool = "mission_set", mission = 1, kind = "mission", title = "Second", brief = "brief" },
  { tool = "mission_set", mission = 1, kind = "road", from = [1, 2], to = [10, 20], width = 8, window = 20, from_reach = 10, to_reach = 10 },
  { tool = "mission_delete", kind = "mission" },
  # This is an unknown world operation. Preserve it exactly.
  __TERRAIN_ROW__
]

[site]
cells = 512
cell_size = 0.25
layers = [{ material = "rock", thickness = 30, density = 1 }]

[avatar]
position = [64.0, 70.0]
""").Replace("__TERRAIN_ROW__", TerrainRow).Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n";

    private static void Check(bool test, string message)
    {
        if (!test) throw new Exception("FAIL: " + message);
        _checks++;
    }
    private static byte[] Bytes(string path) => File.ReadAllBytes(path);
    private static bool Same(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);
    private static string Text(string path) => File.ReadAllText(path);
    private static void ExpectFailure(Action action, string message)
    {
        bool failed = false;
        try { action(); } catch (InvalidDataException) { failed = true; }
        catch (IOException) { failed = true; } catch (InvalidOperationException) { failed = true; }
        Check(failed, message);
    }
    private static MissionTask Task(SiteDocument d) => d.Missions.SelectMany(m => m.Tasks).First();
    private static void Write(string path, string text, bool bom = false) => File.WriteAllText(path, text, new UTF8Encoding(bom, true));

    private static void Synthetic(string dir)
    {
        var source = Path.Combine(dir, "original.toml");
        var copy = Path.Combine(dir, "copy.toml");
        Write(source, Fixture, bom: true);
        var sourceBytes = Bytes(source);
        var d = TomlDocumentLoader.Load(source);
        Check(d.Missions.Count == 1 && Task(d).Id == "task:1", "historical mission_delete shifts the active mission");
        Check(d.Missions[0].Road != null, "road remains attached after index shift");
        var noOp = TomlMissionWriter.Save(d, source);
        Check(!noOp.Written && noOp.BackupPath == null && Same(sourceBytes, Bytes(source)), "unchanged Save is byte-identical and does not create backup");
        TomlMissionWriter.Save(d, copy);
        Check(Same(Bytes(copy), sourceBytes), "unchanged Save As preserves BOM and all bytes");
        Check(d.FilePath == copy, "Save As updates source path");

        var task = Task(d);
        task.Properties["name"] = "Кварц \"😀\"\nline #2 { }";
        task.Properties["pay"] = 35000L;
        d.Missions[0].Properties["title"] = "Edited mission";
        d.Missions[0].Road!.Properties["width"] = 12.5;
        var patch = TomlMissionWriter.Save(d, copy);
        Check(patch.Mode == "In-place mission patch" && patch.PreservedMapOperations == 2, "in-place save preserves both world operations");
        Check(patch.BackupPath != null && Same(Bytes(patch.BackupPath), sourceBytes), "backup is the exact previous copy");
        Check(Same(Bytes(source), sourceBytes), "Save As never touched original map");
        Check(ReferenceEquals(Task(d), task), "save keeps selected live task object");
        Check(Bytes(copy).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "edited output preserves BOM");
        Check(Text(copy).Contains(TerrainRow, StringComparison.Ordinal), "unknown world operation preserved verbatim");
        Check(Text(copy).Contains("# Keep this exact comment.\r\n", StringComparison.Ordinal), "CRLF and comment preserved");
        Check(Text(copy).Contains("tool = \"mission_delete\", kind = \"mission\"", StringComparison.Ordinal), "in-place save retains old history");
        Check(Text(copy).Contains("mission = 1, kind = \"fill\"", StringComparison.Ordinal), "historical index preserved");
        var reread = TomlDocumentLoader.Load(copy);
        Check(Task(reread).Name == task.Name && Task(reread).Pay == 35000, "unicode and edited values round-trip");
        Check(TomlValues.Text(Task(reread).Properties, "material") == "space_gravel", "material alias preserved");
        Check(Task(reread).Properties["extra"] is TomlTable extra && TomlValues.Number(extra, "rank") == 7, "unknown nested task field preserved");
        Check(reread.Missions[0].Title == "Edited mission" && TomlValues.Number(reread.Missions[0].Road!.Properties, "width") == 12.5, "mission metadata and road round-trip");
        Check(!TomlMissionWriter.Save(d, copy).Written, "second save of same live model is a no-op");

        var beforeStructure = Bytes(copy);
        var firstBackup = patch.BackupPath!;
        var m = new Mission(); m.Properties["title"] = "New mission"; d.Missions.Add(m);
        d.Missions[0].Tasks.Remove(task); m.Tasks.Add(task); d.ReindexMissions();
        ExpectFailure(() => TomlMissionWriter.Save(d, copy), "cross-mission transfer blocked");
        Check(Same(beforeStructure, Bytes(copy)), "blocked transfer leaves file unchanged");
        m.Tasks.Remove(task); d.Missions[0].Tasks.Add(task);
        m.Tasks.Add(new MissionTask { Properties = new TomlTable { ["id"] = "task:100", ["kind"] = "todo", ["name"] = "New job" } });
        d.ReindexMissions();
        var report = TomlMissionWriter.Save(d, copy);
        Check(report.Mode == "History-preserving append", "new mission appended without compaction");
        Check(report.BackupPath != null && report.BackupPath != firstBackup && Same(Bytes(report.BackupPath), beforeStructure), "repeated overwrite has separate backup");
        Check(Same(Bytes(firstBackup), sourceBytes), "first backup retained");
        reread = TomlDocumentLoader.Load(copy);
        Check(reread.Missions.Count == 2 && reread.Missions[0].Road != null && reread.Missions[1].Tasks.Single().Id == "task:100", "new mission and road retained");
        Check(Text(copy).Contains(TerrainRow, StringComparison.Ordinal), "unknown world row preserved");
        Check(!TomlMissionWriter.Save(d, copy).Written, "append refreshes source snapshot");
        var road = d.Missions[0].Road!;
        d.SetRoad(d.Missions[0], null);
        var oldRows = TomlDocumentLoader.Load(copy).Operations.ToArray();
        TomlMissionWriter.Save(d, copy);
        var removed = TomlDocumentLoader.Load(copy);
        Check(removed.Missions.Count == 2 && removed.Missions[0].Road == null, "road deletion keeps missions and tasks");
        Check(removed.Operations.Count == oldRows.Length + 1 && removed.Operations.Take(oldRows.Length).Zip(oldRows).All(p => EqualValue(p.First.Raw,p.Second.Raw)), "road removal preserves historical prefix");
        Check(removed.Operations.Last().Tool == "mission_delete" && removed.Operations.Last().Kind == "road", "road deletion appends official command");
        d.SetRoad(d.Missions[0], road);
        TomlMissionWriter.Save(d, copy);
        Check(TomlDocumentLoader.Load(copy).Missions[0].Road != null, "road restoration appends mission_set");

        byte[] valid = Bytes(copy);
        task.Properties["sx"] = 0L;
        ExpectFailure(() => TomlMissionWriter.Save(d, copy), "invalid geometry blocks write");
        Check(Same(valid, Bytes(copy)), "invalid save leaves file unchanged");
        task.Properties["sx"] = 4L;
        var duplicate = new MissionTask { Properties = new TomlTable { ["id"] = "task:1", ["kind"] = "todo" } };
        m.Tasks.Add(duplicate);
        ExpectFailure(() => TomlMissionWriter.Save(d, copy), "duplicate task ID blocks write");
        Check(Same(valid, Bytes(copy)), "duplicate ID leaves file unchanged");
        m.Tasks.Remove(duplicate);
        task.Properties["name"] = "External conflict check";
        File.AppendAllText(copy, "\r\n# external edit\r\n");
        var external = Bytes(copy);
        ExpectFailure(() => TomlMissionWriter.Save(d, copy), "external change blocks in-place save");
        Check(Same(external, Bytes(copy)), "external edit preserved");
        string recovered = Path.Combine(dir, "recovered.toml");
        TomlMissionWriter.Save(d, recovered);
        Check(TomlDocumentLoader.Load(recovered).Missions[0].Tasks[0].Name == "External conflict check", "Save As can recover edited snapshot after disk conflict");
        var other = Path.Combine(dir, "other"); Directory.CreateDirectory(other);
        ExpectFailure(() => TomlMissionWriter.Save(d, Path.Combine(other, "outside.toml")), "different folder blocked to protect relative assets");
    }

    private static void AdditionalCases(string dir)
    {
        string path = Path.Combine(dir, "unknown.toml");
        const string unknown = "name = \"unknown\"\nrecipe = [{ tool = \"task_add\", kind = \"todo\", id = \"task:1\" }, { tool = \"task_set\", id = \"task:1\", value = 2 }]\n";
        Write(path, unknown);
        var doc = TomlDocumentLoader.Load(path);
        var previous = Bytes(path);
        Check(!TomlMissionWriter.Save(doc, path).Written, "unsupported history permits exact no-op");
        Task(doc).Properties["name"] = "Changed";
        ExpectFailure(() => TomlMissionWriter.Save(doc, path), "unsupported mission history blocks edited save");
        Check(Same(previous, Bytes(path)), "unsupported operation preserved on failure");

        string simple = Path.Combine(dir, "simple.toml");
        Write(simple, "name = \"simple\"\nrecipe = [{ tool = \"task_add\", id = \"task:1\", kind = \"todo\" }]\n[site]\ncells = 512\ncell_size = 0.25\n");
        doc = TomlDocumentLoader.Load(simple);
        doc.Missions[0].Properties["title"] = "New title";
        Check(TomlMissionWriter.Save(doc, simple).Mode == "History-preserving append", "append metadata to implicit mission with no trailing comma");
        Check(TomlDocumentLoader.Load(simple).Missions[0].Title == "New title", "appended metadata parsed");
        doc.Missions.Clear(); doc.ReindexMissions();
        TomlMissionWriter.Save(doc, simple);
        Check(TomlDocumentLoader.Load(simple).Missions.Count == 0, "all missions removed");
        Check(TomlDocumentLoader.Load(simple).Operations.Last().Kind == "name", "new mission deletion uses name");

        string empty = Path.Combine(dir, "empty.toml");
        const string emptySource = "name = \"empty\"\n[site]\ncells = 512\ncell_size = 0.25\n";
        Write(empty, emptySource);
        doc = TomlDocumentLoader.Load(empty);
        var mission = new Mission(); mission.Properties["title"] = "New empty mission";
        doc.Missions.Add(mission); doc.ReindexMissions();
        ExpectFailure(() => TomlMissionWriter.Save(doc, empty), "new empty mission blocked");
        Check(Text(empty) == emptySource, "empty mission failure leaves original intact");
        mission.Tasks.Add(new MissionTask { Properties = new TomlTable { ["id"] = "task:1", ["kind"] = "todo" } });
        TomlMissionWriter.Save(doc, empty);
        Check(Text(empty).EndsWith(emptySource, StringComparison.Ordinal), "new recipe added without altering old text");
        Check(TomlDocumentLoader.Load(empty).Missions.Single().Title == "New empty mission", "new nonempty mission persisted in interpreter");
    }

    private static void RealMap(string source, string dir, int index)
    {
        var folder = Path.Combine(dir, "real-" + index); Directory.CreateDirectory(folder);
        var original = Path.Combine(folder, "input.toml"); File.Copy(source, original);
        var bytes = Bytes(original); var copy = Path.Combine(folder, "output.toml");
        var doc = TomlDocumentLoader.Load(original);
        int missionCount = doc.Missions.Count, taskCount = doc.Missions.Sum(m => m.Tasks.Count);
        if (taskCount == 0) { Console.WriteLine("SKIP no tasks: " + source); return; }
        var t = Task(doc); t.Properties["name"] = t.Name + " (regression test)";
        var report = TomlMissionWriter.Save(doc, copy);
        var reread = TomlDocumentLoader.Load(copy);
        Check(report.Mode == "In-place mission patch" && reread.Missions.Count == missionCount && reread.Missions.Sum(m => m.Tasks.Count) == taskCount, "real map patch: " + source);
        Check(Task(reread).Name == t.Name && Same(bytes, Bytes(original)), "real map edited name and untouched source: " + source);
        var m = new Mission(); m.Properties["title"] = "New test mission"; doc.Missions.Add(m);
        doc.Missions.First(x => x.Tasks.Contains(t)).Tasks.Remove(t); m.Tasks.Add(t); doc.ReindexMissions();
        var savedBytes = Bytes(copy);
        ExpectFailure(() => TomlMissionWriter.Save(doc, copy), "real map transfer blocked: " + source);
        Check(Same(savedBytes, Bytes(copy)), "blocked transfer leaves saved file unchanged");
        Check(Same(bytes, Bytes(original)), "original test map untouched: " + source);
        Console.WriteLine($"PASS {Path.GetFileName(source)}: {report.PreservedMapOperations} unrelated recipe operations preserved");
    }

    private static bool EqualValue(object? a, object? b)
    {
        if (a is TomlTable x && b is TomlTable y)
            return x.Count == y.Count && x.All(kv => y.TryGetValue(kv.Key, out var value) && EqualValue(kv.Value, value));
        if (a is TomlArray aa && b is TomlArray bb)
            return aa.Count == bb.Count && aa.Cast<object?>().Zip(bb.Cast<object?>()).All(p => EqualValue(p.First, p.Second));
        return Equals(a, b);
    }

    private static void ReportedRegression(string dir)
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var original = Path.Combine(fixtures, "missions_parce(1).toml");
        var expected = TomlDocumentLoader.Load(Path.Combine(fixtures, "missions_parce_recovered.toml"));
        var broken = TomlDocumentLoader.Load(Path.Combine(fixtures, "missions_parce(3).toml"));
        var input = Path.Combine(dir, "regression.toml"); File.Copy(original, input);
        var doc = TomlDocumentLoader.Load(input);
        Check(doc.Missions.Count == 2 && doc.Missions.Sum(m => m.Tasks.Count) == 25, "reported original has two missions and 25 tasks");
        Check(broken.Operations.Count < expected.Operations.Count, "broken fixture lost history rows");
        for (int i = 0; i < doc.Missions.Count; i++)
        {
            var m = doc.Missions[i]; var e = expected.Missions[i];
            foreach (var kv in e.Properties) m.Properties[kv.Key] = kv.Value;
            foreach (var task in m.Tasks)
            {
                var target = e.Tasks.Single(t => t.Id == task.Id);
                foreach (var kv in target.Properties) task.Properties[kv.Key] = kv.Value;
            }
            if (e.Road != null) doc.SetRoad(m, new RoadGuidance(e.Road.Properties));
        }
        var result = TomlMissionWriter.Save(doc, input);
        var actual = TomlDocumentLoader.Load(input);
        Check(result.Mode == "History-preserving append", "road creation uses append instead of compaction");
        Check(actual.Operations.Count == expected.Operations.Count, "exact number of expected history rows");
        Check(actual.Operations.Zip(expected.Operations).All(p => EqualValue(p.First.Raw, p.Second.Raw)), "all operation payloads and ordering match game-confirmed recovered fixture");
        Check(!TomlMissionWriter.Save(doc, input).Written, "reported regression repeated save no-op");
        // Reorder and delete a task within one mission, then append a new task.
        var first = doc.Missions[0]; var task0 = first.Tasks[0];
        first.Tasks.RemoveAt(0); first.Tasks.Insert(2, task0);
        var removed = first.Tasks[0]; first.Tasks.RemoveAt(0);
        first.Tasks.Add(new MissionTask { Properties = new TomlTable { ["id"] = "task:999", ["kind"] = "todo" } });
        int count = actual.Operations.Count;
        TomlMissionWriter.Save(doc, input);
        actual = TomlDocumentLoader.Load(input);
        Check(actual.Operations.Take(count).Zip(expected.Operations).All(p => EqualValue(p.First.Raw, p.Second.Raw)), "task structural edit keeps entire historical prefix");
        Check(actual.Missions[0].Tasks.Select(t => t.Id).SequenceEqual(first.Tasks.Select(t => t.Id)), "task order matches after append");
        first.Tasks.Add(new MissionTask { Properties = new TomlTable { ["id"] = "task:1", ["kind"] = "todo" } });
        var bytes = Bytes(input);
        ExpectFailure(() => TomlMissionWriter.Save(doc, input), "deleted historical task ID cannot be reused");
        Check(Same(bytes, Bytes(input)), "historical ID failure leaves file unchanged");
        first.Tasks.RemoveAt(first.Tasks.Count - 1);
        doc.Missions.Reverse(); doc.ReindexMissions();
        ExpectFailure(() => TomlMissionWriter.Save(doc, input), "mission reorder blocked");
        doc.Missions.Reverse(); doc.ReindexMissions();
        doc.Missions.RemoveAt(0); doc.ReindexMissions();
        TomlMissionWriter.Save(doc, input);
        actual = TomlDocumentLoader.Load(input);
        Check(actual.Missions.Count == 1 && actual.Missions[0].Title == "ewr", "mission delete appended and remaining mission reindexed");
        doc.Missions[0].Properties["title"] = "After deletion";
        TomlMissionWriter.Save(doc, input);
        Check(TomlDocumentLoader.Load(input).Missions.Single().Title == "After deletion", "second save after index shift uses refreshed baseline identity");
        Console.WriteLine("PASS reported Stage 7 regression: all history rows match recovered fixture.");
    }

    private static void HistoryCases(string dir)
    {
        var path = Path.Combine(dir, "history.toml"); Write(path, Fixture);
        var doc = TomlDocumentLoader.Load(path);
        var history = new MissionHistory(); history.Reset(doc);
        var original = Bytes(path);
        var field = new object();
        Task(doc).Properties["name"] = "A"; history.Record(doc, field);
        Task(doc).Properties["name"] = "AB"; history.Record(doc, field);
        Check(history.IsDirty(doc) && history.CanUndo, "text group is dirty and undoable");
        Check(history.Undo(doc) && Task(doc).Name == "Deliver" && !history.CanUndo && !history.IsDirty(doc), "one undo restores entire text edit and clean state");
        Check(history.Redo(doc) && Task(doc).Name == "AB", "redo restores grouped text");
        history.EndGroup();
        var oldRoad = doc.Missions[0].Road!;
        doc.SetRoad(doc.Missions[0], null); history.Record(doc);
        Check(history.Undo(doc) && doc.Missions[0].Road != null, "undo road deletion");
        Check(history.Redo(doc) && doc.Missions[0].Road == null, "redo road deletion");
        Check(history.Undo(doc), "undo road deletion again");
        var array = (TomlArray)doc.Missions[0].Road!.Properties["from"];
        array[0] = 50L; history.Record(doc);
        Check(!history.CanRedo, "new branch clears redo");
        Check(history.Undo(doc) && TomlValues.Number(doc.Missions[0].Road!.Properties,"width") == 8 && ((TomlArray)doc.Missions[0].Road!.Properties["from"])[0] is long firstX && firstX == 1, "nested arrays are copied independently");
        Check(history.Undo(doc) && !history.IsDirty(doc), "back to original saved state");
        Check(Same(original, Bytes(path)), "history never writes source file");
        for (int i = 0; i < 220; i++) { Task(doc).Properties["name"] = "Edit " + i; history.Record(doc); }
        int count = 0; while (history.Undo(doc)) count++;
        Check(count == MissionHistory.Limit, "history bounded at 200 actions");
        history.Reset(doc); Check(!history.CanUndo && !history.CanRedo && !history.IsDirty(doc), "save boundary resets history");
    }

    private static void AcrossSaveCases(string dir)
    {
        var path = Path.Combine(dir, "across-save.toml"); Write(path, Fixture);
        var doc = TomlDocumentLoader.Load(path);
        var history = new MissionHistory(); history.Reset(doc);
        Task(doc).Properties["name"] = "Saved edit"; history.Record(doc);
        TomlMissionWriter.Save(doc, path); history.MarkSaved(doc);
        Check(history.CanUndo && !history.IsDirty(doc), "save retains compatible history and marks clean");
        Check(history.Undo(doc) && Task(doc).Name == "Deliver" && history.IsDirty(doc), "undo after save restores old value");
        TomlMissionWriter.Save(doc, path); history.MarkSaved(doc);
        Check(history.CanRedo && !history.IsDirty(doc), "save after undo retains compatible redo");
        Check(history.Redo(doc) && Task(doc).Name == "Saved edit" && history.IsDirty(doc), "redo after save restores edit");
        TomlMissionWriter.Save(doc, path); history.MarkSaved(doc);
        Check(Task(TomlDocumentLoader.Load(path)).Name == "Saved edit", "redo can be saved again");
        Task(doc).Properties["pay"] = 100L; history.Record(doc);
        TomlMissionWriter.Save(doc, path); history.MarkSaved(doc);
        Check(!history.CanUndo, "new persisted key is a safe undo boundary");
        doc.SetRoad(doc.Missions[0], null); history.Record(doc);
        TomlMissionWriter.Save(doc, path); history.MarkSaved(doc);
        Check(!history.CanUndo && !history.IsDirty(doc), "saved road deletion is a safe undo boundary");
        Check(TomlDocumentLoader.Load(path).Missions[0].Road == null, "road remains deleted on disk");
    }

    public static int Main(string[] args)
    {
        string dir = Path.Combine(Path.GetTempPath(), "DirtTownStage7Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Synthetic(dir); AdditionalCases(dir); ReportedRegression(dir); HistoryCases(dir); AcrossSaveCases(dir); AllTaskKinds(dir);
            for (int i = 0; i < args.Length; i++) RealMap(args[i], dir, i);
            Console.WriteLine($"PASS: {_checks} assertions. All writes stayed in a temporary test directory.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }
}
