using System.IO;

namespace VoiceInput.Reading;

readonly record struct Voice(string Id, string Name, bool Man, string Hello)
{
    public string Sample => $"{Hello} {(Man ? "Проверил" : "Проверила")} 25 раз: мод для Minecraft больше не падает. Ты сегодня отдыхал?";
}

static class Voices
{
    public const string First = "hiler";

    public static readonly Voice[] All =
    [
        new("hiler", "Хилерша, ласковая", false, "Привет, мой хороший. Садись, отдохни, я о тебе позабочусь."),
        new("koshka", "Кошкодевочка, лёгкая", false, "Мяу. Я тут немного посижу и почитаю тебе."),
        new("tsundere", "Цундере, на понтах", false, "Чего смотришь? Да, читать буду я. Привыкай."),
        new("cundere", "Подружка, весёлая", false, "О, приветик! Сейчас я тебе такое прочитаю!"),
        new("sukkub", "Суккуб, томная", false, "Ну здравствуй. Я знала, что ты выберешь меня."),
        new("nyasha", "Няша, милая", false, "Приветик. Я так рада, что ты меня выбрал."),
        new("elf", "Эльфийка, мечтательная", false, "Здравствуй, путник. Слышишь, как шумит лес?"),
        new("zhrica", "Жрица, почти шёпотом", false, "Тише. Закрой глаза и просто слушай мой голос."),
        new("vedma", "Ведьма, загадочная", false, "А вот и ты. Зелье почти готово, осталось одно слово."),
        new("valkiria", "Валькирия, боевая", false, "Встать, воин! Впереди бой, и я иду рядом!"),
        new("luchnica", "Лучница, дерзкая", false, "Не дёргайся. С такого расстояния я не промахиваюсь."),
        new("neko", "Неко, игривая", false, "Ня! Поиграем? Только чур я первая."),
        new("kitsune", "Кицунэ, хитрая", false, "Хитрю я или говорю правду, угадывай сам."),
        new("pantera", "Пантера, мурлыкает", false, "Не спеши. Хорошая охота не терпит суеты."),
        new("koroleva", "Тёмная Королева, властная", false, "На колени можешь не вставать. Сегодня я добрая."),
        new("paladin", "Паладин, ласковый", true, "Я рядом. Пока я здесь, тебя никто не тронет."),
        new("naemnik", "Наёмник, с хрипотцой", true, "За работу я беру дорого. Но тебе почитаю и так."),
        new("assasin", "Ассасин, тихий", true, "Не оборачивайся. Я давно уже здесь."),
    ];

    public static Voice Find(string id) => All.FirstOrDefault(voice => voice.Id == id) is { Id: not null } known ? known : All[0];

    public static void Unpack(Voice voice, string folder)
    {
        Directory.CreateDirectory(folder);
        var resources = typeof(Voices).Assembly;
        var words = resources.GetManifestResourceInfo(voice.Id + ".txt") is null ? voice.Man ? "man.txt" : "woman.txt" : voice.Id + ".txt";
        foreach (var (name, target) in new[]
        {
            (voice.Id + ".spk", "voice.spk"), (voice.Id + ".rvq", "voice.rvq"), (words, "voice.txt"),
        })
        {
            using var source = resources.GetManifestResourceStream(name)!;
            using var file = File.Create(Path.Combine(folder, target));
            source.CopyTo(file);
        }
    }
}
