using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using EdgeNotes.Models;

namespace EdgeNotes.Services;

/// <summary>
/// Loads and saves all notes in ONE file: Documents\EdgeNotes\notes.json.
///
/// Saving is safe: we write a temporary file first and only then swap it in,
/// so a crash or power cut mid-save can never leave you with a half-written file.
/// The previous version is kept as notes.json.bak (Phase 6 adds 5 rolling backups).
///
/// Saves are "debounced": many quick changes cause one save ~0.4s later.
/// </summary>
public sealed class NoteStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        // Keep non-English letters and symbols readable in the file instead of \uXXXX codes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly DispatcherTimer _saveTimer;

    public NoteStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EdgeNotes");
        FilePath = Path.Combine(Folder, "notes.json");

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) => SaveNow();
    }

    public string Folder { get; }
    public string FilePath { get; }

    /// <summary>All notes, including archived ones.</summary>
    public List<Note> Notes { get; } = [];

    /// <summary>Raised with a short message when saving fails (e.g. disk full, file locked).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>A message to show the user after loading (e.g. "file was damaged, restored backup"), or null.</summary>
    public string? LoadMessage { get; private set; }

    /// <summary>Notes on the deck (not archived), in deck order.</summary>
    public IEnumerable<Note> ActiveNotes => Notes.Where(n => !n.IsArchived).OrderBy(n => n.Order);

    // ---------------------------------------------------------------- loading

    public void Load()
    {
        Notes.Clear();
        Directory.CreateDirectory(Folder);

        if (!File.Exists(FilePath))
        {
            // First run: start with a few friendly notes.
            Notes.AddRange(WelcomeNotes());
            SaveNow();
            return;
        }

        if (TryRead(FilePath, out var notes))
        {
            Notes.AddRange(notes);
            return;
        }

        // The file is damaged. Never overwrite it: set it aside and try the backup.
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string damaged = Path.Combine(Folder, $"notes.damaged-{stamp}.json");
        TryMove(FilePath, damaged);

        if (TryRead(FilePath + ".bak", out var backup))
        {
            Notes.AddRange(backup);
            LoadMessage = $"notes.json was damaged, so the backup copy was loaded. The damaged file was kept as {Path.GetFileName(damaged)}.";
        }
        else
        {
            Notes.AddRange(WelcomeNotes());
            LoadMessage = $"notes.json was damaged and no backup could be read. The damaged file was kept as {Path.GetFileName(damaged)}.";
        }
        SaveNow();
    }

    private static bool TryRead(string path, out List<Note> notes)
    {
        notes = [];
        try
        {
            if (!File.Exists(path)) return false;
            using var stream = File.OpenRead(path);
            var file = JsonSerializer.Deserialize<NotesFile>(stream, JsonOptions);
            if (file?.Notes is null) return false;
            notes = file.Notes;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- changes

    /// <summary>Creates a new empty note at the bottom of the deck and schedules a save.</summary>
    public Note CreateNote()
    {
        var active = ActiveNotes.ToList();
        var last = active.LastOrDefault();

        var note = new Note
        {
            Title = "",
            // Pick the next color after the last note so neighbours look different.
            Color = last is null ? NoteColor.Yellow : NextColor(last.Color),
            Order = active.Count == 0 ? 0 : active.Max(n => n.Order) + 1,
        };
        Notes.Add(note);
        MarkChanged();
        return note;
    }

    /// <summary>Completed (archived) notes, most recently completed first.</summary>
    public IEnumerable<Note> CompletedNotes =>
        Notes.Where(n => n.IsArchived).OrderByDescending(n => n.CompletedUtc ?? n.EditedUtc);

    /// <summary>Removes a note. Returns its position so <see cref="Insert"/> can undo exactly.</summary>
    public int Remove(Note note)
    {
        int index = Notes.IndexOf(note);
        if (index >= 0) Notes.RemoveAt(index);
        MarkChanged();
        return index;
    }

    /// <summary>Puts a removed note back (used by Undo).</summary>
    public void Insert(Note note, int index)
    {
        if (Notes.Contains(note)) return;
        Notes.Insert(Math.Clamp(index, 0, Notes.Count), note);
        MarkChanged();
    }

    /// <summary>Moves a note to the top of the deck.</summary>
    public void MoveToTop(Note note)
    {
        note.Order = ActiveNotes.Select(n => n.Order).DefaultIfEmpty(0).Min() - 1;
        NormalizeOrder();
    }

    /// <summary>Sets the deck order from a list of note ids (top to bottom).</summary>
    public void SetOrder(IReadOnlyList<Guid> ids)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (Notes.FirstOrDefault(n => n.Id == ids[i]) is { } note) note.Order = i;
        }
        NormalizeOrder();
    }

    /// <summary>Renumbers deck positions 0, 1, 2... (keeps the current order).</summary>
    public void NormalizeOrder()
    {
        int i = 0;
        foreach (var note in ActiveNotes.ToList()) note.Order = i++;
        MarkChanged();
    }

    /// <summary>Call after any change to a note. The actual save happens shortly after.</summary>
    public void MarkChanged()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    // ---------------------------------------------------------------- saving

    /// <summary>Writes notes.json right now (safe temp-file-then-swap). Used on exit too.</summary>
    public void SaveNow()
    {
        _saveTimer.Stop();
        string temp = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Folder);

            // 1) Write everything to a temporary file and force it onto the disk.
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new NotesFile { Notes = Notes }, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            // 2) Swap it in. File.Replace also keeps the old file as notes.json.bak.
            if (File.Exists(FilePath))
            {
                try
                {
                    File.Replace(temp, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
                }
                catch (IOException)
                {
                    // Some folders (e.g. certain sync tools) don't support Replace. Fall back.
                    File.Copy(FilePath, FilePath + ".bak", overwrite: true);
                    File.Move(temp, FilePath, overwrite: true);
                }
            }
            else
            {
                File.Move(temp, FilePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Notes are still safe in memory; the next change will try again.
            SaveFailed?.Invoke($"Couldn't save notes: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- helpers

    private static NoteColor NextColor(NoteColor color)
    {
        var all = Enum.GetValues<NoteColor>();
        return all[((int)color + 1) % all.Length];
    }

    private static void TryMove(string from, string to)
    {
        try { File.Move(from, to); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static List<Note> WelcomeNotes() =>
    [
        new() { Order = 0, Color = NoteColor.Mint, Title = "Welcome",
                Body = "Hover the deck to peek at a note.\nClick **+** to add a new one.\n- [ ] Try EdgeNotes for a day\n- [x] Install EdgeNotes" },
        new() { Order = 1, Color = NoteColor.Yellow, Title = "Today",
                Body = "- [ ] Morning revision\n- [ ] Finish assignment\n- [x] Plan the week" },
        new() { Order = 2, Color = NoteColor.Pink, Title = "Ideas",
                Body = "- Weekend trip\n- Books to read\n- *Learn something new*" },
    ];

    /// <summary>The shape of notes.json on disk. "version" lets future versions upgrade old files.</summary>
    private sealed class NotesFile
    {
        public int Version { get; set; } = 1;
        public List<Note> Notes { get; set; } = [];
    }
}
