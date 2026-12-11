using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Editor.Core.Models;
using Editor.Core.Registry;
using Tomlyn.Model;

namespace Editor.App;

public partial class MainWindow
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly HashSet<string> StructuralKeys = new(StringComparer.Ordinal)
        { "tool", "kind", "id", "mission" };
    private static readonly HashSet<string> TextKeys = new(StringComparer.Ordinal)
        { "name", "sheet", "bill", "title", "brief", "done", "material", "machine" };
    private static readonly HashSet<string> PositiveKeys = new(StringComparer.Ordinal)
        { "sx", "sz", "radius", "step", "width" };
    private static readonly HashSet<string> NonnegativeKeys = new(StringComparer.Ordinal)
        { "pay", "tonnes", "count", "length", "tolerance", "depth", "half_min", "width", "window", "from_reach", "to_reach" };

    private void ShowProperties(object? selection)
    {
        _geometryInputs.Clear(); _roadInputs.Clear();
        PropertiesHost.Children.Clear();
        void Heading(string text)
        {
            var label = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,14,0,8) };
            label.SetResourceReference(TextBlock.ForegroundProperty,"AccentBrush");
            PropertiesHost.Children.Add(label);
        }
        void Info(string text) => PropertiesHost.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(0,4,0,8) });
        var shown = new HashSet<string>(StringComparer.Ordinal);
        void Field(TomlTable table, string key, string label, object? fallback = null, bool multiline = false)
        {
            if (!shown.Add(key)) return;
            bool exists = table.TryGetValue(key, out var raw);
            object? value = exists ? raw : fallback;
            if (value is bool flag)
            {
                var check = new CheckBox { Content = label, IsChecked = flag, Foreground = Brushes.White, Margin = new Thickness(0,8,0,8) };
                check.Checked += (_,_) => { table[key] = true; PropertyChanged(selection); };
                check.Unchecked += (_,_) => { table[key] = false; PropertyChanged(selection); };
                PropertiesHost.Children.Add(check); return;
            }
            PropertiesHost.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, Margin = new Thickness(0,8,0,4) });
            if (key == "material")
            {
                AddMaterialSelector(table, value as string ?? "", selection);
                return;
            }
            bool percent = key is "share" or "spoiled";
            bool integer = key == "count" || (value is long or int && !percent && !IsKnownNumber(key));
            bool numeric = percent || integer || IsKnownNumber(key) || value is double or float;
            bool textual = !numeric && (value is string || TextKeys.Contains(key));
            if (!numeric && !textual)
            {
                Info(value == null ? "Not specified" : $"{value.GetType().Name} — preserved, read-only"); return;
            }
            var initial = !exists && numeric && key != "pay" ? "" : percent && value != null ? (Convert.ToDouble(value,Inv)*100).ToString("G",Inv) : Convert.ToString(value,Inv) ?? "";
            var input = new TextBox { Text = initial, Margin = new Thickness(0,0,0,4), MinHeight = multiline ? 72 : 30, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
            PropertiesHost.Children.Add(input);
            if (selection is MissionTask && GeometryKeys.Contains(key)) _geometryInputs[key] = input;
            if (selection is RoadGuidance && key=="width") _roadInputs[key]=input;
            input.LostKeyboardFocus += (_,_) => _history.EndGroup();
            input.TextChanged += (_,_) =>
            {
                if (_syncGeometryInputs) return;
                object next;
                if (numeric)
                {
                    var text = input.Text.Trim().Replace(',', '.');
                    if (!double.TryParse(text,NumberStyles.Float,Inv,out var d) || !double.IsFinite(d) ||
                        (percent && (d < 0 || d > 100)) || (PositiveKeys.Contains(key) && d <= 0) ||
                        (NonnegativeKeys.Contains(key) && d < 0) || (integer && !long.TryParse(text,NumberStyles.Integer,Inv,out _)))
                    { input.BorderBrush = Brushes.IndianRed; input.ToolTip = "Invalid value; last valid value retained"; return; }
                    if (integer) next = long.Parse(text,Inv);
                    else next = percent ? d/100 : d;
                }
                else next = input.Text;
                input.ClearValue(Control.BorderBrushProperty); input.ToolTip = null;
                table[key] = next; PropertyChanged(selection, input);
            };
        }
        if (selection is Mission mission)
        {
            Heading($"MISSION {mission.Index}");
            Field(mission.Properties,"title","Mission title",mission.Title);
            Field(mission.Properties,"brief","Mission briefing","",true);
            Field(mission.Properties,"done","Completion message","",true);
            Field(mission.Properties,"tracked","Show on screen at start",mission.Tracked);
            Info($"{mission.Tasks.Count} tasks");
        }
        else if (selection is MissionTask task)
        {
            var t = task.Properties;
            Heading($"{task.Id} · {task.Kind}");
            Info("Task type: " + task.Kind);
            Field(t,"name","Name",task.Name);
            Field(t,"sheet","Progress text (sheet)","");
            Field(t,"bill","Completion text (bill)","");
            Field(t,"pay","Payment ($)",0.0);
            Heading("GEOMETRY");
            if (task.Geometry is GeometryKind.Rectangle or GeometryKind.Circle)
            {
                Field(t,"x","Position X (m)",0.0); Field(t,"z","Position Z (m)",0.0);
                if (task.Geometry == GeometryKind.Rectangle)
                { Field(t,"sx","Size X (m)",4.0); Field(t,"sz","Size Z (m)",4.0); Field(t,"yaw_deg","Yaw (°)",0.0); }
                else Field(t,"radius","Radius (m)",8.0);
            }
            else Info(task.Geometry == GeometryKind.None ? "No spatial area" : "Unknown geometry");
            Heading("TASK PARAMETERS");
            foreach(var key in TaskRegistry.Get(task.Kind)?.Parameters ?? Array.Empty<string>())
                Field(t,key,DisplayLabel(key),DefaultValue(key));
        }
        else if (selection is RoadGuidance road)
        {
            Heading("ROAD GUIDANCE");
            RoadEndpointFields(road,"from"); RoadEndpointFields(road,"to");
            shown.Add("from");shown.Add("to");
            foreach (var key in new[]{"width","window","from_reach","to_reach"})
                Field(road.Properties,key,DisplayLabel(key),0.0);
            var remove=new Button{Content="Remove Road Guidance",Margin=new Thickness(0,10,0,0)};remove.Click+=(_,_)=>RemoveRoad(road);PropertiesHost.Children.Add(remove);
        }
        else { Info("Select a mission or task to edit its properties."); return; }
        TomlTable? extra = selection switch { Mission m => m.Properties, MissionTask t => t.Properties, RoadGuidance r => r.Properties, _ => null };
        if(extra != null)
        {
            var keys = extra.Select(kv=>kv.Key).Where(k=>!shown.Contains(k)&&!StructuralKeys.Contains(k)).ToArray();
            if(keys.Length>0) Heading("ADDITIONAL PARAMETERS");
            foreach(var key in keys) Field(extra,key,DisplayLabel(key));
        }
    }
    private static bool IsKnownNumber(string key) => key is "x" or "z" or "sx" or "sz" or "yaw_deg" or "radius" or "pay" or "height" or "tolerance" or "share" or "tonnes" or "half_min" or "count" or "depth" or "length" or "to" or "step" or "spoiled" or "width" or "window" or "from_reach" or "to_reach";
    private static object DefaultValue(string key) => key switch { "material" or "machine" => "", "stones" => false, "count" => 1L, _ => 0.0 };
    private static string DisplayLabel(string key) => key switch { "share" => "Required share (%)", "spoiled" => "Spoiled (%)", "material" => "Material", "tonnes" => "Mass (tonnes)", "height" => "Height (m)", "depth" => "Depth (m)", "tolerance" => "Tolerance (m)", "half_min" => "Minimum half-size (m)", "length" => "Length (m)", _ => key };
    private void PropertyChanged(object? selection, object? historyGroup = null)
    {
        _propertiesDirty = true;
        RecordHistory(historyGroup);
        if (MissionTree.SelectedItem is TreeViewItem node)
        {
            SetNodeHeader(node);
        }
        StatusText.Text = "Modified in memory | Ctrl+S to save";
        DrawMap();
    }
}
