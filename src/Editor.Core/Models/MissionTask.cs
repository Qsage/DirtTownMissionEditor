using Tomlyn.Model;
using Editor.Core.Serialization;
using Editor.Core.Registry;
namespace Editor.Core.Models;
public sealed class MissionTask
{
    internal int SourcePosition { get; init; } = -1;
    public required TomlTable Properties { get; init; }
    public string Id => TomlValues.Text(Properties, "id");
    public string Kind => TomlValues.Text(Properties, "kind");
    public string Name => TomlValues.Text(Properties, "name", TaskRegistry.Get(Kind)?.DefaultName ?? Kind);
    public string Sheet => TomlValues.Text(Properties, "sheet");
    public string Bill => TomlValues.Text(Properties, "bill");
    public double Pay => TomlValues.Number(Properties, "pay");
    public GeometryKind Geometry => TaskRegistry.Get(Kind)?.Geometry ?? GeometryKind.Unknown;
}
