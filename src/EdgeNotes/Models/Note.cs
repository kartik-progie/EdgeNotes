using System.Text.Json.Serialization;
using EdgeNotes.Text;

namespace EdgeNotes.Models;

/// <summary>The 8 pastel paper colors a note can have.</summary>
public enum NoteColor
{
    Yellow,
    Pink,
    Mint,
    Blue,
    Purple,
    Orange,
    Grey,
    Green,
}

/// <summary>Where a note's editor window was last placed (screen units).</summary>
public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

/// <summary>
/// One sticky note. This is exactly what gets saved to notes.json.
/// The body is stored as simple Markdown-style text, e.g. "- [x] done item",
/// so the file stays readable and exporting to Markdown is trivial.
/// </summary>
public sealed class Note
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = "";

    /// <summary>Note text in Markdown-style format (see NoteFormat).</summary>
    public string Body { get; set; } = "";

    public NoteColor Color { get; set; } = NoteColor.Yellow;

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime EditedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Position in the deck (0 = top).</summary>
    public int Order { get; set; }

    /// <summary>True once the note is "marked complete" (it leaves the deck).</summary>
    public bool IsArchived { get; set; }

    /// <summary>When it was marked complete (null while on the deck).</summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>Editor window stays above other windows.</summary>
    public bool IsPinned { get; set; }

    /// <summary>Editor text size: 0 = small, 1 = medium, 2 = large.</summary>
    public int TextSize { get; set; } = 1;

    /// <summary>Last editor window position/size, or null to centre it.</summary>
    public WindowPlacement? Window { get; set; }

    /// <summary>
    /// What to show on the tab: the title, or else the first line of text, or "Untitled".
    /// Not saved - worked out on the fly.
    /// </summary>
    [JsonIgnore]
    public string DisplayTitle
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Title)) return Title.Trim();

            foreach (var line in NoteFormat.ParseLines(Body))
            {
                string text = NoteFormat.PlainText(line.Text).Trim();
                if (text.Length > 0) return text.Length > 40 ? text[..40] : text;
            }
            return "Untitled";
        }
    }
}
