using System.Text.RegularExpressions;

namespace VoiceInput.Reading;

static partial class Numbers
{
    static readonly string[] Small =
    [
        "ноль", "один", "два", "три", "четыре", "пять", "шесть", "семь", "восемь", "девять", "десять", "одиннадцать", "двенадцать",
        "тринадцать", "четырнадцать", "пятнадцать", "шестнадцать", "семнадцать", "восемнадцать", "девятнадцать",
    ];
    static readonly string[] Tens = ["", "", "двадцать", "тридцать", "сорок", "пятьдесят", "шестьдесят", "семьдесят", "восемьдесят", "девяносто"];
    static readonly string[] Hundreds = ["", "сто", "двести", "триста", "четыреста", "пятьсот", "шестьсот", "семьсот", "восемьсот", "девятьсот"];
    static readonly string[] Endings = ["ый", "ого", "ом", "ым"];
    static readonly Dictionary<int, string> Stems = new()
    {
        [1] = "перв", [2] = "втор", [4] = "четвёрт", [5] = "пят", [6] = "шест", [7] = "седьм", [8] = "восьм", [9] = "девят", [10] = "десят",
        [11] = "одиннадцат", [12] = "двенадцат", [13] = "тринадцат", [14] = "четырнадцат", [15] = "пятнадцат", [16] = "шестнадцат",
        [17] = "семнадцат", [18] = "восемнадцат", [19] = "девятнадцат", [20] = "двадцат", [30] = "тридцат", [40] = "сороков",
        [50] = "пятидесят", [60] = "шестидесят", [70] = "семидесят", [80] = "восьмидесят", [90] = "девяност",
    };
    static readonly (int Size, string One, string Few, string Many)[] Groups =
        [(1_000_000, "миллион", "миллиона", "миллионов"), (1000, "тысяча", "тысячи", "тысяч")];

    public static string Spell(string text)
    {
        text = Grouped().Replace(text, found => Regex.Replace(found.Value, @"\s", ""));
        text = Date().Replace(text, Day);
        text = Clock().Replace(text, found => $"{Say(found.Groups[1].Value)} {Part(found.Groups[2].Value)}");
        text = Version().Replace(text, found => string.Join(' ', found.Value.TrimStart('v', 'V').Split('.').Select(Part)));
        text = Decimal().Replace(text, found => $"{Say(found.Groups[1].Value)} и {Part(found.Groups[2].Value)}");
        text = Percent().Replace(text, found => $"{Say(found.Groups[1].Value)} {Choose(int.Parse(found.Groups[1].Value), "процент", "процента", "процентов")}");
        text = text.Replace("%", " процентов");
        text = Year().Replace(text, found => Ordinal(int.Parse(found.Groups[1].Value), found.Groups[2].Value.ToLowerInvariant()) + " " + found.Groups[2].Value);
        text = Glued().Replace(text, " ");
        return Whole().Replace(text, found => found.Groups[1].Value is { Length: > 9 } endless
            ? string.Join(' ', endless.Select(digit => Small[digit - '0'])) + found.Groups[2].Value
            : Agree(Say(found.Groups[1].Value), found.Groups[2].Value) + found.Groups[2].Value);
    }

    static string Agree(string number, string next)
    {
        var word = next.Trim().ToLowerInvariant();
        if (word.Length < 3)
            return number;
        if (number.EndsWith("один"))
            return word[^1] is 'а' or 'я' ? number[..^2] + "на" : word[^1] is 'о' or 'е' ? number[..^2] + "но" : number;
        return number.EndsWith("два") && (word[^1] is 'и' or 'ы') ? number[..^1] + "е" : number;
    }

    static string Ordinal(int year, string word)
    {
        var last = year % 100 is > 0 and < 20 ? year % 100 : year % 10 > 0 ? year % 10 : year % 100;
        var ending = word switch { "год" => 0, "года" => 1, "году" => 2, _ => 3 };
        if (last == 0)
            return year == 2000 ? "двухтысячн" + Endings[ending] : Say(year);
        var before = year == last ? "" : Say(year - last) + " ";
        if (last == 3)
            return before + "трет" + new[] { "ий", "ьего", "ьем", "ьим" }[ending];
        return before + Stems[last] + (ending == 0 && (last is 2 or 6 or 7 or 8 or 40) ? "ой" : Endings[ending]);
    }

    static readonly string[] Months =
        ["января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря"];

    static string Day(Match found)
    {
        var (day, month, year) = (int.Parse(found.Groups[1].Value), int.Parse(found.Groups[2].Value), found.Groups[3].Value);
        if (day is 0 or > 31 || month is 0 or > 12)
            return found.Value;
        var last = day < 20 || day % 10 == 0 ? day : day % 10;
        var word = (last == day ? "" : Say(day - last) + " ") + (last == 3 ? "третье" : Stems[last] + "ое");
        return $"{word} {Months[month - 1]}" + (year.Length == 0 ? "" : $" {Ordinal(int.Parse(year), "года")} года");
    }

    static string Part(string digits) =>
        digits.Length > 1 && digits[0] == '0' ? "ноль " + Part(digits[1..]) : Say(digits);

    static string Say(string digits) => digits.Length > 9 ? digits : Say(int.Parse(digits));

    internal static string Say(int number)
    {
        if (number == 0)
            return Small[0];
        var words = new List<string>();
        foreach (var (size, one, few, many) in Groups)
        {
            var count = number / size;
            number %= size;
            if (count == 0)
                continue;
            if (count > 1 || size != 1000 || words.Count > 0)
                Below(count, size == 1000);
            words.Add(Choose(count, one, few, many));
        }
        Below(number, false);
        return string.Join(' ', words);

        void Below(int value, bool woman)
        {
            if (value >= 100)
                words.Add(Hundreds[value / 100]);
            value %= 100;
            if (value >= 20)
            {
                words.Add(Tens[value / 10]);
                value %= 10;
            }
            if (value > 0)
                words.Add(woman && value < 3 ? value == 1 ? "одна" : "две" : Small[value]);
        }
    }

    static string Choose(int count, string one, string few, string many) =>
        count % 100 is > 10 and < 20 ? many : (count % 10) switch { 1 => one, 2 or 3 or 4 => few, _ => many };

    [GeneratedRegex(@"(?<!\d)\d{1,3}(?:[ \u00A0\u202F]\d{3})+(?!\d)")]
    private static partial Regex Grouped();
    [GeneratedRegex(@"(?<![\p{L}\d.])(\d{1,2})\.(\d{2})\.([12]\d{3})(?![\d.]*\d)(?: ?(?:г\.|года|год)(?!\p{L}))?")]
    private static partial Regex Date();
    [GeneratedRegex(@"(?<![\d:.])([01]?\d|2[0-3]):([0-5]\d)(?![\d:])")]
    private static partial Regex Clock();
    [GeneratedRegex(@"(?<![\p{L}\d.])[vV]?\d{1,4}(?:\.\d{1,4})+(?![\d])")]
    private static partial Regex Version();
    [GeneratedRegex(@"(?<!\d)(\d{1,9}),(\d{1,3})(?!\d)")]
    private static partial Regex Decimal();
    [GeneratedRegex(@"(?<!\d)(\d{1,9}) ?%")]
    private static partial Regex Percent();
    [GeneratedRegex(@"(?<!\d)([12]\d{3})[ \u00A0]*[-–]?(?:й|м|го)?[ \u00A0]+(год|года|году|годом)(?!\p{L})", RegexOptions.IgnoreCase)]
    private static partial Regex Year();
    [GeneratedRegex(@"(?<=\p{L})(?=\d)|(?<=\d)(?=\p{L})")]
    private static partial Regex Glued();
    [GeneratedRegex(@"(\d+)([ \u00A0]+[а-яё]+)?", RegexOptions.IgnoreCase)]
    private static partial Regex Whole();
}
