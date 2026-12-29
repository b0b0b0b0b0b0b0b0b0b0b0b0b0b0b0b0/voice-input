namespace VoiceInput.Reading;

sealed class Opening(Action<float[]> sound)
{
    const int Step = 240, Window = 70, Late = 11, Pause = 8, Before = 5;
    const float Quiet = 0.004f;

    readonly List<float> _held = [];
    bool _open;

    public void Add(float[] part)
    {
        if (_open)
        {
            sound(part);
            return;
        }
        _held.AddRange(part);
        if (_held.Count >= Step * Window)
            Finish();
    }

    public void Finish()
    {
        if (_open)
            return;
        _open = true;
        var clean = _held.Skip(Start(_held.ToArray())).ToArray();
        for (var i = 0; i < Math.Min(Step / 2, clean.Length); i++)
            clean[i] *= i / (Step / 2f);
        if (clean.Length > 0)
            sound(clean);
    }

    internal static int Start(float[] samples)
    {
        var loud = samples.Chunk(Step).Select(part => Math.Sqrt(part.Average(sample => (double)sample * sample)) > Quiet).ToArray();
        var from = 0;
        for (var i = 0; i < loud.Length; i++)
        {
            if (loud[i])
                continue;
            var end = i;
            while (end < loud.Length && !loud[end])
                end++;
            if (i <= Late && (i == 0 || end - i >= Pause))
                from = Math.Max(0, end - Before);
            i = end;
        }
        return from * Step;
    }
}
