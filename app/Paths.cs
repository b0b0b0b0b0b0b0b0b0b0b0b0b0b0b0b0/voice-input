using System.IO;

namespace VoiceInput;

static class Paths
{
    static readonly string Beside = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", "voice-input-data");

    public static readonly bool Portable = IsPortable(Environment.ProcessPath ?? "", Directory.Exists(Beside));

    public static readonly string Root =
        Environment.GetEnvironmentVariable("VOICE_INPUT_HOME")
        ?? (Portable ? Beside : null)
        ?? Path.Combine(Environment.GetFolderPath(
            OperatingSystem.IsWindows() ? Environment.SpecialFolder.UserProfile : Environment.SpecialFolder.LocalApplicationData), "voice-input");

    internal static bool IsPortable(string program, bool hasData) =>
        hasData || Path.GetFileName(program).Contains("portable", StringComparison.OrdinalIgnoreCase);

    public static string Models => Path.Combine(Root, "models");
    public static string Voice => Path.Combine(Models, "voice");
    public static string Pronounce => Path.Combine(Root, "pronounce.txt");
    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Dictionary => Path.Combine(Root, "dictionary.txt");
    public static string Delivered => Path.Combine(Root, "dictionary.known");
    public static string Errors => Path.Combine(Root, "errors.log");
}
