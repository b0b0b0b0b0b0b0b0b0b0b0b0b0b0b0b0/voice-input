using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace VoiceInput.Desktop;

sealed class Microphone : IDisposable
{
    readonly WasapiCapture _capture;
    readonly ManualResetEventSlim _stopped = new();

    public string Name { get; }
    public bool Missing { get; }

    public static (string Id, string Name)[] List()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            var found = new List<(string, string)>();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                using (device)
                    found.Add((device.ID, device.FriendlyName));
            return [.. found];
        }
        catch (COMException error)
        {
            Log.Write(error);
            return [];
        }
    }

    static MMDevice? Find(MMDeviceEnumerator devices, string id)
    {
        if (id.Length == 0)
            return null;
        try
        {
            var device = devices.GetDevice(id);
            if (device.State == DeviceState.Active && device.DataFlow == DataFlow.Capture)
                return device;
            device.Dispose();
        }
        catch (Exception error) when (error is COMException or ArgumentException)
        {
        }
        return null;
    }

    public Microphone(string id, Action<float[]> received, Action<Exception> broken)
    {
        using var devices = new MMDeviceEnumerator();
        var chosen = Find(devices, id);
        Missing = id.Length > 0 && chosen is null;
        var device = chosen ?? devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
        Name = device.FriendlyName;
        _capture = new WasapiCapture(device, true, 60)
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
