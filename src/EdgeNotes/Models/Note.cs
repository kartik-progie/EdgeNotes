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

/// <summary>
/// One sticky note. This is exactly what gets saved to notes.json (from Phase 2).
/// The body is stored as simple Markdown-style text, e.g. "- [x] done item",
/// so the file stays readable and exporting to Markdown is trivial.
/// </summary>
public sealed class Note
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = "";

    /// <summary>Note text in Markdown-style format.</summary>
    public string Body { get; set; } = "";

    public NoteColor Color { get; set; } = NoteColor.Yellow;

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime EditedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Position in the deck (0 = top).</summary>
    public int Order { get; set; }

    /// <summary>True once the note is "marked complete" (it leaves the deck).</summary>
    public bool IsArchived { get; set; }
}
