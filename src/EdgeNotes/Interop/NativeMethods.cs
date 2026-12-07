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

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

    /// <summary>Moves/sizes a window in real screen pixels (keeps its z-order, doesn't activate it).</summary>
    public static void MoveWindowPixels(IntPtr hwnd, int x, int y, int width, int height)
    {
        const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;
        SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Re-asserts HWND_TOPMOST without moving, resizing, or activating the window.</summary>
    public static void BringToTopmost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
        SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>Display scaling at a screen point: 1.0 = 100%, 1.5 = 150%, 2.0 = 200%.</summary>
    public static double ScaleAt(int x, int y)
    {
        const uint MONITOR_DEFAULTTONEAREST = 2;
        IntPtr monitor = MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);
        return GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;
    }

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
