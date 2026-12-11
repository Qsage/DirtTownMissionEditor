using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Editor.Core.Models;
using Editor.Core.Serialization;
namespace Editor.App;
public partial class MainWindow
{
    private SiteDocument? _document;
    private async void OpenToml_Click(object sender, RoutedEventArgs e)
    {
        InitializeSettings();
        InitializeSaveUi();
        if (_openingMap || _savingMap) return;
        var dialog = new OpenFileDialog { Filter = "TOML maps (*.toml)|*.toml", CheckFileExists = true };
        if (System.IO.Directory.Exists(_preferences.LastDirectory)) dialog.InitialDirectory = _preferences.LastDirectory;
        if (dialog.ShowDialog(this) != true) return;
        await OpenMapPathAsync(dialog.FileName);
    }
    private async Task OpenMapPathAsync(string path)
    {
        if (_openingMap || _savingMap) return;
        if (!ConfirmSaveChanges()) return;
        _openingMap = true;
        IsEnabled = false;
        try
        {
            var doc = await Task.Run(() => TomlDocumentLoader.Load(path));
            FinishRoadDrag(true); CancelRoadCreation(); FinishTransform(true);
            _document = doc;
            ResetHistory();
            InitializeMissionUi();
            InitTaskIds();
            RebuildMissionTree(initial:true);
            MapInfo.Text = $"{doc.Name} | {doc.MapSize:G} × {doc.MapSize:G} m";
            StatusText.Text = $"{doc.Missions.Count} missions | {doc.Missions.Sum(m => m.Tasks.Count)} tasks | {doc.Warnings.Count} warnings";
            InitializeViewport();
            LoadViewport(doc);
            StatusText.Text += " | " + _previewStatus;
            if (doc.Warnings.Count > 0) StatusText.ToolTip = string.Join("\n", doc.Warnings.Take(50));
            else StatusText.ToolTip = null;
            RememberMap(path);
        }
        catch (Exception ex) { ShowSaveDialog(ex.Message, "Open TOML failed", MessageBoxButton.OK, MessageBoxImage.Error); }
        finally { _openingMap = false; IsEnabled = true; }
    }
}
