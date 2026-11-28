using System.Diagnostics;
using System.Windows;
using EdgeNotes.Deck;
using EdgeNotes.Editor;
using EdgeNotes.Models;
using EdgeNotes.Services;
using EdgeNotes.Tray;

namespace EdgeNotes;

/// <summary>
/// Entry point. Makes sure only one EdgeNotes runs, loads notes.json, then
/// creates the deck (the tabs on the screen edge) and the tray icon, and
/// connects them to the note editor windows.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;

    private readonly AppSettings _settings = new();
    private NoteStore? _store;
    private DeckWindow? _deck;
    private TrayIcon? _tray;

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
#endif

        // Only one copy of EdgeNotes at a time. A second launch just exits quietly.
        _singleInstance = new Mutex(initiallyOwned: true, @"Local\EdgeNotes.SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown();
            return;
        }

        _store = new NoteStore();
        _store.Load();

        _deck = new DeckWindow(_settings);
        _deck.ShowNotes(_store.Notes);
        _deck.NewNoteRequested += CreateNote;
        _deck.NoteClicked += note => OpenEditor(note);
        _deck.Show();

        _tray = new TrayIcon();
        _tray.NewNoteRequested += CreateNote;
        _tray.ToggleSideRequested += OnToggleSide;
        _tray.ToggleDeckRequested += OnToggleDeck;
        _tray.OpenFolderRequested += OpenNotesFolder;
        _tray.QuitRequested += Quit;
        RefreshTray();

        _store.SaveFailed += message => _tray.ShowWarning(message);
        if (_store.LoadMessage is { } loadMessage) _tray.ShowWarning(loadMessage);

        // Save immediately if Windows is shutting down or you sign out.
        SessionEnding += (_, _) => SaveEverything();
    }

    // ================================================================ notes

    /// <summary>"+" button or tray "New note": add a note and open it, cursor in the title.</summary>
    private void CreateNote()
    {
        if (_store is null || _deck is null) return;

        var note = _store.CreateNote();
        if (!_deck.IsVisible) _deck.Show();
        _deck.ShowNotes(_store.Notes);
        RefreshTray();
        OpenEditor(note, focusTitle: true);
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
        editor.Closed += (_, _) =>
        {
            _editors.Remove(note.Id);
            _store.SaveNow();
        };

        _editors[note.Id] = editor;
        editor.Show();
        editor.Activate();
    }

    /// <summary>"Mark complete": the note leaves the deck (restoring it comes in Phase 4).</summary>
    private void MarkComplete(Note note)
    {
        if (_store is null || _deck is null) return;

        note.IsArchived = true;
        _store.MarkChanged();
        if (_editors.TryGetValue(note.Id, out var editor)) editor.Close();
        _deck.ShowNotes(_store.Notes);
    }

    // ================================================================ tray actions

    /// <summary>Tray: "Move deck to the other edge".</summary>
    private void OnToggleSide()
    {
        _settings.Side = _settings.Side == DeckSide.Left ? DeckSide.Right : DeckSide.Left;
        _deck?.ApplySide();
        RefreshTray();
    }

    /// <summary>Tray: "Hide deck" / "Show deck" (also a left-click on the tray icon).</summary>
    private void OnToggleDeck()
    {
        if (_deck is null) return;
        if (_deck.IsVisible) _deck.Hide(); else _deck.Show();
        RefreshTray();
    }

    /// <summary>Tray: open Documents\EdgeNotes in File Explorer.</summary>
    private void OpenNotesFolder()
    {
        if (_store is null) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.Folder}\"") { UseShellExecute = true });
    }

    private void RefreshTray() =>
        _tray?.UpdateState(_settings.Side, _deck?.IsVisible ?? false);

    // ================================================================ quitting

    /// <summary>Pulls unsaved typing out of every open editor, then writes notes.json.</summary>
    private void SaveEverything()
    {
        foreach (var editor in _editors.Values.ToList()) editor.Flush();
        _store?.SaveNow();
    }

    private void Quit()
    {
        SaveEverything();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Make sure the latest changes are on disk before quitting.
        _store?.SaveNow();

        // Remove the tray icon right away (otherwise a "ghost" icon stays until hovered).
        _tray?.Dispose();

        if (_ownsMutex) _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();

        base.OnExit(e);
    }
}
