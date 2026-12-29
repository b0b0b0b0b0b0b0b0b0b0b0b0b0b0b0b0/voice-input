using System.Text.RegularExpressions;

namespace VoiceInput.Speech;

static partial class Stammer
{
    readonly record struct Word(string Before, string Text)
    {
        public string Plain { get; } = Text.ToLowerInvariant().Replace('ё', 'е');
        public bool Close { get; } = Before.Length == 0 || Before is " " or "… " or "... ";
    }

    static readonly HashSet<string> Small =
    [
        "а", "без", "бы", "в", "во", "для", "до", "ее", "его", "если", "же", "за", "и", "из", "из-за", "или", "им", "их", "к", "как", "когда",
        "ко", "который", "мне", "меня", "мы", "на", "не", "но", "о", "об", "он", "она", "они", "оно", "от", "по", "под", "потому", "при",
        "про", "с", "со", "тебе", "тебя", "то", "ты", "у", "чтобы", "что", "это", "этот", "эта", "я",
    ];

    static readonly HashSet<string> Doubled =
    [
        "ага", "бла", "блин", "все", "вот", "вперед", "давай", "давайте", "да", "еле", "еще", "ладно", "нет", "ну", "ой", "очень", "пока",
        "привет", "просто", "сейчас", "спасибо", "стоп", "стой", "так", "тихо", "тук", "ура", "ха", "хватит", "хорошо", "чуть", "эй",
    ];

    [GeneratedRegex(@"[\p{L}\d]+(?:-[\p{L}\d]+)*")]
    private static partial Regex Words();

    [GeneratedRegex("(?:[аеиоуыюя]т|[аеиоуыюя]ть|[аеиоуыюя]л[аои]?|ешь|ишь|ем|им|ете|ите|ся|сь|ться)$")]
    private static partial Regex Verb();

    [GeneratedRegex("^(?:ни|по)?ху(?:й|я|ю|е|ем|и|ев|ям)$")]
    private static partial Regex Strong();

    [GeneratedRegex(@"([.,!?…:;])(?:\s+[.,!?…:;])+(?=\s|$)")]
    private static partial Regex Twice();

    public static string Single(string text) => Twice().Replace(text, "$1");

    public static string Follow(string before, string text)
    {
        if (Words().Matches(before) is not [.., var last] || last.Index + last.Length < before.TrimEnd().Length
            || Words().Match(text) is not { Success: true, Index: 0 } first)
            return text;
        var (old, next) = (new Word("", last.Value).Plain, new Word("", first.Value).Plain);
        return old == next && !Doubled.Contains(next) && !char.IsDigit(next[0]) ? text[first.Length..].TrimStart() : text;
    }

    public static string Clean(string text)
    {
        var words = new List<Word>();
        var end = 0;
        foreach (Match match in Words().Matches(text))
        {
            words.Add(new Word(text[end..match.Index], match.Value));
            end = match.Index + match.Length;
        }
        var tail = text[end..];
        for (var i = 1; i < words.Count; i++)
        {
            var size = Repeated(words, i);
            if (size == 0)
                continue;
            var (first, next) = (words[i - size], words[i]);
            var upper = char.IsUpper(first.Text[0]) && char.IsLower(next.Text[0]);
            words[i] = new Word(first.Before, upper ? char.ToUpper(next.Text[0]) + next.Text[1..] : next.Text);
            words.RemoveRange(i - size, size);
            i = Math.Max(0, i - size - 1);
        }
        return string.Concat(words.Select(word => word.Before + word.Text)) + tail;
    }

    static int Repeated(List<Word> words, int at)
    {
        for (var size = 3; size > 1; size--)
            if (at >= size && at + size <= words.Count && Enumerable.Range(0, size).All(i => words[at - size + i].Plain == words[at + i].Plain)
                && Enumerable.Range(at - size + 1, size * 2 - 1).All(i => words[i].Close)
                && Enumerable.Range(at, size).Any(i => words[i].Plain.Length > 2 && !Doubled.Contains(words[i].Plain) && !char.IsDigit(words[i].Plain[0])))
                return size;
        var (first, next) = (words[at - 1], words[at]);
        if (first.Plain == next.Plain)
            return Small.Contains(next.Plain) ? next.Close || next.Before == ", " ? 1 : 0
                : next.Close && !Doubled.Contains(next.Plain) && !char.IsDigit(next.Plain[0]) && (next.Plain[^1] is not ('о' or 'е') || next.Plain.Length > 6 && next.Plain[^2..] is ("ые" or "ие")) ? 1 : 0;
        return next.Close && Corrected(first.Plain, next.Plain) ? 1 : 0;
    }

    static bool Corrected(string first, string next)
    {
        if (Strong().IsMatch(first) && Strong().IsMatch(next))
            return true;
        if (first.StartsWith("друг") || first.Contains('-') || next.Contains('-') || first[0] is < 'а' or > 'я')
            return false;
        var same = first.Zip(next).TakeWhile(pair => pair.First == pair.Second).Count();
        return same >= 4 && first.Length - same <= 3 && next.Length - same <= 3 && same * 5 >= Math.Max(first.Length, next.Length) * 3
            && Verb().IsMatch(first) == Verb().IsMatch(next);
    }
}
