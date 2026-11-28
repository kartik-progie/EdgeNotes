using System.Drawing.Drawing2D;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace EdgeNotes.Tray;

/// <summary>
/// The icon in the Windows tray (next to the clock) and its right-click menu.
/// WPF has no tray icon of its own, so this uses the WinForms NotifyIcon.
/// The class only raises events; App.xaml.cs decides what they do.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly Drawing.Icon _iconImage;
    private readonly WinForms.ToolStripMenuItem _sideItem;
    private readonly WinForms.ToolStripMenuItem _deckItem;
    private readonly WinForms.ToolStripMenuItem _completedMenu;
    private readonly WinForms.ToolStripMenuItem _visibleMenu;

    public event Action? NewNoteRequested;
    public event Action? ToggleSideRequested;
    public event Action? ToggleDeckRequested;
    public event Action? OpenFolderRequested;
    public event Action? QuitRequested;
    public event Action<Note>? RestoreRequested;
    public event Action<Note>? DeleteRequested;
    public event Action<int>? VisibleCountRequested;

    /// <summary>Asked each time the menu opens, to list the completed notes.</summary>
    public Func<IEnumerable<Note>>? GetCompletedNotes { get; set; }

    public TrayIcon()
    {
        _sideItem = new WinForms.ToolStripMenuItem("Move deck to right edge", null, (_, _) => ToggleSideRequested?.Invoke());
        _deckItem = new WinForms.ToolStripMenuItem("Hide deck", null, (_, _) => ToggleDeckRequested?.Invoke());
        _completedMenu = new WinForms.ToolStripMenuItem("Completed notes");

        // "Visible notes" 3..8: how many tabs the deck shows before the "+N" chip.
        _visibleMenu = new WinForms.ToolStripMenuItem("Notes on deck");
        for (int count = 3; count <= 8; count++)
        {
            int n = count;
            _visibleMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem(n.ToString(), null, (_, _) => VisibleCountRequested?.Invoke(n)) { Tag = n });
        }

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(new WinForms.ToolStripMenuItem("New note", null, (_, _) => NewNoteRequested?.Invoke()));
        menu.Items.Add(_completedMenu);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_visibleMenu);
        menu.Items.Add(_sideItem);
        menu.Items.Add(_deckItem);
        menu.Items.Add(new WinForms.ToolStripMenuItem("Open notes folder", null, (_, _) => OpenFolderRequested?.Invoke()));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(new WinForms.ToolStripMenuItem("Quit EdgeNotes", null, (_, _) => QuitRequested?.Invoke()));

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

        // The completed list is rebuilt every time the menu opens, so it's always current.
        menu.Opening += (_, _) => RebuildCompletedMenu();
        RebuildCompletedMenu();
    }

    /// <summary>Keeps the menu text in sync with the current state.</summary>
    public void UpdateState(DeckSide side, bool deckVisible, int visibleTabs)
    {
        _sideItem.Text = side == DeckSide.Left ? "Move deck to right edge" : "Move deck to left edge";
        _deckItem.Text = deckVisible ? "Hide deck" : "Show deck";
        foreach (WinForms.ToolStripMenuItem item in _visibleMenu.DropDownItems)
            item.Checked = item.Tag is int n && n == visibleTabs;
    }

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
            item.DropDownItems.Add(new WinForms.ToolStripMenuItem("Restore to deck", null, (_, _) => RestoreRequested?.Invoke(note)));
            item.DropDownItems.Add(new WinForms.ToolStripMenuItem("Delete", null, (_, _) => DeleteRequested?.Invoke(note)));
            _completedMenu.DropDownItems.Add(item);
        }
        if (notes.Count > 30)
            _completedMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem($"…and {notes.Count - 30} more (oldest)") { Enabled = false });
    }

    /// <summary>Shows a small Windows notification from the tray icon (used for problems).</summary>
    public void ShowWarning(string message) =>
        _icon.ShowBalloonTip(6000, "EdgeNotes", message, WinForms.ToolTipIcon.Warning);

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
