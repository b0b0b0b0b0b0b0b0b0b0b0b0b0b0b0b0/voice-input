using VoiceInput.Desktop.Linux;
using VoiceInput.Desktop.Mac;

namespace VoiceInput.Desktop;

sealed class Microphone(string id, Action<float[]> received, Action<Exception> broken) : IDisposable
{
    readonly IDisposable _source = OperatingSystem.IsMacOS()
        ? new QueueMicrophone(received)
        : new PulseMicrophone(Known(id) ? id : "", received, broken);

    public string Name { get; } = OperatingSystem.IsMacOS() ? "" : PulseMicrophone.NameOf(id);
    public bool Missing { get; } = id.Length > 0 && !Known(id);

    static bool Known(string id) => id.Length > 0 && List().Any(device => device.Id == id);

    public static (string Id, string Name)[] List() => OperatingSystem.IsMacOS() ? [] : PulseMicrophone.List();

    public void Dispose() => _source.Dispose();
}
