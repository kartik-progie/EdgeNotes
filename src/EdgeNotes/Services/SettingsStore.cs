using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using EdgeNotes.Models;

namespace EdgeNotes.Services;

/// <summary>
/// Loads and saves Documents\EdgeNotes\settings.json, and notices when you edit
/// and save that file yourself (e.g. to change a hotkey) so the app can reload it.
/// A mistake in the file never crashes the app or overwrites your file: the app
/// keeps its current settings and shows a tray message instead.
/// </summary>
public sealed class SettingsStore : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // Write "Ctrl+Alt+N" as-is instead of "Ctrl+Alt+N", so the file is easy to edit.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly DispatcherTimer _debounce;
    private FileSystemWatcher? _watcher;
    private DateTime _ignoreChangesUntil;

    public SettingsStore(string folder)
    {
        Folder = folder;
        FilePath = Path.Combine(folder, "settings.json");

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            if (DateTime.UtcNow >= _ignoreChangesUntil) ChangedOnDisk?.Invoke();
        };
    }

    public string Folder { get; }
    public string FilePath { get; }

    /// <summary>Raised (on the UI thread) after you save settings.json yourself.</summary>
    public event Action? ChangedOnDisk;

    /// <summary>
    /// Reads settings.json. Missing file: returns defaults and creates the file.
    /// Broken file: returns null and puts the reason in <paramref name="error"/>.
    /// </summary>
    public AppSettings? Load(out string? error)
    {
        error = null;
        if (!File.Exists(FilePath))
        {
            var defaults = new AppSettings();
            Save(defaults);
            return defaults;
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Normalize();
            return settings;
        }
        catch (JsonException ex)
        {
            error = $"settings.json has a mistake (line {ex.LineNumber + 1}). Your previous settings are still in use.";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Couldn't read settings.json: {ex.Message}";
            return null;
        }
    }

    /// <summary>Writes settings.json safely (temp file, then swap).</summary>
    public void Save(AppSettings settings)
    {
        // Our own save also triggers the file watcher; ignore that echo.
        _ignoreChangesUntil = DateTime.UtcNow.AddSeconds(1);

        string temp = FilePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not critical: settings still apply for this session.
        }
    }

    /// <summary>Starts watching settings.json for your own edits.</summary>
    public void StartWatching()
    {
        Directory.CreateDirectory(Folder);
        var dispatcher = Dispatcher.CurrentDispatcher;

        _watcher = new FileSystemWatcher(Folder, "settings.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        FileSystemEventHandler onChange = (_, _) => dispatcher.BeginInvoke(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        });
        _watcher.Changed += onChange;
        _watcher.Created += onChange;
        _watcher.Renamed += (s, e) => onChange(s, e);
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        _debounce.Stop();
        _watcher?.Dispose();
    }
}
