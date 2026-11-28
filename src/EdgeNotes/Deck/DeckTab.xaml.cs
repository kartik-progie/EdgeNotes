using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using EdgeNotes.Models;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// All deck sizes in one place (WPF units = 1/96 inch, they scale with Windows DPI).
/// Tweak these to change the look of the deck.
/// </summary>
internal static class DeckMetrics
{
    // At rest: small pills, slightly away from the screen edge, with gaps.
    public const double PillWidth = 7;
    public const double PillHeight = 22;
    public const double PillInset = 10;   // distance from the screen edge
    public const double PillGap = 8;      // space between pills

    // Expanded: paper tabs touching the edge, overlapping like shingles.
    public const double TabWidth = 30;
    public const double TabHeight = 96;
    public const double TabOverlap = 10;  // how much each tab covers the one above
    public const double TabHoverWidth = 37; // a hovered tab slides out a bit further
    public const double TabCorner = 9;

    // The "+N" chip under the tabs (more notes than fit). At rest it's a tiny grey pill.
    public const double ChipRestWidth = 7;
    public const double ChipRestHeight = 10;
    public const double ChipRestGap = 8;
    public const double ChipWidth = 30;
    public const double ChipHeight = 22;
    public const double ChipGap = 6;

    // Dragging a tab further than this (in either direction) starts a reorder instead of a click.
    public const double DragThreshold = 6;

    // The round "+" button under the tabs.
    public const double PlusSize = 30;
    public const double PlusGap = 12;     // space between the last tab and "+"

    // Animation timing.
    public static readonly TimeSpan ExpandDuration = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan CollapseDuration = TimeSpan.FromMilliseconds(170);
    public static readonly TimeSpan StaggerPerTab = TimeSpan.FromMilliseconds(18);
}

/// <summary>
/// One note's tab in the deck. Knows how to animate between "pill" and "tab".
/// </summary>
public partial class DeckTab : UserControl
{
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    private int _index;   // position in the deck (0 = top)
    private DeckSide _side = DeckSide.Left;
    private bool _expanded;

    /// <summary>Raised when the mouse moves onto this tab.</summary>
    public event Action<DeckTab>? Hovered;


    public Note Note { get; }

    /// <summary>Vertical shift used while dragging tabs to reorder them.</summary>
    public TranslateTransform Shift { get; } = new();

    public DeckTab(Note note)
    {
        InitializeComponent();
        Note = note;

        TitleText.Foreground = Palette.SoftInk;
        TitleText.FontFamily = AppFonts.Sans;
        Refresh();

        RenderTransform = Shift;

        // Start in the "at rest" state with no animation.
        Paper.Width = DeckMetrics.PillWidth;
        Paper.Height = DeckMetrics.PillHeight;
        Margin = TargetMargin(expanded: false);

        Paper.MouseEnter += (_, _) =>
        {
            SetHover(true);
            Hovered?.Invoke(this);
        };
        Paper.MouseLeave += (_, _) => SetHover(false);

    }

    /// <summary>Position in the deck (0 = top). Changing it re-places the tab instantly.</summary>
    public int Index
    {
        get => _index;
        set
        {
            _index = value;
            BeginAnimation(MarginProperty, null);
            Margin = TargetMargin(_expanded);
        }
    }

    /// <summary>Re-reads the note's title and color (after a change).</summary>
    public void Refresh()
    {
        Paper.Background = Palette.PaperBrush(Note.Color);
        TitleText.Text = Note.DisplayTitle.ToUpperInvariant();
    }

    /// <summary>Mirrors the tab for the left or right screen edge.</summary>
    public void SetSide(DeckSide side)
    {
        _side = side;
        HorizontalAlignment = side == DeckSide.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        TitleRotate.Angle = side == DeckSide.Left ? -90 : 90;

        // Skip the animation: jump straight to the correct place for this side.
        BeginAnimation(MarginProperty, null);
        Margin = TargetMargin(_expanded);
        Paper.CornerRadius = TargetCorner(_expanded);
    }

    /// <summary>Grows into a tab (true) or shrinks back to a pill (false).</summary>
    public void Animate(bool expanded)
    {
        _expanded = expanded;

        // Lower tabs finish slightly later, which gives a soft "fanning out" feel.
        var duration = (expanded ? DeckMetrics.ExpandDuration : DeckMetrics.CollapseDuration)
                       + DeckMetrics.StaggerPerTab * _index;

        Paper.CornerRadius = TargetCorner(expanded);
        Paper.Cursor = expanded ? Cursors.Hand : null;

        AnimateTo(Paper, WidthProperty, expanded ? DeckMetrics.TabWidth : DeckMetrics.PillWidth, duration);
        AnimateTo(Paper, HeightProperty, expanded ? DeckMetrics.TabHeight : DeckMetrics.PillHeight, duration);
        AnimateTo(TitleText, OpacityProperty, expanded ? 1 : 0, expanded ? duration : TimeSpan.FromMilliseconds(80));
        AnimateTo(Shadow, DropShadowEffect.OpacityProperty, expanded ? 0.22 : 0, duration);

        var margin = new ThicknessAnimation(TargetMargin(expanded), new Duration(duration)) { EasingFunction = Ease };
        BeginAnimation(MarginProperty, margin);
    }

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

    /// <summary>While the deck is open, the tab under the mouse pokes out a little more.</summary>
    private void SetHover(bool hovering)
    {
        if (!_expanded) return;
        double width = hovering ? DeckMetrics.TabHoverWidth : DeckMetrics.TabWidth;
        AnimateTo(Paper, WidthProperty, width, TimeSpan.FromMilliseconds(140));
    }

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

        // Square on the screen-edge side, rounded on the side facing the screen.
        double r = DeckMetrics.TabCorner;
        return _side == DeckSide.Left
            ? new CornerRadius(0, r, r, 0)
            : new CornerRadius(r, 0, 0, r);
    }

    /// <summary>Animates a number property from its current value (so interrupted animations stay smooth).</summary>
    private static void AnimateTo(IAnimatable target, DependencyProperty property, double to, TimeSpan duration)
    {
        var animation = new DoubleAnimation(to, new Duration(duration)) { EasingFunction = Ease };
        target.BeginAnimation(property, animation);
    }
}
