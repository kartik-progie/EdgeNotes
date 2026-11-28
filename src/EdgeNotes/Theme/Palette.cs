using System.Windows.Media;
using EdgeNotes.Models;

namespace EdgeNotes.Theme;

/// <summary>
/// The soft pastel "paper" colors and the ink colors drawn on them.
/// Brushes are created once and frozen (frozen brushes are faster in WPF).
/// </summary>
public static class Palette
{
    private static readonly Dictionary<NoteColor, Color> PaperColors = new()
    {
        [NoteColor.Yellow] = Color.FromRgb(0xF8, 0xDF, 0x8F),
        [NoteColor.Pink]   = Color.FromRgb(0xF6, 0xC9, 0xD6),
        [NoteColor.Mint]   = Color.FromRgb(0xBF, 0xE6, 0xD1),
        [NoteColor.Blue]   = Color.FromRgb(0xC2, 0xDA, 0xF4),
        [NoteColor.Purple] = Color.FromRgb(0xD9, 0xCC, 0xF2),
        [NoteColor.Orange] = Color.FromRgb(0xF8, 0xD0, 0xA8),
        [NoteColor.Grey]   = Color.FromRgb(0xDC, 0xDB, 0xD8),
        [NoteColor.Green]  = Color.FromRgb(0xD0, 0xE8, 0xAC),
    };

    private static readonly Dictionary<NoteColor, SolidColorBrush> PaperBrushes =
        PaperColors.ToDictionary(kv => kv.Key, kv => Freeze(new SolidColorBrush(kv.Value)));

    /// <summary>Faded dark ink used for small labels (tab titles, timestamps).</summary>
    public static readonly SolidColorBrush SoftInk = Freeze(new SolidColorBrush(Color.FromArgb(0x9A, 0x2B, 0x26, 0x1E)));

    /// <summary>Dark translucent strip behind the pills when the deck is at rest.</summary>
    public static readonly SolidColorBrush Rail = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0x18, 0x18, 0x1C)));

    /// <summary>Main dark ink for note text.</summary>
    public static readonly SolidColorBrush Ink = Freeze(new SolidColorBrush(Color.FromRgb(0x2E, 0x2A, 0x24)));

    /// <summary>Faded ink for ticked checklist items.</summary>
    public static readonly SolidColorBrush DoneInk = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0x2E, 0x2A, 0x24)));

    /// <summary>Text color for links inside notes.</summary>
    public static readonly SolidColorBrush LinkInk = Freeze(new SolidColorBrush(Color.FromRgb(0x2F, 0x5B, 0x9A)));

    private static readonly Dictionary<NoteColor, SolidColorBrush> StripBrushes =
        PaperColors.ToDictionary(kv => kv.Key, kv => Freeze(new SolidColorBrush(Darken(kv.Value, 0.93))));

    public static Color Paper(NoteColor color) => PaperColors[color];

    public static SolidColorBrush PaperBrush(NoteColor color) => PaperBrushes[color];

    /// <summary>A slightly darker shade of the paper, for the title strip on the peek card.</summary>
    public static SolidColorBrush StripBrush(NoteColor color) => StripBrushes[color];

    private static Color Darken(Color c, double factor) =>
        Color.FromRgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
