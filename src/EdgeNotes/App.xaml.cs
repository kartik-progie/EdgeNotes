using System.Windows;
using EdgeNotes.Deck;
using EdgeNotes.Models;
using EdgeNotes.Tray;

namespace EdgeNotes;

/// <summary>
/// Entry point. Makes sure only one EdgeNotes runs, then creates the deck
/// (the tabs on the screen edge) and the tray icon, and connects them.
/// </summary>
public partial class App : Application
{
    private Mutex? _singleInstance;
    private bool _ownsMutex;

    private AppSettings _settings = new();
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

        // Phase 1: sample notes held in memory. Phase 2 replaces this with notes.json.
        var notes = SampleNotes.Create();

        _deck = new DeckWindow(_settings);
        _deck.ShowNotes(notes);
        _deck.Show();

        _tray = new TrayIcon();
        _tray.ToggleSideRequested += OnToggleSide;
        _tray.ToggleDeckRequested += OnToggleDeck;
        _tray.QuitRequested += () => Shutdown();
        RefreshTray();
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

    private void RefreshTray() =>
        _tray?.UpdateState(_settings.Side, _deck?.IsVisible ?? false);

    protected override void OnExit(ExitEventArgs e)
    {
        // Remove the tray icon right away (otherwise a "ghost" icon stays until hovered).
        _tray?.Dispose();

        if (_ownsMutex) _singleInstance?.ReleaseMutex();
        _singleInstance?.Dispose();

        base.OnExit(e);
    }
}
