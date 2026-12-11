using System.Text;
using Tomlyn;
using Tomlyn.Model;
using Editor.Core.Models;
using Editor.Core.Recipe;
namespace Editor.Core.Serialization;
public static class TomlDocumentLoader
{
    public static SiteDocument Load(string path)
    {
        path = Path.GetFullPath(path);
        var bytes = File.ReadAllBytes(path);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false, true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        return Parse(path, text, bom);
    }
    internal static SiteDocument Parse(string path, string text, bool bom = false)
    {
        var root = TomlSerializer.Deserialize<TomlTable>(text) ?? throw new InvalidDataException("Empty TOML document");
        var site = root.TryGetValue("site", out var s) ? s as TomlTable : null;
        var doc = new SiteDocument { FilePath = path, OriginalText = text, Root = root, SourceHasUtf8Bom = bom,
            Name = TomlValues.Text(root, "name", Path.GetFileNameWithoutExtension(path)),
            MapSize = site == null ? 0 : TomlValues.Number(site, "cells") * TomlValues.Number(site, "cell_size") };
        if (root.TryGetValue("recipe", out var r))
        {
            if (r is not TomlArray recipe) throw new InvalidDataException("recipe must be an array");
            for (int i = 0; i < recipe.Count; i++)
            {
                if (recipe[i] is not TomlTable row) throw new InvalidDataException($"recipe[{i}] must be a table");
                doc.Operations.Add(new RecipeOperation(i, row));
            }
        }
        RecipeInterpreter.Apply(doc);
        return doc;
    }
}
