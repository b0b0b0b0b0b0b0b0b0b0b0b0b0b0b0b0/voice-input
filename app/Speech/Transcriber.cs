namespace VoiceInput.Speech;

sealed class Transcriber(SpeechModel model, bool eager = false, bool curious = false) : IDisposable
{
    const int HardLimit = 1500;
    const int Tail = 8;
    const int Memory = 800;
    const int Breath = 10;
    const float Doubt = 0.4f;
    const float Whisper = 5;
    const float Farther = 2.5f;
    const string Marks = ".,!?…:;";

    static readonly string[] Knocks = ["да", "нет", "окей", "okay", "ok", "угу", "ага", "а", "ну", "и", "м", "спасибо", "mm-hmm", "hmm", "yeah"];

    readonly int _pause = eager ? 20 : 28;
    readonly int _longPause = eager ? 16 : 18;
    readonly int _longSegment = eager ? 300 : 500;
    readonly MelFrames _mel = new();
    readonly SpeechModel.Live _live = model.OpenLive();
    readonly List<float[]> _segment = [];
    readonly List<Token> _tokens = [];
    readonly List<float> _sound = [];
    int _start;
    int _sent;
    bool _spoken;
    List<float[]> _before = [];
    string _mark = "";
    bool _asked;

    public string Draft => model.Vocabulary.Decode(_tokens);
    public int SilentFrames { get; private set; }

    public string Feed(ReadOnlySpan<float> samples)
    {
        _segment.AddRange(_mel.Push(samples));
        if (curious)
            _sound.AddRange(samples);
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
        var text = _tokens.Count > 0 || !_spoken && _segment.Count is > 30 and < 300 ? Read(_segment) : "";
        _segment.Clear();
        _tokens.Clear();
        _sound.Clear();
        _sent = 0;
        text += _asked && _mark is ("" or ".") ? "?" : _mark;
        _mark = "";
        _asked = false;
        return text;
    }

    public void Drop()
    {
        Trim(_live.Frames);
        _before = [];
        _mark = "";
        _asked = false;
    }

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
        var text = Read(_segment.GetRange(0, Math.Min(_segment.Count, (frame - _start) * SpeechModel.MelPerFrame)));
        Trim(frame);
        _spoken = true;
        return text;
    }

    string Read(List<float[]> mel)
    {
        var (mark, tokens) = Together(mel) ?? (_mark, model.Tokens(mel));
        var asked = curious && Ask(tokens, mel.Count);
        var text = model.Vocabulary.Decode(tokens).TrimStart([.. Marks, ' ']);
        if (text.Length == 0 || Knock(text, mel))
            return "";
        _before = mel.Count > Memory ? mel.GetRange(mel.Count - Memory, Memory) : [.. mel];
        (var body, _mark) = Split(text);
        if (_asked && mark == ".")
            mark = "?";
        _asked = asked;
        return Join(mark, body);
    }

    internal static (string Body, string Mark) Split(string text)
    {
        var body = text.TrimEnd([.. Marks, ' ']);
        return (body, text[body.Length..].Trim().Split(' ')[0]);
    }

    bool Ask(List<Token> tokens, int frames)
    {
        var sound = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sound);
        sound = sound[..Math.Min(sound.Length, frames * MelFrames.Rate / 100)];
        const int Step = SpeechModel.MelPerFrame * MelFrames.Rate / 100;
        var (asked, first) = (false, 0);
        for (var i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count && !model.Vocabulary.Ends(tokens[i]))
                continue;
            if (i > first)
            {
                var from = Math.Clamp((tokens[first].Frame - 4) * Step, 0, sound.Length);
                var to = Math.Clamp((tokens[i - 1].Frame + 6) * Step, from, sound.Length);
                asked = Melody.Asks(model.Vocabulary.Decode(tokens.GetRange(first, i - first)), sound[from..to]);
                if (asked && i < tokens.Count && model.Vocabulary.Question is { } mark && model.Vocabulary.Decode([tokens[i]]) == ".")
                    tokens[i] = tokens[i] with { Id = mark };
            }
            first = i + 1;
        }
        return asked;
    }

    bool Knock(string text, List<float[]> mel)
    {
        if (text.Contains(' '))
            return false;
        var quieter = _before.Count > 0 ? Loudest(_before) - Loudest(mel) : 0;
        return quieter > Whisper
            || (quieter > Farther || Knocks.Contains(text.Trim([.. Marks, '-']).ToLowerInvariant()))
            && model.Tokens(mel) is not [{ Sure: >= Doubt }, ..];
    }

    static float Loudest(List<float[]> mel) => mel.Max(frame => frame.Average());

    (string Mark, List<Token> Tokens)? Together(List<float[]> mel)
    {
        if (_before.Count == 0)
            return null;
        var (left, right, skipped) = Closer(_before, mel);
        var tokens = model.Tokens([.. left, .. right]);
        var border = left.Count / SpeechModel.MelPerFrame;
        var split = tokens.FindIndex(token => token.Frame >= border - 1 && model.Vocabulary.StartsWord(token));
        if (split <= 0)
            return null;
        var known = model.Vocabulary.Decode(tokens.Take(split));
        var shift = skipped / SpeechModel.MelPerFrame - border;
        return (Split(known).Mark, [.. tokens.Skip(split).Select(token => token with { Frame = token.Frame + shift })]);
    }

    static (List<float[]> Left, List<float[]> Right, int Skipped) Closer(List<float[]> left, List<float[]> right)
    {
        var all = left.Concat(right).Select(frame => frame.Average()).Order().ToArray();
        var (floor, voice) = (all[all.Length / 20], all[all.Length * 9 / 10]);
        var limit = floor + (voice - floor) * 0.3f;
        var end = left.FindLastIndex(frame => frame.Average() > limit) + 1;
        var start = Math.Max(0, right.FindIndex(frame => frame.Average() > limit));
        end = Math.Min(left.Count, end + Breath);
        start = Math.Max(0, start - Breath);
        end -= end % SpeechModel.MelPerFrame;
        return (left.GetRange(0, end), right.GetRange(start, right.Count - start), start);
    }

    void Trim(int frame)
    {
        var count = Math.Min(_sent, (frame - _start) * SpeechModel.MelPerFrame);
        if (count <= 0)
            return;
        _segment.RemoveRange(0, count);
        _sound.RemoveRange(0, Math.Min(_sound.Count, count * MelFrames.Rate / 100));
        _sent -= count;
        _start = frame;
        _tokens.RemoveAll(token => token.Frame < frame);
    }

    public static string Join(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : Sticks(right) ? left + right : left + " " + right;

    public static string Lead(string text, bool fresh) =>
        fresh ? text.TrimStart([.. Marks, ' ', '-']) : text.Length == 0 || Sticks(text) ? text : " " + text;

    public static string Ending(string rest, string said) =>
        rest.Length > 0 ? rest + " " : said.Length > 0 && !char.IsWhiteSpace(said[^1]) ? " " : "";

    public static bool Sticks(string text) => text.Length > 0 && (Marks.Contains(text[0]) || text[0] == '-' && text.Length > 1 && char.IsLetter(text[1]));

    public void Dispose() => _live.Dispose();
}
