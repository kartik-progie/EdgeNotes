namespace EdgeNotes.Models;

/// <summary>
/// Temporary notes so Phase 1 has something to show.
/// Phase 2 loads real notes from Documents\EdgeNotes\notes.json instead.
/// </summary>
public static class SampleNotes
{
    public static List<Note> Create() =>
    [
        new() { Order = 0, Color = NoteColor.Mint,   Title = "Welcome",
                Body  = "Hover the deck to peek.\nClick a tab to open it." },
        new() { Order = 1, Color = NoteColor.Yellow, Title = "Upcomings",
                Body  = "- [ ] Exam prep in the morning\n- [x] Assignment\n- [x] Lab report" },
        new() { Order = 2, Color = NoteColor.Pink,   Title = "After exams",
                Body  = "- Trip plan\n- Books to read" },
        new() { Order = 3, Color = NoteColor.Blue,   Title = "Ideas",
                Body  = "EdgeNotes themes?" },
    ];
}
