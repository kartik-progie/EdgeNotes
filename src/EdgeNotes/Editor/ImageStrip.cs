using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EdgeNotes.Services;

namespace EdgeNotes.Editor;

/// <summary>
/// A horizontal row of 50x50 rounded screenshot thumbnails attached below a note line,
/// each with a top-right "×" button to remove it (after confirmation).
/// </summary>
public sealed class ImageStrip : WrapPanel
{
    public const double ThumbSize = 50;

    private readonly List<string> _files = [];

    public IReadOnlyList<string> Files => _files;

    public event Action<string>? ImageClicked;
    public event Action<ImageStrip, string>? DeleteRequested;

    public ImageStrip()
    {
        Orientation = Orientation.Horizontal;
        Margin = new Thickness(0, 4, 0, 2);
    }

    public void AddImage(string fileName)
    {
        _files.Add(fileName);
        Children.Add(BuildTile(fileName));
    }

    public void RemoveImage(string fileName)
    {
        int idx = _files.IndexOf(fileName);
        if (idx < 0) return;
        _files.RemoveAt(idx);
        Children.RemoveAt(idx);
    }

    private FrameworkElement BuildTile(string fileName)
    {
        var grid = new Grid
        {
            Width = ThumbSize,
            Height = ThumbSize,
            Margin = new Thickness(0, 0, 6, 4),
            Cursor = Cursors.Hand,
            ToolTip = "Click to open",
        };

        var frame = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)),
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0, 0, 0)),
            ClipToBounds = true,
        };

        if (ImageStore.LoadBitmap(fileName, decodePixelWidth: 160) is { } bmp)
        {
            frame.Child = new Image
            {
                Source = bmp,
                Stretch = Stretch.UniformToFill,
            };
        }
        else
        {
            frame.Child = new TextBlock
            {
                Text = "?",
                FontSize = 14,
                Opacity = 0.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        frame.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ImageClicked?.Invoke(fileName);
        };

        // Top-right "×" badge (always reachable, brightens on hover).
        var closeBadge = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x22, 0x22, 0x22)),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 2, 0),
            Opacity = 0.78,
            Cursor = Cursors.Hand,
            ToolTip = "Remove screenshot",
            Child = new TextBlock
            {
                Text = "×",
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0),
            },
        };
        closeBadge.MouseEnter += (_, _) => closeBadge.Opacity = 1.0;
        closeBadge.MouseLeave += (_, _) => closeBadge.Opacity = 0.78;
        closeBadge.MouseLeftButtonDown += (_, e) => e.Handled = true;
        closeBadge.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            DeleteRequested?.Invoke(this, fileName);
        };

        grid.Children.Add(frame);
        grid.Children.Add(closeBadge);
        return grid;
    }
}
