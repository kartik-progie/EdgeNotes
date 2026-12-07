using System.Windows;
using System.Windows.Media;
using EdgeNotes.Models;
using Microsoft.Win32;

namespace EdgeNotes.Theme;

/// <summary>
/// The pastel "paper" colours, the ink drawn on them, and the few colours that
/// change between light and dark theme.
///
/// Matched to Peeky Notes (measured from your screen recording):
///   • the paper (pills at rest, cards, editor) is a bright pastel - never dimmed, even in dark mode
///   • the tabs and the card's title strip use a deeper shade of the same colour
///   • labels are a soft slate grey; ticked items turn grey and get crossed out
/// Brushes are frozen (faster in WPF).
/// </summary>
public static class Palette
{
    // Bright paper colours. Mint, yellow and pink are measured from Peeky Notes.
    private static readonly Dictionary<NoteColor, Color> PaperColors = new()
    {
        [NoteColor.Yellow] = Color.FromRgb(0xF8, 0xE3, 0x93),
        [NoteColor.Pink]   = Color.FromRgb(0xF5, 0xC3, 0xD6),
        [NoteColor.Mint]   = Color.FromRgb(0xBD, 0xEE, 0xD1),
        [NoteColor.Blue]   = Color.FromRgb(0xC2, 0xDA, 0xF4),
        [NoteColor.Purple] = Color.FromRgb(0xD9, 0xCC, 0xF2),
        [NoteColor.Orange] = Color.FromRgb(0xF8, 0xD0, 0xA8),
        [NoteColor.Grey]   = Color.FromRgb(0xDC, 0xDB, 0xD8),
        [NoteColor.Green]  = Color.FromRgb(0xD0, 0xE8, 0xAC),
    };

    // Deeper shade for tabs and the title strip. The first three are measured from
    // Peeky Notes; the others follow the same recipe (a bit darker, a bit richer).
    private static readonly Dictionary<NoteColor, Color> DeepColors = new()
    {
        [NoteColor.Yellow] = Color.FromRgb(0xF3, 0xD4, 0x77),
        [NoteColor.Pink]   = Color.FromRgb(0xEE, 0xAE, 0xC6),
        [NoteColor.Mint]   = Color.FromRgb(0xAA, 0xE3, 0xC0),
        [NoteColor.Blue]   = Color.FromRgb(0xA8, 0xC6, 0xEC),
        [NoteColor.Purple] = Color.FromRgb(0xC6, 0xB4, 0xEA),
        [NoteColor.Orange] = Color.FromRgb(0xF1, 0xBC, 0x88),
        [NoteColor.Grey]   = Color.FromRgb(0xC9, 0xC8, 0xC4),
        [NoteColor.Green]  = Color.FromRgb(0xBC, 0xDA, 0x8E),
    };

    private static readonly Dictionary<NoteColor, SolidColorBrush> PaperBrushes =
        PaperColors.ToDictionary(kv => kv.Key, kv => Solid(kv.Value));
    private static readonly Dictionary<NoteColor, SolidColorBrush> DeepBrushes =
        DeepColors.ToDictionary(kv => kv.Key, kv => Solid(kv.Value));
    private static readonly Dictionary<NoteColor, SolidColorBrush> DividerBrushes =
        DeepColors.ToDictionary(kv => kv.Key, kv => Solid(Scale(kv.Value, 0.89)));

    // ---- inks (the same in both themes, because they sit on pastel paper)

    /// <summary>Main dark ink for note text (cool charcoal/slate, matched to Peeky).</summary>
    public static readonly SolidColorBrush Ink = Solid(Color.FromRgb(0x28, 0x2D, 0x35));

    /// <summary>Card titles - Peeky's cool charcoal/slate.</summary>
    public static readonly SolidColorBrush TitleInk = Solid(Color.FromRgb(0x28, 0x2D, 0x35));

    /// <summary>Labels on tabs and on the card's title strip: soft slate grey, slightly see-through.</summary>
    public static readonly SolidColorBrush LabelInk = Solid(Color.FromArgb(0xB8, 0x3A, 0x42, 0x48));

    /// <summary>The "edited 3d" footer.</summary>
    public static readonly SolidColorBrush FooterInk = Solid(Color.FromRgb(0x6E, 0x74, 0x7C));

    /// <summary>Ticked checklist text: cool slate grey, crossed out.</summary>
    public static readonly SolidColorBrush DoneText = Solid(Color.FromRgb(0x6E, 0x74, 0x7C));

    /// <summary>The thin ✓ in front of a ticked item.</summary>
    public static readonly SolidColorBrush TickInk = Solid(Color.FromRgb(0x6E, 0x74, 0x7C));

    /// <summary>Faded ink for ticked items in the editor.</summary>
    public static readonly SolidColorBrush DoneInk = Solid(Color.FromArgb(0x80, 0x28, 0x2D, 0x35));

    /// <summary>Older name for <see cref="LabelInk"/>, used by a few small labels.</summary>
    public static readonly SolidColorBrush SoftInk = LabelInk;

    /// <summary>Text colour for links inside notes.</summary>
    public static readonly SolidColorBrush LinkInk = Solid(Color.FromRgb(0x2F, 0x5B, 0x9A));

    // ---- underlines (Excalifont's built-in underline metric is 0.005 em, which
    //      renders as a barely-visible hairline; these use explicit em-scaled pens)

    public static readonly TextDecoration UnderlineInk = MakeUnderline(Ink);
    public static readonly TextDecoration UnderlineLink = MakeUnderline(LinkInk);
    public static readonly TextDecoration UnderlineDone = MakeUnderline(DoneText);

    /// <summary>Frosted-matte capsule behind the pills at rest so they stand out on both dark and light screens.</summary>
    public static readonly SolidColorBrush Rail = Solid(Color.FromArgb(0x8C, 0x38, 0x3B, 0x40));
    public static readonly SolidColorBrush RailBorder = Solid(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

    /// <summary>The round "+" button: white with a dark cross in both themes (like Peeky).</summary>
    public static readonly SolidColorBrush PlusBackground = Solid(Colors.White);
    public static readonly SolidColorBrush PlusInk = Solid(Color.FromRgb(0x3A, 0x36, 0x30));

    // ---- theme-dependent (set by ApplyTheme): only the small note lists change

    /// <summary>Background of the small "More notes / All notes" lists.</summary>
    public static SolidColorBrush ListBackground { get; private set; } = null!;

    /// <summary>Text on those lists.</summary>
    public static SolidColorBrush ListInk { get; private set; } = null!;

    /// <summary>Row highlight on those lists.</summary>
    public static SolidColorBrush ListHover { get; private set; } = null!;

    /// <summary>True while the dark theme is in use.</summary>
    public static bool IsDark { get; private set; }

    static Palette() => ApplyTheme(dark: false);

    /// <summary>Switches the theme-dependent colours. Note paper stays bright in both themes.</summary>
    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        ListBackground = Solid(dark ? Color.FromRgb(0x2E, 0x2C, 0x29) : Color.FromRgb(0xFB, 0xF8, 0xF1));
        ListInk = Solid(dark ? Color.FromRgb(0xEC, 0xE8, 0xE0) : Color.FromRgb(0x2E, 0x2A, 0x24));
        ListHover = Solid(dark ? Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0, 0, 0));
    }

    /// <summary>Is Windows set to dark mode for apps?</summary>
    public static bool WindowsUsesDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    /// <summary>The bright paper colour (pills, cards, editor).</summary>
    public static Color Paper(NoteColor color) => PaperColors[color];

    public static SolidColorBrush PaperBrush(NoteColor color) => PaperBrushes[color];

    /// <summary>The deeper shade: tabs and the card's title strip.</summary>
    public static Color Deep(NoteColor color) => DeepColors[color];

    public static SolidColorBrush StripBrush(NoteColor color) => DeepBrushes[color];

    /// <summary>The thin line between the card text and its title strip.</summary>
    public static SolidColorBrush DividerBrush(NoteColor color) => DividerBrushes[color];

    private static Color Scale(Color c, double factor) =>
        Color.FromRgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static TextDecoration MakeUnderline(Brush brush)
    {
        var decoration = new TextDecoration
        {
            Location = TextDecorationLocation.Underline,
            Pen = new Pen(brush, 0.085),
            PenThicknessUnit = TextDecorationUnit.FontRenderingEmSize,
            PenOffset = 0.10,
            PenOffsetUnit = TextDecorationUnit.FontRenderingEmSize,
        };
        decoration.Freeze();
        return decoration;
    }
}
