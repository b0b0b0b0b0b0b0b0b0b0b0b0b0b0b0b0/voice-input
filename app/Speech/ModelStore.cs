using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace VoiceInput.Speech;

readonly record struct ModelFile(string Path, string Address, long Size, string Hash);

static class ModelStore
{
    const string Live = "https://huggingface.co/ai-babai/gigaam-v4-onnx/resolve/b383b237364db47ff2e0682cde51be5396c97b7b/";
    const string Final = "https://huggingface.co/istupakov/gigaam-v4-onnx/resolve/8dc5855a691fb7f77081a46bf74c33980647c137/";

    static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static readonly ModelFile[] Files =
    [
        LiveFile("streaming.json", 6203, "f2f4f3013a96a30064a6d784ef9dff72769c578f6818565c090c3f712ba96204"),
        LiveFile("v4_rnnt_640ms_stream_frontend.onnx", 3228803, "ace0f495c4f57cf8c09e1c961e7b811693b26066627bd7e2dddb46548fe2a570"),
        LiveFile("v4_rnnt_640ms_stream_step.int8.onnx", 241144602, "c0eb2185b884ceaef5f0ab79d01f6032591577f1aabbf04b85e7e157436ed69c"),
        LiveFile("v4_rnnt_640ms_e2e_decoder.onnx", 4599971, "9d670e5d65660991c9b4bc634ebbbb1833b7ae2e591bcdf02b64087742fc9012"),
        LiveFile("v4_rnnt_640ms_e2e_joint.onnx", 2712939, "2562c6928dddd340910e8fec75094417d7cbadea7dcea7d4df99892397a19cff"),
        FinalFile("v4_rnnt_encoder.int8.onnx", 249687548, "2709bd3955d33d3f966e2ede092f957bf629010f48fbc120e3773343d8c7f922"),
        FinalFile("v4_rnnt_e2e_decoder.int8.onnx", 2156695, "8a2c5bda3f593e74edca88a63fc1fc29925a78f37ca31ec4a1183ba6449d6612"),
        FinalFile("v4_rnnt_e2e_joint.int8.onnx", 704031, "b8a9206d22d64530a1ec8171f5a346da40da12f7af5d3a02d49c6fd0e4b19d03"),
        FinalFile("v4_rnnt_e2e_vocab.txt", 9982, "4af4f59269ff664ea6a55838b12fa0cb5e07bd5e019202b4d38b3fbc9275e923"),
    ];

    static ModelFile LiveFile(string name, long size, string hash) =>
        new("gigaam-v4-stream/rnnt-streaming-640ms/" + name, Live + "rnnt-streaming-640ms/" + name, size, hash);

    static ModelFile FinalFile(string name, long size, string hash) =>
        new("gigaam-v4/" + name, Final + name, size, hash);

    public static bool Ready(string folder) => Files.All(file => Exists(folder, file));

    static bool Exists(string folder, ModelFile file) =>
        new FileInfo(Path.Combine(folder, file.Path)) is { Exists: true } info && info.Length == file.Size;

    public static async Task DownloadAsync(string folder, IReadOnlyList<ModelFile> files, IProgress<double> progress)
    {
        var total = files.Sum(file => file.Size);
        long before = 0;
        foreach (var file in files)
        {
            if (!Exists(folder, file))
                await FetchAsync(folder, file, done => progress.Report((double)(before + done) / total));
            before += file.Size;
            progress.Report((double)before / total);
        }
    }

    static async Task FetchAsync(string folder, ModelFile file, Action<long> report)
    {
        var target = Path.Combine(folder, file.Path);
        var part = target + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await AppendAsync(file, part, report);
                break;
            }
            catch (Exception error) when (attempt < 8 && error is (HttpRequestException or IOException or OperationCanceledException))
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
            }
        }
        string hash;
        await using (var stream = File.OpenRead(part))
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
        if (hash != file.Hash)
        {
            File.Delete(part);
            throw new InvalidDataException($"Файл скачался с ошибкой: {file.Path}");
        }
        File.Move(part, target, true);
    }

    static async Task AppendAsync(ModelFile file, string part, Action<long> report)
    {
        await using var output = new FileStream(part, FileMode.Append);
        if (output.Position >= file.Size)
            return;
        using var request = new HttpRequestMessage(HttpMethod.Get, file.Address);
        if (output.Position > 0)
            request.Headers.Range = new RangeHeaderValue(output.Position, null);
        using var reply = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        reply.EnsureSuccessStatusCode();
        if (output.Position > 0 && reply.StatusCode != HttpStatusCode.PartialContent)
            output.SetLength(0);
        await using var input = await reply.Content.ReadAsStreamAsync();
        var buffer = new byte[256 * 1024];
        while (true)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var count = await input.ReadAsync(buffer, limit.Token);
            if (count == 0)
                break;
            await output.WriteAsync(buffer.AsMemory(0, count));
            report(output.Position);
        }
        if (output.Position < file.Size)
            throw new IOException("Связь оборвалась");
    }
}
