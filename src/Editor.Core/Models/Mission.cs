using Tomlyn.Model;
using Editor.Core.Serialization;
namespace Editor.Core.Models;
public sealed class Mission
{
    internal int BaselineIndex { get; set; } = -1;
    internal int SourcePosition { get; set; } = -1;
    public int Index { get; internal set; }
    public TomlTable Properties { get; } = new();
    public string Title => TomlValues.Text(Properties, "title", $"Mission {Index}");
    public string Brief => TomlValues.Text(Properties, "brief");
    public string Done => TomlValues.Text(Properties, "done");
    public bool Tracked => !Properties.TryGetValue("tracked", out var v) || v is not false;
    public List<MissionTask> Tasks { get; } = new();
    public RoadGuidance? Road { get; internal set; }
}
