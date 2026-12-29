using System.IO;

namespace VoiceInput.Reading;

sealed class Stress(byte[] rows)
{
    const string Vowels = "аеёиоуыэюя";
    const int Size = 5;

    public static Stress Load(string file) => new(File.Exists(file) ? File.ReadAllBytes(file) : []);

    public string Mark(string word)
    {
        var small = word.ToLowerInvariant();
        if (small.Contains('ё') || !Find(Key(small), out var dotted, out var vowel))
            return word;
        for (var i = 0; i < word.Length; i++)
        {
            if (!Vowels.Contains(small[i]) || vowel-- > 0)
                continue;
            return dotted
                ? word[..i] + (char.IsUpper(word[i]) ? 'Ё' : 'ё') + word[(i + 1)..]
                : word.Insert(i + 1, "\u0301");
        }
        return word;
    }

    internal static ulong Key(string word)
    {
        var value = 0xCBF29CE484222325;
        foreach (var letter in word)
            value = unchecked((value ^ letter) * 0x100000001B3);
        return value >> 29;
    }

    bool Find(ulong key, out bool dotted, out int vowel)
    {
        (dotted, vowel) = (false, 0);
        for (int low = 0, high = rows.Length / Size - 1; low <= high;)
        {
            var middle = (low + high) / 2;
            ulong row = 0;
            for (var i = 0; i < Size; i++)
                row = row << 8 | rows[middle * Size + i];
            if (row >> 5 == key)
            {
                (dotted, vowel) = ((row & 16) != 0, (int)(row & 15));
                return true;
            }
            if (row >> 5 < key)
                low = middle + 1;
            else
                high = middle - 1;
        }
        return false;
    }
}
