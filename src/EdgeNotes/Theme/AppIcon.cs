using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeNotes.Theme;

/// <summary>
/// The app icon (three pastel pills, like the deck at rest), built into the app
/// from Assets\EdgeNotes.ico. Regenerate it with tools\make-icon.ps1.
/// </summary>
public static class AppIcon
{
    private static readonly Uri IconUri = new("pack://application:,,,/Assets/EdgeNotes.ico");

    /// <summary>For WPF windows (title bar / taskbar).</summary>
    public static readonly ImageSource Image = BitmapFrame.Create(IconUri);

    /// <summary>For the tray: a Windows icon at the given pixel size.</summary>
    public static System.Drawing.Icon ForTray(int size)
    {
        using Stream stream = Application.GetResourceStream(IconUri)!.Stream;
        return new System.Drawing.Icon(stream, size, size);
    }
}
