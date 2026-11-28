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
