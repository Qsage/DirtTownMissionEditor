# Dirt Town Mission Editor — User Guide

## 1. Workspace

The left panel is the mission explorer; the central viewport shows mission geometry and an optional map preview; the right panel contains editable properties. The top toolbar includes Save and history controls. The status bar reports loading, warnings and editing status. A leading asterisk in the window title and a gold map information label indicate unsaved changes.

## 2. Open a map and preview

Use File > Open map or the Open button. Select the map `.toml`, not a material catalog or preview image. The editor derives the square map extent from site data. Coordinates use X to the right and Z downward in the viewport.

The preview loader searches the TOML directory for `.preview.jpg` using these stems in order: site name with whitespace replaced by underscores; site name with whitespace removed; TOML filename without extension. For example, `quary_optimized.toml` can use `quary_optimized.preview.jpg`. A standard 1280 × 720 preview is cropped to its central square for display. If a matching JPG is missing or unreadable, geometry editing is still available. The preview is a visual reference, not a heightmap or terrain simulator.

Scroll the mouse wheel to zoom. Drag empty viewport space with the left mouse button to pan. Double-click a task in the mission tree to frame it. Fit Map returns to the full map.

## 3. Missions and tasks

Select a mission to edit its title, brief, completion text and tracked state. Use New Mission to append a mission; add at least one task before saving. Select New Task and choose an objective kind. The tree context menu provides applicable rename, duplicate, delete and ordering operations. Drag tasks within a mission to reorder them. Cross-mission moves may be available in the interface but are not supported by safe save for existing tasks. Existing missions cannot be reordered safely on disk.

Select a task to change its name, progress text (`sheet`), completion text (`bill`), payment (`pay`), geometry and kind-specific properties. Numeric fields are validated. `share` and `spoiled` are displayed as percentages (0–100), stored as fractions (0–1) in TOML. Select a material from the catalog when applicable; existing unknown material IDs are preserved. Keep `material.toml` alongside the executable.

### Sheet formatting

The `sheet` field defines how the task's row appears
on the mission sheet during gameplay.

Use `{}` as a placeholder for the task's progress
figures, including the target value and units
where applicable.

Example:

sheet = "Delivered quartz gravel: {}"

In-game result:

Delivered quartz gravel: 12.3 of 40 t

Leave the field empty to use the game's default
wording with the task name.

## 4. Geometry tools

- Select: choose a task or road.
- Move: drag a selected task to a new location.
- Rotate: adjust rectangle orientation.
- Resize: drag rectangle edge/corner handles or circle radius handles. Global tasks have no editable map geometry.
- Hold Shift while transforming to enable snapping. Default move, resize and rotation increments are 1 m, 0.5 m and 15 degrees; configure them in Settings.
- Esc cancels an active geometry edit or incomplete road placement.

## 5. Road guidance

Select a mission, then activate Road (T). For a mission without road guidance, click the FROM point and then the TO point inside the map. Endpoints must differ. For an existing road, select its tree node or viewport geometry and edit its handles or properties.

Road fields are `from`, `to`, `width`, `window`, `from_reach` and `to_reach`. The endpoint pairs are X/Z coordinates. The editor does not establish the exact gameplay semantics of `window` or the reach parameters; test them in the game. Road guidance does not generate a physical road or edit terrain. Delete the road node to remove the guidance without deleting its mission.

## 6. Task reference

The following is the editor's registered task catalog, not a definitive specification of game mechanics. Parameter names are the actual TOML keys. Existing maps may contain additional parameters; game-side requirements should be verified before publishing a map.

| Kind | Default task name | Geometry | Registered specific fields |
| --- | --- | --- | --- |
| `level` | pad | Rectangle | `height`, `tolerance`, `share` |
| `reach` | goal | Circle | `machine` |
| `fill` | bay | Rectangle | `material`, `tonnes` |
| `find` | loader | Global | `machine` |
| `rock` | boulder | Rectangle | `half_min`, `count` |
| `clear` | lot | Rectangle | `stones`, `half_min` |
| `stones` | yard | Rectangle | `half_min` |
| `strip` | lot | Rectangle | `material`, `tolerance`, `share` |
| `island` | island | Circle | `depth` |
| `sold` | gravel | Global | `material`, `tonnes` |
| `crush` | gravel | Global | `material`, `tonnes` |
| `blast` | rock | Global | `material`, `count` |
| `track` | track | Global | `length` |
| `laps` | laps | Global | `length`, `count` |
| `drop` | cliff drop | Global | `height` |
| `todo` | job | Global | None registered |
| `pile` | pile of gravel | Rectangle | `material`, `height`, `to`, `step`, `share`, `spoiled` |
| `blown` | pillar | Rectangle | `material`, `height`, `share` |
| `gap` | gap | Rectangle | `machine` |
| `drain` | swamp | Rectangle | `depth`, `share` |
| `rescue` | area | Rectangle | `machine` |
| `cover` | beach | Rectangle | `material`, `depth`, `share` |
| `scrub` | track | Rectangle | `share` |

Rectangle geometry uses `x`, `z`, `sx`, `sz`, `yaw_deg`; circle geometry uses `x`, `z`, `radius`. Common fields include name, progress/completion text and payment. Material and machine values must make sense for the target game map. Do not infer the meaning of undocumented game fields solely from their names.

## 7. Keyboard and mouse shortcuts

| Shortcut | Action |
| --- | --- |
| Q | Select tool |
| W | Move tool |
| E | Rotate tool |
| R | Resize tool |
| T | Road guidance tool |
| F | Fit map |
| Shift + transform | Snap to configured increments |
| Esc | Cancel active transform or road placement |
| Mouse wheel | Zoom |
| Left drag on empty viewport | Pan |
| Double-click task in tree | Frame task |
| F2 (mission tree) | Rename selection |
| Ctrl+D (mission tree) | Duplicate selection where supported |
| Delete | Delete selected mission, task or road (confirmation) |
| Ctrl+S | Save |
| Ctrl+Shift+S | Save As |
| Ctrl+Z | Undo |
| Ctrl+Y / Ctrl+Shift+Z | Redo |
| Alt+F4 | Close window |

Tool shortcuts are intended for map editing, not typing into property fields.

## 8. Saving and recovery

Changes remain in memory until saved. The writer preserves unrelated recipe operations and checks the edited result by reloading it. Existing files are backed up using `.bak` (or a unique `.bak` name if a backup already exists). A save without changes may not create a new backup. If the original file changed externally, reload it or use Save As with a different filename in the same folder. Do not edit the file simultaneously in another editor.

Save As is restricted to the original map directory. Keep related assets together. For a separate copy, copy the complete map folder first and open that copy.

If a save is rejected, read the error and undo or correct the unsupported operation. Do not bypass the writer's checks. To recover a backup, close the editor and game, preserve the current file separately, and copy a known-good backup to the original TOML filename. Verify in the game.

Undo/Redo is session-local. Compatible parameter edits may remain undoable after saving; structural edits and newly added keys can create a history boundary. Opening another map resets the history.

## 9. Settings and recent files

Settings provides viewport grid and task label toggles and snapping increments. Window position, size, sidebar widths, recent paths and last-used directory are persisted in `settings.toml` beside the released executable. Use a writable installation folder. In a development checkout the file may be stored at the project root instead. File > Recent Files opens previously used maps; missing entries are disabled. The recent list can be cleared.

## 10. Troubleshooting

| Symptom | Action |
| --- | --- |
| App requests a runtime | Install .NET 10 Desktop Runtime x64 from Microsoft's official download page. |
| App does not launch | Extract all files, keep dependencies together and check the runtime architecture. |
| No background image | Check the JPG filename and location; the map can still be edited without it. |
| Materials unavailable | Check that `material.toml` is beside the executable. |
| Save rejected | Read the error; undo unsupported changes or fix invalid fields. |
| Settings not persisted | Use a writable folder and close the editor normally. |
| Mission differs in game | Restore a backup and report the task kind, parameters, editor/game versions and reproduction steps. |

## 11. Known limitations

- No terrain or physical road editing.
- Existing mission reorder, existing task transfers between missions, new empty missions and removing the final task from a retained mission are blocked by safe save.
- Changing an existing task kind, reusing historical task IDs or removing stored parameter keys is not supported by safe save.
- Unknown or unresolved recipe dependencies can prevent edited saves.
- Undo history across a save is limited to compatible changes.
- The editor's interface is English; native Windows dialogs may follow the OS language.
- Game-side behavior and compatibility with all map variants are not guaranteed. Keep backups.
