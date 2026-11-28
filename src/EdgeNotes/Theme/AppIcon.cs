using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeNotes.Theme;

/// <summary>
/// The app icon for windows (title/taskbar): three pastel pills, like the deck
/// at rest. Drawn in code; a real .ico file comes in Phase 6.
/// </summary>
public static class AppIcon
{
    public static readonly ImageSource Image = Create();

    private static ImageSource Create()
    {
        Color[] colors =
        [
            Color.FromRgb(0xBF, 0xE6, 0xD1), // mint
            Color.FromRgb(0xF8, 0xDF, 0x8F), // yellow
            Color.FromRgb(0xF6, 0xC9, 0xD6), // pink
        ];

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var brush = new SolidColorBrush(colors[i]);
                dc.DrawRoundedRectangle(brush, null, new Rect(5.5 + i * 7.5, 4, 6, 24), 3, 3);
            }
        }

        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var frame = BitmapFrame.Create(bitmap);
        frame.Freeze();
        return frame;
    }
}
