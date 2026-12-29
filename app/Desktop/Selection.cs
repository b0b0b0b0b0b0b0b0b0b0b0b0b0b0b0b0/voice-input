using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace VoiceInput.Desktop;

static class Selection
{
    static readonly string[] Terminals = ["ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "PseudoConsoleWindow", "mintty"];
    static readonly string[] Kept = [DataFormats.UnicodeText, DataFormats.Text, DataFormats.Html, DataFormats.Rtf, DataFormats.FileDrop, DataFormats.Bitmap];

    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(1);
    static uint? _seen;
    static DateTime _copied;

    static bool _taking;

    public static bool Watch()
    {
        var number = Native.GetClipboardSequenceNumber();
        var changed = !_taking && _seen is { } seen && seen != number;
        if (_taking)
            return false;
        _seen = number;
        if (!changed)
            return false;
        _copied = DateTime.Now;
        return true;
    }

    public static bool Ours()
    {
        Native.GetWindowThreadProcessId(Native.GetClipboardOwner(), out var owner);
        return owner == Environment.ProcessId;
    }

    public static string JustCopied() => Hidden() ? "" : Copied();

    public static async Task<(bool Secret, string Text)> MarkedAsync()
    {
        var mouse = Native.GetCursorPos(out var point) ? point : default;
        var asked = Task.Run(() => Ask() is var found && (found.Secret || found.Text.Length > 0) ? found : Under(mouse));
        return await Task.WhenAny(asked, Task.Delay(800)) == asked ? await asked : (false, "");
    }

    public static bool Copyable(nint window) => window != 0 && !Terminals.Contains(Native.ClassName(window));

    public static Task<string> CopyMarkedAsync(nint window) => Copyable(window) ? CopyAsync(window) : Task.FromResult("");

    static (bool Secret, string Text) Under(Native.Point point)
    {
        try
        {
            var element = AutomationElement.FromPoint(new(point.X, point.Y));
            for (var i = 0; element is not null && i < 25; i++)
            {
                if (element.Current.IsPassword)
                    return (true, "");
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out var found) && found is TextPattern pattern
                    && Chosen(pattern) is { Length: > 0 } text)
                    return (false, text);
                element = TreeWalker.RawViewWalker.GetParent(element);
            }
        }
        catch (Exception error) when (error is ElementNotAvailableException or COMException
            or InvalidOperationException or TimeoutException or UnauthorizedAccessException or ArgumentException)
        {
        }
        return (false, "");
    }

    static string Chosen(TextPattern pattern) =>
        string.Join("\n", pattern.GetSelection().Select(range => range.GetText(100_000))).Trim();

    public static async Task<string> TakeAsync()
    {
        Watch();
        var window = Native.GetForegroundWindow();
        var asked = Task.Run(Ask);
        var (secret, text) = await Task.WhenAny(asked, Task.Delay(700)) == asked ? await asked : (false, "");
        if (secret || text.Length > 0)
            return text;
        text = await CopyMarkedAsync(window);
        return text.Length == 0 && DateTime.Now - _copied < Fresh && !Hidden() ? Copied() : text;
    }

    static bool Hidden()
    {
        try
        {
            return Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing")
                || Clipboard.GetData("CanIncludeInClipboardHistory") is System.IO.Stream allowed && allowed.ReadByte() == 0;
        }
        catch (COMException)
        {
            return true;
        }
    }

    static (bool Secret, string Text) Ask()
    {
        try
        {
            if (AutomationElement.FocusedElement is not { } focused)
                return (false, "");
            if (focused.Current.IsPassword)
                return (true, "");
            if (!focused.TryGetCurrentPattern(TextPattern.Pattern, out var found) || found is not TextPattern pattern)
                return (false, "");
            return (false, Chosen(pattern));
        }
        catch (Exception error) when (error is ElementNotAvailableException or COMException
            or InvalidOperationException or TimeoutException or UnauthorizedAccessException or ArgumentException)
        {
            return (false, "");
        }
    }

    static async Task<string> CopyAsync(nint window)
    {
        for (var i = 0; Target.ModifierHeld(); i++)
        {
            if (i == 100)
                return "";
            await Task.Delay(20);
        }
        if (Native.GetForegroundWindow() != window)
            return "";
        _taking = true;
        try
        {
            return await SwapAsync();
        }
        finally
        {
            _seen = Native.GetClipboardSequenceNumber();
            _taking = false;
        }
    }

    static async Task<string> SwapAsync()
    {
        var before = Keep();
        var number = Native.GetClipboardSequenceNumber();
        if (!Target.PressCopy())
            return "";
        for (var i = 0; i < 40 && Native.GetClipboardSequenceNumber() == number; i++)
            await Task.Delay(20);
        if (Native.GetClipboardSequenceNumber() == number)
            return "";
        await Task.Delay(60);
        var text = Copied();
        Restore(before);
        return text;
    }

    public static string Copied()
    {
        for (var i = 0; i < 5; i++)
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
            }
            catch (COMException)
            {
                Thread.Sleep(30);
            }
        }
        return "";
    }

    static DataObject? Keep()
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } now)
                return null;
            var kept = new DataObject();
            var any = false;
            foreach (var format in Kept)
                if (now.GetDataPresent(format, false) && now.GetData(format, false) is { } data)
                {
                    kept.SetData(format, data);
                    any = true;
                }
            return any ? kept : null;
        }
        catch (Exception error) when (error is COMException or OutOfMemoryException or ArgumentException)
        {
            return null;
        }
    }

    static void Restore(DataObject? before)
    {
        try
        {
            if (before is null)
                Clipboard.Clear();
            else
                Clipboard.SetDataObject(before, true);
        }
        catch (COMException error)
        {
            Log.Write(error);
        }
    }
}
