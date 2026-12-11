using Editor.Core.Models;
namespace Editor.Core.Registry;
public sealed record TaskDefinition(string Kind, string DefaultName, GeometryKind Geometry, string[] Parameters);
