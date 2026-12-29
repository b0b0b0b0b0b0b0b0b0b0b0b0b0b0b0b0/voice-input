using System.Diagnostics;
using System.IO;
using System.Text;

namespace VoiceInput.Reading;

sealed class VoiceEngine : IDisposable
{
    public const string Speaker = "qwen-talker-1.7b-base-ru-pruned-Q4_K_M.gguf", Codec = "qwen-tokenizer-12hz-Q8_0.gguf";

    readonly Process _process;
    readonly Lock _lock = new();
    readonly StringBuilder _errors = new();
    readonly byte[] _head = new byte[44];
    int _headed;
    volatile bool _gone;
    byte? _odd;
    long _heard;
    TaskCompletionSource? _line;
    Action<float[]>? _sound;

    public Voice Voice { get; }
    public double Usual { get; set; }
    public bool Alive => !_gone && !_process.HasExited;

    public VoiceEngine(string folder, Voice voice, bool processor)
    {
        Voice = voice;
        Voices.Unpack(voice, folder);
        var start = new ProcessStartInfo(Path.Combine(folder, "engine", "qwen-tts.exe"))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in new[]
        {
            "--model", Speaker, "--codec", Codec, "--ref-spk", "voice.spk", "--ref-rvq", "voice.rvq", "--ref-text", "voice.txt",
            "--lang", "Russian", "--seed", "1", "--max-new", "500", "--stream-by-line", "-o", "-",
        })
            start.ArgumentList.Add(argument);
        if (processor)
        {
            start.ArgumentList.Add("--device");
            start.ArgumentList.Add("CPU");
        }
        _process = Process.Start(start)!;
        try
        {
            _process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        new Thread(Listen) { IsBackground = true }.Start();
        new Thread(Follow) { IsBackground = true }.Start();
    }

    public async Task SayAsync(string line, Action<float[]> sound)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = new Opening(sound);
        lock (_lock)
            (_line, _sound) = (done, opening.Add);
        try
        {
            if (!Alive)
                throw new IOException(Explain());
            await _process.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(line.Replace('\n', ' ') + "\n"));
            await _process.StandardInput.BaseStream.FlushAsync();
            await done.Task;
            for (var heard = -1L; heard != Interlocked.Read(ref _heard);)
            {
                heard = Interlocked.Read(ref _heard);
                await Task.Delay(60);
            }
            lock (_lock)
                opening.Finish();
        }
        finally
        {
            lock (_lock)
                (_line, _sound, _headed, _odd) = (null, null, 0, null);
        }
    }

    void Listen()
    {
        var buffer = new byte[32768];
        try
        {
            var stream = _process.StandardOutput.BaseStream;
            for (int count; (count = stream.Read(buffer)) > 0;)
            {
                lock (_lock)
                    Take(buffer.AsSpan(0, count));
                Interlocked.Add(ref _heard, count);
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
    }

    void Take(ReadOnlySpan<byte> bytes)
    {
        var skip = Math.Min(_head.Length - _headed, bytes.Length);
        bytes[..skip].CopyTo(_head.AsSpan(_headed));
        _headed += skip;
        bytes = bytes[skip..];
        if (bytes.Length == 0)
            return;
        var samples = new float[(bytes.Length + (_odd is null ? 0 : 1)) / 2];
        var at = 0;
        foreach (var part in bytes)
            if (_odd is { } low)
            {
                samples[at++] = (short)(low | part << 8) / 32768f;
                _odd = null;
            }
            else
                _odd = part;
        _sound?.Invoke(samples);
    }

    void Follow()
    {
        try
        {
            while (_process.StandardError.ReadLine() is { } line)
            {
                if (line.StartsWith("[Perf] Total", StringComparison.Ordinal))
                    lock (_lock)
                        _line?.TrySetResult();
                lock (_errors)
                {
                    _errors.AppendLine(line);
                    if (_errors.Length > 8000)
                        _errors.Remove(0, 4000);
                }
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
        lock (_lock)
            _line?.TrySetException(new IOException(Explain()));
    }

    string Explain()
    {
        lock (_errors)
            return "Голос остановился\n" + _errors;
    }

    public void Dispose()
    {
        if (_gone)
            return;
        _gone = true;
        try
        {
            _process.Kill();
            _process.WaitForExit(3000);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        _process.Dispose();
    }
}
