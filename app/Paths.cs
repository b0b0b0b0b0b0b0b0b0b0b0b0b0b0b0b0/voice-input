using System.IO;

namespace VoiceInput;

static class Paths
{
    public static readonly string Root =
        Environment.GetEnvironmentVariable("VOICE_INPUT_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "voice-input");

    public static string Models => Path.Combine(Root, "models");
    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Dictionary => Path.Combine(Root, "dictionary.txt");
    public static string Errors => Path.Combine(Root, "errors.log");
}
