using EdgeNotes.Models;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace EdgeNotes.Tray;

/// <summary>Everything the tray menu needs to show ticks and labels correctly.</summary>
internal sealed record TrayState(
    DeckSide Side,
    bool DeckVisible,
    int VisibleTabs,
    bool HideOverFullscreen,
    bool StartWithWindows,
    string? Monitor,
    AppTheme Theme,
    string NewNoteShortcut,
    string AllNotesShortcut,
    string CompletedShortcut);

/// <summary>
/// The icon in the Windows tray (next to the clock) and its right-click menu:
///
///   New note                 Ctrl+Alt+N
///   All notes                Ctrl+Alt+A
///   Completed notes        ▸ Ctrl+Alt+L
///   ──────────
///   Move deck to right edge
///   Hide over full screen    ✓
///   Start with Windows
///   Settings               ▸ Notes on deck ▸ / Screen ▸ / Theme ▸ / Hide deck /
///                            Open notes folder / Edit settings file (shortcuts)
///   ──────────
///   Quit EdgeNotes
///
/// WPF has no tray icon of its own, so this uses the WinForms NotifyIcon.
/// The class only raises events; App.xaml.cs decides what they do.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly Drawing.Icon _iconImage;

    private readonly WinForms.ToolStripMenuItem _newItem;
    private readonly WinForms.ToolStripMenuItem _allItem;
    private readonly WinForms.ToolStripMenuItem _completedMenu;
    private readonly WinForms.ToolStripMenuItem _sideItem;
    private readonly WinForms.ToolStripMenuItem _fullscreenItem;
    private readonly WinForms.ToolStripMenuItem _startupItem;
    private readonly WinForms.ToolStripMenuItem _visibleMenu;
    private readonly WinForms.ToolStripMenuItem _screenMenu;
    private readonly WinForms.ToolStripMenuItem _themeMenu;
    private readonly WinForms.ToolStripMenuItem _deckItem;

    private TrayState? _state;

    public event Action? NewNoteRequested;
    public event Action? AllNotesRequested;
    public event Action? ToggleSideRequested;
    public event Action? ToggleFullscreenHideRequested;
    public event Action? ToggleStartupRequested;
    public event Action? ToggleDeckRequested;
    public event Action? OpenFolderRequested;
    public event Action? EditSettingsRequested;
    public event Action? QuitRequested;
    public event Action<Note>? RestoreRequested;
    public event Action<Note>? DeleteRequested;
    public event Action<int>? VisibleCountRequested;
    public event Action<string?>? ScreenRequested;
    public event Action<AppTheme>? ThemeRequested;
    public event Action? ExportRequested;
    public event Action? ImportRequested;
    public event Action<Services.BackupInfo>? RestoreBackupRequested;

    /// <summary>Asked each time the menu opens, to list the completed notes.</summary>
    public Func<IEnumerable<Note>>? GetCompletedNotes { get; set; }

    /// <summary>Asked each time the menu opens, to list the automatic backups.</summary>
    public Func<IEnumerable<Services.BackupInfo>>? GetBackups { get; set; }

    private readonly WinForms.ToolStripMenuItem _backupMenu = new("Restore a backup");

    public TrayIcon()
    {
        _newItem = Item("New note", () => NewNoteRequested?.Invoke());
        _allItem = Item("All notes", () => AllNotesRequested?.Invoke());
        _completedMenu = new WinForms.ToolStripMenuItem("Completed notes");
        _sideItem = Item("Move deck to right edge", () => ToggleSideRequested?.Invoke());
        _fullscreenItem = Item("Hide over full screen", () => ToggleFullscreenHideRequested?.Invoke());
        _startupItem = Item("Start with Windows", () => ToggleStartupRequested?.Invoke());

        // ---- Settings submenu
        _visibleMenu = new WinForms.ToolStripMenuItem("Notes on deck");
        for (int count = 3; count <= 8; count++)
        {
            int n = count;
            _visibleMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(n.ToString(), null, (_, _) => VisibleCountRequested?.Invoke(n)) { Tag = n });
        }
        _screenMenu = new WinForms.ToolStripMenuItem("Screen");
        _themeMenu = new WinForms.ToolStripMenuItem("Theme");
        foreach (var theme in Enum.GetValues<AppTheme>())
        {
            string label = theme == AppTheme.System ? "Same as Windows" : theme.ToString();
            _themeMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(label, null, (_, _) => ThemeRequested?.Invoke(theme)) { Tag = theme });
        }
        _deckItem = Item("Hide deck", () => ToggleDeckRequested?.Invoke());

        var settings = new WinForms.ToolStripMenuItem("Settings");
        settings.DropDownItems.Add(_visibleMenu);
        settings.DropDownItems.Add(_screenMenu);
        settings.DropDownItems.Add(_themeMenu);
        settings.DropDownItems.Add(_deckItem);
        settings.DropDownItems.Add(new WinForms.ToolStripSeparator());
        settings.DropDownItems.Add(Item("Open notes folder", () => OpenFolderRequested?.Invoke()));
        settings.DropDownItems.Add(Item("Edit settings file (shortcuts)…", () => EditSettingsRequested?.Invoke()));

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(_newItem);
        menu.Items.Add(_allItem);
        menu.Items.Add(_completedMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_sideItem);
        menu.Items.Add(_fullscreenItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(settings);

        // ---- Backup & export submenu ("&&" shows a single "&" in Windows menus)
        var backup = new WinForms.ToolStripMenuItem("Backup && export");
        backup.DropDownItems.Add(Item("Export notes…", () => ExportRequested?.Invoke()));
        backup.DropDownItems.Add(Item("Import notes…", () => ImportRequested?.Invoke()));
        backup.DropDownItems.Add(new WinForms.ToolStripSeparator());
        backup.DropDownItems.Add(_backupMenu);
        menu.Items.Add(backup);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(Item("Quit EdgeNotes", () => QuitRequested?.Invoke()));

        // Pick the icon frame that matches the tray size at the current display scaling.
        _iconImage = Theme.AppIcon.ForTray(WinForms.SystemInformation.SmallIconSize.Width);
        _icon = new WinForms.NotifyIcon
        {
            Icon = _iconImage,
            Text = AppInfo.NameAndVersion,
            ContextMenuStrip = menu,
            Visible = true,
        };

        // Left-click the tray icon = quickly show/hide the deck.
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) ToggleDeckRequested?.Invoke();
        };

        // Lists that can change (completed notes, connected screens) are rebuilt on every open.
        menu.Opening += (_, _) =>
        {
            RebuildCompletedMenu();
            RebuildScreenMenu();
            RebuildBackupMenu();
        };
        RebuildCompletedMenu();
    }

    private static WinForms.ToolStripMenuItem Item(string text, Action onClick) =>
        new(text, null, (_, _) => onClick());

    /// <summary>Keeps ticks, labels and shortcut hints in sync with the current state.</summary>
    public void UpdateState(TrayState state)
    {
        _state = state;
        _sideItem.Text = state.Side == DeckSide.Left ? "Move deck to right edge" : "Move deck to left edge";
        _deckItem.Text = state.DeckVisible ? "Hide deck" : "Show deck";
        _fullscreenItem.Checked = state.HideOverFullscreen;
        _startupItem.Checked = state.StartWithWindows;

        _newItem.ShortcutKeyDisplayString = state.NewNoteShortcut;
        _allItem.ShortcutKeyDisplayString = state.AllNotesShortcut;
        _completedMenu.ShortcutKeyDisplayString = state.CompletedShortcut;

        foreach (WinForms.ToolStripMenuItem item in _visibleMenu.DropDownItems)
            item.Checked = item.Tag is int n && n == state.VisibleTabs;
        foreach (WinForms.ToolStripMenuItem item in _themeMenu.DropDownItems)
            item.Checked = item.Tag is AppTheme t && t == state.Theme;
    }

    /// <summary>Shows a small Windows notification from the tray icon (e.g. "Exported 12 notes").</summary>
    public void ShowInfo(string message) =>
        _icon.ShowBalloonTip(5000, "EdgeNotes", message, WinForms.ToolTipIcon.Info);

    /// <summary>"Restore a backup ▸" lists the automatic backups, newest first.</summary>
    private void RebuildBackupMenu()
    {
        _backupMenu.DropDownItems.Clear();
        var backups = GetBackups?.Invoke().ToList() ?? [];
        if (backups.Count == 0)
        {
            _backupMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem("No backups yet") { Enabled = false });
            return;
        }
        foreach (var b in backups)
        {
            string count = b.NoteCount < 0 ? "unreadable" : $"{b.NoteCount} notes";
            var item = Item($"{b.SavedLocal:ddd d MMM, HH:mm}   ·   {count}", () => RestoreBackupRequested?.Invoke(b));
            item.Enabled = b.NoteCount >= 0;
            _backupMenu.DropDownItems.Add(item);
        }
    }

    /// <summary>Shows a small Windows notification from the tray icon (used for problems).</summary>
    public void ShowWarning(string message) =>
        _icon.ShowBalloonTip(6000, "EdgeNotes", message, WinForms.ToolTipIcon.Warning);

    /// <summary>
    /// "Completed notes ▸" lists finished notes; each has "Restore to deck" and
    /// "Delete" (which can be undone for 10 seconds).
    /// </summary>
    private void RebuildCompletedMenu()
    {
        _completedMenu.DropDownItems.Clear();
        var notes = GetCompletedNotes?.Invoke().ToList() ?? [];

        if (notes.Count == 0)
        {
            _completedMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem("No completed notes") { Enabled = false });
            return;
        }

        foreach (var note in notes.Take(30))
        {
            string title = note.DisplayTitle;
            if (title.Length > 36) title = title[..36] + "…";
            string when = Text.RelativeTime.Short(note.CompletedUtc ?? note.EditedUtc);

            var item = new WinForms.ToolStripMenuItem($"{title}   ·   {when}");
            item.DropDownItems.Add(Item("Restore to deck", () => RestoreRequested?.Invoke(note)));
            item.DropDownItems.Add(Item("Delete", () => DeleteRequested?.Invoke(note)));
            _completedMenu.DropDownItems.Add(item);
        }
        if (notes.Count > 30)
            _completedMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem($"…and {notes.Count - 30} more (oldest)") { Enabled = false });
    }

    /// <summary>"Screen ▸" lists the connected screens; the deck's screen is ticked.</summary>
    private void RebuildScreenMenu()
    {
        _screenMenu.DropDownItems.Clear();
        var screens = WinForms.Screen.AllScreens;
        bool chosenConnected = screens.Any(s => string.Equals(s.DeviceName, _state?.Monitor, StringComparison.OrdinalIgnoreCase));

        for (int i = 0; i < screens.Length; i++)
        {
            var screen = screens[i];
            string label = $"Screen {i + 1}   {screen.Bounds.Width} × {screen.Bounds.Height}{(screen.Primary ? "   (main)" : "")}";
            bool isCurrent = chosenConnected
                ? string.Equals(screen.DeviceName, _state?.Monitor, StringComparison.OrdinalIgnoreCase)
                : screen.Primary;

            // The main screen is saved as "no choice", so it keeps working if screens are renumbered.
            string? device = screen.Primary ? null : screen.DeviceName;
            _screenMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(label, null, (_, _) => ScreenRequested?.Invoke(device))
            {
                Checked = isCurrent,
            });
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _iconImage.Dispose();
    }
}
