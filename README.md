# EdgeNotes

A personal sticky-notes deck for Windows 10/11 (x64). Notes sit as small pastel
pills on the edge of the screen; hover to fan them out and peek, click to open one
and write in a pencil-style handwriting font.

Built with C# + WPF on .NET 10. No internet, no telemetry, no account.

## Install / run

**Easiest:** copy `publish\EdgeNotes.exe` (plus `Excalifont-LICENSE.txt`) to any
folder you like, e.g. `C:\Apps\EdgeNotes\`, and double-click it. Nothing to install,
.NET is built in. To have it start with Windows, tick *Start with Windows* in the
tray menu (do that *after* moving the .exe to its final folder).

**From source:**

```powershell
dotnet run --project src\EdgeNotes
```

**Build the single .exe yourself:**

```powershell
dotnet publish src\EdgeNotes -p:PublishProfile=SingleFile
```

Output goes to `publish\`. (~148 MB: the whole .NET runtime is inside. It's kept
uncompressed on purpose - compressed it's 66 MB but uses ~75 MB more memory.)

## Using it

- **Hover** the pills on the screen edge: tabs fan out, the hovered note peeks out.
- **Click** a tab or the peek card: the note opens in its own window.
- **+** under the tabs: new note. **Drag** a tab: reorder. **Ctrl+drag**: move the deck up/down.
- More notes than fit? A **+N** chip appears under the tabs; hover it.
- **Delete** / **Mark complete** in a note: a 10-second **Undo** appears in the bottom corner.
- Everything else is in the **tray icon** (right-click): completed notes, edge, full-screen
  hiding, start with Windows, screen, theme, backups, import/export.

### Editor shortcuts

| Keys | Does |
|---|---|
| `- ` / `* ` at line start | bullet list |
| `1. ` at line start | numbered list |
| `[ ] ` at line start | checklist |
| Enter on an empty list line | ends the list |
| Tab / Shift+Tab | indent / outdent a list line |
| Ctrl+Enter | tick / untick the checklist line |
| Ctrl+B / Ctrl+I / Ctrl+U | bold / italic / underline |
| Ctrl+Shift+X | strikethrough |
| Ctrl+K | add / edit link (Ctrl+click opens it) |
| Ctrl+. | next color |
| Esc or Ctrl+W | close (always saved) |

### Global shortcuts

| Keys | Does |
|---|---|
| Ctrl+Alt+N | new note |
| Ctrl+Alt+A | open the deck with a list of all notes |
| Ctrl+Alt+L | open the deck with completed notes (click to restore) |

Change them in tray > Settings > Edit settings file. Save the file and EdgeNotes picks
up the change straight away. Use `""` to turn a shortcut off. A shortcut another app
already uses is skipped quietly; the tray menu shows "(in use)" next to it.

## Your data

Everything lives in `Documents\EdgeNotes\`:

| File | What |
|---|---|
| `notes.json` | all your notes (readable text) |
| `notes.json.bak` | the version before the last save |
| `backups\notes-*.json` | the last 5 snapshots, at most one per 30 minutes |
| `settings.json` | settings and shortcuts |
| `error.log` | only appears if something unexpected happened |

Saves are crash-safe (write a temp file, then swap). A damaged `notes.json` is never
overwritten: it's set aside and the newest readable backup is loaded.

- **Restore:** tray > Backup & export > Restore a backup (your current notes are backed
  up first, and there's a 10-second Undo).
- **Export:** tray > Backup & export > Export notes - JSON (full backup) or Markdown
  (one readable file).
- **Import:** an EdgeNotes JSON export, or any `.md` / `.txt` (each `#` / `##` heading
  becomes a note). Notes are added, never replaced; Undo for 10 seconds.

Note: if your Documents folder is synced by OneDrive, OneDrive will sync these files.
EdgeNotes itself never connects to the internet.

## Project layout

```
src/EdgeNotes/
  App.xaml(.cs)   startup, single instance, wires deck + tray + editors + services
  Assets/         app icon, Excalifont (+ its license)
  Deck/           the edge deck: pills/tabs, peek card, +N list, undo toast
  Editor/         note editor window + rich text <-> note text converter
  Diagnostics/    debug-only self-test:  EdgeNotes.exe --selftest <result-file>
  Interop/        small Win32 helpers (taskbar/Alt+Tab, DPI, rounded corners)
  Models/         Note, AppSettings
  Services/       notes + settings storage, backups, import/export,
                  hotkeys, full-screen watcher, start with Windows
  Text/           note text format parser, "edited 3d" helper
  Theme/          pastel colors (light/dark), fonts, icon
  Tray/           tray icon + menu
tools/make-icon.ps1   redraws Assets\EdgeNotes.ico
```

## Progress

- [x] Phase 1 - tray icon + deck on the edge, always on top, no taskbar/Alt+Tab
- [x] Phase 2 - peek animation, "+" button, JSON save/load
- [x] Phase 3 - editor card
- [x] Phase 4 - mark complete/restore, undo delete, reorder, overflow chip
- [x] Phase 5 - hotkeys, fullscreen hiding, start with Windows, multi-monitor, themes
- [x] Phase 6 - import/export, backups, polish, single-file .exe

## Credits

Handwriting font: [Excalifont](https://plus.excalidraw.com/excalifont) by Excalidraw,
SIL Open Font License 1.1 (see `Excalifont-LICENSE.txt`). Converted from the official
WOFF2 to TTF so Windows apps can use it.
