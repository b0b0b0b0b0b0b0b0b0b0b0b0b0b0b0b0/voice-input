using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace VoiceInput.Speech;

readonly record struct ModelFile(string Path, string Address, string Mirror, long Size, string Hash);

static class ModelStore
{
    const string Live = "https://huggingface.co/ai-babai/gigaam-v4-onnx/resolve/b383b237364db47ff2e0682cde51be5396c97b7b/";
    const string Final = "https://huggingface.co/istupakov/gigaam-v4-onnx/resolve/8dc5855a691fb7f77081a46bf74c33980647c137/";

    const string Mirror = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/download/model-gigaam-v4/";
    const int Piece = 8 * 1024 * 1024, Streams = 6, Attempts = 10;
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    static int _source;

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
        new("gigaam-v4-stream/rnnt-streaming-640ms/" + name, Live + "rnnt-streaming-640ms/" + name, Mirror + name, size, hash);

    static ModelFile FinalFile(string name, long size, string hash) =>
        new("gigaam-v4/" + name, Final + name, Mirror + name, size, hash);

    public static bool Ready(string folder) => Ready(folder, Files);

    public static bool Ready(string folder, IEnumerable<ModelFile> files) => files.All(file => Exists(folder, file));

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
        var (part, map) = (target + ".part", target + ".map");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await FillAsync(file, part, map, report);
        string hash;
        await using (var stream = File.OpenRead(part))
            hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
        File.Delete(map);
        if (hash != file.Hash)
        {
            File.Delete(part);
            throw new InvalidDataException($"Файл скачался с ошибкой: {file.Path}");
        }
        File.Move(part, target, true);
    }

    static async Task FillAsync(ModelFile file, string part, string map, Action<long> report)
    {
        var count = (int)((file.Size + Piece - 1) / Piece);
        using var ready = File.OpenHandle(map, FileMode.OpenOrCreate, FileAccess.ReadWrite);
        var marks = new byte[count];
        if (new FileInfo(part) is { Exists: true } known && known.Length == file.Size)
            RandomAccess.Read(ready, marks, 0);
        using var output = File.OpenHandle(part, FileMode.OpenOrCreate, FileAccess.Write, options: FileOptions.Asynchronous);
        RandomAccess.SetLength(output, file.Size);
        RandomAccess.Write(ready, marks, 0);
        var done = Enumerable.Range(0, count).Where(piece => marks[piece] == 1).Sum(piece => Length(file, piece));
        report(done);
        await Parallel.ForEachAsync(Enumerable.Range(0, count).Where(piece => marks[piece] == 0),
            new ParallelOptions { MaxDegreeOfParallelism = Streams }, async (piece, stop) =>
            {
                for (var attempt = 1; ; attempt++)
                {
                    var source = Volatile.Read(ref _source);
                    long got = 0;
                    try
                    {
                        await LoadAsync(source % 2 == 0 ? file.Mirror : file.Address, file, piece, output, size =>
                        {
                            got += size;
                            report(Interlocked.Add(ref done, size));
                        }, stop);
                        RandomAccess.Write(ready, [1], piece);
                        return;
                    }
                    catch (Exception error) when (attempt < Attempts && !stop.IsCancellationRequested
                        && error is (HttpRequestException or IOException or OperationCanceledException))
                    {
                        Interlocked.Add(ref done, -got);
                        Interlocked.CompareExchange(ref _source, source + 1, source);
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(attempt - 1, 5)), stop);
                    }
                }
            });
    }

    static long Length(ModelFile file, int piece) => Math.Min(Piece, file.Size - (long)piece * Piece);

    static async Task LoadAsync(string address, ModelFile file, int piece, SafeFileHandle output, Action<int> report, CancellationToken stop)
    {
        var position = (long)piece * Piece;
        var end = position + Length(file, piece);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(Patience * 2);
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Range = new RangeHeaderValue(position, end - 1);
        using var reply = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        reply.EnsureSuccessStatusCode();
        if (reply.StatusCode != HttpStatusCode.PartialContent && Length(file, piece) != file.Size)
            throw new IOException("Сервер не отдаёт файл частями");
        await using var input = await reply.Content.ReadAsStreamAsync(limit.Token);
        var buffer = new byte[128 * 1024];
        while (position < end)
        {
            limit.CancelAfter(Patience);
            var count = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, end - position)), limit.Token);
            if (count == 0)
                throw new IOException("Связь оборвалась");
            await RandomAccess.WriteAsync(output, buffer.AsMemory(0, count), position, limit.Token);
            position += count;
            report(count);
        }
    }
}
