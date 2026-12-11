using Editor.Core.Models;
namespace Editor.Core.Registry;
public static class TaskRegistry
{
    public static IReadOnlyList<TaskDefinition> All { get; } = new TaskDefinition[]
    {
        new("level", "pad", GeometryKind.Rectangle, ["height", "tolerance", "share"]),
        new("reach", "goal", GeometryKind.Circle, ["machine"]),
        new("fill", "bay", GeometryKind.Rectangle, ["material", "tonnes"]),
        new("find", "loader", GeometryKind.None, ["machine"]),
        new("rock", "boulder", GeometryKind.Rectangle, ["half_min", "count"]),
        new("clear", "lot", GeometryKind.Rectangle, ["stones", "half_min"]),
        new("stones", "yard", GeometryKind.Rectangle, ["half_min"]),
        new("strip", "lot", GeometryKind.Rectangle, ["material", "tolerance", "share"]),
        new("island", "island", GeometryKind.Circle, ["depth"]),
        new("sold", "gravel", GeometryKind.None, ["material", "tonnes"]),
        new("crush", "gravel", GeometryKind.None, ["material", "tonnes"]),
        new("blast", "rock", GeometryKind.None, ["material", "count"]),
        new("track", "track", GeometryKind.None, ["length"]),
        new("laps", "laps", GeometryKind.None, ["length", "count"]),
        new("drop", "cliff drop", GeometryKind.None, ["height"]),
        new("todo", "job", GeometryKind.None, []),
        new("pile", "pile of gravel", GeometryKind.Rectangle, ["material", "height", "to", "step", "share", "spoiled"]),
        new("blown", "pillar", GeometryKind.Rectangle, ["material", "height", "share"]),
        new("gap", "gap", GeometryKind.Rectangle, ["machine"]),
        new("drain", "swamp", GeometryKind.Rectangle, ["depth", "share"]),
        new("rescue", "area", GeometryKind.Rectangle, ["machine"]),
        new("cover", "beach", GeometryKind.Rectangle, ["material", "depth", "share"]),
        new("scrub", "track", GeometryKind.Rectangle, ["share"]),
    };
    public static TaskDefinition? Get(string kind) => All.FirstOrDefault(t => t.Kind == kind);
}
