using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using EdgeNotes.Services;
using EdgeNotes.Text;
using EdgeNotes.Theme;

namespace EdgeNotes.Editor;

/// <summary>
/// One note open for editing in its own floating window.
///
/// Changes are saved automatically ~0.5s after you stop typing (and on close).
/// The window never writes files itself: it updates the <see cref="Note"/> and
/// raises <see cref="NoteChanged"/>; the app then saves notes.json and refreshes the deck.
/// </summary>
public partial class EditorWindow : Window
{
    private static readonly double[] TextSizes = [15, 18, 22];
    private static readonly string[] TextSizeNames = ["Small", "Medium", "Large"];

    private readonly DispatcherTimer _saveTimer;
    private readonly List<Border> _colorDots = [];

    private bool _loading;          // filling the editor from the note: ignore change events
    private bool _normalizing;      // tidying list lines: ignore the changes that causes
    private bool _textDirty;        // title/text changed since the last save
    private bool _layoutDirty;      // moved/resized since the last save
    private TextRange? _linkRange;  // the text a new link will be applied to

    /// <summary>Text, title, color or size changed (already applied to <see cref="Note"/>).</summary>
    public event Action<Note>? NoteChanged;

    /// <summary>Window moved/resized or pin changed (already applied to <see cref="Note"/>).</summary>
    public event Action<Note>? LayoutChanged;

    /// <summary>"Mark complete" clicked.</summary>
    public event Action<Note>? MarkCompleteRequested;

    /// <summary>"Delete" clicked.</summary>
    public event Action<Note>? DeleteRequested;

    public Note Note { get; }

    /// <param name="note">The note to edit.</param>
    /// <param name="cascade">How many editors are already open (new ones are offset so they don't stack exactly).</param>
    /// <param name="focusTitle">Put the cursor in the title (for brand-new notes).</param>
    public EditorWindow(Note note, int cascade, bool focusTitle)
    {
        InitializeComponent();
        Note = note;
        Icon = AppIcon.Image;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => Flush();

        // Fill everything in from the note without triggering "changed" events.
        _loading = true;
        TitleBox.FontFamily = AppFonts.Sans;
        TitlePlaceholder.FontFamily = AppFonts.Sans;
        TitleBox.Foreground = Palette.Ink;
        TitlePlaceholder.Foreground = Palette.Ink;
        EditedText.Foreground = Palette.Ink;
        TitleBox.Text = note.Title;
        NoteDocument.Setup(Editor.Document, TextSizes[Math.Clamp(note.TextSize, 0, 2)]);
        NoteDocument.Load(Editor.Document, note.Body);
        WireImageStrips();
        BuildColorDots();
        ApplyColor();
        ApplyPin();
        _loading = false;

        Title = note.DisplayTitle;
        UpdateTitlePlaceholder();
        UpdateEdited();
        PlaceWindow(cascade);

        // ---- events
        TitleBox.TextChanged += (_, _) => { UpdateTitlePlaceholder(); MarkTextDirty(); };
        TitleBox.PreviewKeyDown += TitleBox_PreviewKeyDown;
        Editor.TextChanged += Editor_TextChanged;
        Editor.SelectionChanged += (_, _) => { KeepCaretAfterMarker(); ClearTrailingStrikeAtCaret(); UpdateToolbarState(); };
        Editor.PreviewKeyDown += Editor_PreviewKeyDown;
        Editor.PreviewTextInput += Editor_PreviewTextInput;
        Editor.PreviewMouseLeftButtonDown += Editor_PreviewMouseLeftButtonDown;
        DataObject.AddPastingHandler(Editor, OnPaste);
        PreviewKeyDown += Window_PreviewKeyDown;
        LocationChanged += (_, _) => MarkLayoutDirty();
        SizeChanged += (_, _) => MarkLayoutDirty();
        Activated += (_, _) => UpdateEdited();

        Loaded += (_, _) =>
        {
            if (focusTitle)
            {
                TitleBox.Focus();
                TitleBox.SelectAll();
            }
            else
            {
                Editor.Focus();
                Editor.CaretPosition = Editor.Document.ContentEnd;
            }
            _layoutDirty = false; // the initial placement isn't a user move
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.StyleNoteWindow(hwnd, Palette.Paper(Note.Color));
    }

    // ================================================================ saving

    private void MarkTextDirty()
    {
        if (_loading) return;
        _textDirty = true;
        RestartSaveTimer();
    }

    private void MarkLayoutDirty()
    {
        if (_loading || !IsLoaded) return;
        _layoutDirty = true;
        RestartSaveTimer();
    }

    private void RestartSaveTimer()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Writes pending changes into the note right now (also called on close/quit).</summary>
    public void Flush()
    {
        _saveTimer.Stop();

        if (_textDirty)
        {
            _textDirty = false;
            string body = NoteDocument.Save(Editor.Document);
            string title = TitleBox.Text.Trim();
            if (body != Note.Body || title != Note.Title)
            {
                Note.Body = body;
                Note.Title = title;
                Note.EditedUtc = DateTime.UtcNow;
                Title = Note.DisplayTitle;
                UpdateEdited();
                NoteChanged?.Invoke(Note);
            }
        }

        if (_layoutDirty)
        {
            _layoutDirty = false;
            if (WindowState == WindowState.Normal)
            {
                Note.Window = new WindowPlacement { Left = Left, Top = Top, Width = Width, Height = Height };
                LayoutChanged?.Invoke(Note);
            }
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        Flush();
        base.OnClosing(e);
    }

    // ================================================================ window placement

    /// <summary>Restores the last position if it's still on a screen; otherwise centres the window.</summary>
    private void PlaceWindow(int cascade)
    {
        var saved = Note.Window;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                              SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);

        if (saved is not null && saved.Width >= MinWidth && saved.Height >= MinHeight &&
            screen.IntersectsWith(new Rect(saved.Left + 40, saved.Top + 10, 100, 30)))
        {
            Left = saved.Left;
            Top = saved.Top;
            Width = saved.Width;
            Height = saved.Height;
            return;
        }

        Rect work = SystemParameters.WorkArea;
        double offset = (cascade % 6) * 28;
        Left = work.Left + (work.Width - Width) / 2 + offset;
        Top = work.Top + (work.Height - Height) / 2 + offset;
    }

    private void Drag_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // ================================================================ header

    private void UpdateTitlePlaceholder() =>
        TitlePlaceholder.Visibility = TitleBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateEdited() =>
        EditedText.Text = "edited " + RelativeTime.Short(Note.EditedUtc);

    private void TitleBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Enter or Down in the title jumps into the text.
        if (e.Key is Key.Enter or Key.Down)
        {
            e.Handled = true;
            Editor.Focus();
            Editor.CaretPosition = Editor.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            KeepCaretAfterMarker();
        }
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        Note.IsPinned = !Note.IsPinned;
        ApplyPin();
        LayoutChanged?.Invoke(Note);
    }

    private void ApplyPin()
    {
        Topmost = Note.IsPinned;
        PinGlyph.Text = Note.IsPinned ? "" : "";   // filled pin / outline pin
        PinButton.Tag = Note.IsPinned ? "on" : null;
        PinButton.ToolTip = Note.IsPinned ? "Pinned on top (click to unpin)" : "Keep on top of other windows";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MarkComplete_Click(object sender, RoutedEventArgs e)
    {
        Flush();
        MarkCompleteRequested?.Invoke(Note);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        Flush();   // so Undo brings back exactly what you had
        DeleteRequested?.Invoke(Note);
    }

    // ================================================================ colors

    private void BuildColorDots()
    {
        foreach (var color in Enum.GetValues<NoteColor>())
        {
            var dot = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1.6),
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand,
                ToolTip = color.ToString(),
                Tag = color,
                Child = new Ellipse
                {
                    Width = 14,
                    Height = 14,
                    Fill = Palette.PaperBrush(color),
                    Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
                    StrokeThickness = 1,
                },
            };
            // Swallow MouseLeftButtonDown so the parent row's Drag_MouseDown (DragMove)
            // doesn't consume the click before MouseLeftButtonUp fires.
            dot.MouseLeftButtonDown += (_, e) => e.Handled = true;
            dot.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                SetColor(color);
            };
            ColorDots.Children.Add(dot);
            _colorDots.Add(dot);
        }
    }

    private void SetColor(NoteColor color)
    {
        if (Note.Color == color) return;
        Note.Color = color;
        ApplyColor();
        NoteChanged?.Invoke(Note);
    }

    /// <summary>Ctrl+. : next color.</summary>
    private void CycleColor()
    {
        var all = Enum.GetValues<NoteColor>();
        SetColor(all[((int)Note.Color + 1) % all.Length]);
    }

    /// <summary>Re-applies colors after Windows switches between light and dark.</summary>
    public void ApplyTheme() => ApplyColor();

    private void ApplyColor()
    {
        Background = Palette.PaperBrush(Note.Color);
        foreach (var dot in _colorDots)
        {
            var color = (NoteColor)dot.Tag;
            dot.BorderBrush = color == Note.Color ? Palette.Ink : Brushes.Transparent;
            if (dot.Child is Ellipse swatch) swatch.Fill = Palette.PaperBrush(color);
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) NativeMethods.SetBorderColor(hwnd, Palette.Paper(Note.Color));
    }

    // ================================================================ text size

    private void Size_Click(object sender, RoutedEventArgs e)
    {
        Note.TextSize = (Note.TextSize + 1) % TextSizes.Length;
        NoteDocument.SetFontSize(Editor.Document, TextSizes[Note.TextSize]);
        SizeButton.ToolTip = $"Text size: {TextSizeNames[Note.TextSize]}";
        NoteChanged?.Invoke(Note);
    }

    // ================================================================ typing & keys

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _normalizing) return;

        _normalizing = true;
        try { NoteDocument.Normalize(Editor.Document); }
        finally { _normalizing = false; }

        MarkTextDirty();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;

        if (e.Key == Key.Escape && !LinkPopup.IsOpen)
        {
            e.Handled = true;
            Close();
        }
        else if (mods == ModifierKeys.Control && e.Key == Key.W)
        {
            e.Handled = true;
            Close();
        }
        else if (mods == ModifierKeys.Control && e.Key is Key.OemPeriod or Key.Decimal)
        {
            e.Handled = true;
            CycleColor();
        }
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (mods == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.U: e.Handled = true; ToggleDecoration(TextDecorationLocation.Underline); return;
                case Key.K: e.Handled = true; ShowLinkBox(); return;
                case Key.Enter: e.Handled = true; ToggleCheckAtCaret(); return;

                // Built-in RichTextBox shortcuts whose results can't be saved in a note
                // (alignment, font size, sub/superscript) are switched off.
                case Key.E or Key.L or Key.R or Key.J or Key.OemOpenBrackets or Key.OemCloseBrackets
                     or Key.OemPlus or Key.D1 or Key.D2 or Key.D5:
                    e.Handled = true;
                    return;
            }
        }

        if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (key)
            {
                case Key.X: e.Handled = true; ToggleDecoration(TextDecorationLocation.Strikethrough); return;
                case Key.H: e.Handled = true; ToggleBlackout(); return;
                case Key.L: e.Handled = true; ToggleListKind(LineKind.Bullet); return;
                case Key.N: e.Handled = true; ToggleListKind(LineKind.Numbered); return;
                case Key.C: e.Handled = true; ToggleListKind(LineKind.Check); return;
                case Key.OemPlus or Key.OemPeriod or Key.OemComma: e.Handled = true; return;
            }
        }

        // Never allow Backspace or Delete to remove attached screenshot strips.
        if ((key == Key.Back || key == Key.Delete) && mods == ModifierKeys.None && GuardImageStripKey(key))
        {
            e.Handled = true;
            return;
        }

        if (key == Key.Enter && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
        {
            HandleEnter(e);
        }
        else if (key == Key.Tab && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
        {
            // Tab / Shift+Tab indents list lines.
            var p = Editor.CaretPosition.Paragraph;
            if (NoteDocument.MarkerOf(p) is not null)
            {
                e.Handled = true;
                NoteDocument.ChangeIndent(p!, mods == ModifierKeys.Shift ? -1 : 1);
                MarkTextDirty();
            }
        }
    }

    /// <summary>
    /// Enter on a list line starts a new line of the same kind.
    /// Enter on an EMPTY list line ends the list (turns it into a normal line).
    /// </summary>
    private void HandleEnter(KeyEventArgs e)
    {
        var p = Editor.CaretPosition.Paragraph;
        var marker = NoteDocument.MarkerOf(p);
        e.Handled = true;

        if (!Editor.Selection.IsEmpty) Editor.Selection.Text = "";

        if (Editor.CaretPosition.Paragraph is { } currentP &&
            NoteDocument.ImageStripOf(currentP) is not null &&
            Editor.CaretPosition.CompareTo(NoteDocument.TextEnd(currentP)) > 0)
        {
            Editor.CaretPosition = NoteDocument.TextEnd(currentP);
        }

        if (p is null || marker is null)
        {
            // Plain '-' lines continue with '-' (and indent on ':'); other normal lines just break.
            Editor.CaretPosition = NoteDocument.DashEnter(Editor.CaretPosition)
                                   ?? Editor.CaretPosition.InsertParagraphBreak();
        }
        else if (NoteDocument.ListEnter(Editor.CaretPosition) is { } caret)
        {
            Editor.CaretPosition = caret;
        }

        // A new line after a struck-through line shouldn't start out struck-through.
        var current = Editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        if (Has(current, TextDecorationLocation.Strikethrough))
        {
            var updated = new TextDecorationCollection();
            if (Has(current, TextDecorationLocation.Underline)) updated.Add(Palette.UnderlineInk);
            Editor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
            UpdateToolbarState();
        }
        MarkTextDirty();
    }

    /// <summary>
    /// Auto lists: typing "- " , "* " , "1. " or "[ ] " at the start of a line turns it
    /// into a bullet / numbered / checklist line.
    /// </summary>
    private void Editor_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        ClearTrailingStrikeAtCaret();
        if (Editor.CaretPosition.Paragraph is { } currentP &&
            NoteDocument.ImageStripOf(currentP) is not null &&
            Editor.CaretPosition.CompareTo(NoteDocument.TextEnd(currentP)) > 0)
        {
            Editor.CaretPosition = NoteDocument.TextEnd(currentP);
        }
        if (e.Text != " " || !Editor.Selection.IsEmpty) return;

        if (NoteDocument.TryAutoList(Editor.CaretPosition) is { } caret)
        {
            e.Handled = true;
            Editor.CaretPosition = caret;
            MarkTextDirty();
        }
    }

    /// <summary>Never let the cursor sit in front of a list marker.</summary>
    private void KeepCaretAfterMarker()
    {
        if (!Editor.Selection.IsEmpty) return;
        var caret = Editor.CaretPosition;
        if (caret.Paragraph is { } p && p.Inlines.FirstInline is InlineUIContainer { Child: LineMarker } container &&
            caret.CompareTo(container.ElementEnd) < 0)
        {
            Editor.CaretPosition = container.ElementEnd;
        }
    }

    // ================================================================ mouse

    private void Editor_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Click a checklist circle -> tick / untick.
        if (FindAncestor<LineMarker>(e.OriginalSource as DependencyObject) is { Kind: LineKind.Check } marker)
        {
            e.Handled = true;
            marker.Checked = !marker.Checked;
            NoteDocument.Normalize(Editor.Document);
            MarkTextDirty();
            return;
        }

        // Ctrl+click a link -> open it in the browser.
        if (Keyboard.Modifiers == ModifierKeys.Control &&
            FindHyperlink(e.OriginalSource as DependencyObject) is { NavigateUri: { } uri })
        {
            e.Handled = true;
            OpenLink(uri);
        }
    }

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null)
        {
            if (d is T found) return found;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    private static Hyperlink? FindHyperlink(DependencyObject? d)
    {
        while (d is not null)
        {
            if (d is Hyperlink h) return h;
            d = d switch
            {
                TextElement te => te.Parent,
                Visual => VisualTreeHelper.GetParent(d),
                _ => LogicalTreeHelper.GetParent(d),
            };
        }
        return null;
    }

    /// <summary>Only web and mail links are opened - never files or programs.</summary>
    private static void OpenLink(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https" or "mailto")) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // ================================================================ paste

    /// <summary>Pasted text arrives as plain text; pasted images attach as screenshot thumbnails below the line.</summary>
    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
        {
            e.CancelCommand();
            var p = Editor.CaretPosition.Paragraph ?? Editor.Document.Blocks.OfType<Paragraph>().LastOrDefault();
            if (p is null) return;

            string fileName = ImageStore.SavePng(image);
            var strip = NoteDocument.AttachImage(p, fileName);
            WireImageStrip(strip);
            Editor.CaretPosition = NoteDocument.TextEnd(p);
            MarkTextDirty();
            return;
        }

        string? text = e.DataObject.GetData(DataFormats.UnicodeText) as string
                       ?? e.DataObject.GetData(DataFormats.Text) as string;
        e.CancelCommand();
        if (string.IsNullOrEmpty(text)) return;

        Editor.Selection.Text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
        Editor.CaretPosition = Editor.Selection.End;
        Editor.Selection.Select(Editor.CaretPosition, Editor.CaretPosition);
    }

    // ================================================================ screenshots

    private void WireImageStrips()
    {
        foreach (var p in Editor.Document.Blocks.OfType<Paragraph>())
        {
            if (NoteDocument.ImageStripOf(p) is { } strip)
                WireImageStrip(strip);
        }
    }

    private void WireImageStrip(ImageStrip strip)
    {
        strip.ImageClicked -= OpenImagePreview;
        strip.ImageClicked += OpenImagePreview;
        strip.DeleteRequested -= ConfirmDeleteImage;
        strip.DeleteRequested += ConfirmDeleteImage;
    }

    private void OpenImagePreview(string fileName)
    {
        var preview = new ImagePreviewWindow(fileName, Note.Color) { Owner = this };
        preview.DeleteRequested += () => RemoveImageFromDocument(fileName);
        preview.ShowDialog();
    }

    private void ConfirmDeleteImage(ImageStrip strip, string fileName)
    {
        var result = MessageBox.Show(
            this,
            "Remove this screenshot from the note?\n(It will be kept in trash for 10 days.)",
            "Remove screenshot",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        RemoveImageFromParagraph(FindParagraphForStrip(strip), fileName);
    }

    private void RemoveImageFromDocument(string fileName)
    {
        foreach (var p in Editor.Document.Blocks.OfType<Paragraph>())
        {
            if (NoteDocument.ImageStripOf(p) is { } strip && strip.Files.Contains(fileName))
            {
                RemoveImageFromParagraph(p, fileName);
                return;
            }
        }
    }

    private void RemoveImageFromParagraph(Paragraph? p, string fileName)
    {
        if (p is null) return;
        NoteDocument.RemoveImage(p, fileName);
        ImageStore.MoveToTrash(fileName);
        MarkTextDirty();
    }

    private Paragraph? FindParagraphForStrip(ImageStrip strip) =>
        Editor.Document.Blocks.OfType<Paragraph>()
            .FirstOrDefault(p => ReferenceEquals(NoteDocument.ImageStripOf(p), strip));

    private bool GuardImageStripKey(Key key)
    {
        if (!Editor.Selection.IsEmpty)
        {
            return Editor.Document.Blocks.OfType<Paragraph>().Any(p =>
                NoteDocument.ImageStripOf(p) is not null &&
                p.ContentEnd.CompareTo(Editor.Selection.Start) >= 0 &&
                NoteDocument.TextEnd(p).CompareTo(Editor.Selection.End) <= 0);
        }

        var caret = Editor.CaretPosition;
        var p = caret.Paragraph;
        if (p is null) return false;

        if (key == Key.Back)
        {
            if (NoteDocument.ImageStripOf(p) is not null && caret.CompareTo(NoteDocument.TextEnd(p)) > 0)
            {
                Editor.CaretPosition = NoteDocument.TextEnd(p);
                return true;
            }
            if (caret.CompareTo(p.ContentStart) == 0 && p.PreviousBlock is Paragraph prev && NoteDocument.ImageStripOf(prev) is not null)
                return true;
        }
        else if (key == Key.Delete)
        {
            if (NoteDocument.ImageStripOf(p) is not null && caret.CompareTo(NoteDocument.TextEnd(p)) >= 0)
                return true;
        }
        return false;
    }

    // ================================================================ formatting

    private void Bold_Click(object sender, RoutedEventArgs e) => EditingCommands.ToggleBold.Execute(null, Editor);
    private void Italic_Click(object sender, RoutedEventArgs e) => EditingCommands.ToggleItalic.Execute(null, Editor);
    private void Underline_Click(object sender, RoutedEventArgs e) => ToggleDecoration(TextDecorationLocation.Underline);
    private void Strike_Click(object sender, RoutedEventArgs e) => ToggleDecoration(TextDecorationLocation.Strikethrough);
    private void Blackout_Click(object sender, RoutedEventArgs e) => ToggleBlackout();
    private void Checklist_Click(object sender, RoutedEventArgs e) => ToggleListKind(LineKind.Check);
    private void Bullets_Click(object sender, RoutedEventArgs e) => ToggleListKind(LineKind.Bullet);
    private void Numbers_Click(object sender, RoutedEventArgs e) => ToggleListKind(LineKind.Numbered);

    /// <summary>Underline / strikethrough on and off, keeping the other one.</summary>
    private void ToggleDecoration(TextDecorationLocation location)
    {
        var selection = Editor.Selection;

        // Triple-clicking a line selects past its paragraph break (into the start of the
        // next line or ElementEnd). Clamp to the paragraph's ContentEnd so the decoration
        // doesn't bleed into text typed on the following line.
        if (!selection.IsEmpty && selection.Start.Paragraph is { } startP &&
            selection.End.CompareTo(startP.ContentEnd) > 0)
        {
            if (selection.End.Paragraph is { } endP && endP != startP &&
                selection.End.CompareTo(endP.ContentStart) == 0 &&
                endP.PreviousBlock is Paragraph prevP)
            {
                selection.Select(selection.Start, prevP.ContentEnd);
            }
            else if (selection.End.Paragraph is null)
            {
                selection.Select(selection.Start, startP.ContentEnd);
            }
        }

        var current = selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        bool underline = Has(current, TextDecorationLocation.Underline);
        bool strike = Has(current, TextDecorationLocation.Strikethrough);

        if (location == TextDecorationLocation.Underline) underline = !underline;
        else strike = !strike;

        var updated = new TextDecorationCollection();
        if (underline) updated.Add(Palette.UnderlineInk);
        if (strike) updated.Add(TextDecorations.Strikethrough[0]);
        selection.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
        UpdateToolbarState();
    }

    private static bool Has(TextDecorationCollection? decorations, TextDecorationLocation location) =>
        decorations?.Any(d => d.Location == location) == true;

    /// <summary>Blacks out (redacts) the selected text, or the whole current line if nothing is selected.</summary>
    private void ToggleBlackout()
    {
        TextRange target;
        if (!Editor.Selection.IsEmpty)
        {
            target = Editor.Selection;
        }
        else
        {
            var p = Editor.CaretPosition.Paragraph;
            if (p is null) return;
            var start = NoteDocument.MarkerOf(p) is not null && p.Inlines.FirstInline is { } first
                ? first.ElementEnd
                : p.ContentStart;
            target = new TextRange(start, p.ContentEnd);
            if (target.IsEmpty) return;
        }

        bool turnOn = !IsBlackedOut(target);
        Editor.BeginChange();
        try
        {
            target.ApplyPropertyValue(TextElement.BackgroundProperty, turnOn ? Brushes.Black : null);
            target.ApplyPropertyValue(TextElement.ForegroundProperty, turnOn ? Brushes.Black : Editor.Foreground);
        }
        finally
        {
            Editor.EndChange();
        }

        UpdateToolbarState();
        MarkTextDirty();
    }

    private static bool IsBlackedOut(TextRange range) =>
        range.GetPropertyValue(TextElement.BackgroundProperty) is SolidColorBrush b &&
        b.Color == Colors.Black;

    /// <summary>
    /// When the caret sits at the end of a struck-through line,
    /// strip strikethrough from the typing attributes so new words added at the end stay normal.
    /// </summary>
    private void ClearTrailingStrikeAtCaret()
    {
        if (!Editor.Selection.IsEmpty) return;
        var caret = Editor.CaretPosition;
        if (caret.Paragraph is not { } p) return;
        // WPF places the caret at run.ContentEnd (inside the last Run, before run.ElementEnd),
        // so CompareTo(p.ContentEnd) != 0; check that there is no remaining text before p.ContentEnd.
        if (new TextRange(caret, p.ContentEnd).Text.Length > 0) return;
        if (NoteDocument.MarkerOf(p) is { Kind: LineKind.Check, Checked: true }) return;

        var current = Editor.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        if (!Has(current, TextDecorationLocation.Strikethrough)) return;

        var updated = new TextDecorationCollection();
        if (Has(current, TextDecorationLocation.Underline)) updated.Add(Palette.UnderlineInk);
        Editor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
    }

    /// <summary>
    /// Toolbar list buttons: turn the selected lines into that kind of list,
    /// or back into normal lines if they already are.
    /// </summary>
    private void ToggleListKind(LineKind kind)
    {
        var lines = SelectedParagraphs();
        if (lines.Count == 0) return;

        bool allAlready = lines.All(p => NoteDocument.MarkerOf(p)?.Kind == kind);
        Editor.BeginChange();
        foreach (var p in lines)
        {
            if (allAlready)
                NoteDocument.RemoveMarker(p);
            else
                NoteDocument.SetMarker(p, new LineMarker(kind, isChecked: false, NoteDocument.MarkerOf(p)?.Indent ?? 0));
        }
        NoteDocument.Normalize(Editor.Document);
        Editor.EndChange();

        KeepCaretAfterMarker();
        UpdateToolbarState();
        MarkTextDirty();
    }

    /// <summary>Ctrl+Enter: tick/untick the current checklist line (or make it one).</summary>
    private void ToggleCheckAtCaret()
    {
        var p = Editor.CaretPosition.Paragraph;
        if (p is null) return;

        if (NoteDocument.MarkerOf(p) is { Kind: LineKind.Check } marker)
        {
            marker.Checked = !marker.Checked;
            NoteDocument.Normalize(Editor.Document);
            MarkTextDirty();
        }
        else
        {
            ToggleListKind(LineKind.Check);
        }
    }

    private List<Paragraph> SelectedParagraphs()
    {
        var selection = Editor.Selection;
        return Editor.Document.Blocks.OfType<Paragraph>()
            .Where(p => p.ContentEnd.CompareTo(selection.Start) >= 0 && p.ContentStart.CompareTo(selection.End) <= 0)
            .ToList();
    }

    /// <summary>Highlights toolbar buttons that are "on" where the cursor is.</summary>
    private void UpdateToolbarState()
    {
        var selection = Editor.Selection;
        SetOn(BoldButton, selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600);
        SetOn(ItalicButton, selection.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s != FontStyles.Normal);

        var decorations = selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        SetOn(UnderlineButton, Has(decorations, TextDecorationLocation.Underline));
        SetOn(StrikeButton, Has(decorations, TextDecorationLocation.Strikethrough));
        SetOn(BlackoutButton, IsBlackedOut(selection));

        var kind = NoteDocument.MarkerOf(Editor.CaretPosition.Paragraph)?.Kind;
        SetOn(CheckButton, kind == LineKind.Check);
        SetOn(BulletButton, kind == LineKind.Bullet);
        SetOn(NumberButton, kind == LineKind.Numbered);
    }

    private static void SetOn(Button button, bool on) => button.Tag = on ? "on" : null;

    // ================================================================ links

    private void Link_Click(object sender, RoutedEventArgs e) => ShowLinkBox();

    private void ShowLinkBox()
    {
        var selection = Editor.Selection;
        _linkRange = new TextRange(selection.Start, selection.End);

        // Pre-fill: the existing link's address, or a web address from the clipboard.
        string prefill = "";
        if (FindHyperlink(selection.Start.Parent) is { NavigateUri: { } existing })
            prefill = existing.ToString();
        else if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is var clip &&
                 (clip.StartsWith("http://") || clip.StartsWith("https://")) && !clip.Contains('\n'))
            prefill = clip;

        LinkBox.Text = prefill;
        LinkPopup.IsOpen = true;
        LinkBox.Focus();
        LinkBox.SelectAll();
    }

    private void LinkBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            LinkPopup.IsOpen = false;
            Editor.Focus();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            LinkPopup.IsOpen = false;
            ApplyLink(LinkBox.Text.Trim());
            Editor.Focus();
        }
    }

    private void ApplyLink(string address)
    {
        if (_linkRange is null) return;
        var existing = FindHyperlink(_linkRange.Start.Parent);

        // Empty address = remove the link (keep its text).
        if (address.Length == 0)
        {
            if (existing is not null)
            {
                string text = new TextRange(existing.ContentStart, existing.ContentEnd).Text;
                existing.SiblingInlines.InsertBefore(existing, new Run(text));
                existing.SiblingInlines.Remove(existing);
            }
            return;
        }

        if (!address.Contains("://") && !address.StartsWith("mailto:")) address = "https://" + address;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return;

        try
        {
            if (existing is not null)
            {
                existing.NavigateUri = uri;
            }
            else if (_linkRange.IsEmpty)
            {
                // Nothing selected: insert the address itself as a link.
                var run = new Run(address, _linkRange.Start);
                NoteDocument.MakeHyperlink(new Hyperlink(run.ContentStart, run.ContentEnd), uri);
                Editor.CaretPosition = run.ElementEnd.GetNextInsertionPosition(LogicalDirection.Forward) ?? run.ElementEnd;
            }
            else
            {
                NoteDocument.MakeHyperlink(new Hyperlink(_linkRange.Start, _linkRange.End), uri);
            }
        }
        catch (InvalidOperationException)
        {
            // A link can't span several lines; ignore that case.
        }
        MarkTextDirty();
    }

    // ================================================================ more menu

    private void More_Click(object sender, RoutedEventArgs e)
    {
        if (MoreButton.ContextMenu is { } menu)
        {
            MoveCompletedItem.IsEnabled = NoteDocument.HasCompletedTasksToMove(Editor.Document);
            menu.PlacementTarget = MoreButton;
            menu.Placement = PlacementMode.Top;
            menu.IsOpen = true;
        }
    }

    private void MoveCompleted_Click(object sender, RoutedEventArgs e)
    {
        Editor.BeginChange();
        bool moved = NoteDocument.MoveCompletedToBottom(Editor.Document);
        Editor.EndChange();
        if (!moved) return;

        KeepCaretAfterMarker();
        UpdateToolbarState();
        MarkTextDirty();
    }

    private void CopyMarkdown_Click(object sender, RoutedEventArgs e)
    {
        Flush();
        string title = string.IsNullOrWhiteSpace(Note.Title) ? "" : $"# {Note.Title}\n\n";
        TrySetClipboard(title + Note.Body);
    }

    private void CopyPlain_Click(object sender, RoutedEventArgs e)
    {
        Flush();
        var lines = NoteFormat.ParseLines(Note.Body).Select(line =>
        {
            string indent = new(' ', line.Indent * 2);
            string text = NoteFormat.PlainText(line.Text);
            return line.Kind switch
            {
                LineKind.Check => indent + (line.Checked ? "☑ " : "☐ ") + text,
                LineKind.Bullet => indent + "• " + text,
                LineKind.Numbered => indent + line.Number + ". " + text,
                _ => text,
            };
        });
        string title = string.IsNullOrWhiteSpace(Note.Title) ? "" : Note.Title + "\n\n";
        TrySetClipboard(title + string.Join("\n", lines));
    }

    private static void TrySetClipboard(string text)
    {
        // The clipboard can be briefly locked by another app; just skip if so.
        try { Clipboard.SetText(text.Replace("\n", Environment.NewLine)); }
        catch (System.Runtime.InteropServices.COMException) { }
    }
}
