using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace VoiceInput.Desktop.Mac;

sealed class MacDesktop : IDesktop
{
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    const string Services = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const int Status = 25;
    const nint EveryDesktop = 1 | 16 | 256;

    [StructLayout(LayoutKind.Sequential)]
    struct HotkeyId
    {
        public uint Signature, Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct EventKind
    {
        public uint Class, Kind;
    }

    delegate int Handler(nint next, nint happened, nint user);

    [DllImport(Carbon)]
    static extern nint GetApplicationEventTarget();
    [DllImport(Carbon)]
    static extern int InstallEventHandler(nint target, Handler handler, nuint count, ref EventKind kind, nint user, out nint installed);
    [DllImport(Carbon)]
    static extern int RegisterEventHotKey(uint key, uint modifiers, HotkeyId id, nint target, uint options, out nint hotkey);
    [DllImport(Carbon)]
    static extern int UnregisterEventHotKey(nint hotkey);
    [DllImport(Carbon)]
    static extern byte IsSecureEventInputEnabled();
    [DllImport(Services)]
    static extern byte AXIsProcessTrusted();
    [DllImport(Services)]
    static extern byte AXIsProcessTrustedWithOptions(nint options);
    [DllImport(Services)]
    static extern nint CGEventCreateKeyboardEvent(nint source, ushort key, [MarshalAs(UnmanagedType.I1)] bool down);
    [DllImport(Services)]
    static extern void CGEventSetFlags(nint happened, ulong flags);
    [DllImport(Services)]
    static extern void CGEventPost(uint tap, nint happened);
    [DllImport(Foundation)]
    static extern void CFRelease(nint value);

    readonly Pasteboard _board = new();
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly int _self = Environment.ProcessId;
    Handler? _handler;
    nint _hotkey, _front;
    int _round;

    static nint Workspace => ObjC.Call(ObjC.Class("NSWorkspace"), "sharedWorkspace");

    public string HotkeyName => "Control+Option+V";
    public event Action? Hotkey;

    public MacDesktop() => NativeLibrary.Load("/System/Library/Frameworks/AVFoundation.framework/AVFoundation");

    public void Float(Window window, bool clickThrough)
    {
        Apply();
        window.Opened += (_, _) => Apply();

        void Apply()
        {
            if (window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle { NSWindow: var handle } || handle == 0)
                return;
            ObjC.Call(handle, "setLevel:", Status);
            ObjC.Call(handle, "setCollectionBehavior:", EveryDesktop);
            ObjC.Flag(handle, "setHidesOnDeactivate:", false);
            if (ObjC.Can(handle, "_setPreventsActivation:"))
                ObjC.Flag(handle, "_setPreventsActivation:", true);
            if (clickThrough)
                ObjC.Flag(handle, "setIgnoresMouseEvents:", true);
        }
    }

    public void Start()
    {
        _handler = (_, _, _) =>
        {
            Dispatcher.UIThread.Post(() => Hotkey?.Invoke());
            return 0;
        };
        var kind = new EventKind { Class = 0x6b657962, Kind = 5 };
        InstallEventHandler(GetApplicationEventTarget(), _handler, 1, ref kind, 0, out _);
        var code = RegisterEventHotKey(9, 0x1800, new HotkeyId { Signature = 0x766f6963, Id = 1 }, GetApplicationEventTarget(), 0, out _hotkey);
        if (code != 0)
            Log.Write(new InvalidOperationException($"Клавиша занята, код {code}"));
        _watch.Tick += (_, _) => Remember();
        _watch.Start();
        Remember();
        ObjC.Call(ObjC.Call(ObjC.Class("NSApplication"), "sharedApplication"), "deactivate");
        if (AXIsProcessTrusted() == 0)
            Ask();
    }

    void Remember()
    {
        using var pool = ObjC.Autorelease();
        var front = ObjC.Call(Workspace, "frontmostApplication");
        if (front == 0 || front == _front || (int)ObjC.Call(front, "processIdentifier") == _self)
            return;
        ObjC.Call(front, "retain");
        if (_front != 0)
            ObjC.Call(_front, "release");
        _front = front;
    }

    static void Ask()
    {
        using var pool = ObjC.Autorelease();
        var yes = ObjC.Call(ObjC.Class("NSNumber"), "numberWithInt:", 1);
        AXIsProcessTrustedWithOptions(ObjC.Call(ObjC.Class("NSDictionary"), "dictionaryWithObject:forKey:", yes, ObjC.Text("AXTrustedCheckOptionPrompt")));
    }

    public string? Trouble()
    {
        if (AXIsProcessTrusted() == 0)
        {
            Ask();
            return "Чтобы печатать в другие программы, нужно разрешение: Системные настройки, Конфиденциальность и безопасность, Универсальный доступ, включи «Голосовой ввод»";
        }
        using var pool = ObjC.Autorelease();
        var allowed = ObjC.Call(ObjC.Class("AVCaptureDevice"), "authorizationStatusForMediaType:", ObjC.Text("soun"));
        return allowed is 1 or 2
            ? "Микрофон запрещён: Системные настройки, Конфиденциальность и безопасность, Микрофон, включи «Голосовой ввод»"
            : null;
    }

    public void Begin()
    {
        if (_round++ == 0)
            _board.Save();
    }

    public async Task<bool> InsertAsync(string text)
    {
        if (AXIsProcessTrusted() == 0 || IsSecureEventInputEnabled() != 0)
            return false;
        if (!await ReturnAsync())
            return false;
        _board.Put(text);
        await Task.Delay(40);
        Press(true);
        Press(false);
        await Task.Delay(200);
        return true;
    }

    async Task<bool> ReturnAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            using (ObjC.Autorelease())
            {
                var front = ObjC.Call(Workspace, "frontmostApplication");
                if (front != 0 && (int)ObjC.Call(front, "processIdentifier") != _self)
                    return true;
                if (_front == 0)
                    return false;
                ObjC.Call(_front, "activateWithOptions:", 2);
            }
            await Task.Delay(50);
        }
        return false;
    }

    static void Press(bool down)
    {
        var happened = CGEventCreateKeyboardEvent(0, 9, down);
        CGEventSetFlags(happened, 0x100000);
        CGEventPost(0, happened);
        CFRelease(happened);
    }

    public async void End()
    {
        var round = _round;
        if (round == 0)
            return;
        await Task.Delay(500);
        if (round != _round)
            return;
        _round = 0;
        _board.Restore();
    }

    public void SetAutostart(bool on)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");
        var file = Path.Combine(folder, "io.github.b0b0b0.voice-input.plist");
        var program = AppContext.BaseDirectory;
        var end = program.IndexOf(".app/", StringComparison.Ordinal);
        if (!on || end < 0)
        {
            File.Delete(file);
            return;
        }
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0"><dict>
            <key>Label</key><string>io.github.b0b0b0.voice-input</string>
            <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>{program[..(end + 4)]}</string></array>
            <key>RunAtLoad</key><true/>
            </dict></plist>
            """);
    }

    public void Open(string file) => Process.Start("/usr/bin/open", ["-t", file]).Dispose();

    public void Dispose()
    {
        _watch.Stop();
        if (_hotkey != 0)
            UnregisterEventHotKey(_hotkey);
        if (_round > 0)
            _board.Restore();
    }
}
