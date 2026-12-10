using System.IO;
using System.Windows.Media.Imaging;

namespace EdgeNotes.Services;

/// <summary>
/// Saves pasted screenshots as PNG files in Documents\EdgeNotes\images\ and
/// moves deleted ones to images\trash\ where they are kept for 10 days before
/// automatic cleanup on startup.
/// </summary>
public static class ImageStore
{
    private static readonly TimeSpan TrashRetention = TimeSpan.FromDays(10);

    public static string ImagesFolder { get; private set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "EdgeNotes", "images");

    public static string TrashFolder => Path.Combine(ImagesFolder, "trash");

    public static void Initialize(string notesFolder)
    {
        ImagesFolder = Path.Combine(notesFolder, "images");
        Directory.CreateDirectory(ImagesFolder);
        Directory.CreateDirectory(TrashFolder);
    }

    /// <summary>Saves a clipboard bitmap as a PNG and returns its filename (e.g. "a1b2c3...png").</summary>
    public static string SavePng(BitmapSource image)
    {
        Directory.CreateDirectory(ImagesFolder);
        string fileName = $"{Guid.NewGuid():N}.png";
        string path = Path.Combine(ImagesFolder, fileName);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return fileName;
    }

    /// <summary>Returns the full path for an image filename, or null if not found.</summary>
    public static string? ResolvePath(string fileName)
    {
        string safe = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(safe)) return null;

        string active = Path.Combine(ImagesFolder, safe);
        if (File.Exists(active)) return active;

        string trashed = Path.Combine(TrashFolder, safe);
        return File.Exists(trashed) ? trashed : null;
    }

    /// <summary>Loads an image without locking the file on disk.</summary>
    public static BitmapImage? LoadBitmap(string fileName, int decodePixelWidth = 0)
    {
        string? path = ResolvePath(fileName);
        if (path is null) return null;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            if (decodePixelWidth > 0) bmp.DecodePixelWidth = decodePixelWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Moves a deleted screenshot to images\trash\ with a fresh 10-day timestamp.</summary>
    public static void MoveToTrash(string fileName)
    {
        string safe = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(safe)) return;

        string src = Path.Combine(ImagesFolder, safe);
        if (!File.Exists(src)) return;

        try
        {
            Directory.CreateDirectory(TrashFolder);
            string dest = Path.Combine(TrashFolder, safe);
            File.Move(src, dest, overwrite: true);
            File.SetLastWriteTimeUtc(dest, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // If another process briefly holds the file, leave it alone.
        }
    }

    /// <summary>Permanently deletes trashed screenshots older than 10 days.</summary>
    public static void CleanupTrash()
    {
        if (!Directory.Exists(TrashFolder)) return;

        DateTime cutoff = DateTime.UtcNow - TrashRetention;
        try
        {
            foreach (string file in Directory.EnumerateFiles(TrashFolder, "*.png"))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
