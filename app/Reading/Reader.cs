using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VoiceInput.Reading;

sealed class Reader(string folder, Func<double> speed, float volume = 1) : IDisposable
{
    const int Rate = 24000, Ahead = Rate * 12;

    readonly Stretch _stretch = new();
    readonly SemaphoreSlim _turn = new(1);
    VoiceEngine? _engine;
    Stress? _stress;
    CancellationTokenSource? _stop;
    bool _processor;
    DateTime _used = DateTime.Now;

    public bool Busy => _stop is { IsCancellationRequested: false };
    public bool Warm => _engine is { Alive: true };

    public void Stop() => _stop?.Cancel();

    public void Rest(TimeSpan idle)
    {
        if (!Busy && _engine is not null && DateTime.Now - _used > idle && _turn.Wait(0))
        {
            Unload();
            _turn.Release();
        }
    }

    void Unload()
    {
        _engine?.Dispose();
        (_engine, _stress, _processor) = (null, null, false);
    }

    public async Task ReadAsync(string text, Voice voice, Action started)
    {
        Stop();
        using var stop = new CancellationTokenSource();
        _stop = stop;
        await _turn.WaitAsync();
        try
        {
            if (stop.IsCancellationRequested)
                return;
            await Task.Run(() => SpeakAsync(text, voice, started, stop.Token));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        finally
        {
            _used = DateTime.Now;
            if (_stop == stop)
                _stop = null;
            _turn.Release();
        }
    }

    async Task SpeakAsync(string text, Voice voice, Action started, CancellationToken stop)
    {
        _stress ??= Stress.Load(Path.Combine(folder, "stress.bin"));
        var lines = Speakable.Load(_stress).Lines(text);
        if (lines.Count == 0)
            return;
        lock (_stretch)
            _stretch.Clear();
        using var output = new WasapiOut(AudioClientShareMode.Shared, true, 100);
        output.Init(new Source(_stretch, speed, volume, () => stop.IsCancellationRequested));
        var playing = false;
        foreach (var line in lines)
        {
            while (Waiting() > Ahead)
                await Task.Delay(50, stop);
            stop.ThrowIfCancellationRequested();
            await SayAsync(line, voice, sound =>
            {
                if (stop.IsCancellationRequested)
                    return;
                lock (_stretch)
                    _stretch.Add(sound);
                if (playing || Waiting() < Rate / 4)
                    return;
                playing = true;
                output.Play();
                started();
            }, () => playing, stop);
            lock (_stretch)
                _stretch.Add(new float[Rate / (line.EndsWith('.') || line.EndsWith('?') || line.EndsWith('!') ? 5 : 12)]);
        }
        lock (_stretch)
            _stretch.End();
        if (!playing)
        {
            output.Play();
            started();
        }
        while (Waiting() > 0)
            await Task.Delay(50, stop);
        await Task.Delay(200, stop);
    }

    async Task SayAsync(string line, Voice voice, Action<float[]> sound, Func<bool> playing, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (_engine is null || !_engine.Alive || _engine.Voice != voice)
            {
                _engine?.Dispose();
                _engine = new VoiceEngine(folder, voice, _processor);
            }
            try
            {
                var engine = _engine;
                using (stop.Register(() =>
                {
                    if (_processor)
                        engine.Dispose();
                }))
                    await Question.SayAsync(engine, line, sound, () => _processor || stop.IsCancellationRequested || playing() && Waiting() < Rate * 3 / 2);
                return;
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                throw new OperationCanceledException(stop);
            }
            catch (IOException error) when (attempt < 3 && !playing())
            {
                Log.Write(error);
                _processor = true;
            }
        }
    }

    int Waiting()
    {
        lock (_stretch)
            return _stretch.Waiting;
    }

    public void Dispose()
    {
        Stop();
        _engine?.Dispose();
    }

    sealed class Source(Stretch stretch, Func<double> speed, float volume, Func<bool> silent) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);

        public int Read(float[] buffer, int offset, int count)
        {
            var place = buffer.AsSpan(offset, count);
            var ready = 0;
            if (!silent())
                lock (stretch)
                    ready = stretch.Read(place, speed());
            place[ready..].Clear();
            if (volume != 1)
                foreach (ref var sample in place)
                    sample *= volume;
            return count;
        }
    }
}
