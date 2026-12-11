using Tomlyn.Model;
namespace Editor.Core.Models;
public sealed record RoadGuidance(TomlTable Properties)
{
    internal int SourcePosition { get; init; } = -1;
}
