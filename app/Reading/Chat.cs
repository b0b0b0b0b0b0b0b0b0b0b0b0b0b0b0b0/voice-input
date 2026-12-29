using System.Text.RegularExpressions;

namespace VoiceInput.Reading;

static partial class Chat
{
    public static string Clean(string text)
    {
        var said = new List<(string Name, List<string> Lines)>();
        var quote = false;
        var all = text.ReplaceLineEndings("\n").Split('\n');
        var dashes = Enumerable.Range(0, all.Length - 1)
            .Where(i => Dash().IsMatch(all[i]) && all[i + 1].Trim().Length > 0 && !Dash().IsMatch(all[i + 1])).ToHashSet();
        if (dashes.Count == 1 && !dashes.Any(i => Dash().Match(all[i]).Groups["day"].Success))
            dashes.Clear();
        for (var i = 0; i < all.Length; i++)
        {
            var line = all[i];
            var head = new[] { Front(), Behind(), Phone() }.Select(kind => kind.Match(line)).FirstOrDefault(found => found.Success)
                ?? (dashes.Contains(i) ? Dash().Match(line) : null);
            if (head is null)
            {
                if (said.Count == 0)
                    said.Add(("", []));
                quote &= line.StartsWith('>');
                if (!quote && !(said[^1].Name.Length > 0 && Service().IsMatch(line)))
                    said[^1].Lines.Add(line);
                continue;
            }
            var (name, rest) = (Answer().Replace(head.Groups["name"].Value, "").Trim(), head.Groups["text"].Value);
            quote = Answer().IsMatch(head.Groups["name"].Value);
            said.Add((name, Service().IsMatch(rest) ? [] : [rest]));
        }
        var names = said.Select(part => part.Name).Where(name => name.Length > 0).ToArray();
        if (names.Length == 0)
            return text;
        var many = names.Distinct().Count() > 1;
        var before = "";
        var ready = new List<string>();
        foreach (var (name, lines) in said)
        {
            var body = string.Join('\n', lines).Trim();
            if (body.Length == 0)
                continue;
            ready.Add(many && name.Length > 0 && name != before ? $"{name}.\n{body}" : body);
            before = name;
        }
        return string.Join("\n\n", ready);
    }

    [GeneratedRegex(@"^\[\d{1,2}[./]\d{1,2}[./]\d{2,4},? \d{1,2}:\d{2}(?::\d{2})?(?: [AP]M)?\] (?<name>[^:\n]{1,80}):(?: (?<text>.*))?$")]
    private static partial Regex Front();
    [GeneratedRegex(@"^(?<name>[^\[\n]{1,80}), \[\d{1,2}[./]\d{1,2}[./]\d{2,4},? \d{1,2}:\d{2}(?::\d{2})?(?: [AP]M)?\]:?(?<text>)$")]
    private static partial Regex Behind();
    [GeneratedRegex(@"^\[\d{1,2}:\d{2}(?::\d{2})?(?:, \d{1,2}[./]\d{1,2}[./]\d{2,4})?\] ?(?<name>[^:\n]{1,80}): (?<text>.*)$")]
    private static partial Regex Phone();
    [GeneratedRegex(@"^(?<name>[^\n]{1,40}?)\s?—\s?(?<day>(?:вчера|сегодня)(?: в|,)? |\d{1,2}\.\d{1,2}\.\d{2,4},? )?\d{1,2}:\d{2}(?<text>)$", RegexOptions.IgnoreCase)]
    private static partial Regex Dash();
    [GeneratedRegex(@" (?:в ответ|in reply to) .*$")]
    private static partial Regex Answer();
    [GeneratedRegex(@"^(?:Переслано от .*|Forwarded from .*|\[ ?[^\]\n]{1,30} ?\])$")]
    private static partial Regex Service();
}
