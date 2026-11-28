using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// The deck window on the screen edge. It positions itself, keeps one
/// <see cref="DeckTab"/> per note, expands/collapses them on hover, and shows
/// the peek card for the hovered tab. When nothing is happening it does no
/// work at all (timers only run briefly after the mouse moves).
/// </summary>
public partial class DeckWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<DeckTab> _tabs = [];

    // Small delay before collapsing, so a mouse that slips off for a moment doesn't close the deck.
    private readonly DispatcherTimer _collapseTimer;

    // Small delay before peeking, so sweeping the mouse across tabs doesn't flicker cards.
    private readonly DispatcherTimer _peekTimer;
    private DeckTab? _pendingPeek;

    private bool _expanded;

    /// <summary>Raised when the "+" button is clicked.</summary>
    public event Action? NewNoteRequested;

    /// <summary>Raised when a tab or the peek card is clicked (open that note).</summary>
    public event Action<Note>? NoteClicked;

    public DeckWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Rail.Background = Palette.Rail;

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _collapseTimer.Tick += (_, _) => CollapseIfMouseGone();

        _peekTimer = new DispatcherTimer();
        _peekTimer.Tick += (_, _) => PeekPendingTab();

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

    // ================================================================ tabs

    /// <summary>
    /// Syncs the tabs with a list of notes. Existing tabs are reused (so nothing
    /// flickers); new notes get new tabs, removed notes lose theirs.
    /// </summary>
    public void ShowNotes(IEnumerable<Note> notes)
    {
        var visible = notes
            .Where(n => !n.IsArchived)
            .OrderBy(n => n.Order)
            .Take(_settings.MaxVisibleTabs)
            .ToList();

        var existing = _tabs.ToDictionary(t => t.Note.Id);
        _tabs.Clear();
        TabStack.Children.Clear();

        for (int i = 0; i < visible.Count; i++)
        {
            bool isNew = !existing.TryGetValue(visible[i].Id, out var tab);
            if (isNew)
            {
                tab = new DeckTab(visible[i]);
                tab.Hovered += OnTabHovered;
                tab.Clicked += t => OpenNote(t.Note);
                tab.SetSide(_settings.Side);
            }

            tab!.Index = i;
            tab.Refresh();
            _tabs.Add(tab);
            TabStack.Children.Add(tab);

            // A note added while the deck is open grows straight into a tab.
            if (isNew && _expanded) tab.Animate(true);
        }

        // If the peeked note is gone, put the card away; otherwise refresh it.
        if (Card.Note is { } peeked)
        {
            if (visible.Any(n => n.Id == peeked.Id)) Card.Render(peeked);
            else Card.Hide();
        }
    }

    /// <summary>Opens the peek card for a note, if the deck is open and the note has a tab.</summary>
    public void PeekNote(Guid noteId)
    {
        var tab = _tabs.FirstOrDefault(t => t.Note.Id == noteId);
        if (tab is not null && _expanded) ShowPeek(tab);
    }

    // ================================================================ edge / position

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
        PlusButton.HorizontalAlignment = align;
        PlusButton.Margin = left ? new Thickness(3, 0, 0, -42) : new Thickness(0, 0, 3, -42);

        foreach (var tab in _tabs) tab.SetSide(_settings.Side);
        Card.Hide();
        Card.SetSide(_settings.Side);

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

    // ================================================================ hover logic

    // The "hover zone" is the deck area plus the peek card. Entering either keeps
    // the deck open; leaving both (for 300ms) closes it.
    private void Zone_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        SetExpanded(true);
    }

    private void Zone_MouseLeave(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        _collapseTimer.Start();
    }

    private void CollapseIfMouseGone()
    {
        _collapseTimer.Stop();
        if (DeckArea.IsMouseOver || Card.IsMouseOver) return;

        _peekTimer.Stop();
        Card.Hide();
        SetExpanded(false);
    }

    private void OnTabHovered(DeckTab tab)
    {
        _pendingPeek = tab;
        // First peek waits a little longer; switching between tabs is quicker.
        _peekTimer.Interval = TimeSpan.FromMilliseconds(Card.IsShown ? 50 : 110);
        _peekTimer.Stop();
        _peekTimer.Start();
    }

    private void PeekPendingTab()
    {
        _peekTimer.Stop();
        var tab = _pendingPeek;
        _pendingPeek = null;

        // Only peek if the mouse is still on that tab.
        if (tab is null || !_expanded || !tab.IsMouseOver) return;
        ShowPeek(tab);
    }

    private void ShowPeek(DeckTab tab) => Card.Show(tab.Note, PeekTop(tab.Index));

    /// <summary>
    /// Where the card's top edge goes so it's centred on the tab. Computed from the
    /// final (fully expanded) layout, so it's correct even while tabs are still growing.
    /// The card never leaves the screen.
    /// </summary>
    private double PeekTop(int index)
    {
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;
        double stackHeight = _tabs.Count == 0 ? 0 : DeckMetrics.TabHeight + (_tabs.Count - 1) * step;
        double areaHeight = stackHeight + DeckArea.Padding.Top + DeckArea.Padding.Bottom;
        double stackTop = (Root.ActualHeight - areaHeight) / 2 + DeckArea.Padding.Top;

        double tabCenter = stackTop + index * step + DeckMetrics.TabHeight / 2;
        double top = tabCenter - PeekCard.CardHeight / 2;

        top = Math.Min(top, Root.ActualHeight - PeekCard.CardHeight - 8);
        return Math.Max(8, top);
    }

    private void SetExpanded(bool expand)
    {
        if (_expanded == expand) return;
        _expanded = expand;

        foreach (var tab in _tabs) tab.Animate(expand);

        // The dark strip fades away as the paper tabs appear, and comes back at rest.
        Rail.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expand ? 0 : 1, TimeSpan.FromMilliseconds(expand ? 120 : 220)));

        // "+" fades in with the tabs and is only clickable while visible.
        PlusButton.IsHitTestVisible = expand;
        PlusButton.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expand ? 1 : 0, TimeSpan.FromMilliseconds(expand ? 220 : 120)));
    }

    // ================================================================ clicks

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (Card.Note is { } note) OpenNote(note);
    }

    private void OpenNote(Note note)
    {
        // Tuck the card away so it doesn't sit on top of the editor.
        _peekTimer.Stop();
        Card.Hide();
        NoteClicked?.Invoke(note);
    }

    // ================================================================ "+" button

    private void PlusButton_Click(object sender, MouseButtonEventArgs e)
    {
        // A tiny "press" bounce, then ask the app for a new note.
        var bounce = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut },
        };
        PlusScale.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
        PlusScale.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);

        NewNoteRequested?.Invoke();
    }

    // ================================================================ screen changes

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
