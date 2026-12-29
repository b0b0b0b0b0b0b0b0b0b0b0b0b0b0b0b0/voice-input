using System.Text.RegularExpressions;

namespace VoiceInput.Reading;

static partial class Chat
{
    const string Named = "\u0001", Nameless = "\u0002";

    public static string Clean(string text)
    {
        if (Stamp().IsMatch(text) || Panel().IsMatch(text))
            return Discord(text);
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
        return Tell(said) ?? text;
    }

    static string Discord(string text)
    {
        var marked = Stamp().Replace(text, found => found.Groups["open"].Success ? $"\n{Nameless}\n" : $"\n{Named}\n");
        var lines = Tidy([.. marked.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)]);
        var said = new List<(string Name, List<string> Lines)> { ("", []) };
        foreach (var line in lines)
        {
            if (line == Nameless)
                continue;
            if (line != Named)
            {
                said[^1].Lines.Add(line);
                continue;
            }
            var before = said[^1].Lines;
            while (before.Count > 0 && before[^1].All(sign => sign is '—' or '-' or ' '))
                before.RemoveAt(before.Count - 1);
            if (before.Count > 1 && Tag().IsMatch(before[^1]))
                before.RemoveAt(before.Count - 1);
            var name = "";
            if (before.Count > 0)
            {
                name = Tail().Replace(before[^1], "");
                before.RemoveAt(before.Count - 1);
            }
            var quote = Enumerable.Range(1, 3).FirstOrDefault(back => back <= before.Count && Mention().IsMatch(before[^back]));
            if (quote > 1)
                before.RemoveRange(before.Count - quote, quote);
            else if (before.Count > 0 && before[^1].StartsWith('@')
                && said.SelectMany(part => part.Lines).SkipLast(1).Any(old => old.Length > 0 && before[^1].EndsWith(" " + old)))
                before.RemoveAt(before.Count - 1);
            said.Add((name, []));
        }
        return Tell(said) ?? string.Join("\n\n", said[0].Lines);
    }

    static List<string> Tidy(string[] lines)
    {
        var kept = new List<string>();
        var panel = false;
        foreach (var line in lines)
        {
            if (Hint().IsMatch(line))
            {
                if (Hint().Match(line).Length == line.Length && kept.Count > 0 && Emoji().IsMatch(kept[^1]))
                    kept.RemoveAt(kept.Count - 1);
                panel = true;
            }
            else if (React().Match(line) is { Success: true } react)
            {
                while (!panel && !react.Groups["count"].Success && kept.Count > 1 && Counter().IsMatch(kept[^1]))
                    kept.RemoveAt(kept.Count - 1);
                panel = true;
            }
            else if (!(panel && Button().IsMatch(line)) && !Edited().IsMatch(line) && !Divider().IsMatch(line))
            {
                panel = false;
                kept.Add(line);
            }
        }
        return kept;
    }

    static string? Tell(List<(string Name, List<string> Lines)> said)
    {
        var names = said.Select(part => part.Name).Where(name => name.Length > 0).ToArray();
        if (names.Length == 0)
            return null;
        var many = names.Distinct().Count() > 1;
        var before = "";
        var ready = new List<string>();
        foreach (var (name, lines) in said)
        {
            var body = string.Join('\n', lines).Trim();
            if (body.Length == 0)
                continue;
            ready.Add(many && name.Length > 0 && name != before ? $"{Nick(name)}.\n{body}" : body);
            before = name;
        }
        return string.Join("\n\n", ready);
    }

    static string Nick(string name) => Leet().Replace(name, found => found.Value == "0" ? "o" : "ch");

    [GeneratedRegex(@"(?<=[A-Za-z])[04](?=[A-Za-z])")]
    private static partial Regex Leet();
    [GeneratedRegex(@"(?:—\s*)?(?<open>\[\s*)?(?:(?:вчера|сегодня|yesterday|today)(?:\s*(?:в|at|,))?\s*|\d{1,2}[./]\d{1,2}[./]\d{2,4},?\s*)?(?<!\d)\d{1,2}:\d{2}(?:\s?[AP]M)?\s*\]?\s*(?:(?:понедельник|вторник|среда|четверг|пятница|суббота|воскресенье),?\s*\d{1,2}\s+\p{L}+\s+\d{4}\s*г\.?(?:\s*в|,)?|(?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)day,?\s*(?:\p{L}+\s+\d{1,2}|\d{1,2}\s+\p{L}+),?\s+\d{4}(?:\s*at|,)?)\s*\d{1,2}:\d{2}(?:\s?[AP]M)?(?:\s*\])?", RegexOptions.IgnoreCase)]
    private static partial Regex Stamp();
    [GeneratedRegex(@"нажмите, чтобы отреагировать|click to react|^[ \t]*(?:добавить реакцию|add reaction)[ \t\r]*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Panel();
    [GeneratedRegex(@"[.,]?\s*(?:нажмите, чтобы отреагировать|click to react)\.?", RegexOptions.IgnoreCase)]
    private static partial Regex Hint();
    [GeneratedRegex(@"^(?<count>\d+ )?(?:добавить реакцию|add reaction)$", RegexOptions.IgnoreCase)]
    private static partial Regex React();
    [GeneratedRegex(@"^(?:ответить|переслать|ещё|еще|изменить|редактировать|создать ветку|reply|forward|more|edit|create thread)$", RegexOptions.IgnoreCase)]
    private static partial Regex Button();
    [GeneratedRegex(@"^\((?:изменено|ред\.|edited)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex Edited();
    [GeneratedRegex(@"^\d{1,2} \p{L}+ \d{4} г\.$")]
    private static partial Regex Divider();
    [GeneratedRegex(@"^(?::[\w~+-]+:|[\w~+-]*[A-Za-z][\w~+-]*|[^\p{L}\d]+)$")]
    private static partial Regex Emoji();
    [GeneratedRegex(@"^(?:\d{1,4}|:[\w~+-]+:|[^\p{L}\d]+)$")]
    private static partial Regex Counter();
    [GeneratedRegex(@"^[\p{Lu}\d]{2,4}$")]
    private static partial Regex Tag();
    [GeneratedRegex(@"(?:\s+\p{Lu}{2,4})?\s*—?$")]
    private static partial Regex Tail();
    [GeneratedRegex(@"^@\S+(?: \p{Lu}{2,4})?$")]
    private static partial Regex Mention();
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
