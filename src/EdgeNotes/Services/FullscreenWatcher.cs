using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace EdgeNotes.Services;

/// <summary>
/// Tells the app when a full-screen app, game or video is in front, so the deck
/// can get out of the way.
///
/// It reacts instantly when you switch windows (a Windows "foreground changed"
/// event) and also checks every 2 seconds, which catches a video going full
/// screen inside the same window. Both are tiny checks - near-zero CPU.
/// </summary>
public sealed class FullscreenWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int GWL_STYLE = -16;
    private const long WS_CAPTION = 0x00C00000;

    private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    // The desktop and taskbar cover the screen but are never "full-screen apps".
    private static readonly HashSet<string> ShellClasses =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    private readonly WinEventProc _callback;   // kept in a field so it isn't garbage-collected
    private readonly DispatcherTimer _poll;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;
    private IntPtr _hook;

    public FullscreenWatcher()
    {
        _callback = (_, _, _, _, _, _, _) => Check();
        _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _poll.Tick += (_, _) => Check();
    }

    /// <summary>Raised when full-screen starts (true) or ends (false).</summary>
    public event Action<bool>? Changed;

    public bool IsFullscreen { get; private set; }

    /// <summary>
    /// Only full-screen windows on this screen count (Windows device name, e.g. \\.\DISPLAY1).
    /// Null = any screen.
    /// </summary>
    public string? WatchedMonitor { get; set; }

    public bool Enabled
    {
        get => _hook != IntPtr.Zero;
        set
        {
            if (value == Enabled) return;
            if (value)
            {
                _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _callback, 0, 0, WINEVENT_OUTOFCONTEXT);
                _poll.Start();
                Check();
            }
            else
            {
                UnhookWinEvent(_hook);
                _hook = IntPtr.Zero;
                _poll.Stop();
                SetState(false);
            }
        }
    }

    /// <summary>Re-checks right now (e.g. after the deck moved to another screen).</summary>
    public void Check()
    {
        if (!Enabled) return;
        SetState(DetectFullscreen());
    }

    private void SetState(bool fullscreen)
    {
        if (fullscreen == IsFullscreen) return;
        IsFullscreen = fullscreen;
        Changed?.Invoke(fullscreen);
    }

    private bool DetectFullscreen()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;

        // Our own windows (e.g. a note) never hide the deck.
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == _ownProcessId) return IsFullscreen;

        var className = new StringBuilder(64);
        GetClassName(hwnd, className, className.Capacity);
        if (ShellClasses.Contains(className.ToString())) return false;

        // A normal maximised window or a window with a title bar isn't "full screen".
        if (IsZoomed(hwnd)) return false;
        if ((GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64() & WS_CAPTION) == WS_CAPTION) return false;

        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info)) return false;
        if (WatchedMonitor is not null && !string.Equals(info.szDevice, WatchedMonitor, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!GetWindowRect(hwnd, out RECT r)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public void Dispose() => Enabled = false;
}
