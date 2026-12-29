namespace VoiceInput.Reading;

sealed class Stretch
{
    const int Hop = 480, Overlap = 240, Reach = 192, Need = Hop + Overlap + Reach * 2 + 2;

    readonly List<float> _input = [];
    readonly Queue<float> _ready = new();
    double _at = Reach;
    int _next = -1;
    bool _ended;

    public int Waiting => _input.Count + _ready.Count;

    public void Add(ReadOnlySpan<float> sound)
    {
        _ended = false;
        _input.AddRange(sound);
    }

    public void End() => _ended = true;

    public void Clear()
    {
        _ready.Clear();
        Restart();
    }

    void Restart()
    {
        _input.Clear();
        (_at, _next, _ended) = (Reach, -1, false);
    }

    public int Read(Span<float> output, double speed)
    {
        while (_ready.Count < output.Length && Step(speed))
        {
        }
        var count = Math.Min(output.Length, _ready.Count);
        for (var i = 0; i < count; i++)
            output[i] = _ready.Dequeue();
        return count;
    }

    bool Step(double speed)
    {
        var start = (int)_at;
        if (_input.Count < start + Need)
        {
            var from = _next < 0 ? 0 : _next;
            if (!_ended || from >= _input.Count)
                return false;
            foreach (var sample in _input.Skip(from))
                _ready.Enqueue(sample);
            Restart();
            return true;
        }
        if (_next < 0)
        {
            for (var i = 0; i < start; i++)
                _ready.Enqueue(_input[i]);
            _next = start;
        }
        var chosen = Match(start);
        for (var i = 0; i < Hop; i++)
        {
            var share = Math.Min(1f, i / (float)Overlap);
            _ready.Enqueue(_input[chosen + i] * share + (i < Overlap ? _input[_next + i] * (1 - share) : 0));
        }
        _next = chosen + Hop;
        _at += Hop * speed;
        var used = Math.Min((int)_at - Reach, _next);
        if (used > 24000)
        {
            _input.RemoveRange(0, used);
            _at -= used;
            _next -= used;
        }
        return true;
    }

    int Match(int start)
    {
        if (_next >= start - Reach && _next <= start + Reach && Math.Abs(_next - start) < 2)
            return _next;
        var (best, score) = (start, double.MinValue);
        for (var place = start - Reach; place <= start + Reach; place += 2)
        {
            double product = 0, power = 1e-6;
            for (var i = 0; i < Overlap; i += 2)
            {
                product += _input[place + i] * _input[_next + i];
                power += _input[place + i] * _input[place + i];
            }
            var match = product / Math.Sqrt(power);
            if (match > score)
                (best, score) = (place, match);
        }
        return best;
    }
}
