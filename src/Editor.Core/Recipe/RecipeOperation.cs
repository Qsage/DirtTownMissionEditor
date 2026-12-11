using Tomlyn.Model;
using Editor.Core.Serialization;
namespace Editor.Core.Recipe;
public sealed record RecipeOperation(int Position, TomlTable Raw)
{
    public string Tool => TomlValues.Text(Raw, "tool");
    public string Kind => TomlValues.Text(Raw, "kind");
}
