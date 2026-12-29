using System.IO;

namespace VoiceInput.Reading;

readonly record struct Voice(string Id, string Name, bool Man);

static class Voices
{
    public const string First = "hiler";

    public static readonly Voice[] All =
    [
        new("hiler", "Хилерша, ласковая", false),
        new("koshka", "Кошкодевочка, лёгкая", false),
        new("tsundere", "Цундере, на понтах", false),
        new("cundere", "Подружка, весёлая", false),
        new("sukkub", "Суккуб, томная", false),
        new("nyasha", "Няша, милая", false),
        new("elf", "Эльфийка, мечтательная", false),
        new("zhrica", "Жрица, почти шёпотом", false),
        new("vedma", "Ведьма, загадочная", false),
        new("valkiria", "Валькирия, боевая", false),
        new("luchnica", "Лучница, дерзкая", false),
        new("neko", "Неко, игривая", false),
        new("kitsune", "Кицунэ, хитрая", false),
        new("pantera", "Пантера, мурлыкает", false),
        new("koroleva", "Тёмная Королева, властная", false),
        new("paladin", "Паладин, ласковый", true),
        new("naemnik", "Наёмник, с хрипотцой", true),
        new("assasin", "Ассасин, тихий", true),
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
