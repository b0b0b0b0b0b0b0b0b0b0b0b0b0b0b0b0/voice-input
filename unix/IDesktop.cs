using Avalonia.Controls;

namespace VoiceInput.Desktop;

interface IDesktop : IDisposable
{
    string HotkeyName { get; }
    event Action? Hotkey;
    string? Trouble();
    void Float(Window window, bool clickThrough);
    void Start();
    void Begin();
    Task<bool> InsertAsync(string text);
    void End();
    void SetAutostart(bool on);
    void Open(string file);
}
