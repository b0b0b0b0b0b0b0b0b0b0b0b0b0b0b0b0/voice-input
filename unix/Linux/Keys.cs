using System.Runtime.InteropServices;
using System.Text;

namespace VoiceInput.Desktop.Linux;

interface IKeys : IDisposable
{
    void Paste();
}

sealed class XKeys : IKeys
{
    readonly nint _display = X11.XOpenDisplay(null);

    public void Paste()
    {
        if (_display == 0)
            throw new InvalidOperationException("Нет доступа к экрану");
        var shift = X11.XKeysymToKeycode(_display, 0xffe1);
        var insert = X11.XKeysymToKeycode(_display, 0xff63);
        X11.XTestFakeKeyEvent(_display, shift, true, 0);
        X11.XTestFakeKeyEvent(_display, insert, true, 0);
        X11.XTestFakeKeyEvent(_display, insert, false, 0);
        X11.XTestFakeKeyEvent(_display, shift, false, 0);
        X11.XSync(_display, false);
    }

    public void Dispose()
    {
        if (_display != 0)
            X11.XCloseDisplay(_display);
    }
}

sealed unsafe class VirtualKeyboard : IKeys
{
    const ushort Shift = 42, Insert = 110;

    readonly int _device;

    [DllImport("libc", SetLastError = true)]
    static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)]
    static extern int ioctl(int file, nuint request, nint value);
    [DllImport("libc", SetLastError = true)]
    static extern nint write(int file, void* data, nint size);
    [DllImport("libc")]
    static extern int close(int file);

    public VirtualKeyboard()
    {
        _device = open("/dev/uinput", 0x801);
        if (_device < 0)
            throw new UnauthorizedAccessException("Нет доступа к /dev/uinput. Перезайди в систему и запусти программу снова");
        ioctl(_device, 0x40045564, 1);
        ioctl(_device, 0x40045565, Shift);
        ioctl(_device, 0x40045565, Insert);
        var setup = stackalloc byte[92];
        new Span<byte>(setup, 92).Clear();
        setup[0] = 3;
        Encoding.ASCII.GetBytes("voice-input").CopyTo(new Span<byte>(setup + 8, 80));
        if (ioctl(_device, 0x405c5503, (nint)setup) < 0 || ioctl(_device, 0x5501, 0) < 0)
        {
            close(_device);
            throw new InvalidOperationException("Не получилось создать виртуальную клавиатуру");
        }
    }

    public void Paste()
    {
        Press(Shift, 1);
        Press(Insert, 1);
        Press(Insert, 0);
        Press(Shift, 0);
    }

    void Press(ushort key, int down)
    {
        Emit(1, key, down);
        Emit(0, 0, 0);
        Thread.Sleep(4);
    }

    void Emit(ushort type, ushort code, int value)
    {
        var data = stackalloc byte[24];
        new Span<byte>(data, 24).Clear();
        *(ushort*)(data + 16) = type;
        *(ushort*)(data + 18) = code;
        *(int*)(data + 20) = value;
        if (write(_device, data, 24) != 24)
            throw new InvalidOperationException("Виртуальная клавиатура не ответила");
    }

    public void Dispose() => close(_device);
}
