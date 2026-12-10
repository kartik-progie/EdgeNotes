using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using EdgeNotes.Models;
using EdgeNotes.Text;
using EdgeNotes.Theme;
using ShapePath = System.Windows.Shapes.Path;

namespace EdgeNotes.Deck;

/// <summary>
/// The read-only peek card, sized and styled like Peeky Notes. It belongs to one
/// <see cref="DeckTab"/> and slides sideways out of the screen edge when that tab
/// is hovered, and back in when another tab is hovered or the deck closes.
/// </summary>
public partial class PeekCard : UserControl
{
    public const double CardWidth = 280;
    public const double CardHeight = 195;

    private const double BodyFontSize = 15.5;
    private const double LineHeight = 20;          // Peeky's tight line spacing
    private const double CircleSize = 10;
    private const int MaxLinesBuilt = 40;          // more can never be visible anyway

    private static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction EaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private DeckSide _side = DeckSide.Left;

    public PeekCard()
    {
        InitializeComponent();
        Width = CardWidth;
        Height = CardHeight;

        TitleText.FontFamily = AppFonts.Sans;
        TitleText.Foreground = Palette.TitleInk;
        EditedText.FontFamily = AppFonts.Sans;
        EditedText.Foreground = Palette.FooterInk;
        StripTitle.FontFamily = AppFonts.Sans;
        StripTitle.Foreground = Palette.LabelInk;

        Slide.X = HiddenX;
    }

    /// <summary>Fully hidden = pushed past the screen edge (the deck window clips it there).</summary>
    private double HiddenX => _side == DeckSide.Left ? -(CardWidth + 4) : CardWidth + 4;

    /// <summary>Mirrors the card for the left or right screen edge.</summary>
    public void SetSide(DeckSide side)
    {
        _side = side;
        bool left = side == DeckSide.Left;

        HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        // Square on the screen-edge side, rounded on the side facing the screen.
        Paper.CornerRadius = left ? new CornerRadius(0, 13, 13, 0) : new CornerRadius(13, 0, 0, 13);
        Strip.CornerRadius = Paper.CornerRadius;
        StripRotate.Angle = left ? -90 : 90;

        // The title strip is on the side facing the middle of the screen.
        Col0.Width = left ? new GridLength(1, GridUnitType.Star) : new GridLength(27);
        Col2.Width = left ? new GridLength(27) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(ContentGrid, left ? 0 : 2);
        Grid.SetColumn(Strip, left ? 2 : 0);
        ContentGrid.Margin = left ? new Thickness(16, 12, 10, 9) : new Thickness(10, 12, 16, 9);

        Slide.BeginAnimation(TranslateTransform.XProperty, null);
        Slide.X = HiddenX;
    }

    /// <summary>Slides out of the screen edge. The text fades in as it arrives (the paper stays solid).</summary>
    public void SlideOut(TimeSpan duration)
    {
        Slide.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(0, duration) { EasingFunction = EaseOut });
        ContentGrid.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.2, 1, duration) { EasingFunction = EaseOut });
    }

    /// <summary>Slides back into the screen edge; <paramref name="done"/> runs when it's gone.</summary>
    public void SlideIn(TimeSpan duration, Action? done = null)
    {
        var animation = new DoubleAnimation(HiddenX, duration) { EasingFunction = EaseIn };
        if (done is not null) animation.Completed += (_, _) => done();
        Slide.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    /// <summary>Jumps straight to hidden (no animation).</summary>
    public void HideNow()
    {
        Slide.BeginAnimation(TranslateTransform.XProperty, null);
        Slide.X = HiddenX;
    }

    /// <summary>Draws the card for a note (also used when the note changes).</summary>
    public void Render(Note note)
    {
        Paper.Background = Palette.PaperBrush(note.Color);
        Strip.Background = Palette.StripBrush(note.Color);
        Divider.Background = Palette.DividerBrush(note.Color);

        // No title? Then the first line of text acts as the title, so don't show it twice.
        bool hasTitle = !string.IsNullOrWhiteSpace(note.Title);
        TitleText.Text = note.Title.Trim();
        TitleText.Visibility = hasTitle ? Visibility.Visible : Visibility.Collapsed;
        StripTitle.Text = Tracking.Spaced(note.DisplayTitle.ToUpperInvariant());
        EditedText.Text = "edited " + RelativeTime.Short(note.EditedUtc);

        // Show only whole lines: the text area is exactly N lines tall.
        double fixedParts = ContentGrid.Margin.Top + ContentGrid.Margin.Bottom
                            + BodyClip.Margin.Top + EditedText.Height + 4
                            + (hasTitle ? TitleText.Height : 0);
        int lines = Math.Max(1, (int)((CardHeight - fixedParts) / LineHeight));
        BodyClip.Height = lines * LineHeight;

        BodyPanel.Children.Clear();
        var noteLines = NoteFormat.ParseLines(note.Body);

        if (noteLines.All(l => string.IsNullOrWhiteSpace(l.Text)))
        {
            var empty = MakeTextBlock();
            empty.Text = "Nothing here yet - click to write.";
            empty.Opacity = 0.45;
            BodyPanel.Children.Add(empty);
            return;
        }

        foreach (var line in noteLines.Take(MaxLinesBuilt))
            BodyPanel.Children.Add(BuildLine(line));
    }

    // ---------------------------------------------------------------- building lines

    private static FrameworkElement BuildLine(NoteLine line)
    {
        // A blank line takes one full line (keeps everything on the line grid).
        if (line.Kind == LineKind.Paragraph && string.IsNullOrWhiteSpace(line.Text) && line.Images is not { Count: > 0 })
            return new Border { Height = LineHeight };

        var row = new Grid { Margin = new Thickness(line.Indent * 16, 0, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        bool done = line.Kind == LineKind.Check && line.Checked;
        FrameworkElement? marker = line.Kind switch
        {
            LineKind.Check => done ? TickMark() : Circle(),
            LineKind.Bullet => Glyph("•"),
            LineKind.Numbered => Glyph($"{line.Number}."),
            _ => null,
        };
        if (marker is not null) row.Children.Add(marker);

        var text = MakeTextBlock();
        if (done) text.Foreground = Palette.DoneText;   // ticked: grey and crossed out
        foreach (var span in NoteFormat.ParseInline(line.Text))
            text.Inlines.Add(MakeRun(span, struckOut: done));

        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        if (line.Images is not { Count: > 0 }) return row;

        var stack = new StackPanel();
        if (!string.IsNullOrWhiteSpace(line.Text) || marker is not null) stack.Children.Add(row);

        var strip = new WrapPanel { Margin = new Thickness(line.Indent * 16 + (marker is not null ? 16 : 0), 2, 0, 2) };
        foreach (string file in line.Images)
        {
            if (Services.ImageStore.LoadBitmap(file, decodePixelWidth: 72) is not { } bmp) continue;
            strip.Children.Add(new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 4, 2),
                ClipToBounds = true,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0, 0, 0)),
                Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill },
            });
        }
        if (strip.Children.Count > 0) stack.Children.Add(strip);
        return stack;
    }

    private static TextBlock MakeTextBlock() => new()
    {
        FontFamily = AppFonts.Handwriting,
        FontSize = BodyFontSize,
        Foreground = Palette.Ink,
        TextWrapping = TextWrapping.Wrap,
        LineHeight = LineHeight,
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
        if (span.Underline || span.Link is not null)
        {
            var underline = span.Link is not null ? Palette.UnderlineLink
                : struckOut ? Palette.UnderlineDone
                : Palette.UnderlineInk;
            decorations.Add(underline);
        }
        if (span.Strike || struckOut) decorations.Add(TextDecorations.Strikethrough);
        if (decorations.Count > 0) run.TextDecorations = decorations;

        if (span.Link is not null) run.Foreground = Palette.LinkInk;
        if (span.Blackout)
        {
            run.Background = Brushes.Black;
            run.Foreground = Brushes.Black;
        }
        return run;
    }

    /// <summary>Small thin circle for an unticked checklist item.</summary>
    private static FrameworkElement Circle() => new Ellipse
    {
        Width = CircleSize,
        Height = CircleSize,
        Stroke = Palette.Ink,
        StrokeThickness = 1.1,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, (LineHeight - CircleSize) / 2 + 0.5, 7, 0),
    };

    /// <summary>Thin, light ✓ for a ticked checklist item.</summary>
    private static FrameworkElement TickMark() => new ShapePath
    {
        Data = Geometry.Parse("M1,5.6 L3.9,8.4 L9.2,2.2"),
        Width = CircleSize,
        Height = CircleSize,
        Stroke = Palette.TickInk,
        StrokeThickness = 1.2,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, (LineHeight - CircleSize) / 2 + 0.5, 7, 0),
    };

    /// <summary>Bullet dot or list number in front of a line.</summary>
    private static FrameworkElement Glyph(string glyph) => new TextBlock
    {
        Text = glyph,
        FontFamily = AppFonts.Handwriting,
        FontSize = BodyFontSize,
        Foreground = Palette.Ink,
        LineHeight = LineHeight,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        MinWidth = 10,
        Margin = new Thickness(0, 0, 6, 0),
    };
}
