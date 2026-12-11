using Tomlyn.Model;
using Editor.Core.Recipe;
namespace Editor.Core.Models;
public sealed class SiteDocument
{
    public required string FilePath { get; set; }
    public required string OriginalText { get; set; }
    public required TomlTable Root { get; set; }
    public string Name { get; set; } = "";
    public bool SourceHasUtf8Bom { get; set; }
    public double MapSize { get; init; }
    public List<RecipeOperation> Operations { get; } = new();
    public List<Mission> Missions { get; } = new();
    public List<string> Warnings { get; } = new();
    // Refresh the source snapshot, but keep the live mission objects selected in the UI.
    internal void AcceptSavedSource(SiteDocument saved)
    {
        FilePath = saved.FilePath;
        OriginalText = saved.OriginalText;
        SourceHasUtf8Bom = saved.SourceHasUtf8Bom;
        Root = saved.Root;
        Name = saved.Name;
        Operations.Clear(); Operations.AddRange(saved.Operations);
        Warnings.Clear(); Warnings.AddRange(saved.Warnings);
        for (int i = 0; i < Missions.Count; i++)
        {
            Missions[i].BaselineIndex = i;
            Missions[i].SourcePosition = saved.Missions[i].SourcePosition;
        }
    }
    public void SetRoad(Mission mission, RoadGuidance? road)
    {
        if (!Missions.Contains(mission)) throw new ArgumentException("Mission is not part of this document.", nameof(mission));
        mission.Road = road;
        if (road != null) road.Properties["mission"] = (long)mission.Index;
    }
    public void ReindexMissions()
    {
        for (int i=0;i<Missions.Count;i++)
        {
            var m=Missions[i]; m.Index=i;
            m.Properties["mission"]=(long)i;
            foreach(var t in m.Tasks)t.Properties["mission"]=(long)i;
            if(m.Road!=null)m.Road.Properties["mission"]=(long)i;
        }
    }
    public void InsertMissionCopy(Mission source, Mission copy)
    {
        if(source.Road!=null)
        {
            var p=new TomlTable();
            foreach(var kv in source.Road.Properties)
            {
                if(kv.Value is TomlArray a){var c=new TomlArray();foreach(var v in a)c.Add(v);p[kv.Key]=c;}
                else p[kv.Key]=kv.Value;
            }
            copy.Road=new RoadGuidance(p);
        }
        Missions.Insert(Missions.IndexOf(source)+1,copy);
    }
}
