using System.Runtime.InteropServices;

namespace VoiceInput.Desktop.Mac;

sealed unsafe class QueueMicrophone : IDisposable
{
    const string Lib = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    const int Size = 1280;

    [StructLayout(LayoutKind.Sequential)]
    struct Format
    {
        public double Rate;
        public uint Kind, Flags, PacketBytes, PacketFrames, FrameBytes, Channels, Bits, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Buffer
    {
        public uint Capacity;
        public nint Data;
        public uint Count;
    }

    delegate void Received(nint user, nint queue, Buffer* buffer, nint time, uint packets, nint descriptions);

    [DllImport(Lib)]
    static extern int AudioQueueNewInput(ref Format format, Received received, nint user, nint loop, nint mode, uint flags, out nint queue);
    [DllImport(Lib)]
    static extern int AudioQueueAllocateBuffer(nint queue, uint size, out Buffer* buffer);
    [DllImport(Lib)]
    static extern int AudioQueueEnqueueBuffer(nint queue, Buffer* buffer, uint count, nint descriptions);
    [DllImport(Lib)]
    static extern int AudioQueueStart(nint queue, nint time);
    [DllImport(Lib)]
    static extern int AudioQueueStop(nint queue, byte now);
    [DllImport(Lib)]
    static extern int AudioQueueDispose(nint queue, byte now);

    readonly Received _callback;
    readonly nint _queue;
    volatile bool _stopping;

    public QueueMicrophone(Action<float[]> received)
    {
        _callback = (_, queue, buffer, _, _, _) =>
        {
            var source = new ReadOnlySpan<short>((void*)buffer->Data, (int)buffer->Count / 2);
            if (source.Length > 0)
            {
                var samples = new float[source.Length];
                for (var i = 0; i < samples.Length; i++)
                    samples[i] = source[i] / 32768f;
                received(samples);
            }
            if (!_stopping)
                AudioQueueEnqueueBuffer(queue, buffer, 0, 0);
        };
        var format = new Format
        {
            Rate = 16000, Kind = 0x6c70636d, Flags = 12, PacketBytes = 2, PacketFrames = 1, FrameBytes = 2, Channels = 1, Bits = 16,
        };
        Check(AudioQueueNewInput(ref format, _callback, 0, 0, 0, 0, out _queue));
        try
        {
            for (var i = 0; i < 6; i++)
            {
                Check(AudioQueueAllocateBuffer(_queue, Size, out var buffer));
                Check(AudioQueueEnqueueBuffer(_queue, buffer, 0, 0));
            }
            Check(AudioQueueStart(_queue, 0));
        }
        catch
        {
            AudioQueueDispose(_queue, 1);
            throw;
        }
    }

    static void Check(int code)
    {
        if (code != 0)
            throw new IOException($"Микрофон не открылся, код {code}");
    }

    public void Dispose()
    {
        _stopping = true;
        AudioQueueStop(_queue, 1);
        AudioQueueDispose(_queue, 1);
        GC.KeepAlive(_callback);
    }
}
