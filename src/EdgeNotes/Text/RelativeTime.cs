using System.Globalization;

namespace EdgeNotes.Text;

/// <summary>Short "how long ago" text, like "just now", "5m", "3h", "3d", "2w", "Mar 4".</summary>
public static class RelativeTime
{
    public static string Short(DateTime utc)
    {
        TimeSpan ago = DateTime.UtcNow - utc;

        if (ago.TotalMinutes < 1) return "just now";
        if (ago.TotalHours < 1) return $"{(int)ago.TotalMinutes}m";
        if (ago.TotalDays < 1) return $"{(int)ago.TotalHours}h";
        if (ago.TotalDays < 7) return $"{(int)ago.TotalDays}d";
        if (ago.TotalDays < 30) return $"{(int)(ago.TotalDays / 7)}w";

        DateTime local = utc.ToLocalTime();
        // "16 Nov" (and "16 Nov 2025" for other years), the way Peeky Notes writes dates.
        string format = local.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy";
        return local.ToString(format, CultureInfo.CurrentCulture);
    }
}
