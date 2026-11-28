using System.Diagnostics;
using System.Windows;
using EdgeNotes.Deck;
using EdgeNotes.Models;
using EdgeNotes.Services;
using EdgeNotes.Tray;

namespace EdgeNotes;

/// <summary>
/// Entry point. Makes sure only one EdgeNotes runs, loads notes.json, then
/// creates the deck (the tabs on the screen edge) and the tray icon, and
/// connects them.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;

    private readonly AppSettings _settings = new();
    private NoteStore? _store;
    private DeckWindow? _deck;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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
        _deck.Show();

        _tray = new TrayIcon();
        _tray.NewNoteRequested += CreateNote;
        _tray.ToggleSideRequested += OnToggleSide;
        _tray.ToggleDeckRequested += OnToggleDeck;
        _tray.OpenFolderRequested += OpenNotesFolder;
        _tray.QuitRequested += () => Shutdown();
        RefreshTray();

        _store.SaveFailed += message => _tray.ShowWarning(message);
        if (_store.LoadMessage is { } loadMessage) _tray.ShowWarning(loadMessage);

        // Save immediately if Windows is shutting down or you sign out.
        SessionEnding += (_, _) => _store.SaveNow();
    }

    /// <summary>"+" button or tray "New note": add a note at the bottom of the deck.</summary>
    private void CreateNote()
    {
        if (_store is null || _deck is null) return;

        var note = _store.CreateNote();
        if (!_deck.IsVisible) _deck.Show();
        _deck.ShowNotes(_store.Notes);
        _deck.PeekNote(note.Id);   // shows it right away if the deck is open
        RefreshTray();
        // Phase 3: this will also open the new note in the editor.
    }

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
