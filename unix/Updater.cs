using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VoiceInput;

static class Updater
{
    const string Linux = """
        trap 'rm -rf "$1"' EXIT
        chmod 755 "$1"
        pkexec apt-get install -y "$1/$2" || exit 1
        setsid voice-input >/dev/null 2>&1 </dev/null &
        """;

    const string Mac = """
        trap 'rm -rf "$1"' EXIT
        VOICE_INPUT_FROM="file://$1" bash "$1/install.sh"
        """;

    static string File => !OperatingSystem.IsMacOS() ? "voice-input.deb"
        : RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "voice-input-mac-arm64.tar.gz" : "voice-input-mac-x64.tar.gz";

    public static Task<Release> LatestAsync(string? token = null) => Updates.LatestAsync(File, token);

    public static async Task<bool> InstallAsync(Release release, IProgress<double> progress)
    {
        var folder = Directory.CreateTempSubdirectory("voice-input-").FullName;
        try
        {
            await Updates.DownloadAsync(release, Path.Combine(folder, File), progress);
            if (OperatingSystem.IsMacOS())
            {
                await using var source = typeof(Updater).Assembly.GetManifestResourceStream("install.sh")!;
                await using var target = System.IO.File.Create(Path.Combine(folder, "install.sh"));
                await source.CopyToAsync(target);
            }
            var log = Path.Combine(Paths.Root, "update.log");
            var script = "exec >\"$3\" 2>&1 </dev/null\n" + (OperatingSystem.IsMacOS() ? Mac : Linux);
            string[] command = ["-c", script, "voice-input-update", folder, File, log];
            using var process = Process.Start(OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("/bin/bash", command) : new ProcessStartInfo("setsid", ["-w", "bash", .. command]))!;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
            throw;
        }
    }
}
