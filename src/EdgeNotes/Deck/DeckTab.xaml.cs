using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using EdgeNotes.Models;
using EdgeNotes.Text;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// All deck sizes and timings in one place (WPF units = 1/96 inch, they scale with
/// Windows DPI). Sizes are matched to Peeky Notes, measured from your recording.
/// </summary>
internal static class DeckMetrics
{
    // At rest: chunky pastel capsules (Peeky: 10 x 20), slightly away from the edge.
    public const double PillWidth = 10;
    public const double PillHeight = 20;
    public const double PillInset = 10;   // distance from the screen edge
    public const double PillGap = 8;      // space between pills

    // The faint capsule behind the pills at rest.
    public const double RailWidth = 22;
    public const double RailInset = 4;
    public const double RailPadding = 6;  // above the first / below the last pill

    // Deck open: paper tabs touching the edge, stepped wider down the stack (Peeky-style).
    public const double TabWidth = 30;
    public const double TabBaseWidth = 26;
    public const double TabWidthStep = 2.2;
    public const double TabHeight = 70;
    public const double TabOverlap = 7;   // light overlap matching Peeky (no clipped letters)
    public const double TabCorner = 11;   // flat edge near screen before curving (not a full semicircle)
    public const double TabShadowOpacity = 0.09; // soft junction shade where a lower tab overlaps the one above

    public static double TabWidthFor(int index) => TabBaseWidth + Math.Min(index, 4) * TabWidthStep;

    // The "+N" chip under the tabs (more notes than fit). At rest it's a tiny grey pill.
    public const double ChipRestWidth = 10;
    public const double ChipRestHeight = 10;
    public const double ChipRestGap = 8;
    public const double ChipWidth = 30;
    public const double ChipHeight = 22;
    public const double ChipGap = 6;

    // Dragging a tab further than this (in either direction) starts a reorder instead of a click.
    public const double DragThreshold = 6;

    // The round white "+" button under the tabs.
    public const double PlusSize = 28;
    public const double PlusGap = 18;     // space between the deck and "+"

    // Animation timing (opening is quick, like Peeky; closing unchanged for now).
    public static readonly TimeSpan ExpandDuration = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan CollapseDuration = TimeSpan.FromMilliseconds(170);
    public static readonly TimeSpan StaggerPerTab = TimeSpan.FromMilliseconds(10);
    // Opening stays 150 ms; closing is noticeably faster (85 ms) so rapid switches
    // zip old cards away cleanly without lingering behind the next card.
    public static readonly TimeSpan CardOpenDuration = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan CardCloseDuration = TimeSpan.FromMilliseconds(85);
}

/// <summary>
/// One note in the deck: pill at rest, tab when the deck is open, and - when
/// hovered - its peek card pulled out of the screen edge in the tab's place.
/// </summary>
public partial class DeckTab : UserControl
{
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private readonly SolidColorBrush _paperBrush = new();   // light paper (pill at rest + tucked edge)
    private readonly SolidColorBrush _stripBrush = new();   // deeper shade on the tab's title strip
    private PeekCard? _card;                                // created the first time it's needed
    private int _index;                                     // position in the deck (0 = top)
    private DeckSide _side = DeckSide.Left;
    private bool _expanded;

    /// <summary>Raised when the mouse moves onto this tab (or pill).</summary>
    public event Action<DeckTab>? Hovered;

    /// <summary>Raised when this tab's peek card is clicked.</summary>
    public event Action<DeckTab>? CardClicked;

    public Note Note { get; }

    /// <summary>True while this tab's peek card is out.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Vertical shift used while dragging tabs to reorder them.</summary>
    public TranslateTransform Shift { get; } = new();

    public DeckTab(Note note)
    {
        InitializeComponent();
        Note = note;

        Paper.Background = _paperBrush;
        Strip.Background = _stripBrush;
        TitleText.Foreground = Palette.LabelInk;
        TitleText.FontFamily = AppFonts.Sans;
        CardHost.Width = PeekCard.CardWidth;
        RenderTransform = Shift;

        // Start in the "at rest" state with no animation.
        Paper.Width = DeckMetrics.PillWidth;
        Paper.Height = DeckMetrics.PillHeight;
        Margin = TargetMargin(expanded: false);
        Refresh();

        Paper.MouseEnter += (_, _) => Hovered?.Invoke(this);
    }

    /// <summary>Position in the deck (0 = top). Changing it re-places the tab instantly.</summary>
    public int Index
    {
        get => _index;
        set
        {
            _index = value;
            Panel.SetZIndex(this, RestZIndex);
            Strip.Padding = new Thickness(0, 6, 0, 6);
            BeginAnimation(MarginProperty, null);
            Margin = TargetMargin(_expanded);
        }
    }

    /// <summary>Lower tabs sit in front of upper tabs (matching Peeky's stepped stack).</summary>
    public int RestZIndex => _index;

    /// <summary>Re-reads the note's title and colour (after a change).</summary>
    public void Refresh()
    {
        _paperBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _paperBrush.Color = Palette.Paper(Note.Color);
        _stripBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        _stripBrush.Color = Palette.Deep(Note.Color);
        TabDivider.Stroke = Palette.DividerBrush(Note.Color);
        TitleText.Text = Tracking.Spaced(Note.DisplayTitle.ToUpperInvariant());
        _card?.Render(Note);
    }

    /// <summary>Mirrors the tab (and its card) for the left or right screen edge.</summary>
    public void SetSide(DeckSide side)
    {
        _side = side;
        bool left = side == DeckSide.Left;
        var align = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        HorizontalAlignment = align;
        Paper.HorizontalAlignment = align;
        CardHost.HorizontalAlignment = align;
        TabCol0.Width = left ? new GridLength(1, GridUnitType.Star) : new GridLength(25);
        TabCol2.Width = left ? new GridLength(25) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(Strip, left ? 2 : 0);
        TitleRotate.Angle = left ? -90 : 90;
        _card?.SetSide(side);

        // Skip the animation: jump straight to the correct place for this side.
        BeginAnimation(MarginProperty, null);
        Margin = TargetMargin(_expanded);
        var corner = TargetCorner(_expanded);
        Paper.CornerRadius = corner;
        Strip.CornerRadius = corner;
    }

    // ================================================================ pill <-> tab

    /// <summary>
    /// Grows into a tab (true) or shrinks back to a pill (false).
    /// <paramref name="instant"/> jumps straight there (used when the deck closes:
    /// the open deck fades away on top while the pills are already in place underneath).
    /// </summary>
    public void Animate(bool expanded, bool instant = false)
    {
        _expanded = expanded;
        var corner = TargetCorner(expanded);
        double tabWidth = DeckMetrics.TabWidthFor(_index);
        if (instant)
        {
            if (!expanded)
            {
                SnapCardVisualClosed();
                CardHost.BeginAnimation(HeightProperty, null);
                CardHost.Height = 0;
                CardHost.Visibility = Visibility.Collapsed;
                Panel.SetZIndex(this, RestZIndex);
            }
            Paper.CornerRadius = corner;
            Strip.CornerRadius = corner;
            SetNow(Paper, WidthProperty, expanded ? tabWidth : DeckMetrics.PillWidth);
            SetNow(Paper, HeightProperty, expanded ? DeckMetrics.TabHeight : DeckMetrics.PillHeight);
            SetNow(Strip, OpacityProperty, expanded ? 1 : 0);
            SetNow(TabDivider, OpacityProperty, expanded ? 1 : 0);
            SetNow(TitleText, OpacityProperty, expanded ? 1 : 0);
            Shadow.BeginAnimation(DropShadowEffect.OpacityProperty, null);
            Shadow.Opacity = expanded ? DeckMetrics.TabShadowOpacity : 0;
            _paperBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            _paperBrush.Color = Palette.Paper(Note.Color);
            BeginAnimation(MarginProperty, null);
            Margin = TargetMargin(expanded);
            return;
        }

        // Lower tabs finish slightly later, which gives a soft "fanning out" feel.
        var duration = (expanded ? DeckMetrics.ExpandDuration : DeckMetrics.CollapseDuration)
                       + DeckMetrics.StaggerPerTab * _index;

        Paper.CornerRadius = corner;
        Strip.CornerRadius = corner;

        AnimateTo(Paper, WidthProperty, expanded ? tabWidth : DeckMetrics.PillWidth, duration);
        AnimateTo(Paper, HeightProperty, expanded ? DeckMetrics.TabHeight : DeckMetrics.PillHeight, duration);
        var fadeDur = expanded ? duration : TimeSpan.FromMilliseconds(80);
        AnimateTo(Strip, OpacityProperty, expanded ? 1 : 0, fadeDur);
        AnimateTo(TabDivider, OpacityProperty, expanded ? 1 : 0, fadeDur);
        AnimateTo(TitleText, OpacityProperty, expanded ? 1 : 0, fadeDur);
        AnimateTo(Shadow, DropShadowEffect.OpacityProperty, expanded ? DeckMetrics.TabShadowOpacity : 0, duration);

        var margin = new ThicknessAnimation(TargetMargin(expanded), new Duration(duration)) { EasingFunction = Ease };
        BeginAnimation(MarginProperty, margin);
    }

    // ================================================================ the peek card

    /// <summary>Creates (if needed) and returns this tab's peek card.</summary>
    public PeekCard EnsureCard()
    {
        if (_card is null)
        {
            _card = new PeekCard();
            _card.SetSide(_side);
            _card.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                CardClicked?.Invoke(this);
            };
        }
        return _card;
    }

    /// <summary>
    /// Pulls the peek card out of the screen edge horizontally at its fixed Y while
    /// this tab's slot reserves the card's height so the tabs below stay framed around it.
    /// </summary>
    public void OpenCard()
    {
        EnsureCard();
        if (IsOpen) return;
        IsOpen = true;

        _card!.Render(Note);
        _card.IsHitTestVisible = true;
        _card.Visibility = Visibility.Visible;
        Panel.SetZIndex(this, 50);   // the tab sits above neighbours
        CardHost.Visibility = Visibility.Visible;

        double from = Math.Max(CardHost.ActualHeight, DeckMetrics.TabHeight);
        // Linear easing for height so paired open+close heights sum to a constant
        // (eliminates vertical jump during card switches).
        CardHost.BeginAnimation(HeightProperty,
            new DoubleAnimation(from, PeekCard.CardHeight, DeckMetrics.CardOpenDuration));
        _card.SlideOut(DeckMetrics.CardOpenDuration);
    }

    /// <summary>Slides the card back into the edge; the slot shrinks back to a tab.</summary>
    public void CloseCard(bool instant = false)
    {
        if (!IsOpen || _card is null) return;
        IsOpen = false;
        _card.IsHitTestVisible = false;

        if (instant)
        {
            _card.HideNow();
            _card.Visibility = Visibility.Collapsed;
            CardHost.BeginAnimation(HeightProperty, null);
            CardHost.Height = 0;
            CardHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(this, RestZIndex);
            return;
        }

        // Keep CardHost spacer at CardOpenDuration (150 ms) so paired swaps never jiggle
        // neighboring tabs, while the card itself zips back in faster (CardCloseDuration).
        var shrink = new DoubleAnimation(DeckMetrics.TabHeight, DeckMetrics.CardOpenDuration);
        shrink.Completed += (_, _) =>
        {
            if (IsOpen) return;
            CardHost.BeginAnimation(HeightProperty, null);
            CardHost.Height = 0;
            CardHost.Visibility = Visibility.Collapsed;
            Panel.SetZIndex(this, RestZIndex);
        };
        CardHost.BeginAnimation(HeightProperty, shrink);
        _card.SlideIn(DeckMetrics.CardCloseDuration, () =>
        {
            if (IsOpen) return;   // re-opened meanwhile
            _card.Visibility = Visibility.Collapsed;
        });
    }

    /// <summary>Immediately hides any still-closing card visual (used during rapid sweeps).</summary>
    public void SnapCardVisualClosed()
    {
        if (IsOpen || _card is null) return;
        _card.HideNow();
        _card.Visibility = Visibility.Collapsed;
    }

    // ================================================================ drag-to-reorder helpers

    /// <summary>Glides the tab up/down to make room while another tab is dragged.</summary>
    public void AnimateShift(double y) =>
        Shift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y, TimeSpan.FromMilliseconds(140)) { EasingFunction = Ease });

    /// <summary>Puts the tab back in its normal place (no animation).</summary>
    public void ResetShift()
    {
        Shift.BeginAnimation(TranslateTransform.YProperty, null);
        Shift.Y = 0;
    }

    // ================================================================ helpers

    private Thickness TargetMargin(bool expanded)
    {
        // The first tab has no gap/overlap above it.
        double top = _index == 0 ? 0 : (expanded ? -DeckMetrics.TabOverlap : DeckMetrics.PillGap);
        double edge = expanded ? 0 : DeckMetrics.PillInset;

        return _side == DeckSide.Left
            ? new Thickness(edge, top, 0, 0)
            : new Thickness(0, top, edge, 0);
    }

    private CornerRadius TargetCorner(bool expanded)
    {
        if (!expanded) return new CornerRadius(DeckMetrics.PillWidth / 2);

        // Square on the screen-edge side, fully rounded (stadium) on the side facing the screen.
        double r = DeckMetrics.TabCorner;
        return _side == DeckSide.Left
            ? new CornerRadius(0, r, r, 0)
            : new CornerRadius(r, 0, 0, r);
    }

    /// <summary>Stops any animation on a property and sets it straight away.</summary>
    private static void SetNow(UIElement target, DependencyProperty property, double value)
    {
        target.BeginAnimation(property, null);
        target.SetValue(property, value);
    }

    /// <summary>Animates a number property from its current value (so interrupted animations stay smooth).</summary>
    private static void AnimateTo(IAnimatable target, DependencyProperty property, double to, TimeSpan duration)
    {
        var animation = new DoubleAnimation(to, new Duration(duration)) { EasingFunction = Ease };
        target.BeginAnimation(property, animation);
    }
}
