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

    public event Action? NewNoteRequested;
    public event Action? ToggleSideRequested;
    public event Action? ToggleDeckRequested;
    public event Action? OpenFolderRequested;
    public event Action? QuitRequested;

    public TrayIcon()
    {
        _sideItem = new WinForms.ToolStripMenuItem("Move deck to right edge", null, (_, _) => ToggleSideRequested?.Invoke());
        _deckItem = new WinForms.ToolStripMenuItem("Hide deck", null, (_, _) => ToggleDeckRequested?.Invoke());

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(new WinForms.ToolStripMenuItem("New note", null, (_, _) => NewNoteRequested?.Invoke()));
        menu.Items.Add(new WinForms.ToolStripSeparator());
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
    }

    /// <summary>Keeps the menu text in sync with the current state.</summary>
    public void UpdateState(DeckSide side, bool deckVisible)
    {
        _sideItem.Text = side == DeckSide.Left ? "Move deck to right edge" : "Move deck to left edge";
        _deckItem.Text = deckVisible ? "Hide deck" : "Show deck";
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
