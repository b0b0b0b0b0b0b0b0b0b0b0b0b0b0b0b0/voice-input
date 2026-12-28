using System.IO;
using System.Text.RegularExpressions;

namespace VoiceInput.Speech;

sealed class WordFixer
{
    public static string Starter
    {
        get
        {
            using var stream = typeof(WordFixer).Assembly.GetManifestResourceStream("dictionary.txt")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    readonly List<(Regex Heard, string Written)> _rules = [];

    public WordFixer(string text)
    {
        var pairs = Pairs(text);
        foreach (var (heard, written) in pairs.OrderByDescending(pair => pair.Heard.Length))
        {
            var body = string.Join(@"[\s\-]+", heard.TrimEnd('*').Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
                .Select(word => Regex.Escape(word).Replace("ё", "[её]").Replace("Ё", "[её]")));
            var ending = heard.EndsWith('*') ? @"\p{L}{0,3}" : "";
            _rules.Add((new Regex($@"(?<![\p{{L}}\d]){body}{ending}(?![\p{{L}}\d])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), written));
        }
    }

    static List<(string Heard, string Written)> Pairs(string text)
    {
        var pairs = new List<(string Heard, string Written)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var cut = line.IndexOf('=');
            if (line.StartsWith('#') || cut <= 0)
                continue;
            var written = line[..cut].Trim();
            foreach (var heard in line[(cut + 1)..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                if (heard.Any(char.IsLetterOrDigit))
                    pairs.Add((heard, written));
        }
        return pairs;
    }

    static string Plain(string heard) => heard.TrimEnd('*').ToLowerInvariant().Replace('ё', 'е').Replace('-', ' ');

    internal static string Fresh(string starter, string mine, string delivered)
    {
        var known = Pairs(mine).Select(pair => Plain(pair.Heard)).Concat(delivered.Split('\n').Select(line => Plain(line.Trim()))).ToHashSet();
        return string.Concat(Pairs(starter).Where(pair => !known.Contains(Plain(pair.Heard)))
            .GroupBy(pair => pair.Written, pair => pair.Heard)
            .Select(group => $"{group.Key} = {string.Join(", ", group)}{Environment.NewLine}"));
    }

    internal static (string Mine, string Left) Merge(string mine, string fresh)
    {
        var lines = mine.Split('\n');
        var rest = "";
        foreach (var line in fresh.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = line.IndexOf('=');
            var place = Array.FindIndex(lines, old => !old.TrimStart().StartsWith('#')
                && old.IndexOf('=') is > 0 and var at && old[..at].Trim() == line[..cut].Trim() && old[(at + 1)..].Trim().Length > 0);
            if (place < 0)
                rest += line + "\n";
            else
                lines[place] = $"{lines[place].TrimEnd().TrimEnd(',')}, {line[(cut + 1)..].Trim()}{(lines[place].EndsWith('\r') ? "\r" : "")}";
        }
        return (string.Join('\n', lines), rest);
    }

    internal static string Shelve(string starter, string fresh)
    {
        var shelves = new Dictionary<string, string>();
        var shelf = "";
        foreach (var raw in starter.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("# ---"))
                shelf = line;
            else if (!line.StartsWith('#') && line.IndexOf('=') is > 0 and var cut)
                shelves.TryAdd(line[..cut].Trim(), shelf);
        }
        return string.Concat(fresh.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r'))
            .GroupBy(line => shelves.GetValueOrDefault(line[..line.IndexOf('=')].Trim(), ""))
            .Select(group => (group.Key.Length > 0 ? Environment.NewLine + group.Key + Environment.NewLine : "")
                + string.Concat(group.Select(line => line + Environment.NewLine))));
    }

    static void Deliver()
    {
        var all = string.Join('\n', Pairs(Starter).Select(pair => pair.Heard));
        var delivered = File.Exists(Paths.Delivered) ? File.ReadAllText(Paths.Delivered) : "";
        if (!File.Exists(Paths.Dictionary))
            File.WriteAllText(Paths.Dictionary, Starter);
        else if (delivered == all)
            return;
        else
        {
            using var reader = new StreamReader(Paths.Dictionary);
            var mine = reader.ReadToEnd();
            var encoding = reader.CurrentEncoding;
            reader.Dispose();
            var fresh = Fresh(Starter, mine, delivered);
            if (!mine.Contains('\uFFFD'))
            {
                var (merged, rest) = Merge(mine, fresh);
                if (merged != mine)
                    File.WriteAllText(Paths.Dictionary, merged, encoding);
                (mine, fresh) = (merged, rest);
            }
            if (fresh.Length > 0)
                File.AppendAllText(Paths.Dictionary, (mine.Length == 0 || mine.EndsWith('\n') ? "" : Environment.NewLine)
                    + Environment.NewLine + "# Пришло с обновлением" + Environment.NewLine + Shelve(Starter, fresh), encoding);
        }
        File.WriteAllText(Paths.Delivered, all);
    }

    public static WordFixer Load(bool clean = true)
    {
        try
        {
            Deliver();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(error);
        }
        if (!File.Exists(Paths.Dictionary))
            return new WordFixer(Starter) { Clean = clean };
        return new WordFixer(File.ReadAllText(Paths.Dictionary)) { Clean = clean };
    }

    public bool Clean { get; init; } = true;

    public string Fix(string text)
    {
        text = Stammer.Single(text);
        if (Clean)
            text = Stammer.Clean(text);
        foreach (var (heard, written) in _rules)
            text = heard.Replace(text, match =>
                char.IsLower(written[0]) && char.IsUpper(match.Value[0])
                    ? char.ToUpper(written[0]) + written[1..]
                    : written);
        return text;
    }
}
