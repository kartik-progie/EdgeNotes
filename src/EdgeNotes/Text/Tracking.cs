namespace EdgeNotes.Text;

/// <summary>
/// Letter-spacing for the small vertical labels (like "UPCOMING" on Peeky's tabs).
/// WPF text can't be letter-spaced directly, so a hair-thin space (U+200A) is put
/// between the letters.
/// </summary>
public static class Tracking
{
    private const char HairSpace = ' ';

    public static string Spaced(string text) =>
        string.IsNullOrEmpty(text) ? text : string.Join(HairSpace, text.ToCharArray());
}
