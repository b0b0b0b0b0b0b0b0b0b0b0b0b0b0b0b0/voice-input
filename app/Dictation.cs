using System.Collections.Concurrent;
using VoiceInput.Desktop;
using VoiceInput.Speech;

namespace VoiceInput;

readonly record struct Update(int Version, string Ready, string Draft);

sealed class Ear
{
    volatile float _loudest;
    volatile int _heard;

    public bool Deaf => _heard > 16000 * 6 && _loudest < 0.0008f;

    public void Hear(float level, int count)
    {
        _heard = Math.Min(_heard + count, 1 << 24);
        _loudest = Math.Max(_loudest, level);
    }
}

sealed class Dictation
{
    readonly record struct Item(float[]? Samples, int Version);

    readonly BlockingCollection<Item> _queue = [];
    readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Func<SpeechModel> _model;
    readonly WordFixer _fixer;
    readonly Action<Update> _update;
    readonly bool _eager;
    readonly bool _curious;
    readonly Microphone? _microphone;
    volatile bool _cancelled;
    float _level = -1;
    volatile int _silentFrames;
    readonly Ear _ear = new();

    public Dictation(Func<SpeechModel> model, WordFixer fixer, Action<Update> update, bool eager, bool microphone = true, string device = "", bool curious = false)
    {
        _model = model;
        _fixer = fixer;
        _update = update;
        _eager = eager;
        _curious = curious;
        if (microphone)
            _microphone = new Microphone(device, Push, error =>
            {
                Log.Write(error);
                Broken = true;
            });
        new Thread(Work) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
    }

    public string Source => _microphone?.Name ?? "";
    public bool Missing => _microphone?.Missing ?? false;
    public bool Deaf => _ear.Deaf;
    public float TakeLevel() => Interlocked.Exchange(ref _level, -1);
    public double SilentSeconds => _silentFrames * 0.04;
    public bool Broken { get; private set; }
    public Exception? Error { get; private set; }

    public void Push(float[] samples)
    {
        var sum = 0f;
        foreach (var sample in samples)
            sum += sample * sample;
        var level = MathF.Sqrt(sum / samples.Length);
        _ear.Hear(level, samples.Length);
        if (level > Volatile.Read(ref _level))
            Volatile.Write(ref _level, level);
        Add(new Item(samples, 0));
    }

    void Add(Item item)
    {
        try
        {
            _queue.Add(item);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public void Freeze(int version) => Add(new Item(null, version));

    public async Task FinishAsync()
    {
        if (_microphone is not null)
        {
            await Task.Delay(200);
            await Task.Run(_microphone.Dispose);
        }
        _queue.CompleteAdding();
        await _finished.Task;
    }

    public async Task CancelAsync()
    {
        _cancelled = true;
        if (_microphone is not null)
            await Task.Run(_microphone.Dispose);
        _queue.CompleteAdding();
        await _finished.Task;
    }

    void Work()
    {
        try
        {
            using var transcriber = new Transcriber(_model(), _eager, _curious);
            var version = 0;
            var last = "";
            var before = "";
            foreach (var item in _queue.GetConsumingEnumerable())
            {
                if (_cancelled)
                    continue;
                if (item.Samples is null)
                {
                    transcriber.Drop();
                    version = item.Version;
                    last = before = "";
                    continue;
                }
                var ready = Follow(_fixer.Fix(transcriber.Feed(item.Samples)));
                var draft = _fixer.Fix(transcriber.Draft);
                _silentFrames = transcriber.SilentFrames;
                if (ready.Length == 0 && draft == last)
                    continue;
                last = draft;
                _update(new Update(version, ready, draft));
            }

            string Follow(string text)
            {
                if (_fixer.Clean)
                    text = Stammer.Follow(before, text);
                before = text.Length > 0 ? text : before;
                return text;
            }

            if (!_cancelled)
                _update(new Update(version, Follow(_fixer.Fix(transcriber.Finish())), ""));
        }
        catch (Exception error)
        {
            Log.Write(error);
            Error = error;
        }
        finally
        {
            _finished.SetResult();
        }
    }
}
