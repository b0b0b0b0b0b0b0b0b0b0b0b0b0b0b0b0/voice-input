using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using VoiceInput.Desktop;
using VoiceInput.Desktop.Linux;
using VoiceInput.Desktop.Mac;
using VoiceInput.Speech;

namespace VoiceInput;

static class Program
{
    public static IDesktop Desktop() => OperatingSystem.IsMacOS() ? new MacDesktop() : new LinuxDesktop();

    [STAThread]
    static int Main(string[] args)
    {
        Directory.CreateDirectory(Paths.Root);
        if (args.Contains("--download"))
        {
            ModelStore.DownloadAsync(Paths.Models, ModelStore.Files, new Progress<double>()).GetAwaiter().GetResult();
            return ModelStore.Ready(Paths.Models) ? 0 : 1;
        }
#if CHECKS
        if (args is ["--type", var text])
            return Type(text) ? 0 : 1;
        if (args is ["--update"])
        {
            var release = Updater.LatestAsync(Environment.GetEnvironmentVariable("GH_TOKEN")).GetAwaiter().GetResult();
            Console.WriteLine($"ставлю {release.Version}");
            return Updater.InstallAsync(release, new Progress<double>()).GetAwaiter().GetResult() ? 0 : 1;
        }
#endif
        if (args is ["--recognize", var file])
        {
            Recognize(file);
            return 0;
        }
        using var single = Channel.Claim();
        if (single is null)
            return Channel.Send(args.Contains("--toggle") ? "toggle" : "show") ? 0 : 1;
        AppDomain.CurrentDomain.UnhandledException += (_, error) => Log.Write((Exception)error.ExceptionObject);
        Build<App>()
            .AfterSetup(_ => App.Channel = single)
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        return 0;
    }

    static AppBuilder Build<T>() where T : Application, new() => AppBuilder.Configure<T>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "voice-input", EnableSessionManagement = false })
        .With(new MacOSPlatformOptions { ShowInDock = false, DisableDefaultApplicationMenuItems = true });

#if CHECKS
    static bool Type(string text)
    {
        Build<Application>().SetupWithoutStarting();
        using var stop = new CancellationTokenSource();
        var done = false;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                done = await TypeAsync(text);
            }
            catch (Exception error)
            {
                Log.Write(error);
            }
            stop.Cancel();
        });
        Dispatcher.UIThread.MainLoop(stop.Token);
        return done;
    }
#endif

    static void Recognize(string file)
    {
        var sound = MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(file).AsSpan(44));
        var text = "";
        var clock = Stopwatch.StartNew();
        var dictation = new Dictation(() => new SpeechModel(Paths.Models), WordFixer.Load(),
            update => text = Transcriber.Join(text, update.Ready), true, false);
        for (var i = 0; i < sound.Length; i += 640)
        {
            var part = new float[Math.Min(640, sound.Length - i)];
            for (var j = 0; j < part.Length; j++)
                part[j] = sound[i + j] / 32768f;
            dictation.Push(part);
        }
        dictation.FinishAsync().GetAwaiter().GetResult();
        Console.WriteLine($"{text}\nзвук {sound.Length / 16000.0:F1} с, работа {clock.Elapsed.TotalSeconds:F1} с");
    }

#if CHECKS
    static async Task<bool> TypeAsync(string text)
    {
        using var desktop = Desktop();
        desktop.Start();
        Console.WriteLine("запустилась");
        await Task.Delay(5000);
        desktop.Begin();
        var done = await desktop.InsertAsync(text);
        Console.WriteLine($"вставка: {done}, помеха: {desktop.Trouble()}");
        desktop.End();
        await Task.Delay(1000);
        return done;
    }
#endif
}
