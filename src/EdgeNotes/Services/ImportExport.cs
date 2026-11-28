using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using EdgeNotes.Models;

namespace EdgeNotes.Services;

/// <summary>
/// Export all notes to a file, or bring notes in from one.
///
///   JSON      - exactly the notes.json format; the best for a full backup
///               (keeps colors, order, completed notes, window positions).
///   Markdown  - one readable .md file: "## Title" per note, the text as-is.
///               Import also understands any .md/.txt file: each "# " or "## "
///               heading starts a note; text without headings becomes one note.
/// </summary>
public static partial class ImportExport
{
    private const string UntitledHeading = "(untitled)";

    // <!-- color: yellow · completed -->
    [GeneratedRegex(@"^<!--\s*(?<meta>.*?)\s*-->$")]
    private static partial Regex MetaComment();

    [GeneratedRegex(@"^(#{1,2})\s+(?<title>.*)$")]
    private static partial Regex Heading();

    // ================================================================ export

    public static void ExportJson(string path, IEnumerable<Note> notes)
    {
        using var stream = File.Create(path);
        NoteStore.WriteNotesFile(stream, notes);
    }

    public static void ExportMarkdown(string path, IEnumerable<Note> notes) =>
        File.WriteAllText(path, ToMarkdown(notes), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    /// <summary>All notes as one Markdown document (deck order first, then completed).</summary>
    public static string ToMarkdown(IEnumerable<Note> notes)
    {
        var list = notes.ToList();
        var ordered = list.Where(n => !n.IsArchived).OrderBy(n => n.Order)
            .Concat(list.Where(n => n.IsArchived).OrderByDescending(n => n.CompletedUtc ?? n.EditedUtc));

        var sb = new StringBuilder();
        sb.Append("# EdgeNotes export - ").AppendLine(DateTime.Now.ToString("d MMM yyyy, HH:mm"));
        foreach (var note in ordered)
        {
            sb.AppendLine();
            sb.Append("## ").AppendLine(string.IsNullOrWhiteSpace(note.Title) ? UntitledHeading : note.Title.Trim());
            string meta = $"color: {note.Color.ToString().ToLowerInvariant()} · edited {note.EditedUtc.ToLocalTime():yyyy-MM-dd}";
            if (note.IsArchived) meta += " · completed";
            sb.Append("<!-- ").Append(meta).AppendLine(" -->");
            sb.AppendLine();
            // A note line that looks like a heading or a separator would split the note when
            // imported again, so it gets a backslash (EdgeNotes shows it without one).
            foreach (string line in note.Body.Length > 0 ? note.Body.Split('\n') : [])
            {
                bool looksSpecial = line.TrimStart().StartsWith('#') || line.Trim() == "---";
                sb.AppendLine(looksSpecial ? "\\" + line : line);
            }
            sb.AppendLine();
            sb.AppendLine("---");
        }
        return sb.ToString();
    }

    // ================================================================ import

    /// <summary>Reads notes from a .json, .md, .markdown or .txt file.</summary>
    /// <exception cref="FormatException">The file isn't something EdgeNotes can read.</exception>
    public static List<Note> Import(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".json")
        {
            if (!NoteStore.TryRead(path, out var notes))
                throw new FormatException("This JSON file isn't an EdgeNotes notes file.");
            return notes;
        }

        string text = File.ReadAllText(path);
        return FromMarkdown(text, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>
    /// Splits Markdown into notes: each "# " / "## " heading starts a note.
    /// Our own export's comments ("color: mint · completed") are read back too.
    /// </summary>
    public static List<Note> FromMarkdown(string text, string fallbackTitle)
    {
        var notes = new List<Note>();
        Note? current = null;
        var body = new List<string>();

        void Finish()
        {
            if (current is null) return;
            // Drop blank lines at the start and end.
            while (body.Count > 0 && string.IsNullOrWhiteSpace(body[0])) body.RemoveAt(0);
            while (body.Count > 0 && string.IsNullOrWhiteSpace(body[^1])) body.RemoveAt(body.Count - 1);
            current.Body = string.Join("\n", body);
            if (current.Title.Length > 0 || current.Body.Length > 0) notes.Add(current);
            body.Clear();
        }

        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();

            var heading = Heading().Match(line);
            if (heading.Success)
            {
                string title = heading.Groups["title"].Value.Trim();
                if (title.StartsWith("EdgeNotes export", StringComparison.OrdinalIgnoreCase)) continue;

                Finish();
                current = new Note { Title = title == UntitledHeading ? "" : title };
                continue;
            }

            if (line == "---") continue;   // separator between notes

            var meta = MetaComment().Match(line);
            if (meta.Success && current is not null && body.All(string.IsNullOrWhiteSpace))
            {
                ApplyMeta(current, meta.Groups["meta"].Value);
                continue;
            }

            // Text before any heading becomes a note named after the file
            // (blank lines alone don't start a note).
            if (current is null && string.IsNullOrWhiteSpace(line)) continue;
            current ??= new Note { Title = fallbackTitle };
            body.Add(line);
        }
        Finish();
        return notes;
    }

    private static void ApplyMeta(Note note, string meta)
    {
        foreach (string part in meta.Split('·', StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("color:", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse(part["color:".Length..].Trim(), ignoreCase: true, out NoteColor color))
            {
                note.Color = color;
            }
            else if (part.Equals("completed", StringComparison.OrdinalIgnoreCase))
            {
                note.IsArchived = true;
                note.CompletedUtc = DateTime.UtcNow;
            }
        }
    }
}
