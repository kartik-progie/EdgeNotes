using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using EdgeNotes.Theme;
using WinForms = System.Windows.Forms;

namespace EdgeNotes.Deck;

/// <summary>
/// The deck window on the screen edge. It positions itself, keeps one
/// <see cref="DeckTab"/> per visible note, expands/collapses on hover, pulls the
/// hovered tab's peek card out of the edge (Peeky-style: the card takes the tab's
/// place and the tabs below move down), lets you drag tabs to reorder them, and
/// shows a "+N" chip for notes that don't fit. When nothing is happening it does
/// no work at all (timers only run briefly after the mouse moves).
/// </summary>
public partial class DeckWindow : Window
{
    private readonly AppSettings _settings;
    private readonly List<DeckTab> _tabs = [];
    private List<Note> _hidden = [];   // notes that don't fit (behind the "+N" chip)

    // Alpha 1/255: invisible, but Windows still delivers mouse events (instead of click-through).
    private static readonly SolidColorBrush HoverHitBrush = CreateHoverHitBrush();

    private static SolidColorBrush CreateHoverHitBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        brush.Freeze();
        return brush;
    }

    // Small delay before collapsing, so a mouse that slips off for a moment doesn't close the deck.
    private readonly DispatcherTimer _collapseTimer;

    // Tiny delay when switching between cards, so sweeping across tabs doesn't flicker.
    // (The first card after opening the deck comes out immediately.)
    private readonly DispatcherTimer _switchTimer;
    private DeckTab? _pendingTab;
    private bool _pendingChip;

    private bool _expanded;
    private DeckTab? _openTab;   // the tab whose card is out
    private int _cardZ;          // monotonic z-index so incoming cards slide over outgoing ones

    // Drag-to-reorder state.
    private DeckTab? _pressedTab;
    private Point _pressPoint;
    private bool _dragging;
    private int _dragFrom;
    private int _dragTo;

    // Ctrl+drag moves the whole deck up/down the screen edge.
    private readonly TranslateTransform _deckShift = new();
    private bool _movingDeck;
    private double _moveStartOffset;

    // When the deck is opened from the keyboard (Ctrl+Alt+A / L) the mouse isn't on it,
    // so it closes by itself after a while unless you move the mouse onto it.
    private readonly DispatcherTimer _keyboardHoldTimer;

    /// <summary>Raised when the "+" button is clicked.</summary>
    public event Action? NewNoteRequested;

    /// <summary>Raised when a tab or its card is clicked (open that note).</summary>
    public event Action<Note>? NoteClicked;

    /// <summary>Raised after tabs are dragged into a new order: all deck note ids, top to bottom.</summary>
    public event Action<IReadOnlyList<Guid>>? NotesReordered;

    /// <summary>Raised when a note in the "+N" list is clicked.</summary>
    public event Action<Note>? OverflowNoteClicked;

    /// <summary>Raised after Ctrl+drag moved the deck: new position, 0 = top .. 1 = bottom.</summary>
    public event Action<double>? DeckMoved;

    public DeckWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        Rail.Background = Palette.Rail;
        Rail.BorderBrush = Palette.RailBorder;
        Rail.BorderThickness = new Thickness(1);
        ChipText.FontFamily = AppFonts.Sans;
        DeckArea.RenderTransform = _deckShift;
        ApplyTheme();

        // Peeky closes almost as soon as the mouse leaves; this short delay just
        // ignores a mouse that flicks off the edge for a split second.
        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _collapseTimer.Tick += (_, _) => CollapseIfMouseGone();

        _switchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _switchTimer.Tick += (_, _) => ShowPending();

        _keyboardHoldTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _keyboardHoldTimer.Tick += (_, _) =>
        {
            _keyboardHoldTimer.Stop();
            CollapseIfMouseGone();
        };

        // Re-assert HWND_TOPMOST periodically so fullscreen/Chromium apps don't bury the deck.
        var topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        topmostTimer.Tick += (_, _) =>
        {
            if (IsVisible)
                NativeMethods.BringToTopmost(new WindowInteropHelper(this).Handle);
        };
        topmostTimer.Start();

        // Re-glue to the edge when the screen layout or taskbar changes.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreenChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Root.SizeChanged += (_, _) => ApplyVerticalOffset();

        ApplySide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // No taskbar button, no Alt+Tab entry, and clicking doesn't steal focus.
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeToolWindow(hwnd, noActivate: true);

        // Now that the window exists, place it precisely (handles per-monitor scaling).
        PositionOnScreen();
    }

    /// <summary>Colours for the "+" button (white with a dark cross, like Peeky, in both themes).</summary>
    public void ApplyTheme()
    {
        PlusButton.Background = Palette.PlusBackground;
        PlusGlyph.Stroke = Palette.PlusInk;
    }

    /// <summary>The Windows device name of the screen the deck is on (for the fullscreen check).</summary>
    public string CurrentMonitor => FindScreen().DeviceName;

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
                tab.CardClicked += t => OpenNote(t.Note);
                tab.SetSide(_settings.Side);
            }

            tab!.Index = i;
            tab.ResetShift();
            tab.Refresh();   // also refreshes its card if it's out
            _tabs.Add(tab);
            TabStack.Children.Add(tab);

            // A note added while the deck is open grows straight into a tab.
            if (isNew && _expanded) tab.Animate(true);
        }

        // The open card's note was removed / completed: forget it.
        if (_openTab is not null && !_tabs.Contains(_openTab))
        {
            _openTab.CloseCard(instant: true);
            _openTab = null;
        }
        foreach (var oldTab in existing.Values)
        {
            if (!_tabs.Contains(oldTab))
                CardLayer.Children.Remove(oldTab.EnsureCard());
        }

        // "+N" chip and the empty-deck placeholder.
        OverflowChip.Visibility = _hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChipText.Text = $"+{_hidden.Count}";
        EmptyPill.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Overflow.CurrentList == MoreNotesTitle)
        {
            if (_hidden.Count == 0) Overflow.Hide();
            else ShowOverflow();
        }
        ApplyVerticalOffset();   // the deck's height may have changed
    }

    /// <summary>Pulls out a note's card, if the deck is open and the note has a tab.</summary>
    public void PeekNote(Guid noteId)
    {
        var tab = _tabs.FirstOrDefault(t => t.Note.Id == noteId);
        if (tab is not null && _expanded) OpenCard(tab);
    }

    // ================================================================ edge / position

    /// <summary>Moves the deck to the left or right edge (from settings) and mirrors everything.</summary>
    public void ApplySide()
    {
        bool left = _settings.Side == DeckSide.Left;
        var align = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        double pad = DeckMetrics.RailPadding;
        DeckArea.HorizontalAlignment = align;
        // The bottom padding reaches down to the "+" button, so moving onto it never
        // passes through a gap (which would start closing the deck).
        DeckArea.Padding = left ? new Thickness(0, 16 - pad, 12, 22 - pad) : new Thickness(12, 16 - pad, 0, 22 - pad);
        Rail.HorizontalAlignment = align;
        Rail.Width = DeckMetrics.RailWidth;
        Rail.CornerRadius = new CornerRadius(DeckMetrics.RailWidth / 2);
        Rail.Margin = left ? new Thickness(DeckMetrics.RailInset, 0, 0, 0) : new Thickness(0, 0, DeckMetrics.RailInset, 0);
        Column.Margin = new Thickness(0, pad, 0, pad);
        Column.HorizontalAlignment = align;
        TabStack.HorizontalAlignment = align;
        OverflowChip.HorizontalAlignment = align;
        EmptyPill.HorizontalAlignment = align;
        EmptyPill.Margin = left ? new Thickness(DeckMetrics.PillInset, 0, 0, 0) : new Thickness(0, 0, DeckMetrics.PillInset, 0);
        PlusButton.HorizontalAlignment = align;
        double plusZoneHeight = DeckMetrics.PlusGap + DeckMetrics.PlusSize + 12;
        PlusZone.Height = plusZoneHeight;
        PlusZone.Margin = left ? new Thickness(0, 0, -12, -plusZoneHeight) : new Thickness(-12, 0, 0, -plusZoneHeight);
        PlusButton.Margin = left ? new Thickness(1, DeckMetrics.PlusGap, 0, 0) : new Thickness(0, DeckMetrics.PlusGap, 1, 0);

        OverflowChip.BeginAnimation(MarginProperty, null);
        OverflowChip.Margin = ChipMargin(_expanded);
        OverflowChip.CornerRadius = ChipCorner(_expanded);

        CloseOpenCard(instant: true);
        foreach (var tab in _tabs) tab.SetSide(_settings.Side);
        Overflow.Hide();
        Overflow.SetSide(_settings.Side);

        PositionOnScreen();
    }

    /// <summary>The chosen screen, or the main screen if it isn't connected right now.</summary>
    private WinForms.Screen FindScreen() =>
        WinForms.Screen.AllScreens.FirstOrDefault(s =>
            string.Equals(s.DeviceName, _settings.Monitor, StringComparison.OrdinalIgnoreCase))
        ?? WinForms.Screen.PrimaryScreen
        ?? WinForms.Screen.AllScreens[0];

    /// <summary>
    /// Places the window against the chosen edge of the chosen screen's work area
    /// (the screen minus the taskbar), full height. Works in real pixels because
    /// each monitor can have its own scaling (100%, 150%...).
    /// </summary>
    public void PositionOnScreen()
    {
        var work = FindScreen().WorkingArea;   // real pixels
        double scale = NativeMethods.ScaleAt(work.Left + work.Width / 2, work.Top + work.Height / 2);
        int width = (int)Math.Round(Width * scale);
        int x = _settings.Side == DeckSide.Left ? work.Left : work.Right - width;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            // Window not created yet: a close-enough first placement in WPF units.
            Left = x / scale;
            Top = work.Top / scale;
            Height = work.Height / scale;
            return;
        }

        // First move onto the screen (WPF then adapts to that screen's scaling),
        // then set the exact size and position.
        NativeMethods.MoveWindowPixels(hwnd, x, work.Top, width, work.Height);
        Height = work.Height / scale;
        NativeMethods.MoveWindowPixels(hwnd, x, work.Top, width, work.Height);
        ApplyVerticalOffset();
    }

    // ================================================================ vertical position

    /// <summary>
    /// Shifts the deck up/down from the middle according to settings (0 = top, 1 = bottom),
    /// never so far that the open deck would run off the screen.
    /// </summary>
    private void ApplyVerticalOffset()
    {
        double height = Root.ActualHeight;
        if (height <= 0) return;
        _deckShift.Y = ClampOffset((_settings.VerticalPosition - 0.5) * height);
    }

    private double ClampOffset(double offset)
    {
        double room = Math.Max(0, (Root.ActualHeight - ExpandedAreaHeight()) / 2 - 8);
        return Math.Clamp(offset, -room, room);
    }

    /// <summary>Height of the hover area when fully open with a card out, including "+" below it.</summary>
    private double ExpandedAreaHeight()
    {
        double column = ExpandedLayout(withCard: true).StackHeight;
        if (_tabs.Count == 0) column = EmptyPill.Height;
        if (_hidden.Count > 0) column += DeckMetrics.ChipGap + DeckMetrics.ChipHeight;
        return column + DeckArea.Padding.Top + DeckArea.Padding.Bottom + DeckMetrics.PlusGap + DeckMetrics.PlusSize;
    }

    /// <summary>
    /// Where the tab stack sits once fully expanded (computed, so it's right even while
    /// tabs are still growing). Returns its top edge and height in window units.
    /// </summary>
    private (double StackTop, double StackHeight) ExpandedLayout(bool withCard)
    {
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;
        double stackHeight = _tabs.Count == 0 ? 0 : DeckMetrics.TabHeight + (_tabs.Count - 1) * step;
        if (withCard && _tabs.Count > 0) stackHeight += PeekCard.CardHeight - DeckMetrics.TabHeight;

        double columnHeight = stackHeight;
        if (_hidden.Count > 0) columnHeight += DeckMetrics.ChipGap + DeckMetrics.ChipHeight;
        if (_tabs.Count == 0) columnHeight += EmptyPill.Height;

        double pad = DeckMetrics.RailPadding;
        double areaHeight = columnHeight + pad * 2 + DeckArea.Padding.Top + DeckArea.Padding.Bottom;
        double stackTop = (Root.ActualHeight - areaHeight) / 2 + DeckArea.Padding.Top + pad + _deckShift.Y;
        return (stackTop, stackHeight);
    }

    // ================================================================ lists opened from the keyboard

    /// <summary>
    /// Ctrl+Alt+A / Ctrl+Alt+L: opens the deck and slides out a list of notes,
    /// even though the mouse isn't on the deck. It closes by itself after a few
    /// seconds unless you move the mouse onto it.
    /// </summary>
    public void OpenList(string title, IReadOnlyList<Note> notes, Func<Note, DateTime> timeOf, Action<Note> onPick, string rowHint)
    {
        if (!IsVisible) Show();
        SetExpanded(true);
        _switchTimer.Stop();
        CloseOpenCard();

        double center = Root.ActualHeight / 2 + _deckShift.Y;
        Overflow.Show(title, notes, center, Root.ActualHeight, timeOf, note =>
        {
            Overflow.Hide();
            onPick(note);
        }, rowHint);

        _keyboardHoldTimer.Stop();
        _keyboardHoldTimer.Start();
    }

    // ================================================================ hover logic

    // The "hover zone" is the deck area (tabs + the card that's out) plus the note list.
    // Entering any of them keeps the deck open; leaving all of them (for 300ms) closes it.
    private void Zone_MouseEnter(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        bool wasExpanded = _expanded;
        SetExpanded(true);

        // Open the closest pill's card on the exact same tick as tab expansion
        // so tabs + card unfold together (Peeky-style), even if the cursor
        // entered via DeckArea's padding before hitting a pill.
        if (!wasExpanded && _openTab is null && _tabs.Count > 0 && ReferenceEquals(sender, DeckArea) && !OverflowChip.IsMouseOver)
        {
            var hovered = _tabs.FirstOrDefault(t => t.IsMouseOver) ?? ClosestTab(e.GetPosition(TabStack).Y);
            if (hovered is not null) OpenCard(hovered);
        }
    }

    private DeckTab? ClosestTab(double yInStack)
    {
        DeckTab? best = null;
        double bestDist = double.MaxValue;
        foreach (var tab in _tabs)
        {
            double mid = tab.TranslatePoint(new Point(0, tab.ActualHeight / 2), TabStack).Y;
            double dist = Math.Abs(mid - yInStack);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = tab;
            }
        }
        return best;
    }

    private void Zone_MouseLeave(object sender, MouseEventArgs e)
    {
        _collapseTimer.Stop();
        _collapseTimer.Start();
    }

    private void CollapseIfMouseGone()
    {
        _collapseTimer.Stop();
        if (_dragging || _movingDeck || DeckArea.IsMouseOver || CardLayer.IsMouseOver || Overflow.IsMouseOver) return;
        if (_keyboardHoldTimer.IsEnabled) return;   // opened from the keyboard: wait for its timer
        _keyboardHoldTimer.Stop();

        _switchTimer.Stop();
        FadeClose();
    }

    /// <summary>
    /// Closes the deck the way Peeky Notes does: the whole open deck (tabs, card,
    /// "+", list) quickly fades out as one piece, while the pills and rail smoothly
    /// fade in underneath — a true crossfade with no bright-pill pop-through.
    /// </summary>
    private void FadeClose()
    {
        if (!_expanded) return;

        // Half-resolution snapshot (96 dpi): 4x less work than full sharpness on a
        // high-DPI screen, and no one can see the softness during a 0.1 s fade.
        int width = (int)Math.Ceiling(Root.ActualWidth);
        int height = (int)Math.Ceiling(Root.ActualHeight);
        if (width > 0 && height > 0)
        {
            var snapshot = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            snapshot.Render(Root);
            snapshot.Freeze();
            Ghost.BeginAnimation(OpacityProperty, null);
            Ghost.Source = snapshot;
            Ghost.Opacity = 1;
        }

        // Underneath the snapshot, jump straight back to the resting pills — but keep
        // them invisible so they don't shine through the fading ghost.
        CloseOpenCard(instant: true);
        Overflow.HideNow();
        SetExpanded(false, instant: true);

        // Hide pills/rail while the crossfade runs; they'll fade in below.
        foreach (var tab in _tabs) tab.Opacity = 0;
        Rail.Opacity = 0;

        var ghostDuration = TimeSpan.FromMilliseconds(120);
        var pillDuration = TimeSpan.FromMilliseconds(120);
        var pillDelay = TimeSpan.FromMilliseconds(45);
        var fadeEase = new QuadraticEase();

        var ghostFade = new DoubleAnimation(0, ghostDuration) { EasingFunction = fadeEase };
        ghostFade.Completed += (_, _) => ClearGhost();

        // Start fading only once the snapshot has actually been drawn on screen,
        // otherwise a quick fade could finish before its first frame appears.
        EventHandler? startFade = null;
        startFade = (_, _) =>
        {
            CompositionTarget.Rendering -= startFade;
            Dispatcher.BeginInvoke(() =>
            {
                if (Ghost.Source is not null)
                {
                    // Ghost fades out first; pills/rail fade in slightly after so it
                    // doesn't look like the open card is dropping down into the pills.
                    Ghost.BeginAnimation(OpacityProperty, ghostFade);
                    var pillFade = new DoubleAnimation(0, 1, pillDuration)
                    {
                        BeginTime = pillDelay,
                        EasingFunction = fadeEase,
                    };
                    foreach (var tab in _tabs)
                        tab.BeginAnimation(OpacityProperty, pillFade);
                    Rail.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, pillDuration)
                    {
                        BeginTime = pillDelay,
                        EasingFunction = fadeEase,
                    });
                }
            }, DispatcherPriority.Background);
        };
        CompositionTarget.Rendering += startFade;
    }

    /// <summary>Drops the closing snapshot (frees its memory).</summary>
    private void ClearGhost()
    {
        Ghost.BeginAnimation(OpacityProperty, null);
        Ghost.Opacity = 0;
        Ghost.Source = null;
    }

    private void OnTabHovered(DeckTab tab)
    {
        if (_dragging || _movingDeck) return;
        _pendingTab = tab;
        _pendingChip = false;
        _switchTimer.Stop();

        if (_openTab is null)
        {
            // Opening the deck (or the first card): right away, together with the tabs.
            if (_expanded) OpenCard(tab);
        }
        else
        {
            _switchTimer.Start();
        }
    }

    private void Chip_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_dragging) return;
        _pendingTab = null;
        _pendingChip = true;
        _switchTimer.Stop();
        _switchTimer.Start();
    }

    private void Chip_Click(object sender, MouseButtonEventArgs e) => ShowOverflow();

    private void ShowPending()
    {
        _switchTimer.Stop();
        if (_dragging || _movingDeck || !_expanded) return;

        if (_pendingChip)
        {
            _pendingChip = false;
            if (OverflowChip.IsMouseOver) ShowOverflow();
            return;
        }

        var tab = _pendingTab;
        _pendingTab = null;
        if (tab is not null && tab.IsMouseOver) OpenCard(tab);   // only if the mouse is still there
    }

    /// <summary>Pulls out this tab's card purely horizontally at its fixed Y; the previously open card slides back into the edge.</summary>
    private void OpenCard(DeckTab tab)
    {
        Overflow.Hide();
        if (_openTab == tab && tab.IsOpen) return;

        var card = tab.EnsureCard();
        if (!CardLayer.Children.Contains(card)) CardLayer.Children.Add(card);

        var (stackTop, _) = ExpandedLayout(withCard: true);
        double step = DeckMetrics.TabHeight - DeckMetrics.TabOverlap;
        double cardTop = stackTop + tab.Index * step;
        double cardLeft = _settings.Side == DeckSide.Left
            ? 0
            : (Root.ActualWidth > 0 ? Root.ActualWidth : Width) - PeekCard.CardWidth;

        Canvas.SetLeft(card, cardLeft);
        Canvas.SetTop(card, cardTop);
        Panel.SetZIndex(card, ++_cardZ);

        // Immediately clear any older cards still sliding out from an earlier rapid switch
        // so at most one outgoing card and one incoming card ever animate at once.
        foreach (var t in _tabs)
        {
            if (t != tab && t != _openTab) t.SnapCardVisualClosed();
        }

        if (_openTab is not null && _openTab != tab && _openTab.IsOpen)
        {
            _openTab.CloseCard();
            tab.OpenCard();
        }
        else
        {
            tab.OpenCard();
        }
        _openTab = tab;
    }

    private void CloseOpenCard(bool instant = false)
    {
        _openTab?.CloseCard(instant);
        _openTab = null;
    }

    private const string MoreNotesTitle = "More notes";

    private void ShowOverflow()
    {
        if (_hidden.Count == 0) return;
        CloseOpenCard();
        var (stackTop, stackHeight) = ExpandedLayout(withCard: false);
        double chipCenter = stackTop + stackHeight + DeckMetrics.ChipGap + DeckMetrics.ChipHeight / 2;
        Overflow.Show(MoreNotesTitle, _hidden, chipCenter, Root.ActualHeight, n => n.EditedUtc, note =>
        {
            Overflow.Hide();
            OverflowNoteClicked?.Invoke(note);
        }, "Open (moves it to the top of the deck)");
    }

    private void SetExpanded(bool expand, bool instant = false)
    {
        if (_expanded == expand) return;
        _expanded = expand;

        // Re-opening while the close fade is still running: drop the fading snapshot
        // and ensure tabs are immediately at full opacity.
        if (expand)
        {
            if (Ghost.Source is not null) ClearGhost();
            foreach (var tab in _tabs)
            {
                tab.BeginAnimation(OpacityProperty, null);
                tab.Opacity = 1;
            }
        }

        if (instant)
        {
            foreach (var tab in _tabs) tab.Animate(expand, instant: true);
            SetChipNow(expand);
            Rail.BeginAnimation(OpacityProperty, null);
            Rail.Opacity = expand ? 0 : 1;
            PlusZone.IsHitTestVisible = expand;
            PlusZone.Background = expand ? HoverHitBrush : null;
            PlusButton.IsHitTestVisible = expand;
            PlusButton.BeginAnimation(OpacityProperty, null);
            PlusButton.Opacity = expand ? 1 : 0;
            return;
        }

        foreach (var tab in _tabs) tab.Animate(expand);
        AnimateChip(expand);

        // The faint capsule fades away as the paper tabs appear, and comes back at rest.
        Rail.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expand ? 0 : 1, TimeSpan.FromMilliseconds(expand ? 100 : 220)));

        // "+" fades in near the end of the open animation once tabs settle at their final Y.
        PlusZone.IsHitTestVisible = expand;
        PlusZone.Background = expand ? HoverHitBrush : null;
        PlusButton.IsHitTestVisible = expand;
        var plusAnim = expand
            ? new DoubleAnimation(1, TimeSpan.FromMilliseconds(90)) { BeginTime = TimeSpan.FromMilliseconds(70) }
            : new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        PlusButton.BeginAnimation(OpacityProperty, plusAnim);
    }

    // ================================================================ "+N" chip

    private void AnimateChip(bool expanded)
    {
        var duration = expanded ? DeckMetrics.ExpandDuration : DeckMetrics.CollapseDuration;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        OverflowChip.CornerRadius = ChipCorner(expanded);
        OverflowChip.BeginAnimation(WidthProperty,
            new DoubleAnimation(expanded ? DeckMetrics.ChipWidth : DeckMetrics.ChipRestWidth, duration) { EasingFunction = ease });
        OverflowChip.BeginAnimation(HeightProperty,
            new DoubleAnimation(expanded ? DeckMetrics.ChipHeight : DeckMetrics.ChipRestHeight, duration) { EasingFunction = ease });
        OverflowChip.BeginAnimation(MarginProperty,
            new ThicknessAnimation(ChipMargin(expanded), duration) { EasingFunction = ease });
        ChipText.BeginAnimation(OpacityProperty,
            new DoubleAnimation(expanded ? 1 : 0, TimeSpan.FromMilliseconds(expanded ? 160 : 80)));
    }

    private void SetChipNow(bool expanded)
    {
        OverflowChip.CornerRadius = ChipCorner(expanded);
        OverflowChip.BeginAnimation(WidthProperty, null);
        OverflowChip.Width = expanded ? DeckMetrics.ChipWidth : DeckMetrics.ChipRestWidth;
        OverflowChip.BeginAnimation(HeightProperty, null);
        OverflowChip.Height = expanded ? DeckMetrics.ChipHeight : DeckMetrics.ChipRestHeight;
        OverflowChip.BeginAnimation(MarginProperty, null);
        OverflowChip.Margin = ChipMargin(expanded);
        ChipText.BeginAnimation(OpacityProperty, null);
        ChipText.Opacity = expanded ? 1 : 0;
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
        return _settings.Side == DeckSide.Left ? new CornerRadius(0, 11, 11, 0) : new CornerRadius(11, 0, 0, 11);
    }

    // ================================================================ click / drag tabs (and their cards)

    private void TabStack_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedTab = FindTab(e.OriginalSource as DependencyObject);
        if (_pressedTab is null) return;

        _pressPoint = e.GetPosition(Root);
        _dragging = false;

        // Ctrl + drag = move the whole deck up/down instead of reordering.
        _movingDeck = Keyboard.Modifiers == ModifierKeys.Control;
        _moveStartOffset = _deckShift.Y;
        if (_movingDeck)
        {
            _switchTimer.Stop();
            CloseOpenCard(instant: true);
            Overflow.Hide();
        }

        TabStack.CaptureMouse();
        e.Handled = true;
    }

    private void TabStack_MouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedTab is null || e.LeftButton != MouseButtonState.Pressed) return;

        double dy = e.GetPosition(Root).Y - _pressPoint.Y;
        if (_movingDeck)
        {
            _deckShift.Y = ClampOffset(_moveStartOffset + dy);
            return;
        }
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
        bool wasMovingDeck = _movingDeck;
        _pressedTab = null;
        _movingDeck = false;
        TabStack.ReleaseMouseCapture();

        if (wasMovingDeck)
        {
            // Save where the deck now sits: 0 = top .. 1 = bottom.
            double height = Root.ActualHeight;
            if (height > 0) DeckMoved?.Invoke(Math.Clamp(0.5 + _deckShift.Y / height, 0, 1));
        }
        else if (wasDragging) FinishDrag();
        else OpenNote(tab.Note);   // a simple click opens the note
    }

    private void TabStack_LostCapture(object sender, MouseEventArgs e)
    {
        // Capture lost mid-drag (e.g. Alt+Tab): put everything back as it was.
        if (_movingDeck && _pressedTab is not null)
        {
            _pressedTab = null;
            _movingDeck = false;
            ApplyVerticalOffset();
        }
        if (_dragging && _pressedTab is not null)
        {
            _pressedTab = null;
            _dragging = false;
            foreach (var tab in _tabs)
            {
                tab.ResetShift();
                Panel.SetZIndex(tab, tab.RestZIndex);
            }
        }
    }

    private void StartDrag()
    {
        _dragging = true;
        _switchTimer.Stop();
        CloseOpenCard(instant: true);   // drag the plain tab, not the card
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
        foreach (var tab in _tabs) Panel.SetZIndex(tab, tab.RestZIndex);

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

    private void OpenNote(Note note)
    {
        // Fade the deck straight back to pills so the other tabs don't jump/re-center
        // when opening a note into the editor.
        _switchTimer.Stop();
        FadeClose();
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

#if DEBUG
    /// <summary>Developer demo (no mouse needed): open the deck and pull out a tab's card.</summary>
    public void DebugOpen(int index)
    {
        SetExpanded(true);
        if (index >= 0 && index < _tabs.Count) OpenCard(_tabs[index]);
    }

    /// <summary>Developer demo: close the deck the normal way.</summary>
    public void DebugClose() => FadeClose();
#endif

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
