namespace VoiceInput;

sealed class Loudness
{
    const double Range = 26;

    double _floor = -50;
    double _smooth;

    public void Reset() => _smooth = 0;

    public double Push(float level)
    {
        var loudness = 20 * Math.Log10(Math.Max(level, 1e-5));
        _floor = loudness < _floor ? Math.Max(-75, _floor + (loudness - _floor) * 0.3) : Math.Min(-30, _floor + 0.03);
        var height = Math.Clamp((loudness - _floor - 8) / Range, 0, 1);
        return _smooth = height > _smooth ? height : _smooth * 0.45 + height * 0.55;
    }
}

sealed class Mimic
{
    public const int Frames = 10;

    readonly Loudness _loudness = new();
    int _mouth;
    bool _closed, _listening;

    public int Frame => _listening ? _mouth + (_closed ? 4 : 0) : _closed ? 9 : 8;

    public void Listen(bool on)
    {
        _listening = on;
        _mouth = 0;
        _loudness.Reset();
    }

    public void Hear(float level) => _mouth = _loudness.Push(level) switch { < 0.12 => 0, < 0.35 => 1, < 0.62 => 2, _ => 3 };

    public TimeSpan Blink()
    {
        _closed = !_closed;
        return TimeSpan.FromMilliseconds(_closed ? 140 : _listening ? Random.Shared.Next(2000, 5000) : Random.Shared.Next(4000, 9000));
    }
}
