# Dirt Town Mission Editor

An unofficial Windows desktop editor for missions in Dirt Town TOML maps. Create and edit missions, place task areas on a map preview, configure objectives and road guidance, and save changes without rebuilding the terrain recipe.

## Requirements

- Windows x64 supported by .NET 10.
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Select **Desktop Runtime**, not just the base .NET Runtime. The SDK is not required to run the editor.
- A Dirt Town TOML map. A matching JPG preview is optional.

## Installation

1. Install the Desktop Runtime if it is not already installed.
2. Extract the entire editor ZIP to a writable folder.
3. Run `Editor.App.exe`. Keep the DLLs, JSON files and `material.toml` alongside it.

No editor installer is required. The public package is framework-dependent; the .NET runtime is not bundled.

## Quick start

1. Make a separate backup of your complete map folder.
2. Choose **File > Open map** and select the map TOML.
3. Select a mission or task in the left panel. Edit its fields in **Properties** on the right.
4. Use **New Mission** and **New Task** to add objectives, or use the tree context menu to manage existing ones.
5. Use the viewport tools to place, move, rotate or resize task geometry. Global tasks do not have a map area.
6. Save with **Ctrl+S** and verify the resulting mission in the game.

## Features

- 23 registered task kinds, with rectangle, circle and global objectives.
- Visual task editing, map preview, zoom, panning and configurable snapping.
- Mission metadata, task progress/completion text, payments and material selection.
- Mission road guidance editing (not physical terrain roads).
- Undo/Redo, recent files and persistent editor preferences.
- History-aware TOML writer with round-trip checks, backup files and protection against unsupported edits.

## Important limitations

The editor focuses on missions, not terrain, geological layers or physical road generation. Some structural changes cannot be saved safely yet: moving existing tasks between missions, reordering existing missions, saving a new empty mission, or removing the final task of a retained mission. The editor may allow these changes in memory but reject saving. Undo the operation or adjust the mission before saving.

Save As must stay in the original map folder to preserve relative assets. Copy the full map folder first if you need a separate working location. Undo/Redo across saves retains compatible history only. Unknown or unresolved recipe dependencies may block edited saves. Always test your map in Dirt Town; editor validation does not guarantee game compatibility.

See [User Guide](USER-GUIDE.md) for controls and task parameters and [Changelog](CHANGELOG.md) for release notes.

This is an unofficial community tool, not an official Dirt Town product. The game and its assets are not included.
