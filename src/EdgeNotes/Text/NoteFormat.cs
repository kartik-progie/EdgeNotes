using System.Text;
using System.Text.RegularExpressions;

namespace EdgeNotes.Text;

/// <summary>What kind of line a note line is.</summary>
public enum LineKind
{
    Paragraph,
    Bullet,     // "- text"
    Numbered,   // "1. text"
    Check,      // "- [ ] text" or "- [x] text"
}

/// <summary>One parsed line of a note.</summary>
public sealed record NoteLine(
    LineKind Kind,
    string Text,
    int Indent = 0,
    bool Checked = false,
    int Number = 0,
    IReadOnlyList<string>? Images = null);

/// <summary>A run of text with the same formatting.</summary>
public sealed record TextSpan(string Text, bool Bold, bool Italic, bool Underline, bool Strike, string? Link = null, bool Blackout = false);

/// <summary>
/// Reads the Markdown-style text that notes are stored in.
///
///   - [ ] todo          checklist item (unticked)
///   - [x] done          checklist item (ticked)
///   - item              bullet
///   1. item             numbered
///   **bold**  *italic*  &lt;u&gt;underline&lt;/u&gt;  ~~strike~~  [text](https://link)
///
/// A backslash makes the next symbol literal, e.g. \* shows a real asterisk.
/// Indent with 2 spaces per level.
/// </summary>
public static partial class NoteFormat
{
    [GeneratedRegex(@"^(?<indent>\s*)[-*] \[(?<mark>[ xX])\] ?(?<text>.*)$")]
    private static partial Regex CheckLine();

    [GeneratedRegex(@"^(?<indent>\s*)[-*•] (?<text>.*)$")]
    private static partial Regex BulletLine();

    [GeneratedRegex(@"^(?<indent>\s*)(?<num>\d{1,4})[.)] (?<text>.*)$")]
    private static partial Regex NumberedLine();

    [GeneratedRegex(@"\G\[(?<text>[^\]]+)\]\((?<url>[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"!\[img\]\((?<file>[^)\s]+)\)")]
    private static partial Regex ImageTag();

    /// <summary>Symbols that can be written as "\x" to mean a literal x.</summary>
    public const string EscapableChars = @"\*~[]()<>-.•#";

    /// <summary>A line's text with all formatting marks removed (for titles and previews).</summary>
    public static string PlainText(string text) =>
        string.Concat(ParseInline(text).Select(s => s.Text));

    /// <summary>Splits a note body into lines and works out what each line is.</summary>
    public static List<NoteLine> ParseLines(string body)
    {
        var result = new List<NoteLine>();
        if (string.IsNullOrEmpty(body)) return result;

        foreach (string raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            Match m;
            if ((m = CheckLine().Match(raw)).Success)
            {
                var (text, images) = ExtractImages(m.Groups["text"].Value);
                result.Add(new NoteLine(LineKind.Check, text, IndentLevel(m),
                                        Checked: m.Groups["mark"].Value is "x" or "X", Images: images));
            }
            else if ((m = BulletLine().Match(raw)).Success)
            {
                var (text, images) = ExtractImages(m.Groups["text"].Value);
                result.Add(new NoteLine(LineKind.Bullet, text, IndentLevel(m), Images: images));
            }
            else if ((m = NumberedLine().Match(raw)).Success)
            {
                var (text, images) = ExtractImages(m.Groups["text"].Value);
                result.Add(new NoteLine(LineKind.Numbered, text, IndentLevel(m),
                                        Number: int.Parse(m.Groups["num"].Value), Images: images));
            }
            else
            {
                var (text, images) = ExtractImages(raw);
                result.Add(new NoteLine(LineKind.Paragraph, text, Images: images));
            }
        }
        return result;
    }

    private static (string Text, IReadOnlyList<string>? Images) ExtractImages(string input)
    {
        var matches = ImageTag().Matches(input);
        if (matches.Count == 0) return (input, null);

        var images = new List<string>(matches.Count);
        foreach (Match match in matches)
            images.Add(match.Groups["file"].Value);

        string cleaned = ImageTag().Replace(input, "");
        return (cleaned, images);
    }

    /// <summary>Splits one line into runs of bold / italic / underline / strike / link text.</summary>
    public static List<TextSpan> ParseInline(string text)
    {
        var spans = new List<TextSpan>();
        var buffer = new StringBuilder();
        bool bold = false, italic = false, underline = false, strike = false, blackout = false;

        void Flush()
        {
            if (buffer.Length == 0) return;
            spans.Add(new TextSpan(buffer.ToString(), bold, italic, underline, strike, Blackout: blackout));
            buffer.Clear();
        }

        bool At(int pos, string token) => string.CompareOrdinal(text, pos, token, 0, token.Length) == 0;

        int p = 0;
        while (p < text.Length)
        {
            char c = text[p];

            if (c == '\\' && p + 1 < text.Length && EscapableChars.Contains(text[p + 1]))
            {
                buffer.Append(text[p + 1]);   // escaped symbol: show it as-is
                p += 2;
            }
            else if (At(p, "**")) { Flush(); bold = !bold; p += 2; }
            else if (At(p, "~~")) { Flush(); strike = !strike; p += 2; }
            else if (At(p, "<u>")) { Flush(); underline = true; p += 3; }
            else if (At(p, "</u>")) { Flush(); underline = false; p += 4; }
            else if (At(p, "<blk>")) { Flush(); blackout = true; p += 5; }
            else if (At(p, "</blk>")) { Flush(); blackout = false; p += 6; }
            else if (c == '*') { Flush(); italic = !italic; p += 1; }
            else if (c == '[' && Link().Match(text, p) is { Success: true } link)
            {
                Flush();
                spans.Add(new TextSpan(link.Groups["text"].Value, bold, italic, underline, strike,
                                       link.Groups["url"].Value, blackout));
                p += link.Length;
            }
            else
            {
                buffer.Append(c);
                p += 1;
            }
        }
        Flush();
        return spans;
    }

    /// <summary>2 spaces (or 1 tab) = one indent level.</summary>
    private static int IndentLevel(Match m)
    {
        string indent = m.Groups["indent"].Value;
        int spaces = indent.Sum(ch => ch == '\t' ? 2 : 1);
        return spaces / 2;
    }
}
