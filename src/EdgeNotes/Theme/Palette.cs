using System.Windows.Media;
using EdgeNotes.Models;
using Microsoft.Win32;

namespace EdgeNotes.Theme;

/// <summary>
/// The soft pastel "paper" colors, the ink drawn on them, and the few colors that
/// change between light and dark theme.
///
/// In dark theme the papers are dimmed a little (less glare at night) and the
/// small lists / "+" button turn dark. Ink stays dark: it sits on pastel paper.
/// Brushes are frozen (faster in WPF) and rebuilt when the theme changes.
/// </summary>
public static class Palette
{
    private static readonly Dictionary<NoteColor, Color> BasePaper = new()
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

    // ---- the same in both themes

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

    // ---- theme-dependent (set by ApplyTheme)

    private static Dictionary<NoteColor, Color> _paper = null!;
    private static Dictionary<NoteColor, SolidColorBrush> _paperBrushes = null!;
    private static Dictionary<NoteColor, SolidColorBrush> _stripBrushes = null!;

    /// <summary>Background of the small "More notes / All notes" lists.</summary>
    public static SolidColorBrush ListBackground { get; private set; } = null!;

    /// <summary>Text on those lists.</summary>
    public static SolidColorBrush ListInk { get; private set; } = null!;

    /// <summary>Row highlight on those lists.</summary>
    public static SolidColorBrush ListHover { get; private set; } = null!;

    /// <summary>The round "+" button and its cross.</summary>
    public static SolidColorBrush PlusBackground { get; private set; } = null!;
    public static SolidColorBrush PlusInk { get; private set; } = null!;

    /// <summary>True while the dark theme is in use.</summary>
    public static bool IsDark { get; private set; }

    static Palette() => ApplyTheme(dark: false);

    /// <summary>Switches every theme-dependent color. Callers then refresh their windows.</summary>
    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        double dim = dark ? 0.86 : 1.0;

        _paper = BasePaper.ToDictionary(kv => kv.Key, kv => Scale(kv.Value, dim));
        _paperBrushes = _paper.ToDictionary(kv => kv.Key, kv => Freeze(new SolidColorBrush(kv.Value)));
        _stripBrushes = _paper.ToDictionary(kv => kv.Key, kv => Freeze(new SolidColorBrush(Scale(kv.Value, 0.93))));

        ListBackground = Solid(dark ? Color.FromRgb(0x2E, 0x2C, 0x29) : Color.FromRgb(0xFB, 0xF8, 0xF1));
        ListInk = Solid(dark ? Color.FromRgb(0xEC, 0xE8, 0xE0) : Color.FromRgb(0x2E, 0x2A, 0x24));
        ListHover = Solid(dark ? Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0, 0, 0));
        PlusBackground = Solid(dark ? Color.FromRgb(0x3A, 0x38, 0x34) : Color.FromRgb(0xF6, 0xF4, 0xEF));
        PlusInk = Solid(dark ? Color.FromRgb(0xE6, 0xE1, 0xD8) : Color.FromRgb(0x4A, 0x46, 0x3F));
    }

    /// <summary>Is Windows set to dark mode for apps?</summary>
    public static bool WindowsUsesDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    public static Color Paper(NoteColor color) => _paper[color];

    public static SolidColorBrush PaperBrush(NoteColor color) => _paperBrushes[color];

    /// <summary>A slightly darker shade of the paper, for the title strip on the peek card.</summary>
    public static SolidColorBrush StripBrush(NoteColor color) => _stripBrushes[color];

    private static Color Scale(Color c, double factor) =>
        Color.FromRgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private static SolidColorBrush Solid(Color color) => Freeze(new SolidColorBrush(color));

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
