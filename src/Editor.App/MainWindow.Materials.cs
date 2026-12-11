using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tomlyn;
using Tomlyn.Model;

namespace Editor.App;

public partial class MainWindow
{
    private sealed record MaterialOption(string Id, string Name, string Category, double? Density = null, double? Price = null, string? Canonical = null)
    {
        public string Display => Id.Length == 0 ? "(Not specified)" : Canonical != null ? $"{Name} ({Id} → {Canonical})" : $"{Name} ({Id})";
        public string Details => $"{Id}" + (Canonical != null ? $" → {Canonical}" : "") + (Category.Length > 0 ? $" · {Category}" : "") + (Density is double d ? $" · {d:G} kg/m³" : "") + (Density.HasValue ? (Price is double p ? $" · ${p:G}" : " · Price unavailable") : "");
    }

    private static string MaterialCatalogPath()
    {
        // Published application: prefer a catalog next to the executable.
        var besideExe = Path.Combine(AppContext.BaseDirectory, "material.toml");
        if (File.Exists(besideExe)) return besideExe;
        // Development: locate the project-root catalog, regardless of working directory.
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "material.toml");
            if (File.Exists(candidate)) return candidate;
        }
        return besideExe;
    }

    private void AddMaterialSelector(TomlTable table, string current, object? selection)
    {
        var combo = new ComboBox
        {
            Margin = new Thickness(0,0,0,4), MinHeight = 30,
            IsEditable = false, IsTextSearchEnabled = true,
            DisplayMemberPath = nameof(MaterialOption.Display),
            SelectedValuePath = nameof(MaterialOption.Id)
        };
        combo.SetResourceReference(
            FrameworkElement.StyleProperty,
            "DarkComboBoxStyle"
        );
        combo.SetResourceReference(
            ItemsControl.ItemContainerStyleProperty,
            "DarkComboBoxItemStyle"
        );
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray,
            FontSize = 11, Margin = new Thickness(0,0,0,4) };
        var reload = new Button { Content = "Reload materials", Margin = new Thickness(0,0,0,4) };
        bool loading = false;
        void Reload()
        {
            loading = true;
            try
            {
                var path = MaterialCatalogPath();
                var options = new List<MaterialOption>();
                string? error = null;
                try
                {
                    var data = TomlSerializer.Deserialize<TomlTable>(File.ReadAllText(path));
                    if (data == null || !data.TryGetValue("material", out var raw) || raw is not System.Collections.IEnumerable rows || (raw is not TomlTableArray && raw is not TomlArray))
                        throw new InvalidDataException("Expected [[material]] entries.");
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in rows)
                    {
                        if (entry is not TomlTable row) throw new InvalidDataException("Invalid material entry.");
                        if (!row.TryGetValue("id", out var idRaw) || idRaw is not string id || string.IsNullOrWhiteSpace(id))
                            throw new InvalidDataException("Every material needs a non-empty id.");
                        if (!seen.Add(id)) throw new InvalidDataException("Duplicate material id: " + id);
                        string name = row.TryGetValue("name", out var n) && n is string label ? label : id;
                        string category = row.TryGetValue("category", out var c) && c is string group ? group : "";
                        double? Number(string key) => row.TryGetValue(key, out var v) ? v switch
                        { long l => (double)l, int i => (double)i, double d => d, _ => null } : null;
                        var primary = new MaterialOption(id, name, category, Number("density"), Number("price"));
                        options.Add(primary);
                        if (row.TryGetValue("aliases", out var aliasRaw))
                        {
                            if (aliasRaw is not TomlArray aliases) throw new InvalidDataException("Invalid aliases for " + id);
                            foreach (var a in aliases)
                            {
                                if (a is not string alias || string.IsNullOrWhiteSpace(alias) || !seen.Add(alias))
                                    throw new InvalidDataException("Invalid or duplicate alias for " + id);
                                options.Add(primary with { Id = alias, Canonical = id });
                            }
                        }
                    }
                }
                catch (Exception ex) { options.Clear(); error = ex.Message; }
                bool known = options.Any(m => m.Id == current);
                if (!known) options.Add(new MaterialOption(current, current.Length == 0 ? "" : "Unknown material", ""));
                combo.ItemsSource = options.OrderBy(m => m.Canonical != null).ThenBy(m => m.Name).ThenBy(m => m.Id).ToList();
                combo.SelectedValue = current;
                combo.ToolTip = "Material catalog v5.4: " + path;
                hint.Text = error != null ? "Catalog unavailable: " + error :
                    current.Length != 0 && !known ? "Unknown ID preserved. Add it to material.toml to register it." :
                    $"{options.Count(m => m.Id.Length != 0 && m.Canonical == null)} materials · {options.Count(m => m.Canonical != null)} aliases" + (options.FirstOrDefault(m => m.Id == current) is MaterialOption selected && current.Length != 0 ? "\n" + selected.Details : "");
                hint.Foreground = error != null || (current.Length != 0 && !known) ? Brushes.Orange : Brushes.LightGray;
            }
            finally { loading = false; }
        }
        combo.SelectionChanged += (_, _) =>
        {
            if (loading || combo.SelectedItem is not MaterialOption item || item.Id.Length == 0 || item.Id == current) return;
            current = item.Id;
            table["material"] = item.Id;
            PropertyChanged(selection);
            hint.Text = item.Details;
            hint.Foreground = Brushes.LightGray;
        };
        reload.Click += (_, _) => Reload();
        Reload();
        PropertiesHost.Children.Add(combo);
        PropertiesHost.Children.Add(hint);
        PropertiesHost.Children.Add(reload);
    }
}
