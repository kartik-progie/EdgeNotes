using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
/// <see cref="DeckTab"/> per visible note, expands/collapses on hover, shows the
/// peek card for the hovered tab, lets you drag tabs to reorder them, and shows a
/// "+N" chip for notes that don't fit. When nothing is happening it does no work
/// at all (timers only run briefly after the mouse moves).
/// </summary>
public partial class DeckWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<DeckTab> _tabs = [];
    private List<Note> _hidden = [];   // notes that don't fit (behind the "+N" chip)

    // Small delay before collapsing, so a mouse that slips off for a moment doesn't close the deck.
    private readonly DispatcherTimer _collapseTimer;

    // Small delay before peeking, so sweeping the mouse across tabs doesn't flicker cards.
    private readonly DispatcherTimer _peekTimer;
    private DeckTab? _pendingPeek;
    private bool _pendingChip;

    private bool _expanded;

    // Drag-to-reorder state.
    private DeckTab? _pressedTab;
    private Point _pressPoint;
    private bool _dragging;
    private int _dragFrom;
    private int _dragTo;

    /// <summary>Raised when the "+" button is clicked.</summary>
    public event Action? NewNoteRequested;

    /// <summary>Raised when a tab or the peek card is clicked (open that note).</summary>
    public event Action<Note>? NoteClicked;

    /// <summary>Raised after tabs are dragged into a new order: all deck note ids, top to bottom.</summary>
    public event Action<IReadOnlyList<Guid>>? NotesReordered;

    /// <summary>Raised when a note in the "+N" list is clicked.</summary>
    public event Action<Note>? OverflowNoteClicked;

    public DeckWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Rail.Background = Palette.Rail;
        ChipText.FontFamily = AppFonts.Sans;
        Overflow.NotePicked += note =>
        {
            Overflow.Hide();
            OverflowNoteClicked?.Invoke(note);
        };

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _collapseTimer.Tick += (_, _) => CollapseIfMouseGone();

        _peekTimer = new DispatcherTimer();
        _peekTimer.Tick += (_, _) => ShowPending();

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
    /// Syncs the deck with the notes. Existing tabs are reused (so nothing flickers);
    /// new notes get new tabs, removed notes lose theirs. Notes beyond the visible
    /// limit go behind the "+N" chip.
    /// </summary>
    public void ShowNotes(IEnumerable<Note> notes)
    {
        var active = notes.Where(n => !n.IsArchived).OrderBy(n => n.Order).ToList();
        var visible = active.Take(_settings.MaxVisibleTabs).ToList();
        _hidden = active.Skip(_settings.MaxVisibleTabs).ToList();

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
                tab.SetSide(_settings.Side);
            }

            tab!.Index = i;
            tab.ResetShift();
            tab.Refresh();
            _tabs.Add(tab);
            TabStack.Children.Add(tab);

            // A note added while the deck is open grows straight into a tab.
            if (isNew && _expanded) tab.Animate(true);
        }

        // "+N" chip and the empty-deck placeholder.
        OverflowChip.Visibility = _hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChipText.Text = $"+{_hidden.Count}";
        EmptyPill.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_hidden.Count == 0) Overflow.Hide();
        else if (Overflow.IsShown) ShowOverflow();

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
        Column.HorizontalAlignment = align;
        TabStack.HorizontalAlignment = align;
        OverflowChip.HorizontalAlignment = align;
        EmptyPill.HorizontalAlignment = align;
        EmptyPill.Margin = left ? new Thickness(DeckMetrics.PillInset, 0, 0, 0) : new Thickness(0, 0, DeckMetrics.PillInset, 0);
        PlusButton.HorizontalAlignment = align;
        PlusButton.Margin = left ? new Thickness(3, 0, 0, -42) : new Thickness(0, 0, 3, -42);

        OverflowChip.BeginAnimation(MarginProperty, null);
        OverflowChip.Margin = ChipMargin(_expanded);
        OverflowChip.CornerRadius = ChipCorner(_expanded);

        foreach (var tab in _tabs) tab.SetSide(_settings.Side);
        Card.Hide();
        Card.SetSide(_settings.Side);
        Overflow.Hide();
        Overflow.SetSide(_settings.Side);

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

    // The "hover zone" is the deck area plus the cards. Entering any of them keeps
    // the deck open; leaving all of them (for 300ms) closes it.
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
        if (_dragging || DeckArea.IsMouseOver || Card.IsMouseOver || Overflow.IsMouseOver) return;

        _peekTimer.Stop();
        Card.Hide();
        Overflow.Hide();
        SetExpanded(false);
    }

    private void OnTabHovered(DeckTab tab)
    {
        if (_dragging) return;
        _pendingPeek = tab;
        _pendingChip = false;
        RestartPeekTimer();
    }

    private void Chip_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_dragging) return;
        _pendingPeek = null;
        _pendingChip = true;
        RestartPeekTimer();
    }

    private void Chip_Click(object sender, MouseButtonEventArgs e) => ShowOverflow();

    private void RestartPeekTimer()
    {
        // First peek waits a little longer; switching between items is quicker.
        bool anyShown = Card.IsShown || Overflow.IsShown;
        _peekTimer.Interval = TimeSpan.FromMilliseconds(anyShown ? 50 : 110);
        _peekTimer.Stop();
        _peekTimer.Start();
    }

    private void ShowPending()
    {
        _peekTimer.Stop();
        if (_dragging || !_expanded) return;

        if (_pendingChip)
        {
            _pendingChip = false;
            if (OverflowChip.IsMouseOver) ShowOverflow();
            return;
        }

        var tab = _pendingPeek;
        _pendingPeek = null;
        if (tab is not null && tab.IsMouseOver) ShowPeek(tab);   // only if the mouse is still there
    }

    private void ShowPeek(DeckTab tab)
    {
        Overflow.Hide();
        Card.Show(tab.Note, PeekTop(tab.Index));
    }

    private void ShowOverflow()
    {
        if (_hidden.Count == 0) return;
        Card.Hide();
        var (stackTop, stackHeight) = ExpandedLayout();
        double chipCenter = stackTop + stackHeight + DeckMetrics.ChipGap + DeckMetrics.ChipHeight / 2;
        Overflow.Show(_hidden, chipCenter, Root.ActualHeight);
    }

    /// <summary>
    /// Where the tab stack sits once fully expanded (computed, so it's right even while
    /// the tabs are still growing). Returns its top edge and height in window units.
    /// </summary>
    private (double StackTop, double StackHeight) ExpandedLayout()
    {
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;
        double stackHeight = _tabs.Count == 0 ? 0 : DeckMetrics.TabHeight + (_tabs.Count - 1) * step;

        double columnHeight = stackHeight;
        if (_hidden.Count > 0) columnHeight += DeckMetrics.ChipGap + DeckMetrics.ChipHeight;
        if (_tabs.Count == 0) columnHeight += EmptyPill.Height;

        double areaHeight = columnHeight + DeckArea.Padding.Top + DeckArea.Padding.Bottom;
        double stackTop = (Root.ActualHeight - areaHeight) / 2 + DeckArea.Padding.Top;
        return (stackTop, stackHeight);
    }

    /// <summary>Top edge for the peek card so it's centred on a tab, kept on screen.</summary>
    private double PeekTop(int index)
    {
        var (stackTop, _) = ExpandedLayout();
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;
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
        AnimateChip(expand);

        // The dark strip fades away as the paper tabs appear, and comes back at rest.
        Rail.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expand ? 0 : 1, TimeSpan.FromMilliseconds(expand ? 120 : 220)));

        // "+" fades in with the tabs and is only clickable while visible.
        PlusButton.IsHitTestVisible = expand;
        PlusButton.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expand ? 1 : 0, TimeSpan.FromMilliseconds(expand ? 220 : 120)));
    }

    // ================================================================ "+N" chip

    private void AnimateChip(bool expanded)
    {
        var duration = TimeSpan.FromMilliseconds(expanded ? 240 : 170);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        OverflowChip.CornerRadius = ChipCorner(expanded);
        OverflowChip.BeginAnimation(WidthProperty,
            new DoubleAnimation(expanded ? DeckMetrics.ChipWidth : DeckMetrics.ChipRestWidth, duration) { EasingFunction = ease });
        OverflowChip.BeginAnimation(HeightProperty,
            new DoubleAnimation(expanded ? DeckMetrics.ChipHeight : DeckMetrics.ChipRestHeight, duration) { EasingFunction = ease });
        OverflowChip.BeginAnimation(MarginProperty,
            new ThicknessAnimation(ChipMargin(expanded), duration) { EasingFunction = ease });
        ChipText.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expanded ? 1 : 0, TimeSpan.FromMilliseconds(expanded ? 240 : 80)));
    }

    private Thickness ChipMargin(bool expanded)
    {
        double top = expanded ? DeckMetrics.ChipGap : DeckMetrics.ChipRestGap;
        double edge = expanded ? 0 : DeckMetrics.PillInset;
        return _settings.Side == DeckSide.Left ? new Thickness(edge, top, 0, 0) : new Thickness(0, top, edge, 0);
    }

    private CornerRadius ChipCorner(bool expanded)
    {
        if (!expanded) return new CornerRadius(DeckMetrics.ChipRestWidth / 2);
        return _settings.Side == DeckSide.Left ? new CornerRadius(0, 8, 8, 0) : new CornerRadius(8, 0, 0, 8);
    }

    // ================================================================ click / drag tabs

    private void TabStack_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedTab = FindTab(e.OriginalSource as DependencyObject);
        if (_pressedTab is null) return;

        _pressPoint = e.GetPosition(Root);
        _dragging = false;
        TabStack.CaptureMouse();
        e.Handled = true;
    }

    private void TabStack_MouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedTab is null || e.LeftButton != MouseButtonState.Pressed) return;

        double dy = e.GetPosition(Root).Y - _pressPoint.Y;
        if (!_dragging)
        {
            if (!_expanded || _tabs.Count < 2 || Math.Abs(dy) < DeckMetrics.DragThreshold) return;
            StartDrag();
        }
        UpdateDrag(dy);
    }

    private void TabStack_MouseUp(object sender, MouseButtonEventArgs e)
    {
        var tab = _pressedTab;
        if (tab is null) return;
        e.Handled = true;

        bool wasDragging = _dragging;
        _pressedTab = null;
        TabStack.ReleaseMouseCapture();

        if (wasDragging) FinishDrag();
        else OpenNote(tab.Note);   // a simple click opens the note
    }

    private void TabStack_LostCapture(object sender, MouseEventArgs e)
    {
        // Capture lost mid-drag (e.g. Alt+Tab): put everything back as it was.
        if (_dragging && _pressedTab is not null)
        {
            _pressedTab = null;
            _dragging = false;
            foreach (var tab in _tabs)
            {
                tab.ResetShift();
                Panel.SetZIndex(tab, 0);
            }
        }
    }

    private void StartDrag()
    {
        _dragging = true;
        _peekTimer.Stop();
        Card.Hide();
        Overflow.Hide();

        _dragFrom = _dragTo = _pressedTab!.Index;
        Panel.SetZIndex(_pressedTab, 100);   // the dragged tab floats above the others
    }

    private void UpdateDrag(double dy)
    {
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;

        // Keep the dragged tab within the stack.
        dy = Math.Clamp(dy, -_dragFrom * step, (_tabs.Count - 1 - _dragFrom) * step);
        _pressedTab!.Shift.BeginAnimation(TranslateTransform.YProperty, null);
        _pressedTab.Shift.Y = dy;

        int to = Math.Clamp((int)Math.Round(_dragFrom + dy / step), 0, _tabs.Count - 1);
        if (to == _dragTo) return;
        _dragTo = to;

        // The other tabs glide up or down to make room.
        for (int i = 0; i < _tabs.Count; i++)
        {
            if (i == _dragFrom) continue;
            double shift = 0;
            if (_dragFrom < _dragTo && i > _dragFrom && i <= _dragTo) shift = -step;
            if (_dragFrom > _dragTo && i >= _dragTo && i < _dragFrom) shift = step;
            _tabs[i].AnimateShift(shift);
        }
    }

    private void FinishDrag()
    {
        _dragging = false;
        foreach (var tab in _tabs) Panel.SetZIndex(tab, 0);

        if (_dragTo == _dragFrom)
        {
            foreach (var tab in _tabs) tab.AnimateShift(0);
            return;
        }

        // New order: the visible tabs as rearranged, then the hidden notes as they were.
        var ids = _tabs.Select(t => t.Note.Id).ToList();
        var moved = ids[_dragFrom];
        ids.RemoveAt(_dragFrom);
        ids.Insert(_dragTo, moved);
        ids.AddRange(_hidden.Select(n => n.Id));

        NotesReordered?.Invoke(ids);   // the app saves the order and calls ShowNotes
    }

    private static DeckTab? FindTab(DependencyObject? d)
    {
        while (d is not null && d is not DeckTab)
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as DeckTab;
    }

    // ================================================================ open notes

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
