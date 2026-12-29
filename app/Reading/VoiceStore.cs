using System.IO;
using System.IO.Compression;
using VoiceInput.Speech;

namespace VoiceInput.Reading;

static class VoiceStore
{
    const string Source = "https://huggingface.co/Igor282/qwen3-tts-12hz-1.7b-ru-pruned-enru-Q4_K_M/resolve/a40e80e92028caf6d026b86eeb1f1303feed818d/";
    const string Mirror = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/download/voice-qwen3/";
    const string Archive = "voice-engine-win-x64.zip";

    public static readonly ModelFile[] Files =
    [
        new(Archive, Mirror + Archive, Mirror + Archive, 18150880, "933cc3ed6f0835c95f38f108b7ea04310a58d3b2a3fff742a8f14802f4298f85"),
        new("stress.bin", Mirror + "stress.bin", Mirror + "stress.bin", 15723305, "57303057cbdbe05226499bc6283a42719e6089eb1b4d3b0ad3265aafd060c440"),
        new(VoiceEngine.Codec, Source + VoiceEngine.Codec, Mirror + VoiceEngine.Codec, 291150624, "1883beeed99348fc35e23dd225e9082f93f6f8c109330a33d935baa8acdbfd94"),
        new(VoiceEngine.Speaker, Source + VoiceEngine.Speaker, Mirror + VoiceEngine.Speaker, 1157193440, "bd6d673fbb9d4306596bcb0c9c1e822742441a3f6b8fe374fdf3822695c63efc"),
    ];

    static string Mark(string folder) => Path.Combine(folder, "engine", Files[0].Hash[..12]);

    public static bool Ready(string folder) => ModelStore.Ready(folder, Files) && File.Exists(Mark(folder));

    public static async Task DownloadAsync(string folder, IProgress<double> progress)
    {
        await ModelStore.DownloadAsync(folder, Files, progress);
        await Task.Run(() => Unpack(folder));
    }

    public static void Unpack(string folder)
    {
        var engine = Path.Combine(folder, "engine");
        if (Directory.Exists(engine))
            Directory.Delete(engine, true);
        ZipFile.ExtractToDirectory(Path.Combine(folder, Archive), engine);
        File.WriteAllText(Mark(folder), "");
    }
}
