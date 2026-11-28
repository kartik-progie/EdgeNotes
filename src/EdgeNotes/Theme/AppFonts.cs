using System.Windows.Media;

namespace EdgeNotes.Theme;

/// <summary>The fonts used across the app, in one place.</summary>
public static class AppFonts
{
    /// <summary>
    /// Handwriting font for note text. For now this is "Segoe Print", which ships with
    /// Windows. Phase 3 bundles Excalifont and switches to it here.
    /// </summary>
    public static readonly FontFamily Handwriting = new("Segoe Print");

    /// <summary>Bold sans-serif for titles and small labels.</summary>
    public static readonly FontFamily Sans = new("Segoe UI Variable Display, Segoe UI");
}
