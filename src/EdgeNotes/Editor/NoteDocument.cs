using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using EdgeNotes.Text;
using EdgeNotes.Theme;

namespace EdgeNotes.Editor;

/// <summary>
/// Converts between the editor's rich text (a WPF FlowDocument) and the
/// Markdown-style text saved in notes.json, and keeps list lines tidy.
///
/// The document model is simple on purpose: every line is one Paragraph.
/// A list line starts with a <see cref="LineMarker"/> (checkbox / bullet / number)
/// and uses a hanging indent so wrapped text lines up after the marker.
/// </summary>
public static partial class NoteDocument
{
    private const double IndentStep = 22;
    private const int MaxIndent = 4;

    [GeneratedRegex(@"^(\s*)([-*•]|\d{1,4}[.)])( )")]
    private static partial Regex LooksLikeListStart();

    // ================================================================ setup

    /// <summary>Applies the handwriting look to a document.</summary>
    public static void Setup(FlowDocument doc, double fontSize)
    {
        doc.PagePadding = new Thickness(0);
        doc.FontFamily = AppFonts.Handwriting;
        doc.Foreground = Palette.Ink;
        doc.TextAlignment = TextAlignment.Left;
        SetFontSize(doc, fontSize);
    }

    /// <summary>Changes the text size; line spacing follows it.</summary>
    public static void SetFontSize(FlowDocument doc, double fontSize)
    {
        doc.FontSize = fontSize;
        doc.LineHeight = Math.Round(fontSize * 1.55);
        doc.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
    }

    // ================================================================ text -> document

    /// <summary>Fills the document from a note body.</summary>
    public static void Load(FlowDocument doc, string body)
    {
        doc.Blocks.Clear();

        var lines = NoteFormat.ParseLines(body);
        if (lines.Count == 0) lines.Add(new NoteLine(LineKind.Paragraph, ""));

        foreach (var line in lines)
        {
            var paragraph = new Paragraph();
            foreach (var span in NoteFormat.ParseInline(line.Text))
                paragraph.Inlines.Add(MakeInline(span));

            if (line.Kind != LineKind.Paragraph)
                SetMarker(paragraph, new LineMarker(line.Kind, line.Checked, Math.Min(line.Indent, MaxIndent)));

            if (line.Images is { Count: > 0 })
            {
                foreach (string file in line.Images)
                    AttachImage(paragraph, file);
            }

            doc.Blocks.Add(paragraph);
        }
        Normalize(doc);
    }

    private static Inline MakeInline(TextSpan span)
    {
        var run = new Run(span.Text);
        if (span.Bold) run.FontWeight = FontWeights.Bold;
        if (span.Italic) run.FontStyle = FontStyles.Italic;

        var decorations = new TextDecorationCollection();
        if (span.Underline) decorations.Add(Palette.UnderlineInk);
        if (span.Strike) decorations.Add(TextDecorations.Strikethrough[0]);
        if (decorations.Count > 0) run.TextDecorations = decorations;

        Inline result = span.Link is not null && Uri.TryCreate(span.Link, UriKind.Absolute, out var uri)
            ? MakeHyperlink(new Hyperlink(run), uri)
            : run;
        if (span.Blackout)
        {
            result.Background = Brushes.Black;
            result.Foreground = Brushes.Black;
        }
        return result;
    }

    /// <summary>Gives a link the note's link color and a hint.</summary>
    public static Hyperlink MakeHyperlink(Hyperlink link, Uri uri)
    {
        link.NavigateUri = uri;
        link.Foreground = Palette.LinkInk;
        link.TextDecorations = new TextDecorationCollection { Palette.UnderlineLink };
        link.ToolTip = "Ctrl+click to open";
        return link;
    }

    // ================================================================ document -> text

    /// <summary>Turns the document back into Markdown-style text for saving.</summary>
    public static string Save(FlowDocument doc)
    {
        var lines = new List<string>();
        foreach (var block in doc.Blocks.ToList())
        {
            lines.Add(block is Paragraph p
                ? ParagraphToLine(p)
                : new TextRange(block.ContentStart, block.ContentEnd).Text.Trim());
        }

        // Drop empty lines at the end.
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1])) lines.RemoveAt(lines.Count - 1);
        return string.Join("\n", lines);
    }

    private static string ParagraphToLine(Paragraph p)
    {
        var marker = MarkerOf(p);
        string text = InlinesToMarkdown(p);

        if (marker is null)
        {
            // A normal line that happens to start with "- " or "1. " must not turn
            // into a list when loaded again, so escape that first symbol.
            var m = LooksLikeListStart().Match(text);
            if (m.Success)
            {
                int at = m.Groups[2].Index + (char.IsDigit(text[m.Groups[2].Index]) ? m.Groups[2].Length - 1 : 0);
                text = text.Insert(at, "\\");
            }
            return text + ImagesToMarkdown(p);
        }

        string indent = new(' ', marker.Indent * 2);
        string prefix = marker.Kind switch
        {
            LineKind.Check => marker.Checked ? "- [x] " : "- [ ] ",
            LineKind.Numbered => $"{marker.Number}. ",
            _ => "- ",
        };
        return indent + prefix + text + ImagesToMarkdown(p);
    }

    private static string ImagesToMarkdown(Paragraph p)
    {
        if (ImageStripOf(p) is not { Files.Count: > 0 } strip) return "";
        return string.Concat(strip.Files.Select(f => $"![img]({f})"));
    }

    /// <summary>Formatting of one piece of text.</summary>
    private readonly record struct Format(bool Bold, bool Italic, bool Underline, bool Strike, string? Link, bool Blackout);

    private static string InlinesToMarkdown(Paragraph p)
    {
        // 1) Collect every piece of text with its formatting.
        var pieces = new List<(string Text, Format Format)>();
        void Walk(InlineCollection inlines)
        {
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case Run run:
                        pieces.Add((run.Text, FormatOf(run, p)));
                        break;
                    case Span span: // Bold, Italic, Underline, Hyperlink are all Spans
                        Walk(span.Inlines);
                        break;
                    case LineBreak lb:
                        if (lb.NextInline is not InlineUIContainer { Child: ImageStrip })
                            pieces.Add((" ", default));
                        break;
                    // InlineUIContainer (the marker) has no text.
                }
            }
        }
        Walk(p.Inlines);

        // 2) Join neighbours with identical formatting.
        var merged = new List<(string Text, Format Format)>();
        foreach (var piece in pieces.Where(x => x.Text.Length > 0))
        {
            if (merged.Count > 0 && merged[^1].Format == piece.Format)
                merged[^1] = (merged[^1].Text + piece.Text, piece.Format);
            else
                merged.Add(piece);
        }

        // 3) Write it out, adding a mark only where the formatting changes.
        var sb = new StringBuilder();
        var current = new Format();
        foreach (var (text, format) in merged)
        {
            sb.Append(Transition(current, format));
            current = format with { Link = null };

            string escaped = Escape(text);
            sb.Append(format.Link is null ? escaped : $"[{escaped}]({EscapeUrl(format.Link)})");
        }
        sb.Append(Transition(current, new Format()));
        return sb.ToString();
    }

    /// <summary>The marks needed to go from one formatting to another.</summary>
    private static string Transition(Format from, Format to)
    {
        var sb = new StringBuilder();
        if (from.Blackout != to.Blackout) sb.Append(to.Blackout ? "<blk>" : "</blk>");
        if (from.Strike != to.Strike) sb.Append("~~");
        if (from.Underline != to.Underline) sb.Append(to.Underline ? "<u>" : "</u>");
        if (from.Bold != to.Bold) sb.Append("**");
        if (from.Italic != to.Italic) sb.Append('*');
        return sb.ToString();
    }

    /// <summary>Works out a run's formatting by looking at it and the elements around it.</summary>
    private static Format FormatOf(Run run, Paragraph paragraph)
    {
        bool bold = run.FontWeight.ToOpenTypeWeight() >= 600;
        bool italic = run.FontStyle != FontStyles.Normal;
        bool underline = false, strike = false, blackout = false;
        string? link = null;

        // Walk up to the paragraph. (The paragraph's own strikethrough is how ticked
        // checklist lines look - that's not text formatting, so we stop before it.)
        for (DependencyObject? d = run; d is not null && d != paragraph; d = (d as TextElement)?.Parent)
        {
            if (d is TextElement { Background: SolidColorBrush { Color: { A: 255, R: 0, G: 0, B: 0 } } })
                blackout = true;
            if (d is Hyperlink h)
            {
                link = h.NavigateUri?.ToString();
                continue; // a link's own underline is just how links look
            }
            if (d is Inline { TextDecorations: { } decorations })
            {
                foreach (var decoration in decorations)
                {
                    if (decoration.Location == TextDecorationLocation.Underline) underline = true;
                    if (decoration.Location == TextDecorationLocation.Strikethrough) strike = true;
                }
            }
        }
        return new Format(bold, italic, underline, strike, link, blackout);
    }

    private static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\\' or '*' or '~' or '[' or ']' or '<') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string EscapeUrl(string url) =>
        url.Replace(" ", "%20").Replace("(", "%28").Replace(")", "%29");

    // ================================================================ markers

    /// <summary>The marker at the start of a paragraph, or null for a normal line.</summary>
    public static LineMarker? MarkerOf(Paragraph? p) =>
        p?.Inlines.FirstInline is InlineUIContainer { Child: LineMarker marker } ? marker : null;

    /// <summary>Puts a marker at the start of a paragraph (replacing any existing one).</summary>
    public static void SetMarker(Paragraph p, LineMarker marker)
    {
        RemoveMarker(p);
        var container = new InlineUIContainer(marker) { BaselineAlignment = BaselineAlignment.Center };
        if (p.Inlines.FirstInline is { } first) p.Inlines.InsertBefore(first, container);
        else p.Inlines.Add(container);
        ApplyStyle(p, marker);
    }

    /// <summary>Turns a list line back into a normal line.</summary>
    public static void RemoveMarker(Paragraph p)
    {
        foreach (var container in MarkerContainers(p).ToList())
        {
            container.Child = null;
            p.Inlines.Remove(container);
        }
        ApplyStyle(p, null);
    }

    private static IEnumerable<InlineUIContainer> MarkerContainers(Paragraph p) =>
        p.Inlines.OfType<InlineUIContainer>().Where(c => c.Child is LineMarker);

    /// <summary>Is the line empty apart from its marker?</summary>
    public static bool IsEmpty(Paragraph p) =>
        ImageStripOf(p) is null &&
        new TextRange(p.ContentStart, p.ContentEnd).Text.Trim().Trim('￼').Length == 0;

    // ================================================================ images

    /// <summary>The screenshot strip at the end of a paragraph, or null.</summary>
    public static ImageStrip? ImageStripOf(Paragraph? p) =>
        p?.Inlines.LastInline is InlineUIContainer { Child: ImageStrip strip } ? strip : null;

    /// <summary>The TextPointer right before the image strip's LineBreak (or ContentEnd if none).</summary>
    public static TextPointer TextEnd(Paragraph p)
    {
        if (p.Inlines.LastInline is InlineUIContainer { Child: ImageStrip } container)
            return container.PreviousInline is LineBreak lb ? lb.ElementStart : container.ElementStart;
        return p.ContentEnd;
    }

    /// <summary>Attaches a screenshot filename to the paragraph's strip (creating the strip if needed).</summary>
    public static ImageStrip AttachImage(Paragraph p, string fileName)
    {
        var strip = ImageStripOf(p);
        if (strip is null)
        {
            strip = new ImageStrip();
            p.Inlines.Add(new LineBreak());
            p.Inlines.Add(new InlineUIContainer(strip) { BaselineAlignment = BaselineAlignment.Top });
        }
        strip.AddImage(fileName);
        return strip;
    }

    /// <summary>Removes one screenshot from a paragraph (and removes the strip if empty).</summary>
    public static void RemoveImage(Paragraph p, string fileName)
    {
        if (p.Inlines.LastInline is not InlineUIContainer { Child: ImageStrip strip } container) return;
        strip.RemoveImage(fileName);
        if (strip.Files.Count == 0)
        {
            if (container.PreviousInline is LineBreak lb) p.Inlines.Remove(lb);
            container.Child = null;
            p.Inlines.Remove(container);
        }
    }

    // ================================================================ tidy-up

    /// <summary>
    /// Run after every edit. Makes sure each list line has exactly one marker at
    /// its start, renumbers numbered lists, and sets indents / ticked styling.
    /// Only changes what is actually wrong, so it's cheap to call often.
    /// </summary>
    public static void Normalize(FlowDocument doc)
    {
        int number = 0;
        int numberIndent = -1;

        foreach (var block in doc.Blocks.ToList())
        {
            if (block is not Paragraph p) { number = 0; continue; }

            // A marker that ended up in the middle of a line (e.g. after joining two
            // lines with Backspace) is moved to the front if nothing is before it,
            // otherwise removed.
            var containers = MarkerContainers(p).ToList();
            var marker = MarkerOf(p);
            foreach (var c in containers)
            {
                if (marker is not null && c.Child == marker) continue;

                string textBefore = new TextRange(p.ContentStart, c.ElementStart).Text;
                if (c.Child is not LineMarker stray) continue;
                c.Child = null;
                p.Inlines.Remove(c);

                if (marker is null && string.IsNullOrWhiteSpace(textBefore))
                {
                    SetMarker(p, stray);
                    marker = stray;
                }
            }

            // Numbers count up within a run of numbered lines at the same indent.
            if (marker is { Kind: LineKind.Numbered })
            {
                number = numberIndent == marker.Indent ? number + 1 : 1;
                numberIndent = marker.Indent;
                marker.Number = number;
            }
            else if (marker is null || marker.Indent <= numberIndent)
            {
                number = 0;
                numberIndent = -1;
            }

            ApplyStyle(p, marker);
        }
    }

    /// <summary>Indent, hanging indent and "ticked" look for one line.</summary>
    public static void ApplyStyle(Paragraph p, LineMarker? marker)
    {
        double markerWidth = marker?.Width ?? 0;
        double left = (marker?.Indent ?? 0) * IndentStep + markerWidth;

        var margin = new Thickness(left, 0, 0, 2);
        if (p.Margin != margin) p.Margin = margin;
        if (p.TextIndent != -markerWidth) p.TextIndent = -markerWidth;

        bool done = marker is { Kind: LineKind.Check, Checked: true };
        if (done)
        {
            if (p.Foreground != Palette.DoneInk) p.Foreground = Palette.DoneInk;
            if (p.TextDecorations != TextDecorations.Strikethrough) p.TextDecorations = TextDecorations.Strikethrough;
        }
        else
        {
            if (p.ReadLocalValue(TextElement.ForegroundProperty) != DependencyProperty.UnsetValue)
                p.ClearValue(TextElement.ForegroundProperty);
            if (p.ReadLocalValue(Paragraph.TextDecorationsProperty) != DependencyProperty.UnsetValue)
                p.ClearValue(Paragraph.TextDecorationsProperty);
        }
    }

    // ================================================================ typing helpers

    [GeneratedRegex(@"^\d{1,4}[.)]$")]
    private static partial Regex NumberStart();

    /// <summary>
    /// Auto lists: called when SPACE is typed. If the line so far is "-", "*", "1." or
    /// "[ ]" it becomes a list line and the typed symbols are removed.
    /// Returns where the cursor should go, or null if nothing happened (type the space normally).
    /// </summary>
    public static TextPointer? TryAutoList(TextPointer caret)
    {
        var p = caret.Paragraph;
        if (p is null || MarkerOf(p) is not null) return null;

        var typed = new TextRange(p.ContentStart, caret);
        string before = typed.Text;

        LineKind? kind = before switch
        {
            "-" or "*" or "•" => LineKind.Bullet,
            "[]" or "[ ]" or "[x]" or "[X]" => LineKind.Check,
            _ when NumberStart().IsMatch(before) => LineKind.Numbered,
            _ => null,
        };
        if (kind is null) return null;

        typed.Text = "";
        SetMarker(p, new LineMarker(kind.Value, isChecked: before is "[x]" or "[X]"));
        Normalize((FlowDocument)p.Parent);
        return p.Inlines.FirstInline.ElementEnd;
    }

    /// <summary>
    /// Enter on a list line: an EMPTY list line becomes a normal line (ends the list);
    /// otherwise the line is split and the new line gets the same kind of marker.
    /// Returns the new cursor position, or null if this isn't a list line.
    /// </summary>
    public static TextPointer? ListEnter(TextPointer caret)
    {
        var p = caret.Paragraph;
        if (MarkerOf(p) is not { } marker) return null;

        if (IsEmpty(p!))
        {
            RemoveMarker(p!);
            return p!.ContentStart;
        }

        string before = new TextRange(p!.ContentStart, caret).Text.TrimEnd(' ', '\t', '\uFFFC');
        string after = new TextRange(caret, p.ContentEnd).Text.Trim();
        int nextIndent = before.EndsWith(':') && after.Length == 0
            ? Math.Min(marker.Indent + 1, MaxIndent)
            : marker.Indent;

        var start = caret.InsertParagraphBreak();
        if (start.Paragraph is not { } newLine) return start;

        SetMarker(newLine, new LineMarker(marker.Kind, isChecked: false, nextIndent));
        Normalize((FlowDocument)newLine.Parent);
        return newLine.Inlines.FirstInline.ElementEnd;
    }

    /// <summary>
    /// Enter on a plain line starting with '-': an empty "-" line clears the '-',
    /// otherwise the new line starts with '-' (indented by 2 spaces if the line ends with ':').
    /// Returns the new cursor position, or null if this isn't a '-' line.
    /// </summary>
    public static TextPointer? DashEnter(TextPointer caret)
    {
        var p = caret.Paragraph;
        if (p is null || MarkerOf(p) is not null) return null;

        string before = new TextRange(p.ContentStart, caret).Text;
        string trimmedStart = before.TrimStart(' ', '\t');
        if (!trimmedStart.StartsWith('-')) return null;

        string after = new TextRange(caret, p.ContentEnd).Text.Trim();
        if (trimmedStart.TrimEnd(' ', '\t').Length == 1 && after.Length == 0)
        {
            new TextRange(p.ContentStart, p.ContentEnd).Text = "";
            return p.ContentStart;
        }

        string leading = before[..(before.Length - trimmedStart.Length)];
        if (before.TrimEnd(' ', '\t').EndsWith(':') && after.Length == 0)
            leading += "  ";

        var start = caret.InsertParagraphBreak();
        if (start.Paragraph is not { } newLine) return start;

        var run = new Run(leading + "-");
        if (newLine.Inlines.FirstInline is { } first) newLine.Inlines.InsertBefore(first, run);
        else newLine.Inlines.Add(run);
        return run.ContentEnd;
    }

    /// <summary>Changes a list line's nesting level by +1 / -1.</summary>
    public static void ChangeIndent(Paragraph p, int delta)
    {
        if (MarkerOf(p) is not { } marker) return;
        marker.Indent = Math.Clamp(marker.Indent + delta, 0, MaxIndent);
        ApplyStyle(p, marker);
    }

    // ================================================================ task sorting

    /// <summary>True if any ticked checklist item sits above an unticked item or paragraph.</summary>
    public static bool HasCompletedTasksToMove(FlowDocument doc) =>
        PartitionForMoveCompleted(doc).NeedsMove;

    /// <summary>
    /// Moves all ticked checklist items (along with any indented child lines)
    /// to the bottom of the note, preserving relative order.
    /// Returns true if the document changed.
    /// </summary>
    public static bool MoveCompletedToBottom(FlowDocument doc)
    {
        var (remaining, completed, trailingEmpty, needsMove) = PartitionForMoveCompleted(doc);
        if (!needsMove) return false;

        doc.Blocks.Clear();
        foreach (var block in remaining) doc.Blocks.Add(block);
        foreach (var block in completed) doc.Blocks.Add(block);
        foreach (var block in trailingEmpty) doc.Blocks.Add(block);

        Normalize(doc);
        return true;
    }

    private static (List<Block> Remaining, List<Block> Completed, List<Block> TrailingEmpty, bool NeedsMove)
        PartitionForMoveCompleted(FlowDocument doc)
    {
        var all = doc.Blocks.ToList();
        int activeCount = all.Count;
        while (activeCount > 0 && all[activeCount - 1] is Paragraph ep && MarkerOf(ep) is null && IsEmpty(ep))
            activeCount--;

        var remaining = new List<Block>(activeCount);
        var completed = new List<Block>();
        bool seenCompleted = false;
        bool needsMove = false;

        for (int i = 0; i < activeCount; i++)
        {
            if (all[i] is Paragraph p && MarkerOf(p) is { Kind: LineKind.Check, Checked: true } marker)
            {
                seenCompleted = true;
                completed.Add(p);
                while (i + 1 < activeCount && all[i + 1] is Paragraph child && MarkerOf(child)?.Indent > marker.Indent)
                {
                    i++;
                    completed.Add(child);
                }
            }
            else
            {
                if (seenCompleted) needsMove = true;
                remaining.Add(all[i]);
            }
        }

        var trailingEmpty = all.GetRange(activeCount, all.Count - activeCount);
        return (remaining, completed, trailingEmpty, needsMove);
    }
}
