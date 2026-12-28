using System.Diagnostics;
using System.Text;

namespace VoiceInput.Desktop.Linux;

sealed class Clipboard
{
    readonly record struct Saved(string Kind, byte[] Data);

    Saved? _before;
    string? _ours;

    public void Save() => _before = Read();

    public async Task PutAsync(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        await Task.WhenAll(WriteAsync("clipboard", "UTF8_STRING", data), WriteAsync("primary", "UTF8_STRING", data));
        _ours = text;
    }

    public async Task RestoreAsync()
    {
        var (before, ours) = (_before, _ours);
        (_before, _ours) = (null, null);
        if (before is not { } saved || ours is null)
            return;
        if (Read() is { Kind: "UTF8_STRING" } now && Encoding.UTF8.GetString(now.Data) == ours)
            await WriteAsync("clipboard", saved.Kind, saved.Data);
    }

    static Saved? Read()
    {
        var kinds = Encoding.UTF8.GetString(Get("TARGETS")).Split('\n', StringSplitOptions.TrimEntries);
        var kind = kinds.Contains("image/png") ? "image/png" : kinds.Contains("UTF8_STRING") ? "UTF8_STRING" : null;
        return kind is null ? null : new Saved(kind, Get(kind));
    }

    static byte[] Get(string kind)
    {
        using var process = Process.Start(new ProcessStartInfo("xclip", ["-selection", "clipboard", "-t", kind, "-o"])
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        using var memory = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(memory);
        if (!copy.Wait(1500))
        {
            process.Kill();
            return [];
        }
        process.WaitForExit(500);
        return process.HasExited && process.ExitCode == 0 ? memory.ToArray() : [];
    }

    static async Task WriteAsync(string selection, string kind, byte[] data)
    {
        using var process = Process.Start(new ProcessStartInfo("xclip", ["-selection", selection, "-t", kind, "-i"])
        {
            RedirectStandardInput = true,
        })!;
        await process.StandardInput.BaseStream.WriteAsync(data);
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException("Буфер обмена недоступен");
    }
}
