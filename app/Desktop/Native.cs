using System.Runtime.InteropServices;
using System.Text;

namespace VoiceInput.Desktop;

static class Native
{
    public const int WmHotkey = 0x0312;
    public const int WmMouseActivate = 0x0021;
    public const int MaNoActivate = 3;
    public const int ExStyle = -20;
    public const int NoActivateStyle = 0x08000000;
    public const int ToolWindowStyle = 0x00000080;
    public const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoActivate = 0x10;
    public static readonly nint Topmost = -1, NotTopmost = -2;

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyInput
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public nint Extra;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseHookData
    {
        public Point Position;
        public uint Data, Flags, Time;
        public nint Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public uint Id;
        public nint W, L;
        public uint Time;
        public Point Position;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo
    {
        public int Size, Flags;
        public nint Cursor;
        public Point Position;
    }

    [DllImport("user32.dll")]
    static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")]
    static extern nint LoadCursorW(nint module, nint name);

    static readonly nint Beam = LoadCursorW(0, 32513);

    public static bool CursorHidden()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        return !GetCursorInfo(ref info) || info.Cursor == 0;
    }

    public static bool OverText()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        return GetCursorInfo(ref info) && info.Cursor != 0 && info.Cursor == Beam;
    }

    public delegate nint HookProc(int code, nint w, nint l);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")]
    public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")]
    public static extern bool IsWindow(nint window);
    [DllImport("user32.dll")]
    public static extern nint GetWindow(nint window, uint relation);
    [DllImport("user32.dll")]
    public static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(nint window, int how);
    [DllImport("user32.dll")]
    public static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassNameW(nint window, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextW(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")]
    public static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")]
    public static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")]
    static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")]
    public static extern nint GetClipboardOwner();
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")]
    public static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")]
    public static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll")]
    public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")]
    public static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32.dll")]
    public static extern int GetMessageW(out Message message, nint window, uint min, uint max);
    [DllImport("user32.dll")]
    public static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("user32.dll")]
    public static extern bool PeekMessageW(out Message message, nint window, uint min, uint max, uint remove);
    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern nint GetModuleHandleW(string? name);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern nint OpenProcess(uint access, bool inherit, uint process);
    [DllImport("kernel32.dll")]
    public static extern bool CloseHandle(nint handle);
    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)]
    public static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);

    [DllImport("user32.dll")]
    public static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")]
    public static extern nint GetAncestor(nint window, uint kind);

    public static string ClassName(nint window)
    {
        var text = new StringBuilder(256);
        GetClassNameW(window, text, text.Capacity);
        return text.ToString();
    }

    public static string Title(nint window)
    {
        var text = new StringBuilder(512);
        GetWindowTextW(window, text, text.Capacity);
        return text.ToString();
    }

    public static MonitorInfo Monitor(nint monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(monitor, ref info);
        return info;
    }

    public static MonitorInfo MonitorAt(int x, int y) =>
        Monitor(MonitorFromPoint(new Point { X = x, Y = y }, 2));

    public static void SetNoActivate(nint window, bool on)
    {
        var style = GetWindowLongPtrW(window, ExStyle) | ToolWindowStyle;
        SetWindowLongPtrW(window, ExStyle, on ? style | NoActivateStyle : style & ~NoActivateStyle);
    }

    public static void SetClickThrough(nint window) =>
        SetWindowLongPtrW(window, ExStyle, GetWindowLongPtrW(window, ExStyle) | 0x20);

    public static void Move(nint window, int x, int y) =>
        SetWindowPos(window, Topmost, x, y, 0, 0, NoSize | NoActivate);
}
