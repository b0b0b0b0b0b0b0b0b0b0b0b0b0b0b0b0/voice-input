using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Win32;

namespace VoiceInput;

static class Setup
{
    const string Name = "Голосовой ввод";
    const string AppsKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoiceInput";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Notices = "licenses.txt";

    static readonly string Folder = Path.Combine(Paths.Root, "app");
    static readonly string Program = Path.Combine(Folder, "VoiceInput.exe");
    static readonly string Desktop =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk");
    static readonly string Menu =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");

    public static bool Needed =>
        !Paths.Portable && !File.Exists(Path.Combine(AppContext.BaseDirectory, "VoiceInput.dll"))
        && !string.Equals(Environment.ProcessPath, Program, StringComparison.OrdinalIgnoreCase);

    public static int Check()
    {
        try
        {
            using var options = new SessionOptions();
            return 0;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(Paths.Root);
            Log.Write(error);
            return 1;
        }
    }

    public static bool CanWrite()
    {
        try
        {
            Directory.CreateDirectory(Paths.Root);
            var probe = Path.Combine(Paths.Root, ".probe");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"В эту папку нельзя записывать:\n{Paths.Root}\n\nПеренеси программу в другую папку и запусти снова.",
                Name, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public static void Install()
    {
        try
        {
            var fresh = !File.Exists(Program);
            StopOthers();
            Directory.CreateDirectory(Folder);
            CopySelf();
            using (var stream = typeof(Setup).Assembly.GetManifestResourceStream(Notices))
                if (stream is not null)
                {
                    using var file = File.Create(Path.Combine(Folder, Notices));
                    stream.CopyTo(file);
                }
            Shortcut(Menu);
            if (fresh)
                Shortcut(Desktop);
            Register();
            Process.Start(new ProcessStartInfo(Program) { UseShellExecute = false, WorkingDirectory = Folder });
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(Paths.Root);
            Log.Write(error);
            MessageBox.Show($"Не получилось установить программу.\n\n{error.Message}", Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    static void StopOthers()
    {
        foreach (var other in Process.GetProcessesByName("VoiceInput"))
            using (other)
            {
                if (other.Id == Environment.ProcessId || other.SessionId != Process.GetCurrentProcess().SessionId)
                    continue;
                other.Kill();
                other.WaitForExit(5000);
            }
    }

    static void CopySelf()
    {
        var fresh = Program + ".new";
        using (var source = File.OpenRead(Environment.ProcessPath!))
        using (var target = File.Create(fresh))
            source.CopyTo(target);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(fresh, Program, true);
                return;
            }
            catch (Exception error) when (attempt < 20 && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    static void Shortcut(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        var link = shell.CreateShortcut(path);
        link.TargetPath = Program;
        link.WorkingDirectory = Folder;
        link.IconLocation = Program + ",0";
        link.Save();
    }

    static void Register()
    {
        using var key = Registry.CurrentUser.CreateSubKey(AppsKey);
        key.SetValue("DisplayName", Name);
        key.SetValue("DisplayIcon", Program);
        key.SetValue("DisplayVersion", typeof(Setup).Assembly.GetName().Version!.ToString(3));
        key.SetValue("Publisher", "b0b0b0");
        key.SetValue("InstallLocation", Folder);
        key.SetValue("UninstallString", $"\"{Program}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{Program}\" --uninstall --quiet");
        key.SetValue("EstimatedSize", (int)(new FileInfo(Program).Length / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public static void Uninstall(bool quiet)
    {
        if (!quiet && MessageBox.Show("Удалить программу вместе с моделью, словарём и настройками?", Name,
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            StopOthers();
            foreach (var file in new[] { Desktop, Menu, Paths.Settings, Paths.Dictionary, Paths.Errors, Path.Combine(Folder, Notices) })
                File.Delete(file);
            foreach (var model in new[] { "gigaam-v4", "gigaam-v4-stream" })
                if (Directory.Exists(Path.Combine(Paths.Models, model)))
                    Directory.Delete(Path.Combine(Paths.Models, model), true);
            Registry.CurrentUser.DeleteSubKeyTree(AppsKey, false);
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                key?.DeleteValue("VoiceInput", false);
            var script = $"ping -n 4 127.0.0.1 >nul & del /q \"{Program}\" & rd \"{Folder}\" & rd \"{Paths.Models}\" & rd \"{Paths.Root}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"{script}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
            });
            if (!quiet)
                MessageBox.Show("Программа удалена.", Name, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            Log.Write(error);
            if (!quiet)
                MessageBox.Show($"Удалилось не всё.\n\n{error.Message}", Name, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
