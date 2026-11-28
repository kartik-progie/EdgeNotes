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
/// The small list that slides out when you hover the "+N" chip: the notes that
/// don't fit on the deck. Clicking one brings it to the top of the deck and opens it.
/// </summary>
public sealed class OverflowCard : Border
{
    public const double CardWidth = 300;
    private const double RowHeight = 38;
    private const double TuckUnderTabs = 6;

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };
    private static readonly Brush RowHover = Frozen(new SolidColorBrush(Color.FromArgb(0x12, 0, 0, 0)));

    private readonly TranslateTransform _slide = new();
    private readonly StackPanel _rows = new();
    private DeckSide _side = DeckSide.Left;

    /// <summary>Raised when a note in the list is clicked.</summary>
    public event Action<Note>? NotePicked;

    public bool IsShown { get; private set; }

    public OverflowCard()
    {
        Width = CardWidth;
        VerticalAlignment = VerticalAlignment.Top;
        Background = Frozen(new SolidColorBrush(Color.FromRgb(0xFB, 0xF8, 0xF1)));
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(8, 10, 8, 10);
        Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Direction = 270, Opacity = 0.28 };
        RenderTransform = _slide;
        Cursor = System.Windows.Input.Cursors.Hand;

        var header = new TextBlock
        {
            Text = "More notes",
            FontFamily = AppFonts.Sans,
            FontSize = 12,
            Foreground = Palette.Ink,
            Opacity = 0.55,
            Margin = new Thickness(10, 0, 0, 4),
        };
        Child = new StackPanel { Children = { header, _rows } };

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

    /// <summary>Slides out next to the chip, centred on <paramref name="centerY"/>.</summary>
    public void Show(IReadOnlyList<Note> notes, double centerY, double windowHeight)
    {
        _rows.Children.Clear();
        foreach (var note in notes) _rows.Children.Add(BuildRow(note));

        double height = Padding.Top + Padding.Bottom + 22 + notes.Count * RowHeight;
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
        IsHitTestVisible = false;
        Animate(_slide, TranslateTransform.XProperty, HiddenX, 190, EaseIn);
        Animate(this, OpacityProperty, 0, 200, EaseIn);
    }

    /// <summary>One line: color dot, title, "edited 3d".</summary>
    private FrameworkElement BuildRow(Note note)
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
            Stroke = Frozen(new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0))),
            StrokeThickness = 1,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = note.DisplayTitle,
            FontFamily = AppFonts.Sans,
            FontSize = 13.5,
            Foreground = Palette.Ink,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var edited = new TextBlock
        {
            Text = RelativeTime.Short(note.EditedUtc),
            FontFamily = AppFonts.Sans,
            FontSize = 11.5,
            Foreground = Palette.Ink,
            Opacity = 0.5,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(edited, 2);
        grid.Children.Add(dot);
        grid.Children.Add(title);
        grid.Children.Add(edited);

        var row = new Border
        {
            Height = RowHeight,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Child = grid,
            ToolTip = "Open (moves it to the top of the deck)",
        };
        row.MouseEnter += (_, _) => row.Background = RowHover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) => NotePicked?.Invoke(note);
        return row;
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction ease) =>
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
