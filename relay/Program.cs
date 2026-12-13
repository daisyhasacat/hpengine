// NOT ORIGINAL (dev branch): relay server for multiplayer ghosts. Every connected HPEngine client sends its player's pose
// (STATE); the server keeps the newest state of each client and forwards it to every other client (PEER), sends a new
// client the states it already has, and tells the others when a client leaves (LEFT). Every 5 s it prints the connected
// clients with their map and position. Wire format: hpengine/Net/HarryRelayClient.cs.
//
//   dotnet run --project relay/HarryRelay.csproj -c Release -- [--port 7777] [--bind 0.0.0.0]
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace HarryRelay
{
    static class Program
    {
        const int MaxBody = 1 << 20;

        sealed class Client
        {
            public uint Id; public string Remote;
            public Channel<byte[]> Out = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
            public byte[] LastPeerMessage;   // this client's newest state as a PEER message
            public string Map = "-"; public float X, Y, Z; public DateTime Seen = DateTime.UtcNow;
        }

        static readonly ConcurrentDictionary<uint, Client> Clients = new();
        static uint _nextId;

        internal static async Task<int> Main(string[] args)
        {
            int port = 7777; IPAddress bind = IPAddress.Any;
            for (int i = 0; i < args.Length; i++)
                switch (args[i])
                {
                    case "--port": port = int.Parse(args[++i]); break;
                    case "--bind": bind = IPAddress.Parse(args[++i]); break;
                    default: Console.Error.WriteLine($"unknown argument {args[i]}; usage: [--port 7777] [--bind 0.0.0.0]"); return 2;
                }
            var listener = new TcpListener(bind, port);
            listener.Start();
            Console.WriteLine($"[Relay] listening on {bind}:{port}");
            _ = Task.Run(Report);
            while (true)
            {
                TcpClient tcp = await listener.AcceptTcpClientAsync();
                tcp.NoDelay = true;
                _ = Task.Run(() => Serve(tcp));
            }
        }

        static async Task Report()
        {
            while (true)
            {
                await Task.Delay(5000);
                if (Clients.IsEmpty) continue;
                var sb = new StringBuilder($"[Relay] {Clients.Count} connected:");
                foreach (Client c in Clients.Values.OrderBy(c => c.Id))
                    sb.Append(FormattableString.Invariant($"\n  #{c.Id} {c.Remote} map {c.Map} at ({c.X:F0}, {c.Y:F0}, {c.Z:F0}), {(DateTime.UtcNow - c.Seen).TotalSeconds:F1}s ago"));
                Console.WriteLine(sb);
            }
        }

        static async Task Serve(TcpClient tcp)
        {
            var c = new Client { Id = Interlocked.Increment(ref _nextId), Remote = tcp.Client.RemoteEndPoint?.ToString() ?? "?" };
            NetworkStream ns = tcp.GetStream();
            using var cts = new CancellationTokenSource();
            Task writer = Task.Run(async () =>
            {
                try { await foreach (byte[] m in c.Out.Reader.ReadAllAsync(cts.Token)) await ns.WriteAsync(m, cts.Token); }
                catch (Exception) { cts.Cancel(); }
            });
            foreach (Client other in Clients.Values) if (other.LastPeerMessage is { } m) c.Out.Writer.TryWrite(m);
            Clients[c.Id] = c;
            Console.WriteLine($"[Relay] #{c.Id} connected from {c.Remote}");
            try
            {
                var head = new byte[4];
                while (!cts.IsCancellationRequested)
                {
                    await ns.ReadExactlyAsync(head, cts.Token);
                    int len = BinaryPrimitives.ReadInt32LittleEndian(head);
                    if (len < 1 || len > MaxBody) throw new InvalidDataException($"message length {len}");
                    var body = new byte[len];
                    await ns.ReadExactlyAsync(body, cts.Token);
                    if (body[0] != 1) continue;   // only STATE comes from clients
                    if (!Peek(body.AsSpan(1), out string map, out float x, out float y, out float z)) throw new InvalidDataException("bad STATE");
                    c.Map = map; c.X = x; c.Y = y; c.Z = z; c.Seen = DateTime.UtcNow;
                    // PEER = u8 2, u32 id, the STATE payload.
                    var peer = new byte[4 + 5 + len - 1];
                    BinaryPrimitives.WriteInt32LittleEndian(peer, 5 + len - 1);
                    peer[4] = 2;
                    BinaryPrimitives.WriteUInt32LittleEndian(peer.AsSpan(5), c.Id);
                    body.AsSpan(1).CopyTo(peer.AsSpan(9));
                    c.LastPeerMessage = peer;
                    foreach (Client other in Clients.Values) if (other.Id != c.Id) other.Out.Writer.TryWrite(peer);
                }
            }
            catch (Exception e) when (e is IOException or EndOfStreamException or InvalidDataException or OperationCanceledException or SocketException)
            {
                Console.WriteLine($"[Relay] #{c.Id} left ({e.Message})");
            }
            finally
            {
                Clients.TryRemove(c.Id, out _);
                cts.Cancel();
                c.Out.Writer.TryComplete();
                tcp.Dispose();
                var left = new byte[9];
                BinaryPrimitives.WriteInt32LittleEndian(left, 5);
                left[4] = 3;
                BinaryPrimitives.WriteUInt32LittleEndian(left.AsSpan(5), c.Id);
                foreach (Client other in Clients.Values) other.Out.Writer.TryWrite(left);
            }
        }

        // The map and Location of a STATE payload (the points are forwarded unread); checks the declared point count.
        static bool Peek(ReadOnlySpan<byte> s, out string map, out float x, out float y, out float z)
        {
            map = null; x = y = z = 0;
            if (s.Length < 1) return false;
            int o = 0, ml = s[o++];
            if (s.Length < o + ml + 2) return false;
            map = Encoding.UTF8.GetString(s.Slice(o, ml)); o += ml;
            int mel = BinaryPrimitives.ReadUInt16LittleEndian(s[o..]); o += 2 + mel;
            if (s.Length < o + 14) return false;
            x = BinaryPrimitives.ReadSingleLittleEndian(s[o..]); y = BinaryPrimitives.ReadSingleLittleEndian(s[(o + 4)..]);
            z = BinaryPrimitives.ReadSingleLittleEndian(s[(o + 8)..]); o += 12;
            int n = BinaryPrimitives.ReadUInt16LittleEndian(s[o..]); o += 2;
            return s.Length == o + n * 6 && float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
        }
    }
}
