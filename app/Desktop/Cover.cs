namespace VoiceInput.Desktop;

sealed class Cover : IDisposable
{
    const uint Still = Native.NoMove | Native.NoSize | Native.NoActivate | 0x0200;

    readonly nint _window;

    public Cover(nint window, nint below)
    {
        if (IsTopmost(window) || !Native.SetWindowPos(window, Native.Topmost, 0, 0, 0, 0, Still))
            return;
        _window = window;
        if (below != 0 && IsTopmost(below))
            Native.SetWindowPos(window, below, 0, 0, 0, 0, Still);
    }

    public static bool IsTopmost(nint window) => (Native.GetWindowLongPtrW(window, Native.ExStyle) & 8) != 0;

    public void Dispose()
    {
        if (_window != 0)
            Native.SetWindowPos(_window, Native.NotTopmost, 0, 0, 0, 0, Still);
    }
}
