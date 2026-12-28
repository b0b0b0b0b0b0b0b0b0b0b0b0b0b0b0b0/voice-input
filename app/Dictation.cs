using System.Collections.Concurrent;
using VoiceInput.Desktop;
using VoiceInput.Speech;

namespace VoiceInput;

readonly record struct Update(int Version, string Ready, string Draft);

sealed class Dictation
{
    readonly record struct Item(float[]? Samples, int Version);

    readonly BlockingCollection<Item> _queue = [];
    readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Func<SpeechModel> _model;
    readonly WordFixer _fixer;
    readonly Action<Update> _update;
    readonly bool _eager;
    readonly Microphone? _microphone;
    volatile bool _cancelled;
    float _level = -1;
    volatile int _silentFrames;
    volatile float _loudest;
    volatile int _taken;

    public Dictation(Func<SpeechModel> model, WordFixer fixer, Action<Update> update, bool eager, bool microphone = true, string device = "")
    {
        _model = model;
        _fixer = fixer;
        _update = update;
        _eager = eager;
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
    public bool Deaf => _taken > 16000 * 6 && _loudest < 0.0008f;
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
        _taken = Math.Min(_taken + samples.Length, 1 << 24);
        _loudest = Math.Max(_loudest, level);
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
            using var transcriber = new Transcriber(_model(), _eager);
            var version = 0;
            var last = "";
            foreach (var item in _queue.GetConsumingEnumerable())
            {
                if (_cancelled)
                    continue;
                if (item.Samples is null)
                {
                    transcriber.Drop();
                    version = item.Version;
                    last = "";
                    continue;
                }
                var ready = _fixer.Fix(transcriber.Feed(item.Samples));
                var draft = _fixer.Fix(transcriber.Draft);
                _silentFrames = transcriber.SilentFrames;
                if (ready.Length == 0 && draft == last)
                    continue;
                last = draft;
                _update(new Update(version, ready, draft));
            }
            if (!_cancelled)
                _update(new Update(version, _fixer.Fix(transcriber.Finish()), ""));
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
