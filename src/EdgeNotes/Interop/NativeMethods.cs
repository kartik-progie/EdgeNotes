using System.Runtime.InteropServices;

namespace EdgeNotes.Interop;

/// <summary>
/// Small Windows API helpers that WPF doesn't expose directly.
/// </summary>
internal static class NativeMethods
{
    private const int GWL_EXSTYLE = -20;

    /// <summary>Tool window: never shown in the taskbar or in Alt+Tab.</summary>
    private const long WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>App window: forces a taskbar button. We remove it.</summary>
    private const long WS_EX_APPWINDOW = 0x00040000;

    /// <summary>No-activate: clicking the window doesn't steal focus from the app you're using.</summary>
    private const long WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    /// <summary>
    /// Windows 11: rounded corners + a border tinted to match the note's paper.
    /// On Windows 10 these calls simply do nothing (corners stay square).
    /// </summary>
    public static void StyleNoteWindow(IntPtr hwnd, System.Windows.Media.Color border)
    {
        int corner = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        SetBorderColor(hwnd, border);
    }

    /// <summary>Windows 11: tints the thin window border (format is 0x00BBGGRR).</summary>
    public static void SetBorderColor(IntPtr hwnd, System.Windows.Media.Color color)
    {
        int value = color.R | (color.G << 8) | (color.B << 16);
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref value, sizeof(int));
    }

    /// <summary>
    /// Hides a window from the taskbar and Alt+Tab, and (optionally) stops it
    /// from taking keyboard focus when clicked.
    /// </summary>
    public static void MakeToolWindow(IntPtr hwnd, bool noActivate)
    {
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        style |= WS_EX_TOOLWINDOW;
        style &= ~WS_EX_APPWINDOW;
        if (noActivate) style |= WS_EX_NOACTIVATE;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));
    }
}
