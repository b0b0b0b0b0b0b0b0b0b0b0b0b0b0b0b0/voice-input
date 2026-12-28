using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceInput.Desktop.Linux;

sealed class PulseMicrophone : IDisposable
{
    readonly Process _process;
    readonly Thread _reader;
    volatile bool _stopping;

    public PulseMicrophone(Action<float[]> received, Action<Exception> broken)
    {
        _process = Process.Start(new ProcessStartInfo("parec",
            ["--format=s16le", "--rate=16000", "--channels=1", "--latency-msec=60", "--client-name=voice-input"])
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
