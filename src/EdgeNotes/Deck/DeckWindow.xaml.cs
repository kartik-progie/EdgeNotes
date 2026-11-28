using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// The deck window on the screen edge. It positions itself, builds one
/// <see cref="DeckTab"/> per note, and expands/collapses them on hover.
/// When nothing is happening it does no work at all (no timers running).
/// </summary>
public partial class DeckWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<DeckTab> _tabs = [];

    // Small delay before collapsing, so a mouse that slips off for a moment doesn't close the deck.
    private readonly DispatcherTimer _collapseTimer;
    private bool _expanded;

    public DeckWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Rail.Background = Palette.Rail;

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            SetExpanded(false);
        };

        // Re-glue to the edge when the screen layout or taskbar changes.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreenChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;

        ApplySide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // No taskbar button, no Alt+Tab entry, and clicking doesn't steal focus.
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeToolWindow(hwnd, noActivate: true);
    }

    /// <summary>Rebuilds the tabs from a list of notes (archived notes are skipped).</summary>
    public void ShowNotes(IEnumerable<Note> notes)
    {
        TabStack.Children.Clear();
        _tabs.Clear();

        var visible = notes
            .Where(n => !n.IsArchived)
            .OrderBy(n => n.Order)
            .Take(_settings.MaxVisibleTabs);

        int index = 0;
        foreach (var note in visible)
        {
            var tab = new DeckTab(note, index++);
            tab.SetSide(_settings.Side);
            _tabs.Add(tab);
            TabStack.Children.Add(tab);
        }
    }

    /// <summary>Moves the deck to the left or right edge (from settings) and mirrors everything.</summary>
    public void ApplySide()
    {
        bool left = _settings.Side == DeckSide.Left;
        var align = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        DeckArea.HorizontalAlignment = align;
        DeckArea.Padding = left ? new Thickness(0, 16, 12, 16) : new Thickness(12, 16, 0, 16);
        Rail.HorizontalAlignment = align;
        Rail.Margin = left ? new Thickness(5, -7, 0, -7) : new Thickness(0, -7, 5, -7);
        TabStack.HorizontalAlignment = align;

        foreach (var tab in _tabs) tab.SetSide(_settings.Side);

        PositionOnScreen();
    }

    /// <summary>
    /// Places the window against the chosen edge of the primary screen's work area
    /// (the screen minus the taskbar). Multi-monitor choice comes in Phase 5.
    /// </summary>
    private void PositionOnScreen()
    {
        Rect area = SystemParameters.WorkArea;
        Height = area.Height;
        Top = area.Top;
        Left = _settings.Side == DeckSide.Left ? area.Left : area.Right - Width;
    }

    private void DeckArea_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        SetExpanded(true);
    }

    private void DeckArea_MouseLeave(object sender, MouseEventArgs e)
    {
        _collapseTimer.Start();
    }

    private void SetExpanded(bool expand)
    {
        if (_expanded == expand) return;
        _expanded = expand;

        foreach (var tab in _tabs) tab.Animate(expand);

        // The dark strip fades away as the paper tabs appear, and comes back at rest.
        var fade = new DoubleAnimation(expand ? 0 : 1, TimeSpan.FromMilliseconds(expand ? 120 : 220));
        Rail.BeginAnimation(OpacityProperty, fade);
    }

    private void OnScreenChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(PositionOnScreen);

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea))
            Dispatcher.BeginInvoke(PositionOnScreen);
    }

    protected override void OnClosed(EventArgs e)
    {
        // Static events keep objects alive, so always unsubscribe.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnScreenChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        base.OnClosed(e);
    }
}
