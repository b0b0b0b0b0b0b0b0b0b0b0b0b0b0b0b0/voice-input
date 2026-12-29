namespace VoiceInput.Desktop;

readonly record struct Click(nint Window, int X, int Y);

sealed class Touches(nint window)
{
    static readonly int[] Editing = [0x08, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2E, 'A', 'V', 'X', 'Z'];
    static readonly int[] Typing =
        [0x01, 0x20, 0x21, 0x22, .. Editing, .. Enumerable.Range(0x30, 0x2B), .. Enumerable.Range(0xBA, 0x25)];

    static readonly int[] Jumps = [0x09, 0x0D, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 'F', 'G', 'K', 'T', 'W', .. Enumerable.Range(0x30, 10)];

    static readonly TimeSpan Calm = TimeSpan.FromMilliseconds(1200);

    DateTime _last;
    DateTime _any;
    Click? _elsewhere;
    Click? _inside;
    bool _jumped, _entered;

    public bool Acted { get; private set; }

    public bool Moved { get; private set; }
    public bool Calmed => DateTime.Now - _any >= Calm;
    public bool Busy => DateTime.Now - _last < Calm;

    public void Poll()
    {
        var command = Native.GetAsyncKeyState(0x11) < 0 || Native.GetAsyncKeyState(0x12) < 0;
        var pressed = false;
        if (command && Native.GetAsyncKeyState(0x09) < 0)
            _jumped = Acted = true;
        if (command || Native.GetAsyncKeyState(0x02) < 0 || Native.GetAsyncKeyState(0x5B) < 0)
            _any = DateTime.Now;
        if ((Native.GetAsyncKeyState(0x0D) & 0x8001) != 0)
        {
            _any = DateTime.Now;
            _entered |= Native.GetForegroundWindow() == window;
        }
        foreach (var key in Typing)
            if ((Native.GetAsyncKeyState(key) & 0x8001) != 0)
            {
                _any = DateTime.Now;
                Acted |= command && Jumps.Contains(key);
                _jumped |= command && Jumps.Contains(key) && Native.GetForegroundWindow() == window;
                pressed |= key == 0x01 ? OverWindow() : !command || Editing.Contains(key);
            }
        if (!pressed || Native.GetForegroundWindow() != window)
            return;
        Moved = true;
        _last = DateTime.Now;
    }

    public Click? TakeElsewhere()
    {
        var click = _elsewhere;
        _elsewhere = null;
        return click;
    }

    public Click? TakeInside()
    {
        var click = _inside;
        _inside = null;
        return click;
    }

    public bool TakeJumped()
    {
        var jumped = _jumped;
        _jumped = false;
        return jumped;
    }

    public void Settle() => Acted = false;
    public bool Entered => _entered;

    public bool TakeEntered()
    {
        var entered = _entered;
        _entered = false;
        return entered;
    }

    bool OverWindow()
    {
        Native.GetCursorPos(out var point);
        var under = Native.GetAncestor(Native.WindowFromPoint(point), 2);
        Native.GetWindowThreadProcessId(under, out var owner);
        Acted |= owner != Environment.ProcessId;
        if (under == window)
        {
            _inside = new Click(under, point.X, point.Y);
            return true;
        }
        _elsewhere = new Click(under, point.X, point.Y);
        return false;
    }

    public void Forget()
    {
        if ((Native.GetAsyncKeyState(0x01) & 0x8001) != 0)
            OverWindow();
        foreach (var key in Typing)
            Native.GetAsyncKeyState(key);
        _entered |= (Native.GetAsyncKeyState(0x0D) & 0x8001) != 0 && Native.GetForegroundWindow() == window;
        Moved = false;
    }
}
