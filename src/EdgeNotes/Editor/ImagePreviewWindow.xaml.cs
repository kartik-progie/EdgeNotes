using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using EdgeNotes.Interop;
using EdgeNotes.Models;
using EdgeNotes.Services;
using EdgeNotes.Theme;

namespace EdgeNotes.Editor;

/// <summary>
/// Floating preview window (default note size) for viewing, copying, or deleting
/// an attached screenshot.
/// </summary>
public partial class ImagePreviewWindow : Window
{
    private readonly BitmapImage? _bitmap;

    public event Action? DeleteRequested;

    public ImagePreviewWindow(string fileName, NoteColor color)
    {
        InitializeComponent();
        Background = Palette.PaperBrush(color);

        _bitmap = ImageStore.LoadBitmap(fileName);
        PreviewImage.Source = _bitmap;
        CopyButton.IsEnabled = _bitmap is not null;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.StyleNoteWindow(hwnd, Palette.Paper(color));
        };
    }

    private void Drag_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap is null) return;
        try
        {
            Clipboard.SetImage(_bitmap);
            CopyButton.Content = "Copied";
        }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            this,
            "Remove this screenshot from the note?\n(It will be kept in trash for 10 days.)",
            "Remove screenshot",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        DeleteRequested?.Invoke();
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
