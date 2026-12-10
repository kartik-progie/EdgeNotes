using System.Diagnostics;
using System.IO;
using System.Windows;
using EdgeNotes.Deck;
using EdgeNotes.Editor;
using EdgeNotes.Models;
using EdgeNotes.Services;
using EdgeNotes.Theme;
using EdgeNotes.Tray;
using Microsoft.Win32;

namespace EdgeNotes;

/// <summary>
/// Entry point. Makes sure only one EdgeNotes runs, loads notes.json and
/// settings.json, then creates the deck (the tabs on the screen edge), the tray
/// icon, global shortcuts and the full-screen watcher, and connects them all to
/// the note editor windows.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;

    private readonly AppSettings _settings = new();
    private SettingsStore? _settingsStore;
    private NoteStore? _store;
    private DeckWindow? _deck;
    private TrayIcon? _tray;
    private UndoToast? _toast;
    private HotkeyService? _hotkeys;
    private FullscreenWatcher? _fullscreen;

    // The deck is shown when you want it (tray "Hide deck" / left-click) AND no
    // full-screen app is in front.
    private bool _deckWanted = true;
    private bool _fullscreenActive;

    // What the tray shows next to each shortcut ("Ctrl+Alt+N", or "... (in use)").
    private string _newNoteShortcut = "", _allNotesShortcut = "", _completedShortcut = "";

    /// <summary>Open editor windows, one per note at most.</summary>
    private readonly Dictionary<Guid, EditorWindow> _editors = [];

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

#if DEBUG
        // Developer check of the editor converter (see Diagnostics/SelfTest.cs).
        if (e.Args.Length == 2 && e.Args[0] == "--selftest")
        {
            Shutdown(Diagnostics.SelfTest.Run(e.Args[1]));
            return;
        }

        // Developer demo for screen recordings without touching the mouse:
        //   --demo <side left|right> <first tab> <second tab>
        // Uses a throwaway notes folder; opens the deck, then switches cards, then quits.
        if (e.Args.Length == 4 && e.Args[0] == "--demo")
        {
            RunDemo(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]));
            return;
        }
#endif

        // Safety net: an unexpected error is written to error.log, your notes are saved,
        // and EdgeNotes keeps running instead of vanishing.
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ReportCrash(args.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            ReportCrash(args.ExceptionObject as Exception);

        // Only one copy of EdgeNotes at a time. A second launch just exits quietly.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\EdgeNotes.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        // ---- data
        _store = new NoteStore();
        _store.Load();
        ImageStore.Initialize(_store.Folder);
        ImageStore.CleanupTrash();

        _settingsStore = new SettingsStore(_store.Folder);
        string? settingsError = null;
        if (_settingsStore.Load(out settingsError) is { } loaded) _settings.CopyFrom(loaded);
        _settingsStore.ChangedOnDisk += ReloadSettingsFile;
        _settingsStore.StartWatching();

        ApplyTheme(force: true);

        // ---- deck
        _deck = new DeckWindow(_settings);
        _deck.ShowNotes(_store.Notes);
        _deck.NewNoteRequested += CreateNote;
        _deck.NoteClicked += note => OpenEditor(note);
        _deck.NotesReordered += ids =>
        {
            _store.SetOrder(ids);
            _deck.ShowNotes(_store.Notes);
        };
        _deck.OverflowNoteClicked += note =>
        {
            // Opening a hidden note brings it to the top of the deck, so it's easy to find again.
            _store.MoveToTop(note);
            _deck.ShowNotes(_store.Notes);
            OpenEditor(note);
        };
        _deck.DeckMoved += position =>
        {
            _settings.VerticalPosition = position;
            SaveSettings();
        };
        _deck.Show();

        _toast = new UndoToast();

        // ---- tray
        _tray = new TrayIcon();
        _tray.NewNoteRequested += CreateNote;
        _tray.AllNotesRequested += ShowAllNotes;
        _tray.GetCompletedNotes = () => _store.CompletedNotes;
        _tray.RestoreRequested += Restore;
        _tray.DeleteRequested += DeleteNote;
        _tray.ToggleSideRequested += OnToggleSide;
        _tray.ToggleFullscreenHideRequested += OnToggleFullscreenHide;
        _tray.ToggleStartupRequested += OnToggleStartup;
        _tray.ToggleDeckRequested += OnToggleDeck;
        _tray.VisibleCountRequested += count =>
        {
            _settings.MaxVisibleTabs = count;
            SaveSettings();
            _deck.ShowNotes(_store.Notes);
            RefreshTray();
        };
        _tray.ScreenRequested += device =>
        {
            _settings.Monitor = device;
            SaveSettings();
            _deck.ApplySide();
            UpdateFullscreenWatcher();
            RefreshTray();
        };
        _tray.ThemeRequested += theme =>
        {
            _settings.Theme = theme;
            SaveSettings();
            ApplyTheme();
            RefreshTray();
        };
        _tray.OpenFolderRequested += OpenNotesFolder;
        _tray.EditSettingsRequested += EditSettingsFile;
        _tray.ExportRequested += ExportNotes;
        _tray.ImportRequested += ImportNotes;
        _tray.GetBackups = () => _store.ListBackups();
        _tray.RestoreBackupRequested += RestoreBackup;
        _tray.QuitRequested += Quit;

        _store.SaveFailed += message => _tray.ShowWarning(message);
        if (_store.LoadMessage is { } loadMessage) _tray.ShowWarning(loadMessage);
        if (settingsError is not null) _tray.ShowWarning(settingsError);

        // ---- shortcuts, full-screen watcher, startup entry
        _hotkeys = new HotkeyService();
        RegisterHotkeys();

        _fullscreen = new FullscreenWatcher();
        _fullscreen.Changed += isFullscreen =>
        {
            _fullscreenActive = isFullscreen;
            UpdateDeckVisibility();
        };
        UpdateFullscreenWatcher();

        StartupService.RefreshPathIfEnabled();
        SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;

        RefreshTray();

        // Save immediately if Windows is shutting down or you sign out.
        SessionEnding += (_, _) => SaveEverything();
    }

#if DEBUG
    private void RunDemo(string side, int first, int second)
    {
        string folder = Path.Combine(Path.GetTempPath(), "EdgeNotes-demo");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        var store = new NoteStore(folder);
        store.Load();   // the three welcome notes

        var settings = new AppSettings { Side = side == "left" ? DeckSide.Left : DeckSide.Right };
        Palette.ApplyTheme(Palette.WindowsUsesDarkMode());
        var deck = new DeckWindow(settings);
        deck.ShowNotes(store.Notes);
        deck.Show();

        // t=1.0s open deck + first card, t=2.5s switch to the second card,
        // t=3.8s close the deck, t=4.8s quit.
        void At(int ms, Action action)
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); action(); };
            timer.Start();
        }
        At(1000, () => deck.DebugOpen(first));
        At(2500, () => deck.DebugOpen(second));
        At(3800, () => deck.DebugClose());
        At(4800, () => Shutdown());
    }
#endif

    // ================================================================ notes

    /// <summary>"+" button, tray or Ctrl+Alt+N: add a note and open it, cursor in the title.</summary>
    private void CreateNote()
    {
        if (_store is null || _deck is null) return;

        var note = _store.CreateNote();
        _deckWanted = true;
        UpdateDeckVisibility();
        _deck.ShowNotes(_store.Notes);
        OpenEditor(note, focusTitle: true);
    }

    /// <summary>Tray or Ctrl+Alt+A: open the deck with a list of every note.</summary>
    private void ShowAllNotes()
    {
        if (_store is null || _deck is null) return;
        _deck.OpenList("All notes", _store.ActiveNotes.ToList(), n => n.EditedUtc, note => OpenEditor(note), "Open");
    }

    /// <summary>Ctrl+Alt+L: open the deck with the completed notes; click one to put it back.</summary>
    private void ShowCompletedNotes()
    {
        if (_store is null || _deck is null) return;
        _deck.OpenList("Completed notes", _store.CompletedNotes.ToList(), n => n.CompletedUtc ?? n.EditedUtc,
                       Restore, "Put it back on the deck");
    }

    /// <summary>Opens a note's editor, or brings it to the front if it's already open.</summary>
    private void OpenEditor(Note note, bool focusTitle = false)
    {
        if (_store is null || _deck is null) return;

        if (_editors.TryGetValue(note.Id, out var open))
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }

        var editor = new EditorWindow(note, cascade: _editors.Count, focusTitle);
        editor.NoteChanged += _ =>
        {
            _store.MarkChanged();
            _deck.ShowNotes(_store.Notes);   // refresh tab title/color and the peek card
        };
        editor.LayoutChanged += _ => _store.MarkChanged();
        editor.MarkCompleteRequested += MarkComplete;
        editor.DeleteRequested += DeleteNote;
        editor.Closed += (_, _) =>
        {
            _editors.Remove(note.Id);
            _store.SaveNow();
        };

        _editors[note.Id] = editor;
        editor.Show();
        editor.Activate();
    }

    /// <summary>
    /// "Mark complete": the note leaves the deck and goes to tray > Completed notes.
    /// A 10-second Undo puts it straight back.
    /// </summary>
    private void MarkComplete(Note note)
    {
        if (_store is null || _deck is null) return;

        note.IsArchived = true;
        note.CompletedUtc = DateTime.UtcNow;
        _store.MarkChanged();
        CloseEditor(note);
        _deck.ShowNotes(_store.Notes);

        _toast?.Present("Marked complete", () =>
        {
            note.IsArchived = false;
            note.CompletedUtc = null;
            _store.MarkChanged();
            _deck.ShowNotes(_store.Notes);
        }, _settings.Side);
    }

    /// <summary>Completed notes > Restore: back onto the deck, at the top.</summary>
    private void Restore(Note note)
    {
        if (_store is null || _deck is null) return;

        note.IsArchived = false;
        note.CompletedUtc = null;
        _store.MoveToTop(note);
        _deckWanted = true;
        UpdateDeckVisibility();
        _deck.ShowNotes(_store.Notes);
    }

    /// <summary>
    /// Delete, no "are you sure?" popup. Instead a toast offers Undo for 10 seconds,
    /// which puts the note back exactly where it was.
    /// </summary>
    private void DeleteNote(Note note)
    {
        if (_store is null || _deck is null) return;

        CloseEditor(note);
        int index = _store.Remove(note);
        _deck.ShowNotes(_store.Notes);

        _toast?.Present("Note deleted", () =>
        {
            _store.Insert(note, index);
            _deck.ShowNotes(_store.Notes);
        }, _settings.Side);
    }

    private void CloseEditor(Note note)
    {
        if (_editors.TryGetValue(note.Id, out var editor)) editor.Close();
    }

    // ================================================================ settings

    private void SaveSettings() => _settingsStore?.Save(_settings);

    /// <summary>You saved settings.json yourself (e.g. new shortcuts): apply it all.</summary>
    private void ReloadSettingsFile()
    {
        if (_settingsStore is null || _deck is null || _store is null) return;

        var loaded = _settingsStore.Load(out string? error);
        if (loaded is null)
        {
            if (error is not null) _tray?.ShowWarning(error);
            return;
        }

        _settings.CopyFrom(loaded);
        ApplyTheme();
        _deck.ApplySide();
        _deck.ShowNotes(_store.Notes);
        RegisterHotkeys();
        UpdateFullscreenWatcher();
        RefreshTray();
    }

    /// <summary>Tray > Settings > Edit settings file: opens settings.json in Notepad.</summary>
    private void EditSettingsFile()
    {
        if (_settingsStore is null) return;
        if (!File.Exists(_settingsStore.FilePath)) SaveSettings();
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_settingsStore.FilePath}\"") { UseShellExecute = true });
    }

    /// <summary>
    /// (Re)registers the three global shortcuts. One that's already used by another
    /// program is skipped quietly; the tray shows "(in use)" next to it.
    /// </summary>
    private void RegisterHotkeys()
    {
        if (_hotkeys is null) return;
        _hotkeys.UnregisterAll();
        _newNoteShortcut = Register(_settings.HotkeyNewNote, CreateNote);
        _allNotesShortcut = Register(_settings.HotkeyAllNotes, ShowAllNotes);
        _completedShortcut = Register(_settings.HotkeyCompleted, ShowCompletedNotes);
    }

    private string Register(string gesture, Action action)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return "";
        if (!HotkeyService.TryParse(gesture, out _, out _)) return $"{gesture} (not valid)";
        return _hotkeys!.Register(gesture, action) ? gesture : $"{gesture} (in use)";
    }

    // ================================================================ theme

    /// <summary>Picks light or dark (from settings or Windows) and recolors everything.</summary>
    private void ApplyTheme(bool force = false)
    {
        bool dark = _settings.Theme switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => Palette.WindowsUsesDarkMode(),
        };
        if (!force && dark == Palette.IsDark) return;

        Palette.ApplyTheme(dark);
        if (_deck is not null && _store is not null)
        {
            _deck.ApplyTheme();
            _deck.ShowNotes(_store.Notes);
        }
        foreach (var editor in _editors.Values) editor.ApplyTheme();
    }

    private void OnWindowsPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        // Raised on a background thread when Windows settings change (e.g. light/dark mode).
        if (e.Category == UserPreferenceCategory.General)
            Dispatcher.BeginInvoke(() => ApplyTheme());
    }

    // ================================================================ deck visibility

    private void UpdateDeckVisibility()
    {
        if (_deck is null) return;
        bool show = _deckWanted && !_fullscreenActive;
        if (show && !_deck.IsVisible) _deck.Show();
        else if (!show && _deck.IsVisible) _deck.Hide();
        RefreshTray();
    }

    private void UpdateFullscreenWatcher()
    {
        if (_fullscreen is null || _deck is null) return;
        _fullscreen.WatchedMonitor = _deck.CurrentMonitor;
        _fullscreen.Enabled = _settings.HideOverFullscreen;
        _fullscreen.Check();
    }

    // ================================================================ tray actions

    /// <summary>Tray: "Move deck to the other edge".</summary>
    private void OnToggleSide()
    {
        _settings.Side = _settings.Side == DeckSide.Left ? DeckSide.Right : DeckSide.Left;
        SaveSettings();
        _deck?.ApplySide();
        RefreshTray();
    }

    /// <summary>Tray: "Hide deck" / "Show deck" (also a left-click on the tray icon).</summary>
    private void OnToggleDeck()
    {
        _deckWanted = !_deckWanted;
        UpdateDeckVisibility();
    }

    private void OnToggleFullscreenHide()
    {
        _settings.HideOverFullscreen = !_settings.HideOverFullscreen;
        SaveSettings();
        UpdateFullscreenWatcher();
        RefreshTray();
    }

    private void OnToggleStartup()
    {
        try
        {
            StartupService.SetEnabled(!StartupService.IsEnabled());
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            _tray?.ShowWarning($"Couldn't change 'Start with Windows': {ex.Message}");
        }
        RefreshTray();
    }

    /// <summary>Tray: open Documents\EdgeNotes in File Explorer.</summary>
    private void OpenNotesFolder()
    {
        if (_store is null) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.Folder}\"") { UseShellExecute = true });
    }

    private void RefreshTray() =>
        _tray?.UpdateState(new TrayState(
            _settings.Side,
            _deckWanted,
            _settings.MaxVisibleTabs,
            _settings.HideOverFullscreen,
            StartupService.IsEnabled(),
            _settings.Monitor,
            _settings.Theme,
            _newNoteShortcut,
            _allNotesShortcut,
            _completedShortcut));

    // ================================================================ backup & export

    /// <summary>Tray > Backup & export > Export notes: all notes (incl. completed) to JSON or Markdown.</summary>
    private void ExportNotes()
    {
        if (_store is null) return;
        SaveEverything();

        var dialog = new SaveFileDialog
        {
            Title = "Export EdgeNotes",
            FileName = $"EdgeNotes {DateTime.Now:yyyy-MM-dd}",
            Filter = "EdgeNotes backup (*.json)|*.json|Markdown (*.md)|*.md",
            AddExtension = true,
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            if (Path.GetExtension(dialog.FileName).Equals(".md", StringComparison.OrdinalIgnoreCase))
                ImportExport.ExportMarkdown(dialog.FileName, _store.Notes);
            else
                ImportExport.ExportJson(dialog.FileName, _store.Notes);
            _tray?.ShowInfo($"Exported {_store.Notes.Count} notes to {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _tray?.ShowWarning($"Couldn't export: {ex.Message}");
        }
    }

    /// <summary>
    /// Tray > Backup & export > Import notes: adds notes from an EdgeNotes .json export or any
    /// .md / .txt file. Nothing is replaced, and a 10-second Undo removes them again.
    /// </summary>
    private void ImportNotes()
    {
        if (_store is null || _deck is null) return;

        var dialog = new OpenFileDialog
        {
            Title = "Import notes",
            Filter = "Notes (*.json, *.md, *.txt)|*.json;*.md;*.markdown;*.txt|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog() != true) return;

        List<Note> added;
        try
        {
            added = _store.AddImported(ImportExport.Import(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            _tray?.ShowWarning($"Couldn't import: {ex.Message}");
            return;
        }

        if (added.Count == 0)
        {
            _tray?.ShowInfo("Nothing new to import - those notes are already here.");
            return;
        }

        _deck.ShowNotes(_store.Notes);
        _toast?.Present($"Imported {added.Count} note{(added.Count == 1 ? "" : "s")}", () =>
        {
            foreach (var note in added) _store.Remove(note);
            _deck.ShowNotes(_store.Notes);
        }, _settings.Side);
    }

    /// <summary>
    /// Tray > Backup & export > Restore a backup: swaps in that backup. Your current notes
    /// are backed up first, and a 10-second Undo swaps straight back.
    /// </summary>
    private void RestoreBackup(BackupInfo backup)
    {
        if (_store is null || _deck is null) return;

        if (!NoteStore.TryRead(backup.Path, out var notes))
        {
            _tray?.ShowWarning("That backup couldn't be read.");
            return;
        }

        // Editors hold the current notes; close them (they save) before swapping.
        foreach (var editor in _editors.Values.ToList()) editor.Close();
        _store.SaveNow();
        _store.BackupNow();

        var previous = _store.ReplaceAll(notes);
        _deck.ShowNotes(_store.Notes);
        _toast?.Present($"Restored backup from {backup.SavedLocal:d MMM, HH:mm}", () =>
        {
            foreach (var editor in _editors.Values.ToList()) editor.Close();
            _store.ReplaceAll(previous);
            _deck.ShowNotes(_store.Notes);
        }, _settings.Side);
    }

    // ================================================================ errors

    private DateTime _lastCrashNotice = DateTime.MinValue;

    /// <summary>Logs an unexpected error, saves notes, and tells you (at most once a minute).</summary>
    private void ReportCrash(Exception? ex)
    {
        try
        {
            string folder = _store?.Folder ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EdgeNotes");
            Directory.CreateDirectory(folder);
            string log = Path.Combine(folder, "error.log");

            // Keep the log small: start over once it passes ~200 KB.
            if (File.Exists(log) && new FileInfo(log).Length > 200_000) File.Delete(log);
            File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {AppInfo.NameAndVersion}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            // Nowhere to write: carry on.
        }

        try { SaveEverything(); }
        catch (Exception saveError) when (saveError is IOException or UnauthorizedAccessException or InvalidOperationException) { }

        if (DateTime.UtcNow - _lastCrashNotice > TimeSpan.FromMinutes(1))
        {
            _lastCrashNotice = DateTime.UtcNow;
            _tray?.ShowWarning("Something went wrong, but your notes are saved. Details are in error.log in the notes folder.");
        }
    }

    // ================================================================ quitting

    /// <summary>Pulls unsaved typing out of every open editor, then writes notes.json.</summary>
    private void SaveEverything()
    {
        foreach (var editor in _editors.Values.ToList()) editor.Flush();
        _store?.SaveNow();
    }

    private void Quit()
    {
        _toast?.Dismiss();   // a pending delete/complete simply stays done
        SaveEverything();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Make sure the latest changes are on disk before quitting.
        _store?.SaveNow();

        SystemEvents.UserPreferenceChanged -= OnWindowsPreferenceChanged;
        _fullscreen?.Dispose();
        _hotkeys?.Dispose();
        _settingsStore?.Dispose();

        // Remove the tray icon right away (otherwise a "ghost" icon stays until hovered).
        _tray?.Dispose();

        if (_ownsMutex) _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();

        base.OnExit(e);
    }
}
