using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using EdgeNotes.Models;
using EdgeNotes.Text;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// A small list card that slides out beside the deck. Used for:
///   • "More notes"      - hover the "+N" chip (notes that don't fit on the deck)
///   • "All notes"       - Ctrl+Alt+A
///   • "Completed notes" - Ctrl+Alt+L (click one to put it back on the deck)
/// </summary>
public sealed class OverflowCard : Border
{
    public const double CardWidth = 300;
    private const double RowHeight = 38;
    private const double TuckUnderTabs = 6;

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private readonly TranslateTransform _slide = new();
    private readonly TextBlock _header;
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroller;
    private DeckSide _side = DeckSide.Left;

    public bool IsShown { get; private set; }

    /// <summary>What the card is currently listing (e.g. "More notes").</summary>
    public string? CurrentList { get; private set; }

    public OverflowCard()
    {
        Width = CardWidth;
        VerticalAlignment = VerticalAlignment.Top;
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(8, 10, 8, 10);
        Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.28 };
        RenderTransform = _slide;

        _header = new TextBlock
        {
            FontFamily = AppFonts.Sans,
            FontSize = 12,
            Opacity = 0.6,
            Margin = new Thickness(10, 0, 0, 4),
        };
        _scroller = new ScrollViewer
        {
            Content = _rows,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        var layout = new DockPanel();
        DockPanel.SetDock(_header, Dock.Top);
        layout.Children.Add(_header);
        layout.Children.Add(_scroller);
        Child = layout;

        Opacity = 0;
        IsHitTestVisible = false;
        SetSide(DeckSide.Left);
    }

    private double HiddenX
    {
        get
        {
            double distance = CardWidth + DeckMetrics.TabWidth + 40;
            return _side == DeckSide.Left ? -distance : distance;
        }
    }

    public void SetSide(DeckSide side)
    {
        _side = side;
        bool left = side == DeckSide.Left;
        double offset = DeckMetrics.TabWidth - TuckUnderTabs;
        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Margin = left ? new Thickness(offset, 0, 0, 0) : new Thickness(0, 0, offset, 0);
        if (!IsShown)
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _slide.X = HiddenX;
        }
    }

    /// <summary>
    /// Slides out a list of notes, centred on <paramref name="centerY"/>.
    /// <paramref name="timeOf"/> picks which date to show ("edited" or "completed");
    /// <paramref name="onPick"/> runs when a note is clicked.
    /// </summary>
    public void Show(string title, IReadOnlyList<Note> notes, double centerY, double windowHeight,
                     Func<Note, DateTime> timeOf, Action<Note> onPick, string rowHint)
    {
        CurrentList = title;
        Background = Palette.ListBackground;
        _header.Foreground = Palette.ListInk;
        _header.Text = notes.Count == 0 ? $"{title} - none yet" : title;

        _rows.Children.Clear();
        foreach (var note in notes) _rows.Children.Add(BuildRow(note, timeOf(note), onPick, rowHint));

        // Long lists scroll instead of running off the screen.
        double maxListHeight = Math.Max(RowHeight * 3, windowHeight - 120);
        _scroller.MaxHeight = maxListHeight;
        double height = Padding.Top + Padding.Bottom + 22 + Math.Min(notes.Count * RowHeight, maxListHeight);
        double top = Math.Max(8, Math.Min(centerY - height / 2, windowHeight - height - 8));

        bool wasShown = IsShown;
        IsShown = true;
        IsHitTestVisible = true;

        if (!wasShown)
        {
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            _slide.Y = top;
            Animate(_slide, TranslateTransform.XProperty, 0, 230, EaseOut);
        }
        else
        {
            Animate(_slide, TranslateTransform.YProperty, top, 180, EaseOut);
            Animate(_slide, TranslateTransform.XProperty, 0, 180, EaseOut);
        }
        Animate(this, OpacityProperty, 1, 150, EaseOut);
    }

    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;
        CurrentList = null;
        IsHitTestVisible = false;
        Animate(_slide, TranslateTransform.XProperty, HiddenX, 190, EaseIn);
        Animate(this, OpacityProperty, 0, 200, EaseIn);
    }

    /// <summary>Hides immediately, no animation (the deck's close fade covers it).</summary>
    public void HideNow()
    {
        IsShown = false;
        CurrentList = null;
        IsHitTestVisible = false;
        _slide.BeginAnimation(TranslateTransform.XProperty, null);
        _slide.X = HiddenX;
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
    }

    /// <summary>One line: color dot, title, "3d".</summary>
    private static FrameworkElement BuildRow(Note note, DateTime time, Action<Note> onPick, string hint)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new Ellipse
        {
            Width = 11,
            Height = 11,
            Fill = Palette.PaperBrush(note.Color),
            Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
            StrokeThickness = 1,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = note.DisplayTitle,
            FontFamily = AppFonts.Sans,
            FontSize = 13.5,
            Foreground = Palette.ListInk,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var when = new TextBlock
        {
            Text = RelativeTime.Short(time),
            FontFamily = AppFonts.Sans,
            FontSize = 11.5,
            Foreground = Palette.ListInk,
            Opacity = 0.5,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(when, 2);
        grid.Children.Add(dot);
        grid.Children.Add(title);
        grid.Children.Add(when);

        var row = new Border
        {
            Height = RowHeight,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Child = grid,
            ToolTip = hint,
        };
        row.MouseEnter += (_, _) => row.Background = Palette.ListHover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) => onPick(note);
        return row;
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction ease) =>
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
}
