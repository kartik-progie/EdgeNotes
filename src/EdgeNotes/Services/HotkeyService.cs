using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace EdgeNotes.Services;

/// <summary>
/// System-wide keyboard shortcuts that work from any app (e.g. Ctrl+Alt+N).
/// Uses Windows' RegisterHotKey with a hidden message-only window.
/// If another program already owns a shortcut, registering just returns false
/// (no error popup) and the tray menu shows it as "(in use)".
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _actions = [];
    private int _nextId = 1;

    public HotkeyService()
    {
        // A message-only window (HWND_MESSAGE = -3): invisible, never in Alt+Tab.
        _window = new HwndSource(new HwndSourceParameters("EdgeNotes hotkeys") { ParentWindow = new IntPtr(-3) });
        _window.AddHook(WndProc);
    }

    /// <summary>
    /// Registers a shortcut like "Ctrl+Alt+N". Returns false if the text isn't a
    /// valid shortcut or another program already uses it. Empty text = not wanted (returns true).
    /// </summary>
    public bool Register(string gesture, Action action)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return true;
        if (!TryParse(gesture, out uint modifiers, out uint vk)) return false;

        int id = _nextId++;
        if (!RegisterHotKey(_window.Handle, id, modifiers | MOD_NOREPEAT, vk)) return false;
        _actions[id] = action;
        return true;
    }

    /// <summary>Releases all shortcuts (before re-registering changed ones).</summary>
    public void UnregisterAll()
    {
        foreach (int id in _actions.Keys) UnregisterHotKey(_window.Handle, id);
        _actions.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            handled = true;
            action();
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Reads text like "Ctrl+Alt+N", "Ctrl+Shift+F2" or "Win+Alt+5".
    /// At least Ctrl, Alt or Win is required so normal typing is never captured.
    /// </summary>
    public static bool TryParse(string text, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;

        foreach (string part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= MOD_CONTROL; break;
                case "alt": modifiers |= MOD_ALT; break;
                case "shift": modifiers |= MOD_SHIFT; break;
                case "win" or "windows": modifiers |= MOD_WIN; break;
                default: return false;
            }
        }
        if ((modifiers & (MOD_CONTROL | MOD_ALT | MOD_WIN)) == 0) return false;

        string keyName = parts[^1];
        if (keyName.Length == 1 && char.IsDigit(keyName[0])) keyName = "D" + keyName;   // "5" -> Key.D5
        if (keyName == ".") keyName = "OemPeriod";
        if (!Enum.TryParse(keyName, ignoreCase: true, out Key key) || key == Key.None) return false;

        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        return vk != 0;
    }

    public void Dispose()
    {
        UnregisterAll();
        _window.Dispose();
    }
}
