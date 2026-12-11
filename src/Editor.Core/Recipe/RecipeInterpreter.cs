using Editor.Core.Models;
using Editor.Core.Serialization;
namespace Editor.Core.Recipe;
public static class RecipeInterpreter
{
    public static void Apply(SiteDocument doc)
    {
        doc.Missions.Clear(); doc.Warnings.Clear();
        Mission Ensure(int index)
        {
            while (doc.Missions.Count <= index) doc.Missions.Add(new Mission { Index = doc.Missions.Count });
            return doc.Missions[index];
        }
        foreach (var op in doc.Operations)
        {
            var t = op.Raw;
            var index = TomlValues.Index(t, "mission");
            var id = TomlValues.Text(t, "id");
            void Warn(string message) => doc.Warnings.Add($"recipe[{op.Position}]: {message}");
            var owner = doc.Missions.FirstOrDefault(m => m.Tasks.Any(task => task.Id == id));
            var task = owner?.Tasks.FirstOrDefault(item => item.Id == id);
            switch (op.Tool)
            {
                case "task_add":
                    if (index < 0 || index > 10000 || id.Length == 0 || task != null) { Warn("Invalid mission index or missing/duplicate task ID"); break; }
                    Ensure(index).Tasks.Add(new MissionTask { Properties = TomlValues.Copy(t), SourcePosition = op.Position });
                    break;
                case "task_delete":
                    if (task == null) Warn($"Missing task {id}"); else owner!.Tasks.Remove(task);
                    break;
                case "task_move":
                    var pos = TomlValues.Index(t, "pos", -1);
                    if (task == null || pos < 0 || pos >= owner!.Tasks.Count) { Warn("Invalid task move"); break; }
                    owner.Tasks.Remove(task); owner.Tasks.Insert(pos, task);
                    break;
                case "mission_set":
                    if (index < 0 || index > 10000) { Warn("Invalid mission index"); break; }
                    if (op.Kind == "mission")
                    {
                        var mission = Ensure(index);
                        mission.SourcePosition = op.Position;
                        foreach (var kv in t) if (kv.Key is not ("tool" or "kind" or "mission")) mission.Properties[kv.Key] = kv.Value;
                    }
                    else if (op.Kind == "road") Ensure(index).Road = new RoadGuidance(TomlValues.Copy(t)) { SourcePosition = op.Position };
                    else Warn($"Unsupported mission kind {op.Kind}");
                    break;
                case "mission_delete":
                    if (index < 0 || index >= doc.Missions.Count) { Warn("Missing mission"); break; }
                    if (op.Kind == "road") { doc.Missions[index].Road = null; break; }
                    if (op.Kind is not ("" or "mission" or "name")) { Warn($"Unsupported mission deletion kind {op.Kind}"); break; }
                    doc.Missions.RemoveAt(index);
                    for (int i = index; i < doc.Missions.Count; i++) doc.Missions[i].Index = i;
                    break;
                // Known non-mission operations: preserve in Operations and Root.
                case "site_set": case "heightmap": case "paint":
                case "spawn": case "spawn_delete": case "attachment":
                case "machine": case "prop": case "ride_key_add":
                case "ride_key_set": case "ride_key_delete": case "block":
                case "pile": break;
                default: Warn($"Uninterpreted operation {op.Tool}; retained in source"); break;
            }
        }
        for (int i = 0; i < doc.Missions.Count; i++) doc.Missions[i].BaselineIndex = i;
    }
}
