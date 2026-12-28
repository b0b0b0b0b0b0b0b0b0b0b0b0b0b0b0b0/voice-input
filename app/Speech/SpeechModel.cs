using System.IO;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;

namespace VoiceInput.Speech;

sealed class SpeechModel : IDisposable
{
    public const int ChunkMel = 64;
    public const int MelPerFrame = 4;

    readonly InferenceSession _frontend;
    readonly InferenceSession _step;
    readonly InferenceSession _encoder;
    readonly Transducer _live;
    readonly Transducer _final;
    readonly long[][] _frontShapes;
    readonly long[][] _cacheShapes;

    public Vocabulary Vocabulary { get; }

    public SpeechModel(string models)
    {
        var streaming = Path.Combine(models, "gigaam-v4-stream", "rnnt-streaming-640ms");
        var offline = Path.Combine(models, "gigaam-v4");
        using var options = new SessionOptions { IntraOpNumThreads = 4 };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        Vocabulary = new Vocabulary(Path.Combine(offline, "v4_rnnt_e2e_vocab.txt"));
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(streaming, "streaming.json")));
        _frontShapes = Shapes(manifest.RootElement.GetProperty("frontend").GetProperty("states"));
        _cacheShapes = Shapes(manifest.RootElement.GetProperty("states"));
        var prefix = Path.Combine(streaming, "v4_rnnt_640ms_");
        _frontend = new InferenceSession(prefix + "stream_frontend.onnx", options);
        _step = new InferenceSession(prefix + "stream_step.int8.onnx", options);
        _live = new Transducer(prefix + "e2e_decoder.onnx", prefix + "e2e_joint.onnx", options, Vocabulary.Blank);
        prefix = Path.Combine(offline, "v4_rnnt_");
        _encoder = new InferenceSession(prefix + "encoder.int8.onnx", options);
        _final = new Transducer(
            prefix + "e2e_decoder.int8.onnx", prefix + "e2e_joint.int8.onnx", options, Vocabulary.Blank);
    }

    static long[][] Shapes(JsonElement states) =>
        [.. states.EnumerateArray().Select(state =>
            state.GetProperty("shape").EnumerateArray().Select(size => size.GetInt64()).ToArray())];

    static float[] Pack(IReadOnlyList<float[]> mel, int start, int count, int width)
    {
        var data = new float[MelFrames.Bands * width];
        for (var frame = 0; frame < count; frame++)
            for (var band = 0; band < MelFrames.Bands; band++)
                data[band * width + frame] = mel[start + frame][band];
        return data;
    }

    public string Recognize(IReadOnlyList<float[]> mel) => Vocabulary.Decode(Tokens(mel));

    public List<Token> Tokens(IReadOnlyList<float[]> mel)
    {
        if (mel.Count < MelPerFrame)
            return [];
        using var signal = OrtValue.CreateTensorValueFromMemory(
            Pack(mel, 0, mel.Count, mel.Count), [1, MelFrames.Bands, mel.Count]);
        using var length = OrtValue.CreateTensorValueFromMemory(new long[] { mel.Count }, [1]);
        using var run = new RunOptions();
        using var result = _encoder.Run(run, _encoder.InputNames, [signal, length], _encoder.OutputNames);
        var stride = (int)result[0].GetTensorTypeAndShape().Shape[2];
        var frames = result[1].GetTensorDataAsSpan<int>()[0];
        var tokens = new List<Token>();
        _final.Decode(_final.Start(), result[0].GetTensorDataAsSpan<float>(), frames, stride, 0, tokens);
        return tokens;
    }

    public Live OpenLive() => new(this);

    public void Dispose()
    {
        _frontend.Dispose();
        _step.Dispose();
        _encoder.Dispose();
        _live.Dispose();
        _final.Dispose();
    }

    public sealed class Live : IDisposable
    {
        readonly SpeechModel _model;
        readonly Transducer.State _state;
        OrtValue[] _front;
        OrtValue[] _caches;
        IDisposable? _frontOwner;
        IDisposable? _cacheOwner;

        internal Live(SpeechModel model)
        {
            _model = model;
            _state = model._live.Start();
            _front = Zeros(model._frontShapes);
            _caches = [
                OrtValue.CreateTensorValueFromMemory(new long[1], [1]),
                OrtValue.CreateTensorValueFromMemory(new long[1], [1]),
                .. Zeros(model._cacheShapes),
            ];
        }

        public int Frames { get; private set; }

        static OrtValue[] Zeros(long[][] shapes) =>
            [.. shapes.Select(shape => OrtValue.CreateTensorValueFromMemory(
                new float[shape.Aggregate(1L, (a, b) => a * b)], shape))];

        public void Push(IReadOnlyList<float[]> mel, int start, int count, List<Token> output)
        {
            using var run = new RunOptions();
            using var signal = OrtValue.CreateTensorValueFromMemory(
                Pack(mel, start, count, ChunkMel), [1, MelFrames.Bands, ChunkMel]);
            using var length = OrtValue.CreateTensorValueFromMemory(new long[] { count }, [1]);
            var front = _model._frontend.Run(
                run, _model._frontend.InputNames, [signal, length, .. _front], _model._frontend.OutputNames);
            Replace(ref _front, ref _frontOwner, front, 2);
            var step = _model._step.Run(
                run, _model._step.InputNames, [front[0], front[1], .. _caches], _model._step.OutputNames);
            Replace(ref _caches, ref _cacheOwner, step, 2);
            var stride = (int)step[0].GetTensorTypeAndShape().Shape[2];
            var frames = (int)step[1].GetTensorDataAsSpan<long>()[0];
            _model._live.Decode(_state, step[0].GetTensorDataAsSpan<float>(), frames, stride, Frames, output);
            Frames += frames;
        }

        static void Replace(
            ref OrtValue[] values, ref IDisposable? owner, IDisposableReadOnlyCollection<OrtValue> next, int skip)
        {
            Release(values, owner);
            values = [.. next.Skip(skip)];
            owner = next;
        }

        static void Release(OrtValue[] values, IDisposable? owner)
        {
            if (owner is not null)
                owner.Dispose();
            else
                foreach (var value in values)
                    value.Dispose();
        }

        public void Dispose()
        {
            Release(_front, _frontOwner);
            Release(_caches, _cacheOwner);
        }
    }
}
