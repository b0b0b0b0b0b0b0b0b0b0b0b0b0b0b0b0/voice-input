namespace VoiceInput.Speech;

sealed class Transcriber(SpeechModel model, bool eager = false) : IDisposable
{
    const int HardLimit = 1500;
    const int Tail = 8;

    readonly int _pause = eager ? 20 : 28;
    readonly int _longPause = eager ? 16 : 18;
    readonly int _longSegment = eager ? 300 : 500;
    readonly MelFrames _mel = new();
    readonly SpeechModel.Live _live = model.OpenLive();
    readonly List<float[]> _segment = [];
    readonly List<Token> _tokens = [];
    int _start;
    int _sent;
    bool _spoken;
    bool _open;

    public string Draft => model.Vocabulary.Decode(_tokens);
    public int SilentFrames { get; private set; }

    public string Feed(ReadOnlySpan<float> samples)
    {
        _segment.AddRange(_mel.Push(samples));
        var ready = "";
        while (_segment.Count - _sent >= SpeechModel.ChunkMel)
        {
            Step(SpeechModel.ChunkMel);
            ready = Join(ready, Settle());
        }
        return ready;
    }

    public string Finish()
    {
        if (_segment.Count > _sent)
            Step(_segment.Count - _sent);
        var mel = _segment;
        var text = _tokens.Count > 0 || !_spoken && mel.Count is > 30 and < 300 ? model.Recognize(mel) : "";
        _segment.Clear();
        _tokens.Clear();
        _sent = 0;
        return Continue(text);
    }

    public void Drop() => Trim(_live.Frames);

    void Step(int count)
    {
        var before = _tokens.Count;
        var frames = _live.Frames;
        _live.Push(_segment, _sent, count, _tokens);
        _sent += count;
        SilentFrames = _tokens.Count > before ? 0 : SilentFrames + _live.Frames - frames;
    }

    string Settle()
    {
        var now = _live.Frames;
        if (_tokens.Count == 0)
        {
            if (now - _start > 50)
                Trim(now - 25);
            return "";
        }
        var gap = now - _tokens[^1].Frame;
        var length = now - _start;
        if (gap >= (length > _longSegment ? _longPause : _pause))
            return Cut(_tokens[^1].Frame + Tail);
        return length > HardLimit ? Cut(WidestGap()) : "";
    }

    int WidestGap()
    {
        var best = _tokens.Count - 1;
        for (var i = _tokens.Count / 2; i < _tokens.Count; i++)
            if (i > 0 && Gap(i) > Gap(best))
                best = i;
        return best > 0 ? (_tokens[best].Frame + _tokens[best - 1].Frame + 1) / 2 : _live.Frames;

        int Gap(int i) => i > 0 ? _tokens[i].Frame - _tokens[i - 1].Frame : 0;
    }

    string Cut(int frame)
    {
        var text = model.Recognize(_segment.GetRange(0, Math.Min(_segment.Count, (frame - _start) * SpeechModel.MelPerFrame)));
        Trim(frame);
        _spoken = true;
        return Continue(text);
    }

    string Continue(string text)
    {
        if (text.Length == 0)
            return text;
        if (_open && text[0] is >= 'А' and <= 'Я' && (text.Length < 2 || !char.IsUpper(text[1])))
            text = char.ToLower(text[0]) + text[1..];
        _open = char.IsLetterOrDigit(text[^1]) || text[^1] == ',';
        return text;
    }

    void Trim(int frame)
    {
        var count = Math.Min(_sent, (frame - _start) * SpeechModel.MelPerFrame);
        if (count <= 0)
            return;
        _segment.RemoveRange(0, count);
        _sent -= count;
        _start = frame;
        _tokens.RemoveAll(token => token.Frame < frame);
    }

    public static string Join(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : left + " " + right;

    public void Dispose() => _live.Dispose();
}
