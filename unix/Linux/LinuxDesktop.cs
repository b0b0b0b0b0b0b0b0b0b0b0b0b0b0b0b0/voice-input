using System.Diagnostics;
using Avalonia.Controls;

namespace VoiceInput.Desktop.Linux;

sealed class LinuxDesktop : IDesktop
{
    const string Base = "org.gnome.settings-daemon.plugins.media-keys";
    const string Root = "/org/gnome/settings-daemon/plugins/media-keys/custom-keybindings/voice-input";

    static readonly bool Wayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
    static readonly (string Path, string Key)[] Hotkeys = [(Root + "-1/", "Pause"), (Root + "-2/", "<Control><Alt>v")];

    readonly nint _display = X11.XOpenDisplay(null);
    readonly Clipboard _clipboard = new();
    IKeys? _keys;
    Task _restore = Task.CompletedTask;

    public string HotkeyName => "Pause или Ctrl+Alt+V";

    public event Action? Hotkey { add { } remove { } }

    public string? Trouble() => null;

    public void Float(Window window, bool clickThrough)
    {
        if (window.TryGetPlatformHandle() is not { } handle || _display == 0)
            return;
        X11.Unmanaged(_display, handle.Handle, clickThrough);
        window.Opened += (_, _) => X11.Raise(_display, handle.Handle);
    }

    public void Start()
    {
        try
        {
            _keys ??= Wayland ? new VirtualKeyboard() : new XKeys();
        }
        catch (Exception error)
        {
            Log.Write(error);
        }
        try
        {
            AddHotkeys();
        }
        catch (Exception error)
        {
            Log.Write(error);
        }
    }

    static void AddHotkeys()
    {
        if (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.Contains("GNOME") != true)
            return;
        var known = Settings("get", Base, "custom-keybindings").Trim();
        var paths = known.Split('\'').Where(part => part.StartsWith('/')).ToList();
        foreach (var (path, key) in Hotkeys)
        {
            if (paths.Contains(path))
                continue;
            paths.Add(path);
            var schema = $"{Base}.custom-keybinding:{path}";
            Settings("set", schema, "name", "Голосовой ввод");
            Settings("set", schema, "command", "voice-input --toggle");
            Settings("set", schema, "binding", key);
        }
        var list = "[" + string.Join(", ", paths.Select(path => $"'{path}'")) + "]";
        if (list != known)
            Settings("set", Base, "custom-keybindings", list);
    }

    static string Settings(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("gsettings", arguments) { RedirectStandardOutput = true })!;
        var answer = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? answer : throw new InvalidOperationException("gsettings: " + string.Join(' ', arguments));
    }

    public void Begin()
    {
        _restore.Wait(1000);
        _clipboard.Save();
    }

    public async Task<bool> InsertAsync(string text)
    {
        try
        {
            _keys ??= Wayland ? new VirtualKeyboard() : new XKeys();
            await _clipboard.PutAsync(text);
            await Task.Delay(60);
            _keys.Paste();
            await Task.Delay(180);
            return true;
        }
        catch (Exception error)
        {
            Log.Write(error);
            return false;
        }
    }

    public void End() => _restore = Task.Run(async () =>
    {
        await Task.Delay(400);
        await _clipboard.RestoreAsync();
    });

    public void SetAutostart(bool on)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart");
        var file = Path.Combine(folder, "voice-input.desktop");
        if (!on)
        {
            File.Delete(file);
            return;
        }
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, "[Desktop Entry]\nType=Application\nName=Голосовой ввод\nExec=voice-input\nIcon=voice-input\n");
    }

    public void Open(string file) => Process.Start(new ProcessStartInfo("xdg-open", [file]))?.Dispose();

    public void Dispose() => _keys?.Dispose();
}
