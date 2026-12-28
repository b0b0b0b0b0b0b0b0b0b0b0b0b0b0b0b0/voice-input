using System.Diagnostics;
using System.Text;

namespace VoiceInput.Desktop.Linux;

sealed class Clipboard
{
    const int Limit = 32 << 20;
    const int Part = 1 << 20;

    static readonly string[] Selections = ["clipboard", "primary"];

    readonly record struct Saved(string Kind, List<ArraySegment<byte>> Data);

    Saved?[] _before = [null, null];
    string? _ours;

    public void Save() => _before = Task.WhenAll(Selections.Select(name => Task.Run(() => ReadAsync(name)))).GetAwaiter().GetResult();

    public async Task PutAsync(string text)
    {
        List<ArraySegment<byte>> data = [Encoding.UTF8.GetBytes(text)];
        _ours = text;
        await Task.WhenAll(Selections.Select(name => WriteAsync(name, "UTF8_STRING", data)));
    }

    public async Task RestoreAsync()
    {
        var (before, ours) = (_before, _ours);
        (_before, _ours) = ([null, null], null);
        if (ours is not null)
            await Task.WhenAll(Selections.Select((name, i) => RestoreAsync(name, before[i], Encoding.UTF8.GetBytes(ours))));
    }

    static async Task RestoreAsync(string selection, Saved? before, byte[] ours)
    {
        if (await GetAsync(selection, "UTF8_STRING", ours.Length) is not [var now] || !now.AsSpan().SequenceEqual(ours))
            return;
        await WriteAsync(selection, before?.Kind ?? "UTF8_STRING", before?.Data ?? []);
    }

    static async Task<Saved?> ReadAsync(string selection)
    {
        if (await GetAsync(selection, "TARGETS", Part) is not [var known])
            return null;
        var kinds = Encoding.UTF8.GetString(known).Split('\n', StringSplitOptions.TrimEntries);
        var kind = kinds.Contains("image/png") ? "image/png" : kinds.Contains("UTF8_STRING") ? "UTF8_STRING" : null;
        return kind is not null && await GetAsync(selection, kind, Limit) is { Count: > 0 } data ? new Saved(kind, data) : null;
    }

    static async Task<List<ArraySegment<byte>>?> GetAsync(string selection, string kind, int limit)
    {
        using var process = Process.Start(new ProcessStartInfo("xclip", ["-selection", selection, "-t", kind, "-o"])
        {
            RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        using var patience = new CancellationTokenSource(1500);
        var parts = new List<ArraySegment<byte>>();
        try
        {
            for (var left = limit + 1; left > 0;)
            {
                var part = new byte[Math.Min(Part, left)];
                var count = await process.StandardOutput.BaseStream.ReadAtLeastAsync(part, part.Length, false, patience.Token);
                if (count > 0)
                    parts.Add(new(part, 0, count));
                left -= count;
                if (count == part.Length)
                    continue;
                await process.WaitForExitAsync(patience.Token);
                return process.ExitCode == 0 ? parts : null;
            }
        }
        catch (OperationCanceledException)
        {
        }
        process.Kill();
        return null;
    }

    static async Task WriteAsync(string selection, string kind, List<ArraySegment<byte>> data)
    {
        using var process = Process.Start(new ProcessStartInfo("xclip", ["-selection", selection, "-t", kind, "-i"])
        {
            RedirectStandardInput = true,
        })!;
        foreach (var part in data)
            await process.StandardInput.BaseStream.WriteAsync(part);
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException("Буфер обмена недоступен");
    }
}
