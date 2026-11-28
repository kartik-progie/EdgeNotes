using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using EdgeNotes.Models;

namespace EdgeNotes.Services;

/// <summary>A saved backup of notes.json.</summary>
public sealed record BackupInfo(string Path, DateTime SavedLocal, int NoteCount);

/// <summary>
/// Loads and saves all notes in ONE file: Documents\EdgeNotes\notes.json.
///
/// Saving is safe: we write a temporary file first and only then swap it in,
/// so a crash or power cut mid-save can never leave you with a half-written file.
///   • notes.json.bak     = the version just before the latest save
///   • backups\notes-*.json = the last 5 snapshots, taken at most every 30 minutes
///                           (so they reach back in time instead of all being from
///                           the last few keystrokes)
///
/// Saves are "debounced": many quick changes cause one save ~0.4s later.
/// </summary>
public sealed class NoteStore
{
    public const int BackupsToKeep = 5;
    private static readonly TimeSpan BackupEvery = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        // Keep non-English letters and symbols readable in the file instead of \uXXXX codes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly DispatcherTimer _saveTimer;
    private DateTime _lastBackupUtc;

    public NoteStore(string? folder = null)
    {
        Folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EdgeNotes");
        FilePath = Path.Combine(Folder, "notes.json");
        BackupFolder = Path.Combine(Folder, "backups");

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick += (_, _) => SaveNow();
    }

    public string Folder { get; }
    public string FilePath { get; }
    public string BackupFolder { get; }

    /// <summary>All notes, including archived ones.</summary>
    public List<Note> Notes { get; } = [];

    /// <summary>Raised with a short message when saving fails (e.g. disk full, file locked).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>A message to show the user after loading (e.g. "file was damaged, restored backup"), or null.</summary>
    public string? LoadMessage { get; private set; }

    /// <summary>Notes on the deck (not archived), in deck order.</summary>
    public IEnumerable<Note> ActiveNotes => Notes.Where(n => !n.IsArchived).OrderBy(n => n.Order);

    /// <summary>Completed (archived) notes, most recently completed first.</summary>
    public IEnumerable<Note> CompletedNotes =>
        Notes.Where(n => n.IsArchived).OrderByDescending(n => n.CompletedUtc ?? n.EditedUtc);

    // ---------------------------------------------------------------- loading

    public void Load()
    {
        Notes.Clear();
        Directory.CreateDirectory(Folder);
        _lastBackupUtc = ListBackups().FirstOrDefault()?.SavedLocal.ToUniversalTime() ?? DateTime.MinValue;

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

        // The file is damaged. Never overwrite it: set it aside and try the backups,
        // newest first (notes.json.bak, then the backups folder).
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string damaged = Path.Combine(Folder, $"notes.damaged-{stamp}.json");
        TryMove(FilePath, damaged);

        var candidates = new List<string> { FilePath + ".bak" };
        candidates.AddRange(ListBackups().Select(b => b.Path));
        foreach (string candidate in candidates)
        {
            if (TryRead(candidate, out var restored))
            {
                Notes.AddRange(restored);
                LoadMessage = $"notes.json was damaged, so a backup ({Path.GetFileName(candidate)}) was loaded. " +
                              $"The damaged file was kept as {Path.GetFileName(damaged)}.";
                SaveNow();
                return;
            }
        }

        Notes.AddRange(WelcomeNotes());
        LoadMessage = $"notes.json was damaged and no backup could be read. The damaged file was kept as {Path.GetFileName(damaged)}.";
        SaveNow();
    }

    /// <summary>Reads a notes file (notes.json, a backup, or an EdgeNotes JSON export).</summary>
    public static bool TryRead(string path, out List<Note> notes)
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
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Writes notes in the notes.json format (used for exports too).</summary>
    public static void WriteNotesFile(Stream stream, IEnumerable<Note> notes) =>
        JsonSerializer.Serialize(stream, new NotesFile { Notes = notes.ToList() }, JsonOptions);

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

    /// <summary>
    /// Adds imported notes at the bottom of the deck. Notes that are already here
    /// (same id and same text) are skipped; a clash of ids gets a fresh id.
    /// Returns the notes actually added.
    /// </summary>
    public List<Note> AddImported(IEnumerable<Note> incoming)
    {
        var added = new List<Note>();
        int nextOrder = ActiveNotes.Select(n => n.Order).DefaultIfEmpty(-1).Max() + 1;

        foreach (var note in incoming)
        {
            var existing = Notes.FirstOrDefault(n => n.Id == note.Id);
            if (existing is not null)
            {
                if (existing.Title == note.Title && existing.Body == note.Body) continue; // already have it
                note.Id = Guid.NewGuid();
            }
            if (!note.IsArchived) note.Order = nextOrder++;
            Notes.Add(note);
            added.Add(note);
        }
        if (added.Count > 0) MarkChanged();
        return added;
    }

    /// <summary>Swaps in a whole new set of notes (restore a backup). Returns the old set, for Undo.</summary>
    public List<Note> ReplaceAll(IEnumerable<Note> notes)
    {
        var old = Notes.ToList();
        Notes.Clear();
        Notes.AddRange(notes);
        MarkChanged();
        return old;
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
            BackupIfDue();

            // 1) Write everything to a temporary file and force it onto the disk.
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                WriteNotesFile(stream, Notes);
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

    // ---------------------------------------------------------------- backups

    /// <summary>Snapshots the current notes.json if the last snapshot is 30+ minutes old.</summary>
    private void BackupIfDue()
    {
        if (DateTime.UtcNow - _lastBackupUtc < BackupEvery) return;
        BackupNow();
    }

    /// <summary>Copies notes.json into the backups folder now and keeps only the newest 5.</summary>
    public void BackupNow()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            Directory.CreateDirectory(BackupFolder);
            string name = $"notes-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json";
            File.Copy(FilePath, Path.Combine(BackupFolder, name), overwrite: true);
            _lastBackupUtc = DateTime.UtcNow;

            foreach (var old in ListBackupFiles().Skip(BackupsToKeep)) old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A missed backup isn't worth interrupting you; the next save tries again.
        }
    }

    /// <summary>The backups, newest first, with how many notes each holds.</summary>
    public List<BackupInfo> ListBackups() =>
        ListBackupFiles()
            .Select(f => new BackupInfo(f.FullName, f.LastWriteTime, TryRead(f.FullName, out var n) ? n.Count : -1))
            .ToList();

    private IEnumerable<FileInfo> ListBackupFiles()
    {
        var dir = new DirectoryInfo(BackupFolder);
        return dir.Exists
            ? dir.GetFiles("notes-*.json").OrderByDescending(f => f.LastWriteTimeUtc)
            : [];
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
                Body = "Hover the deck to peek at a note, click to open it.\n" +
                       "- **+** under the tabs, or **Ctrl+Alt+N** from anywhere: new note\n" +
                       "- **Ctrl+Alt+A**: list of all notes\n" +
                       "- Drag a tab to reorder, **Ctrl**+drag to move the deck\n" +
                       "- Right-click the tray icon for settings\n" +
                       "- [ ] Try EdgeNotes for a day\n- [x] Install EdgeNotes" },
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
