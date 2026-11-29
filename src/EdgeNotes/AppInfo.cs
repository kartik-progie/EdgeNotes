using System.Reflection;

namespace EdgeNotes;

/// <summary>
/// The app's version, read from the &lt;Version&gt; in EdgeNotes.csproj, so the number
/// only has to be changed in one place.
/// </summary>
public static class AppInfo
{
    /// <summary>Short version for people, e.g. "1.1" (or "1.1.2" if the last part isn't 0).</summary>
    public static readonly string Version = FormatVersion(Assembly.GetExecutingAssembly().GetName().Version);

    /// <summary>"EdgeNotes 1.1".</summary>
    public static string NameAndVersion => $"EdgeNotes {Version}";

    private static string FormatVersion(Version? v) =>
        v is null ? "?" : v.Build > 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : $"{v.Major}.{v.Minor}";
}
