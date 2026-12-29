using System.IO;
using System.Text;
using Microsoft.ML.OnnxRuntime;

namespace VoiceInput.Speech;

readonly record struct Token(int Id, int Frame, float Sure = 1);

sealed class Vocabulary
{
    readonly string[] _pieces;

    public Vocabulary(string path)
    {
        var lines = File.ReadAllLines(path).Where(line => line.Length > 0).ToArray();
        _pieces = new string[lines.Length];
        foreach (var line in lines)
        {
            var cut = line.LastIndexOf(' ');
            _pieces[int.Parse(line[(cut + 1)..])] = line[..cut];
        }
        Blank = _pieces.Length - 1;
        Question = Array.IndexOf(_pieces, "?") is var mark && mark >= 0 ? mark : null;
    }

    public int Blank { get; }
    public int? Question { get; }

    public bool Ends(Token token) => _pieces[token.Id].Trim('\u2581') is "." or "?" or "!" or "...";

    public bool StartsWord(Token token) => _pieces[token.Id].Length > 1 && _pieces[token.Id][0] == '\u2581' && char.IsLetterOrDigit(_pieces[token.Id][1])
        || _pieces[token.Id] is "\u2581" or "-";

    public string Decode(IEnumerable<Token> tokens)
    {
        var text = new StringBuilder();
        foreach (var token in tokens)
            if (_pieces[token.Id] != "<unk>")
                text.Append(_pieces[token.Id]);
        return text.Replace('\u2581', ' ').ToString().Trim();
    }
}

sealed class Transducer : IDisposable
{
    public const int Width = 768;
    const int Hidden = 320;
    const int MaxPerFrame = 10;

    readonly InferenceSession _decoder;
    readonly InferenceSession _joint;
    readonly int _blank;

    public Transducer(string decoder, string joint, SessionOptions options, int blank)
    {
        _decoder = new InferenceSession(decoder, options);
        _joint = new InferenceSession(joint, options);
        _blank = blank;
    }

    public sealed class State
    {
        public float[] Prediction = [];
        public float[] H = new float[Hidden];
        public float[] C = new float[Hidden];
    }

    public State Start()
    {
        var state = new State();
        Predict(state, _blank);
        return state;
    }

    public void Decode(State state, ReadOnlySpan<float> encoded, int frames, int stride, int offset, List<Token> output)
    {
        var vector = new float[Width];
        for (var frame = 0; frame < frames; frame++)
        {
            for (var i = 0; i < Width; i++)
                vector[i] = encoded[i * stride + frame];
            for (var step = 0; step < MaxPerFrame; step++)
            {
                var (token, sure) = Best(vector, state.Prediction);
                if (token == _blank)
                    break;
                output.Add(new Token(token, offset + frame, sure));
                Predict(state, token);
            }
        }
    }

    void Predict(State state, int token)
    {
        using var x = OrtValue.CreateTensorValueFromMemory(new long[] { token }, [1, 1]);
        using var h = OrtValue.CreateTensorValueFromMemory(state.H, [1, 1, Hidden]);
        using var c = OrtValue.CreateTensorValueFromMemory(state.C, [1, 1, Hidden]);
        using var run = new RunOptions();
        using var result = _decoder.Run(run, _decoder.InputNames, [x, h, c], _decoder.OutputNames);
        state.Prediction = result[0].GetTensorDataAsSpan<float>().ToArray();
        state.H = result[1].GetTensorDataAsSpan<float>().ToArray();
        state.C = result[2].GetTensorDataAsSpan<float>().ToArray();
    }

    (int Token, float Sure) Best(float[] vector, float[] prediction)
    {
        using var enc = OrtValue.CreateTensorValueFromMemory(vector, [1, Width, 1]);
        using var dec = OrtValue.CreateTensorValueFromMemory(prediction, [1, Hidden, 1]);
        using var run = new RunOptions();
        using var result = _joint.Run(run, _joint.InputNames, [enc, dec], _joint.OutputNames);
        var logits = result[0].GetTensorDataAsSpan<float>();
        var best = 0;
        for (var i = 1; i < logits.Length; i++)
            if (logits[i] > logits[best])
                best = i;
        if (best == _blank)
            return (best, 1);
        var sum = 0f;
        foreach (var logit in logits)
            sum += MathF.Exp(logit - logits[best]);
        return (best, 1 / sum);
    }

    public void Dispose()
    {
        _decoder.Dispose();
        _joint.Dispose();
    }
}
