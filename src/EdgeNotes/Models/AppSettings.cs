namespace EdgeNotes.Models;

/// <summary>Which screen edge the deck sits on.</summary>
public enum DeckSide
{
    Left,
    Right,
}

/// <summary>
/// App settings. Phase 1 keeps them in memory only;
/// Phase 5 saves them to settings.json.
/// </summary>
public sealed class AppSettings
{
    public DeckSide Side { get; set; } = DeckSide.Left;

    /// <summary>How many tabs the deck shows before the "+N" chip (3-8).</summary>
    public int MaxVisibleTabs { get; set; } = 8;
}
