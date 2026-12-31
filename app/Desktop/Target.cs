using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace VoiceInput.Desktop;

enum Obstacle { None, Password, Elevated, Game }

enum InsertResult { Done, WindowChanged, KeysHeld, Failed, Password, FieldLost, ChatChanged, Emptied }

readonly record struct InsertReport(InsertResult Result, int Sent);

sealed class Target(nint window, params string[] toEnd)
{
    static readonly string[] Games = ["GLFW30", "LWJGL", "UnityWndClass", "SDL_app", "UnrealWindow", "Valve001"];
    static readonly string[] Shell =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow"];

    static readonly string[] Popups = ["Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "#32768"];

    readonly record struct Focus(bool Password, bool Field, bool AtEnd, bool Selected, System.Windows.Rect Place,
        string Id, string Name, bool Web, bool Empty);

    readonly Touches _touches = new(window);
    readonly string _title = Native.Title(window);
    bool _hadField;
    bool _toEnd;
    bool _chat;
    System.Windows.Rect _place;
    Place _source;
    string _process = "";
    bool _web, _jumped, _away, _lost, _told, _filled;
    Click? _chosen;

    public nint Window => window;
    public bool IsShell => window == 0 || Shell.Contains(Native.ClassName(window));
    public bool SameTitle => _title == Native.Title(window);

    public static Target Current(params string[] toEnd) => new(Native.GetForegroundWindow(), toEnd);

    public static bool FullScreen(nint window)
    {
        if (window == 0 || Shell.Contains(Native.ClassName(window)) || Native.IsZoomed(window))
            return false;
        Native.GetWindowRect(window, out var rect);
        var screen = Native.Monitor(Native.MonitorFromWindow(window, 2)).Monitor;
        return rect.Left <= screen.Left && rect.Top <= screen.Top
            && rect.Right >= screen.Right && rect.Bottom >= screen.Bottom;
    }

    public async Task<Obstacle> CheckAsync()
    {
        if (Games.Contains(Native.ClassName(window)))
            return Obstacle.Game;
        if (IsElevated(window) && !Environment.IsPrivilegedProcess)
            return Obstacle.Elevated;
        var focus = await FocusAsync();
        _hadField = focus?.Field ?? false;
        _place = focus?.Place ?? System.Windows.Rect.Empty;
        _process = ProcessName();
        _source = Now(focus);
        _web = focus?.Web ?? false;
        _chat = toEnd.Contains(_process, StringComparer.OrdinalIgnoreCase);
        _toEnd = _chat || focus?.AtEnd == true;
        _touches.Forget();
        _touches.TakeInside();
        _touches.TakeJumped();
        _touches.TakeEntered();
        _touches.Settle();
        return focus?.Password == true ? Obstacle.Password : Obstacle.None;
    }

    static bool IsElevated(nint window)
    {
        Native.GetWindowThreadProcessId(window, out var id);
        if (id == 0)
            return false;
        var process = Native.OpenProcess(0x1000, false, id);
        if (process == 0)
            return Marshal.GetLastWin32Error() == 5;
        try
        {
            if (!Native.OpenProcessToken(process, 8, out var token))
                return Marshal.GetLastWin32Error() == 5;
            try
            {
                return Native.GetTokenInformation(token, 20, out var elevated, 4, out _) && elevated != 0;
            }
            finally
            {
                Native.CloseHandle(token);
            }
        }
        finally
        {
            Native.CloseHandle(process);
        }
    }

    public void Watch()
    {
        _touches.Poll();
        if (_touches.TakeJumped())
            (_jumped, _chosen) = (true, null);
        if (_touches.TakeInside() is not { } click)
            return;
        Native.GetWindowRect(window, out var rect);
        if (Near(_place, _chat, rect, click))
            (_away, _chosen) = (false, click);
        else
            (_away, _jumped, _chosen) = (_away || _chat || (_web && Sane(_place)), true, null);
    }

    public void ForgetEntered() => _touches.TakeEntered();

    public async Task<bool> EmptiedAsync()
    {
        Watch();
        var emptied = _touches.TakeEntered();
        if (!emptied && _filled && Native.GetForegroundWindow() == window)
            emptied = await FocusAsync() is { Field: true, Empty: true };
        _filled &= !emptied;
        return emptied;
    }

    async Task NoteAsync()
    {
        await Task.Delay(250);
        if (Native.GetForegroundWindow() == window && await FocusAsync() is { Field: true, Empty: false })
            _filled = true;
    }

    static bool Sane(System.Windows.Rect place) => !place.IsEmpty && place is { Width: >= 100, Height: >= 15 };

    internal static bool Near(System.Windows.Rect place, bool chat, Native.Rect rect, Click click)
    {
        if (!Sane(place))
            return !chat || Chosen(false, true, rect, click.Y);
        return click.X >= place.Left - 60 && click.X <= place.Right + 160 && click.Y >= place.Top - 80 && click.Y <= place.Bottom + 80;
    }

    Place Now(Focus? focus) => new(focus?.Id ?? "", focus?.Name ?? "", Native.Title(window));

    bool Changed(Focus? focus)
    {
        Watch();
        var now = Now(focus);
        var titled = _chat || Place.App(_web, _process);
        var differs = _source.Differs(now, titled);
        _lost = _source.Moved(now, titled, _process, _jumped, _away, _touches.Acted) && (differs || !_told || focus is null);
        _told |= _lost && differs;
        if (_lost)
            return true;
        (_jumped, _away, _chosen) = (false, false, null);
        _touches.Settle();
        if (focus is { Field: true } known)
            (_place, _source) = (known.Place, Now(focus));
        else
            _source = _source with { Title = Native.Title(window) };
        return false;
    }

    public Click? TakeClickElsewhere()
    {
        if (!_lost || _chosen is not { } chosen)
            return ClickElsewhere();
        _chosen = null;
        return chosen;
    }

    Click? ClickElsewhere() =>
        _touches.TakeElsewhere() is { } click && click.Window != 0 && !IsOurs(click.Window)
            && !Shell.Contains(Native.ClassName(click.Window)) ? click : null;

    public bool Calm => _touches.Calmed && !ModifierHeld();
    public bool Exists => Native.IsWindow(window);
    public bool Open => Exists && !Native.IsIconic(window);

    public static bool Popup(nint front) => IsOurs(front) || Popups.Contains(Native.ClassName(front));

    public static bool CanLeave(nint front) => !FullScreen(front) && !Games.Contains(Native.ClassName(front));

    static bool CanRestore(nint front) =>
        front != 0 && !IsOurs(front) && !Shell.Contains(Native.ClassName(front)) && Native.IsWindow(front);

    public async Task<InsertReport> ReturnAndInsertAsync(string text, bool enter, nint pill)
    {
        var front = Native.GetForegroundWindow();
        var away = front != window;
        if (away && (IsShell || !CanLeave(front)))
            return new(InsertResult.WindowChanged, 0);
        if (away && _lost)
            return new(InsertResult.ChatChanged, 0);
        using var cover = away && CanRestore(front) ? new Cover(front, pill) : null;
        if (away && !await ActivateAsync())
            return new(InsertResult.WindowChanged, 0);
        var report = await InsertAsync(text, enter);
        if (away && CanRestore(front) && Native.GetForegroundWindow() == window)
            await new Target(front).ActivateAsync();
        return report;
    }

    static bool IsOurs(nint other)
    {
        Native.GetWindowThreadProcessId(other, out var id);
        return id == Environment.ProcessId;
    }

    public bool Chosen(Click click)
    {
        Native.GetWindowRect(window, out var rect);
        var inside = _hadField && (_place.IsEmpty || _place.Contains(click.X, click.Y));
        return Chosen(inside, _chat, rect, click.Y);
    }

    internal static bool Chosen(bool field, bool chat, Native.Rect rect, int clickY) =>
        field || (chat && clickY > rect.Bottom - Math.Max(90, rect.Height / 8));

    string ProcessName()
    {
        Native.GetWindowThreadProcessId(window, out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return "";
        }
    }

    static bool Blank(AutomationElement element) =>
        element.TryGetCurrentPattern(TextPattern.Pattern, out var found) && found is TextPattern pattern
        && string.IsNullOrWhiteSpace(pattern.DocumentRange.GetText(64).Trim('\u200B', '\uFEFF'));

    internal static (bool AtEnd, bool Selected) Caret(AutomationElement element)
    {
        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var found) || found is not TextPattern pattern)
            return default;
        var selection = pattern.GetSelection();
        if (selection.Length == 0)
            return default;
        var selected = selection[0].GetText(1).Length > 0;
        var rest = pattern.DocumentRange.Clone();
        rest.MoveEndpointByRange(TextPatternRangeEndpoint.Start, selection[0], TextPatternRangeEndpoint.End);
        return (string.IsNullOrWhiteSpace(rest.GetText(64).Trim('\u200B', '\uFEFF')), selected);
    }

    static async Task<Focus?> FocusAsync()
    {
        var question = Task.Run<Focus?>(() =>
        {
            try
            {
                if (AutomationElement.FocusedElement is not { } focused)
                    return null;
                var element = focused.Current;
                var field = element.ControlType == ControlType.Edit
                    || (element.ControlType == ControlType.Document && element.FrameworkId != "Chrome");
                var (atEnd, selected) = field && !element.IsPassword ? Caret(focused) : default;
                return new Focus(element.IsPassword, field, atEnd, selected, element.BoundingRectangle,
                    string.Join('.', focused.GetRuntimeId() ?? []), field ? element.Name ?? "" : "", element.FrameworkId == "Chrome",
                    field && !element.IsPassword && Blank(focused));
            }
            catch (Exception error) when (error is ElementNotAvailableException or COMException
                or InvalidOperationException or TimeoutException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }
        });
        return await Task.WhenAny(question, Task.Delay(500)) == question ? await question : null;
    }

    public async Task<bool> ActivateAsync()
    {
        if (!Native.IsWindow(window))
            return false;
        if (Native.IsIconic(window))
            Native.ShowWindow(window, 9);
        Send([new Native.Input()]);
        Native.SetForegroundWindow(window);
        for (var i = 0; i < 25; i++)
        {
            if (Native.GetForegroundWindow() == window)
            {
                await Task.Delay(120);
                return true;
            }
            await Task.Delay(20);
        }
        return false;
    }

    public async Task<InsertReport> InsertAsync(string text, bool enter, bool returning = false)
    {
        if (Native.GetForegroundWindow() != window || IsShell)
            return new(InsertResult.WindowChanged, 0);
        for (Watch(); _touches.Busy; Watch())
            await Task.Delay(50);
        var focus = await FocusAsync();
        for (var i = 0; i < 15 && _toEnd && _touches.Moved && focus is { Selected: true, Password: false }; i++)
        {
            await Task.Delay(400);
            Watch();
            focus = await FocusAsync();
        }
        if (Native.GetForegroundWindow() != window)
            return new(InsertResult.WindowChanged, 0);
        if (focus?.Password == true)
            return new(InsertResult.Password, 0);
        if (!_touches.Moved && focus is not null)
        {
            _toEnd |= focus.Value.AtEnd;
            _hadField |= focus.Value.Field;
        }
        if (_hadField && focus is { Field: false })
            return new(InsertResult.FieldLost, 0);
        var held = false;
        for (var i = 0; ModifierHeld(); i++)
        {
            if (i == 150)
                return new(InsertResult.KeysHeld, 0);
            held = true;
            Watch();
            await Task.Delay(20);
        }
        if (held)
            focus = await FocusAsync();
        if (focus?.Password == true)
            return new(InsertResult.Password, 0);
        if (returning && Native.GetForegroundWindow() != window)
            return new(InsertResult.WindowChanged, 0);
        if (returning && _hadField && focus is not { Field: true })
            return new(InsertResult.FieldLost, 0);
        if (returning && _source.Differs(Now(focus), _chat || _web))
            return new(InsertResult.ChatChanged, 0);
        if (Changed(focus))
            return new(InsertResult.ChatChanged, 0);
        text = text.Replace("\r\n", "\n");
        if (_toEnd && _touches.Moved)
        {
            if (!Send([Key(0x11, false), Key(0x23, false, 1), Key(0x23, true, 1), Key(0x11, true)]))
                return new(InsertResult.Failed, 0);
            await Task.Delay(60);
        }
        Watch();
        if (_touches.Entered)
            return new(InsertResult.Emptied, 0);
        for (var start = 0; start < text.Length;)
        {
            var end = Math.Min(text.Length, start + 40);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
                end--;
            if (Native.GetForegroundWindow() != window)
                return new(InsertResult.WindowChanged, start);
            if (ModifierHeld())
                return new(InsertResult.KeysHeld, start);
            if (!Send(Keys(text.AsSpan(start, end - start))))
                return new(InsertResult.Failed, start);
            start = end;
            await Task.Delay(8);
        }
        if (enter && SameTitle && Native.GetForegroundWindow() == window)
        {
            await Task.Delay(80);
            var last = await FocusAsync();
            if (SameTitle && Native.GetForegroundWindow() == window && !Changed(last))
                Send([Key(0x0D, false), Key(0x0D, true)]);
        }
        _touches.Forget();
        if (text.Contains('\n'))
            _touches.TakeEntered();
        _ = NoteAsync();
        return new(InsertResult.Done, text.Length);
    }

    internal static bool PressCopy() => Send([Key(0x11, false), Key(0x43, false), Key(0x43, true), Key(0x11, true)]);

    internal static bool ModifierHeld() =>
        new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(key => Native.GetAsyncKeyState(key) < 0);

    internal static Native.Input[] Keys(ReadOnlySpan<char> text)
    {
        var keys = new List<Native.Input>(text.Length * 2);
        foreach (var letter in text)
        {
            if (letter == '\n')
            {
                keys.AddRange([Key(0x10, false), Key(0x0D, false), Key(0x0D, true), Key(0x10, true)]);
                continue;
            }
            keys.Add(Letter(letter, 4));
            keys.Add(Letter(letter, 6));
        }
        return [.. keys];
    }

    static Native.Input Letter(char letter, uint flags) =>
        new() { Type = 1, Keyboard = new() { Scan = letter, Flags = flags } };

    static Native.Input Key(ushort key, bool up, uint flags = 0) =>
        new() { Type = 1, Keyboard = new() { Key = key, Flags = flags | (up ? 2u : 0u) } };

    static bool Send(Native.Input[] keys) =>
        Native.SendInput((uint)keys.Length, keys, Marshal.SizeOf<Native.Input>()) == keys.Length;
}
