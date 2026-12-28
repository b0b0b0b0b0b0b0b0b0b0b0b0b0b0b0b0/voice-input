using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace VoiceInput.Desktop;

sealed class Hotkey : IDisposable
{
    readonly HwndSource _source = new(new HwndSourceParameters("VoiceInputHotkey") { ParentWindow = -3 });
    readonly uint _modifiers;
    readonly uint _key;
    bool _active;

    public Hotkey(string text, Action pressed)
    {
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            switch (part.ToLowerInvariant())
            {
                case "alt": _modifiers |= 1; break;
                case "ctrl": _modifiers |= 2; break;
                case "shift": _modifiers |= 4; break;
                case "win": _modifiers |= 8; break;
                default:
                    var name = part.Length == 1 && char.IsDigit(part[0]) ? "D" + part : part;
                    if (Enum.TryParse<System.Windows.Forms.Keys>(name, true, out var key))
                        _key = (uint)key;
                    break;
            }
        _source.AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message == Native.WmHotkey)
            {
                handled = true;
                pressed();
            }
            return 0;
        });
    }

    public bool Enable(bool on)
    {
        if (on == _active)
            return true;
        if (!on)
        {
            Native.UnregisterHotKey(_source.Handle, 1);
            _active = false;
            return true;
        }
        _active = _key != 0 && Native.RegisterHotKey(_source.Handle, 1, _modifiers | 0x4000, _key);
        return _active;
    }

    public void Dispose()
    {
        Enable(false);
        _source.Dispose();
    }
}

sealed class MouseTrigger : IDisposable
{
    const int Quit = 0x0012, Down = 0x020B, Up = 0x020C;

    readonly Thread _thread;
    readonly uint _button;
    readonly Action _pressed;
    readonly ManualResetEventSlim _ready = new();
    uint _threadId;
    bool _swallow;

    public volatile bool Paused;

    public MouseTrigger(SideButton button, Action pressed)
    {
        _button = button == SideButton.Near ? 1u : 2u;
        _pressed = pressed;
        _thread = new Thread(Listen) { IsBackground = true, Priority = ThreadPriority.Highest };
        _thread.Start();
        _ready.Wait();
    }

    void Listen()
    {
        _threadId = Native.GetCurrentThreadId();
        Native.PeekMessageW(out _, 0, 0, 0, 0);
        Native.HookProc proc = Hook;
        var hook = Native.SetWindowsHookExW(14, proc, Native.GetModuleHandleW(null), 0);
        _ready.Set();
        while (Native.GetMessageW(out _, 0, 0, 0) > 0)
        {
        }
        Native.UnhookWindowsHookEx(hook);
        GC.KeepAlive(proc);
    }

    nint Hook(int code, nint message, nint data)
    {
        if (code >= 0 && (message == Down || message == Up)
            && Marshal.PtrToStructure<Native.MouseHookData>(data).Data >> 16 == _button)
        {
            if (message == Down && !Paused)
            {
                _swallow = true;
                _pressed();
                return 1;
            }
            if (message == Up && _swallow)
            {
                _swallow = false;
                return 1;
            }
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    public void Dispose()
    {
        Native.PostThreadMessageW(_threadId, Quit, 0, 0);
        _thread.Join(1000);
    }
}
