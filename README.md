# EdgeNotes

A personal sticky-notes deck for Windows 10/11 (x64). Notes sit as small pastel
pills on the edge of the screen; hover to fan them out, click to open one.

Built with C# + WPF on .NET 10.

## Build and run

```powershell
dotnet run --project src\EdgeNotes
```

## Project layout

```
src/EdgeNotes/
  App.xaml(.cs)   startup: single instance, creates deck + tray, opens editors
  Assets/Fonts/   Excalifont (SIL Open Font License 1.1) + its license
  Deck/           the edge deck (pills -> tabs, hover, peek card, "+")
  Editor/         note editor window + rich text <-> note text converter
  Diagnostics/    debug-only self-test (EdgeNotes.exe --selftest <file>)
  Interop/        small Win32 helpers (no taskbar / Alt+Tab, rounded corners)
  Models/         Note, AppSettings
  Services/       NoteStore: notes.json load/save
  Text/           note text format parser, "edited 3d" helper
  Theme/          pastel paper colors, fonts, app icon
  Tray/           tray icon + menu
```

## Editor shortcuts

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

## Global shortcuts and settings

| Keys | Does |
|---|---|
| Ctrl+Alt+N | new note |
| Ctrl+Alt+A | open the deck with a list of all notes |
| Ctrl+Alt+L | open the deck with completed notes (click to restore) |
| Ctrl + drag a tab | move the deck up/down the screen edge |

Change shortcuts in tray > Settings > Edit settings file (`Documents\EdgeNotes\settings.json`).
Save the file and EdgeNotes picks up the change straight away. Use `""` to turn a shortcut off.

## Credits

Handwriting font: [Excalifont](https://plus.excalidraw.com/excalifont) by Excalidraw,
SIL Open Font License 1.1 (see `src/EdgeNotes/Assets/Fonts/Excalifont-LICENSE.txt`).
Converted from the official WOFF2 to TTF so Windows apps can use it.

## Progress

- [x] Phase 1 - tray icon + deck on the edge, always on top, no taskbar/Alt+Tab
- [x] Phase 2 - peek animation, "+" button, JSON save/load
- [x] Phase 3 - editor card
- [x] Phase 4 - mark complete/restore, undo delete, reorder, overflow chip
- [x] Phase 5 - hotkeys, fullscreen hiding, start with Windows, multi-monitor, themes
- [ ] Phase 6 - import/export, backups, polish, single-file .exe
