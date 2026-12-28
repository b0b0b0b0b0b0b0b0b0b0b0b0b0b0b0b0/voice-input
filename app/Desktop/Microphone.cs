using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VoiceInput.Desktop;

sealed class Microphone : IDisposable
{
    readonly WasapiCapture _capture;
    readonly ManualResetEventSlim _stopped = new();

    public Microphone(Action<float[]> received, Action<Exception> broken)
    {
        using var devices = new MMDeviceEnumerator();
        _capture = new WasapiCapture(devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console), true, 60)
        {
            WaveFormat = new WaveFormat(16000, 16, 1),
        };
        _capture.DataAvailable += (_, data) =>
        {
            var source = MemoryMarshal.Cast<byte, short>(data.Buffer.AsSpan(0, data.BytesRecorded));
            if (source.IsEmpty)
                return;
            var samples = new float[source.Length];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = source[i] / 32768f;
            received(samples);
        };
        _capture.RecordingStopped += (_, end) =>
        {
            _stopped.Set();
            if (end.Exception is not null)
                broken(end.Exception);
        };
        _capture.StartRecording();
    }

    public void Dispose()
    {
        _capture.StopRecording();
        _stopped.Wait(1000);
        _capture.Dispose();
    }
}
