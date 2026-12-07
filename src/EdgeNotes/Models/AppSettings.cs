namespace EdgeNotes.Models;

/// <summary>Which screen edge the deck sits on.</summary>
public enum DeckSide
{
    Left,
    Right,
}

/// <summary>Light / dark look. System follows the Windows setting.</summary>
public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>
/// App settings, saved to Documents\EdgeNotes\settings.json.
/// Most are changed from the tray menu; hotkeys are changed by editing the file
/// (tray > Settings > Edit settings file). The app reloads the file when you save it.
/// "Start with Windows" isn't stored here - Windows itself remembers it.
/// </summary>
public sealed class AppSettings
{
    public DeckSide Side { get; set; } = DeckSide.Left;

    /// <summary>How many tabs the deck shows before the "+N" chip (3-8).</summary>
    public int MaxVisibleTabs { get; set; } = 8;

    /// <summary>Where the deck's middle sits on the screen edge: 0 = top, 0.5 = middle, 1 = bottom.</summary>
    public double VerticalPosition { get; set; } = 0.5;

    /// <summary>Screen the deck is on (Windows device name like \\.\DISPLAY2). Empty = main screen.</summary>
    public string? Monitor { get; set; }

    /// <summary>Hide the deck while a full-screen app, game or video is in front.</summary>
    public bool HideOverFullscreen { get; set; } = false;

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>Global shortcuts, e.g. "Ctrl+Alt+N". Leave empty ("") to turn one off.</summary>
    public string HotkeyNewNote { get; set; } = "Ctrl+Alt+N";
    public string HotkeyAllNotes { get; set; } = "Ctrl+Alt+A";
    public string HotkeyCompleted { get; set; } = "Ctrl+Alt+L";

    /// <summary>Fixes out-of-range values (e.g. from a hand-edited file).</summary>
    public void Normalize()
    {
        MaxVisibleTabs = Math.Clamp(MaxVisibleTabs, 3, 8);
        VerticalPosition = double.IsFinite(VerticalPosition) ? Math.Clamp(VerticalPosition, 0, 1) : 0.5;
        if (string.IsNullOrWhiteSpace(Monitor)) Monitor = null;
        HotkeyNewNote ??= "";
        HotkeyAllNotes ??= "";
        HotkeyCompleted ??= "";
    }

    /// <summary>Copies every value from another settings object (used when the file is reloaded).</summary>
    public void CopyFrom(AppSettings other)
    {
        Side = other.Side;
        MaxVisibleTabs = other.MaxVisibleTabs;
        VerticalPosition = other.VerticalPosition;
        Monitor = other.Monitor;
        HideOverFullscreen = other.HideOverFullscreen;
        Theme = other.Theme;
        HotkeyNewNote = other.HotkeyNewNote;
        HotkeyAllNotes = other.HotkeyAllNotes;
        HotkeyCompleted = other.HotkeyCompleted;
        Normalize();
    }
}
