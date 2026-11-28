using System.Drawing.Drawing2D;
using EdgeNotes.Interop;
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

    /// <summary>Asked each time the menu opens, to list the completed notes.</summary>
    public Func<IEnumerable<Note>>? GetCompletedNotes { get; set; }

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
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(Item("Quit EdgeNotes", () => QuitRequested?.Invoke()));

        _iconImage = CreateIconImage();
        _icon = new WinForms.NotifyIcon
        {
            Icon = _iconImage,
            Text = "EdgeNotes",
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

    /// <summary>
    /// Draws the tray icon in code: three pastel pills side by side,
    /// like the deck at rest. (A proper .ico file comes in Phase 6.)
    /// </summary>
    private static Drawing.Icon CreateIconImage()
    {
        Drawing.Color[] colors =
        [
            Drawing.Color.FromArgb(0xBF, 0xE6, 0xD1), // mint
            Drawing.Color.FromArgb(0xF8, 0xDF, 0x8F), // yellow
            Drawing.Color.FromArgb(0xF6, 0xC9, 0xD6), // pink
        ];

        using var bitmap = new Drawing.Bitmap(32, 32, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);

            const int pillWidth = 7, pillHeight = 24, gap = 3, top = 4;
            int left = (32 - (3 * pillWidth + 2 * gap)) / 2;

            for (int i = 0; i < colors.Length; i++)
            {
                int x = left + i * (pillWidth + gap);
                using var path = new GraphicsPath();
                path.AddArc(x, top, pillWidth, pillWidth, 180, 180);                          // round top
                path.AddArc(x, top + pillHeight - pillWidth, pillWidth, pillWidth, 0, 180);  // round bottom
                path.CloseFigure();
                using var brush = new Drawing.SolidBrush(colors[i]);
                g.FillPath(brush, path);
            }
        }

        // GetHicon creates an unmanaged handle; clone it into a managed Icon and free the handle.
        IntPtr handle = bitmap.GetHicon();
        try
        {
            using var temp = Drawing.Icon.FromHandle(handle);
            return (Drawing.Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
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
