using VoiceInput.Desktop.Linux;
using VoiceInput.Desktop.Mac;

namespace VoiceInput.Desktop;

sealed class Microphone(Action<float[]> received, Action<Exception> broken) : IDisposable
{
    readonly IDisposable _source = OperatingSystem.IsMacOS()
        ? new QueueMicrophone(received)
        : new PulseMicrophone(received, broken);

    public void Dispose() => _source.Dispose();
}
