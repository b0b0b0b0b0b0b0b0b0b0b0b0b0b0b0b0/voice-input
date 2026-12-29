using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace VoiceInput;

enum SideButton { Off, Near, Far }

enum ButtonLook { Dragon, Microphone }

sealed class Settings
{
    public static readonly (string Name, ButtonLook Value)[] Looks = [("Дракончик", ButtonLook.Dragon), ("Микрофон", ButtonLook.Microphone)];
    public static readonly (string Name, int Value)[] Sizes = [("Маленькая", 44), ("Обычная", 56), ("Большая", 72), ("Огромная", 96)];

    static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public string Hotkey { get; set; } = "Pause";
    public SideButton SideButton { get; set; } = SideButton.Off;
    public string Microphone { get; set; } = "";
    public string MicrophoneName { get; set; } = "";
    public bool ShowButton { get; set; } = true;
    public ButtonLook ButtonLook { get; set; } = ButtonLook.Dragon;
    public int ButtonSize { get; set => field = Math.Clamp(value, 32, 200); } = 56;
    public bool WriteAtOnce { get; set; } = true;
    public bool Autostart { get; set; } = !Paths.Portable;
    public bool CleanRepeats { get; set; } = true;
    public bool AskByVoice { get; set; }
    public bool SendCommand { get; set; }
    public string[] AlwaysToEnd { get; set; } =
        ["Telegram", "AyuGram", "64Gram", "Discord", "DiscordPTB", "DiscordCanary", "Vesktop", "WhatsApp"];
    public string ReadHotkey { get; set; } = "Shift+Pause";
    public bool ReadButton { get; set; } = true;
    public string Voice { get; set; } = "hiler";
    public double ReadSpeed { get; set => field = double.IsFinite(value) ? Math.Clamp(value, 0.6, 2) : 1; } = 1;
    public int? ButtonX { get; set; }
    public int? ButtonY { get; set; }

    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.Settings), Format) ?? new();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(Paths.Settings, JsonSerializer.Serialize(this, Format));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(error);
        }
    }
}

static class Log
{
    public static void Write(Exception error)
    {
        try
        {
            File.AppendAllText(Paths.Errors, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {error}\n\n");
        }
        catch (Exception inner) when (inner is IOException or UnauthorizedAccessException)
        {
        }
    }
}
