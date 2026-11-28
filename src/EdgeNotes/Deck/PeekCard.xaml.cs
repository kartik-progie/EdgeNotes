using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;
using EdgeNotes.Models;
using EdgeNotes.Text;
using EdgeNotes.Theme;

namespace EdgeNotes.Deck;

/// <summary>
/// The read-only "peek" card. Slides out from the screen edge, follows the
/// hovered tab up and down, and slides back in when the deck closes.
/// </summary>
public partial class PeekCard : UserControl
{
    public const double CardWidth = 400;
    public const double CardHeight = 290;

    private const double BodyFontSize = 17;
    private const double BodyLineHeight = 27;
    private const int MaxLinesShown = 30;   // more would be clipped anyway

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private DeckSide _side = DeckSide.Left;

    public PeekCard()
    {
        InitializeComponent();
        Width = CardWidth;
        Height = CardHeight;

        TitleText.FontFamily = AppFonts.Sans;
        TitleText.Foreground = Palette.Ink;
        EditedText.FontFamily = AppFonts.Sans;
        EditedText.Foreground = Palette.Ink;
        StripTitle.FontFamily = AppFonts.Sans;
        StripTitle.Foreground = Palette.SoftInk;

        // Start hidden, tucked behind the screen edge.
        Opacity = 0;
        IsHitTestVisible = false;
        Slide.X = HiddenX;
    }

    /// <summary>The note currently on the card (null before the first peek).</summary>
    public Note? Note { get; private set; }

    /// <summary>True while the card is out (or sliding out).</summary>
    public bool IsShown { get; private set; }

    /// <summary>How far the card tucks under the tab column, so it looks like it comes from behind the stack.</summary>
    private const double TuckUnderTabs = 6;

    /// <summary>Fully hidden = pushed past the screen edge (the window clips it there).</summary>
    private double HiddenX
    {
        get
        {
            double distance = CardWidth + DeckMetrics.TabWidth + 40;
            return _side == DeckSide.Left ? -distance : distance;
        }
    }

    /// <summary>Mirrors the card for the left or right screen edge.</summary>
    public void SetSide(DeckSide side)
    {
        _side = side;
        bool left = side == DeckSide.Left;

        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        // Sit just beyond the tab column, a little tucked underneath it.
        double offset = DeckMetrics.TabWidth - TuckUnderTabs;
        Margin = left ? new Thickness(offset, 0, 0, 0) : new Thickness(0, 0, offset, 0);

        Paper.CornerRadius = new CornerRadius(14);
        Strip.CornerRadius = left ? new CornerRadius(0, 14, 14, 0) : new CornerRadius(14, 0, 0, 14);
        StripRotate.Angle = left ? -90 : 90;

        // The title strip is always on the side facing the middle of the screen.
        Col0.Width = left ? new GridLength(1, GridUnitType.Star) : new GridLength(30);
        Col1.Width = left ? new GridLength(30) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(ContentGrid, left ? 0 : 1);
        Grid.SetColumn(Strip, left ? 1 : 0);
        ContentGrid.Margin = left ? new Thickness(22, 18, 14, 14) : new Thickness(14, 18, 22, 14);

        if (!IsShown)
        {
            Slide.BeginAnimation(TranslateTransform.XProperty, null);
            Slide.X = HiddenX;
        }
    }

    /// <summary>Slides the card out (or moves it) to show a note at vertical position <paramref name="top"/>.</summary>
    public void Show(Note note, double top)
    {
        bool wasShown = IsShown;
        bool otherNote = Note?.Id != note.Id;

        IsShown = true;
        IsHitTestVisible = true;
        Note = note;
        Render(note);

        if (!wasShown)
        {
            // Fresh peek: jump to the right height, then slide out of the edge.
            Slide.BeginAnimation(TranslateTransform.YProperty, null);
            Slide.Y = top;
            Animate(Slide, TranslateTransform.XProperty, 0, 240, EaseOut);
            Animate(this, OpacityProperty, 1, 150, EaseOut);
        }
        else
        {
            // Already out: glide to the new tab and give the content a soft refresh.
            Animate(Slide, TranslateTransform.YProperty, top, 190, EaseOut);
            Animate(Slide, TranslateTransform.XProperty, 0, 190, EaseOut);
            Animate(this, OpacityProperty, 1, 120, EaseOut);
            if (otherNote)
            {
                ContentGrid.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = EaseOut });
            }
        }
    }

    /// <summary>Slides the card back into the screen edge.</summary>
    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;
        IsHitTestVisible = false;
        Animate(Slide, TranslateTransform.XProperty, HiddenX, 190, EaseIn);
        Animate(this, OpacityProperty, 0, 200, EaseIn);
    }

    /// <summary>Redraws the card for a note (also used when the note changes).</summary>
    public void Render(Note note)
    {
        Paper.Background = Palette.PaperBrush(note.Color);
        Strip.Background = Palette.StripBrush(note.Color);

        // No title? Then the first line of text acts as the title, so don't show it twice.
        bool hasTitle = !string.IsNullOrWhiteSpace(note.Title);
        TitleText.Text = note.Title.Trim();
        TitleText.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;
        StripTitle.Text = note.DisplayTitle.ToUpperInvariant();
        EditedText.Text = "edited " + RelativeTime.Short(note.EditedUtc);

        BodyPanel.Children.Clear();
        var lines = NoteFormat.ParseLines(note.Body);

        if (lines.All(l => string.IsNullOrWhiteSpace(l.Text)))
        {
            var empty = MakeTextBlock();
            empty.Text = "Nothing here yet - click to write.";
            empty.Opacity = 0.45;
            BodyPanel.Children.Add(empty);
            return;
        }

        foreach (var line in lines.Take(MaxLinesShown))
            BodyPanel.Children.Add(BuildLine(line));
    }

    // ---------------------------------------------------------------- building lines

    private static FrameworkElement BuildLine(NoteLine line)
    {
        // Blank line = small gap.
        if (line.Kind == LineKind.Paragraph && string.IsNullOrWhiteSpace(line.Text))
            return new Border { Height = 8 };

        var row = new Grid { Margin = new Thickness(line.Indent * 18, 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        FrameworkElement? marker = line.Kind switch
        {
            LineKind.Check => line.Checked ? CheckMark() : Circle(),
            LineKind.Bullet => Glyph("•"),
            LineKind.Numbered => Glyph($"{line.Number}."),
            _ => null,
        };
        if (marker is not null) row.Children.Add(marker);

        var text = MakeTextBlock();
        foreach (var span in NoteFormat.ParseInline(line.Text))
            text.Inlines.Add(MakeRun(span, struckOut: line.Kind == LineKind.Check && line.Checked));

        // Ticked items are faded and crossed out.
        if (line.Kind == LineKind.Check && line.Checked)
        {
            text.Opacity = 0.5;
            if (marker is not null) marker.Opacity = 0.5;
        }

        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    private static TextBlock MakeTextBlock() => new()
    {
        FontFamily = AppFonts.Handwriting,
        FontSize = BodyFontSize,
        Foreground = Palette.Ink,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = BodyLineHeight,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };

    private static Run MakeRun(TextSpan span, bool struckOut)
    {
        var run = new Run(span.Text)
        {
            FontWeight = span.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = span.Italic ? FontStyles.Italic : FontStyles.Normal,
        };

        var decorations = new TextDecorationCollection();
        if (span.Underline || span.Link is not null) decorations.Add(TextDecorations.Underline);
        if (span.Strike || struckOut) decorations.Add(TextDecorations.Strikethrough);
        if (decorations.Count > 0) run.TextDecorations = decorations;

        if (span.Link is not null) run.Foreground = Palette.LinkInk;
        return run;
    }

    /// <summary>Empty circle for an unticked checklist item.</summary>
    private static FrameworkElement Circle() => new Ellipse
    {
        Width = 12,
        Height = 12,
        Stroke = Palette.Ink,
        StrokeThickness = 1.3,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, (BodyLineHeight - 12) / 2, 9, 0),
    };

    /// <summary>Small check mark for a ticked checklist item.</summary>
    private static FrameworkElement CheckMark() => new ShapePath
    {
        Data = Geometry.Parse("M1,6.5 L4.5,10 L11,2.5"),
        Width = 12,
        Height = 12,
        Stroke = Palette.Ink,
        StrokeThickness = 1.6,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, (BodyLineHeight - 12) / 2, 9, 0),
    };

    /// <summary>Bullet dot or list number in front of a line.</summary>
    private static FrameworkElement Glyph(string glyph) => new TextBlock
    {
        Text = glyph,
        FontFamily = AppFonts.Handwriting,
        FontSize = BodyFontSize,
        Foreground = Palette.Ink,
        LineHeight = BodyLineHeight,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        MinWidth = 12,
        Margin = new Thickness(0, 0, 7, 0),
    };

    private static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction ease) =>
        target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
}
