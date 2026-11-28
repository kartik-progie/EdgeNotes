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
  App.xaml(.cs)   startup: single instance, creates deck + tray
  Deck/           the edge deck (pills -> tabs, hover behaviour)
  Interop/        small Win32 helpers (no taskbar / Alt+Tab)
  Models/         Note, AppSettings
  Theme/          pastel paper colors
  Tray/           tray icon + menu
```

## Progress

- [x] Phase 1 - tray icon + deck on the edge, always on top, no taskbar/Alt+Tab
- [x] Phase 2 - peek animation, "+" button, JSON save/load
- [ ] Phase 3 - editor card
- [ ] Phase 4 - mark complete/restore, undo delete, reorder, overflow chip
- [ ] Phase 5 - hotkeys, fullscreen hiding, start with Windows, multi-monitor, themes
- [ ] Phase 6 - import/export, backups, polish, single-file .exe
