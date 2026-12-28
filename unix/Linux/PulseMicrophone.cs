using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceInput.Desktop.Linux;

sealed class PulseMicrophone : IDisposable
{
    readonly Process _process;
    readonly Thread _reader;
    volatile bool _stopping;

    public static (string Id, string Name)[] List() => [.. All().Where(device => !device.Id.EndsWith(".monitor"))];

    public static string NameOf(string id)
    {
        var all = All();
        if (all.FirstOrDefault(device => device.Id == id) is { Id: not null } known)
            return known.Name;
        var usual = Ask("get-default-source").Trim();
        return all.FirstOrDefault(device => device.Id == usual).Name ?? "";
    }

    static (string Id, string Name)[] All()
    {
        var found = new List<(string, string)>();
        var id = "";
        foreach (var line in Ask("list", "sources").Split('\n', StringSplitOptions.TrimEntries))
            if (line.StartsWith("Name: "))
                id = line[6..];
            else if (line.StartsWith("Description: ") && id.Length > 0)
            {
                found.Add((id, line[13..]));
                id = "";
            }
        return [.. found];
    }

    static string Ask(params string[] question)
    {
        try
        {
            var start = new ProcessStartInfo("pactl", question) { RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["LC_ALL"] = "C.UTF-8";
            using var process = Process.Start(start)!;
            var answer = process.StandardOutput.ReadToEndAsync();
            if (answer.Wait(2000))
                return answer.Result;
            process.Kill();
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Log.Write(error);
        }
        return "";
    }

    public PulseMicrophone(string id, Action<float[]> received, Action<Exception> broken)
    {
        _process = Process.Start(new ProcessStartInfo("parec",
            ["--format=s16le", "--rate=16000", "--channels=1", "--latency-msec=60", "--client-name=voice-input", .. id.Length > 0 ? [$"--device={id}"] : Array.Empty<string>()])
        {
            RedirectStandardOutput = true,
        })!;
        _reader = new Thread(() =>
        {
            try
            {
                var stream = _process.StandardOutput.BaseStream;
                var buffer = new byte[1920];
                while (true)
                {
                    var count = stream.ReadAtLeast(buffer, buffer.Length, false);
                    if (count < 2)
                        break;
                    var source = MemoryMarshal.Cast<byte, short>(buffer.AsSpan(0, count & ~1));
                    var samples = new float[source.Length];
                    for (var i = 0; i < samples.Length; i++)
                        samples[i] = source[i] / 32768f;
                    received(samples);
                }
                if (!_stopping)
                    broken(new IOException("Микрофон отключился"));
            }
            catch (Exception error)
            {
                if (!_stopping)
                    broken(error);
            }
        }) { IsBackground = true };
        _reader.Start();
    }

    public void Dispose()
    {
        _stopping = true;
        if (!_process.HasExited)
            _process.Kill();
        _reader.Join(1000);
        _process.Dispose();
    }
}
