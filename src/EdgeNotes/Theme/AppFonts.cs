using System.Windows.Media;

namespace EdgeNotes.Theme;

/// <summary>The fonts used across the app, in one place.</summary>
public static class AppFonts
{
    /// <summary>
    /// Pencil-style handwriting for note text: Excalifont, bundled inside the app
    /// (Assets\Fonts, SIL Open Font License 1.1). If a character isn't in
    /// Excalifont (e.g. emoji or other scripts), Windows falls back to Segoe Print.
    /// </summary>
    public static readonly FontFamily Handwriting =
        new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Excalifont, Segoe Print");

    /// <summary>Bold sans-serif for titles and small labels.</summary>
    public static readonly FontFamily Sans = new("Segoe UI Variable Display, Segoe UI");

    /// <summary>Windows' built-in icon font (Windows 11 name first, Windows 10 fallback).</summary>
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
}
