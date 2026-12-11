using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Editor.Core.Models;

namespace Editor.App;

public partial class MainWindow
{
    private readonly MissionHistory _history = new();
    private bool _restoringHistory;
    private void ResetHistory()
    {
        if (_document == null) return;
        _history.Reset(_document);
        _propertiesDirty = false;
        UpdateHistoryButtons();
    }
    private void RecordHistory(object? group = null)
    {
        if (_document == null || _restoringHistory || _openingMap || _drag != null || _roadDrag != null) return;
        _history.Record(_document, group);
        _propertiesDirty = _history.IsDirty(_document);
        UpdateHistoryButtons();
    }
    private void UpdateHistoryButtons()
    {
        if (FindName("UndoButton") is Button undo) undo.IsEnabled = _document != null && _history.CanUndo;
        if (FindName("RedoButton") is Button redo) redo.IsEnabled = _document != null && _history.CanRedo;
    }
    private void Undo_Click(object sender, RoutedEventArgs e) => ChangeHistory(false);
    private void Redo_Click(object sender, RoutedEventArgs e) => ChangeHistory(true);
    private void HistoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || _document == null) return;
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control && e.Key == Key.Z) { e.Handled = true; ChangeHistory(false); }
        else if ((mods == ModifierKeys.Control && e.Key == Key.Y) || (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)) { e.Handled = true; ChangeHistory(true); }
    }
    private void ChangeHistory(bool redo)
    {
        if (_document == null || _savingMap || _openingMap || _restoringHistory) return;
        // An unfinished transform is cancelled, not recorded as a separate action.
        FinishTransform(true); FinishRoadDrag(true); CancelRoadCreation();
        _panStart = null; if (MapCanvas.IsMouseCaptured) MapCanvas.ReleaseMouseCapture();
        _history.EndGroup();
        var selection = _selectedMapObject;
        string? taskId = (selection as MissionTask)?.Id;
        int index = Owner(selection)?.Index ?? -1;
        _restoringHistory = true;
        try
        {
            if (!(redo ? _history.Redo(_document) : _history.Undo(_document))) { DrawMap(); return; }
            var owner = index >= 0 && index < _document.Missions.Count ? _document.Missions[index] : null;
            object? next = taskId != null ? _document.Missions.SelectMany(m => m.Tasks).FirstOrDefault(t => t.Id == taskId) : null;
            next ??= selection is RoadGuidance ? (object?)owner?.Road ?? owner : owner;
            RebuildMissionTree(next);
            _propertiesDirty = _history.IsDirty(_document);
            StatusText.Text = (redo ? "Redo" : "Undo") + (_propertiesDirty ? " | Modified in memory | Ctrl+S to save" : " | Saved state");
        }
        finally { _restoringHistory = false; UpdateHistoryButtons(); }
    }
}
