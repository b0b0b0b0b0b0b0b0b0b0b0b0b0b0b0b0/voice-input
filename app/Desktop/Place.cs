using System.Text.RegularExpressions;

namespace VoiceInput.Desktop;

readonly partial record struct Place(string Id, string Name, string Title)
{
    [GeneratedRegex(@"^[\s•●*]*(?:\(\d+\+?\)[\s•●*]*)?|\s*[–—-]?\s*\(\d+\+?\)\s*$")]
    private static partial Regex Counter();

    [GeneratedRegex(@"[\p{L}\d]+")]
    private static partial Regex Words();

    static readonly string[] Browsers =
        ["chrome", "msedge", "firefox", "browser", "opera", "brave", "vivaldi", "arc", "zen", "thorium", "chromium", "waterfox", "librewolf"];

    internal static bool App(bool web, string process) => web && !Browsers.Contains(process, StringComparer.OrdinalIgnoreCase);

    static string Plain(string title) => Counter().Replace(title, "").Trim();

    internal static bool Telling(string title, string process) =>
        Words().Matches(Plain(title)).Any(word => !process.Contains(word.Value, StringComparison.OrdinalIgnoreCase)
            && !word.Value.Equals("desktop", StringComparison.OrdinalIgnoreCase));

    public bool Differs(Place now, bool chat) =>
        (Name.Length > 0 && now.Name.Length > 0 && Name != now.Name)
        || (chat && Plain(Title) != Plain(now.Title))
        || (Id.Length > 0 && now.Id.Length > 0 && Id != now.Id);

    public bool Moved(Place now, bool chat, string process, bool jumped, bool away, bool acted)
    {
        if (Name.Length > 0 && now.Name.Length > 0 && Name != now.Name)
            return acted || jumped || away;
        if (!jumped && !away)
            return false;
        if (chat && Plain(Title) != Plain(now.Title))
            return true;
        if (chat && Telling(now.Title, process))
            return false;
        return away || (Id.Length > 0 && now.Id.Length > 0 && Id != now.Id);
    }
}
