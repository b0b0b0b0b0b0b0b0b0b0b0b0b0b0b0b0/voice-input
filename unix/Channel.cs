using System.Net.Sockets;
using System.Text;

namespace VoiceInput;

sealed class Channel : IDisposable
{
    static readonly string Folder = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } known ? known : Paths.Root;
    static readonly string Address = Path.Combine(Folder, "voice-input.sock");

    readonly Socket _socket;
    readonly FileStream _lock;

    Channel(Socket socket, FileStream claim) => (_socket, _lock) = (socket, claim);

    public static Channel? Claim()
    {
        FileStream claim;
        try
        {
            claim = new FileStream(Path.Combine(Paths.Root, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
        File.Delete(Address);
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(Address));
        socket.Listen(4);
        return new Channel(socket, claim);
    }

    public static bool Send(string command)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(Address));
            socket.Send(Encoding.UTF8.GetBytes(command));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public void Listen(Action<string> received) => Task.Run(async () =>
    {
        var buffer = new byte[64];
        while (true)
        {
            try
            {
                using var client = await _socket.AcceptAsync();
                var count = await client.ReceiveAsync(buffer);
                received(Encoding.UTF8.GetString(buffer, 0, count));
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException error)
            {
                Log.Write(error);
                await Task.Delay(500);
            }
        }
    });

    public void Dispose()
    {
        _socket.Dispose();
        _lock.Dispose();
        File.Delete(Address);
    }
}
