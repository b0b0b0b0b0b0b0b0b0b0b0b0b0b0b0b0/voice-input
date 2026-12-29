namespace VoiceInput.Desktop;

sealed class Picker
{
    const int Reach = 10;

    Native.Point _from, _last;
    DateTime _pressed;
    bool _down;
    int _clicks;

    public bool Pressed { get; private set; }
    public bool OverText { get; private set; }

    public bool Selected(bool down, Native.Point mouse, DateTime now, bool text = false)
    {
        Pressed = down && !_down;
        var lifted = !down && _down;
        _down = down;
        if (Pressed)
            OverText = false;
        if (down)
            OverText |= text;
        if (Pressed)
        {
            _clicks = now - _pressed < TimeSpan.FromMilliseconds(500) && Near(mouse, _last) ? _clicks + 1 : 1;
            (_from, _last, _pressed) = (mouse, mouse, now);
        }
        return lifted && (!Near(mouse, _from) || _clicks == 3);
    }

    static bool Near(Native.Point one, Native.Point two) => Math.Abs(one.X - two.X) < Reach && Math.Abs(one.Y - two.Y) < Reach;
}
