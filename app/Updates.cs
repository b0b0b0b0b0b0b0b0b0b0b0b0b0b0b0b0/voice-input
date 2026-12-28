using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VoiceInput;

sealed record Release(Version Version, string Address, string Hash, long Size);

static partial class Updates
{
    public const string Page = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/latest";

    const string Api = "https://api.github.com/repos/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/latest";
    const string Files = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/download/";

    static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static Version Current { get; } = typeof(Updates).Assembly.GetName().Version is { } known
        ? new Version(known.Major, known.Minor, known.Build) : new Version(0, 0, 0);

    [GeneratedRegex(@"\((\d+\.\d+\.\d+)\)$")]
    private static partial Regex Mark();

    public static bool Broken(Exception error) => error is HttpRequestException or IOException or InvalidDataException
        or UnauthorizedAccessException or OperationCanceledException or JsonException;

    public static async Task<Release> LatestAsync(string file, string? token = null)
    {
        using var patience = new CancellationTokenSource(Patience);
        using var request = new HttpRequestMessage(HttpMethod.Get, Api);
        request.Headers.Add("User-Agent", "voice-input");
        if (!string.IsNullOrEmpty(token))
            request.Headers.Authorization = new("Bearer", token);
        using var answer = await Client.SendAsync(request, patience.Token);
        answer.EnsureSuccessStatusCode();
        return Read(await answer.Content.ReadAsStringAsync(patience.Token), file);
    }

    internal static Release Read(string text, string file)
    {
        using var json = JsonDocument.Parse(text);
        var root = json.RootElement;
        if (!Version.TryParse(Text(root, "tag_name").TrimStart('v'), out var version) || !root.TryGetProperty("assets", out var assets))
            throw new InvalidDataException("Непонятный ответ GitHub");
        foreach (var asset in assets.EnumerateArray())
        {
            if (Text(asset, "name") != file)
                continue;
            var (address, digest) = (Text(asset, "browser_download_url"), Text(asset, "digest"));
            if (!address.StartsWith(Files, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                throw new InvalidDataException("Непонятный файл в выпуске");
            if (Mark().Match(Text(asset, "label")) is { Success: true } mark)
                version = Version.Parse(mark.Groups[1].Value);
            return new Release(version, address, digest["sha256:".Length..], asset.GetProperty("size").GetInt64());
        }
        throw new InvalidDataException("В выпуске нет файла " + file);
    }

    static string Text(JsonElement from, string name) =>
        from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    public static async Task DownloadAsync(Release release, string path, IProgress<double> progress)
    {
        using var patience = new CancellationTokenSource(Patience);
        using var request = new HttpRequestMessage(HttpMethod.Get, release.Address);
        using var answer = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, patience.Token);
        answer.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var source = await answer.Content.ReadAsStreamAsync(patience.Token);
        await using (var target = File.Create(path))
        {
            var buffer = new byte[1 << 17];
            long done = 0;
            while (true)
            {
                patience.CancelAfter(Patience);
                var count = await source.ReadAsync(buffer, patience.Token);
                if (count == 0)
                    break;
                done += count;
                if (done > release.Size)
                    throw new InvalidDataException("Файл больше, чем должен быть");
                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), patience.Token);
                progress.Report((double)done / release.Size);
            }
        }
        if (Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Hash, StringComparison.OrdinalIgnoreCase))
            return;
        File.Delete(path);
        throw new InvalidDataException("Файл скачался с ошибкой");
    }
}
