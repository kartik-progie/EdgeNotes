using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using EdgeNotes.Text;
using EdgeNotes.Theme;
using ShapePath = System.Windows.Shapes.Path;

namespace EdgeNotes.Editor;

/// <summary>
/// The little thing at the start of a list line in the editor:
/// a checkbox circle, a bullet dot, or a number. It lives inside the text
/// (as an InlineUIContainer) and also remembers the line's kind and indent,
/// so the document itself is the single source of truth.
/// </summary>
public sealed class LineMarker : Border
{
    private const double CheckSize = 15;

    private bool _checked;
    private int _number = 1;

    public LineMarker(LineKind kind, bool isChecked = false, int indent = 0)
    {
        Kind = kind;
        _checked = isChecked;
        Indent = indent;

        // Transparent (not null) background so the whole marker is clickable.
        Background = Brushes.Transparent;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Width = kind switch
        {
            LineKind.Check => 26,
            LineKind.Numbered => 28,
            _ => 20,
        };
        Cursor = kind == LineKind.Check ? Cursors.Hand : Cursors.IBeam;
        Focusable = false;

        UpdateVisual();
    }

    public LineKind Kind { get; }

    /// <summary>Nesting level, 0-4 (2 spaces per level in the saved text).</summary>
    public int Indent { get; set; }

    /// <summary>Ticked? (checklist lines only)</summary>
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            UpdateVisual();
        }
    }

    /// <summary>The number shown on numbered lines (worked out by NoteDocument.Normalize).</summary>
    public int Number
    {
        get => _number;
        set
        {
            if (_number == value) return;
            _number = value;
            UpdateVisual();
        }
    }

    private void UpdateVisual()
    {
        Child = Kind switch
        {
            LineKind.Check => _checked ? CheckedCircle() : EmptyCircle(),
            LineKind.Numbered => Label($"{_number}."),
            _ => Label("•"),
        };
    }

    /// <summary>Unticked: an empty pencil circle.</summary>
    private static FrameworkElement EmptyCircle() => new Ellipse
    {
        Width = CheckSize,
        Height = CheckSize,
        Stroke = Palette.Ink,
        StrokeThickness = 1.4,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// <summary>Ticked: a filled dark circle with a light check mark, slightly faded.</summary>
    private static FrameworkElement CheckedCircle()
    {
        var grid = new Grid
        {
            Width = CheckSize,
            Height = CheckSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            Opacity = 0.75,
        };
        grid.Children.Add(new Ellipse { Fill = Palette.Ink });
        grid.Children.Add(new ShapePath
        {
            Data = Geometry.Parse("M4,7.8 L6.6,10.3 L11.2,4.9"),
            Stroke = Brushes.White,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        });
        return grid;
    }

    /// <summary>Bullet or number. Font and size are inherited from the note text.</summary>
    private static FrameworkElement Label(string text) => new TextBlock
    {
        Text = text,
        Foreground = Palette.Ink,
        HorizontalAlignment = HorizontalAlignment.Left,
    };
}
