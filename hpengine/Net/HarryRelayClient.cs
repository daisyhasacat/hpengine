// NOT ORIGINAL (dev branch, multiplayer ghosts): relays the local player's drawn pose to a relay server (relay/) and keeps
// the poses other connected clients send, so the frontend draws them as extra copies of the player mesh (ActorBuilder.
// AddGhosts). Frontend only: the pose is read from the tick's WorldFrame (MeshPoses of WorldFrame.LocalPlayerId) and the
// ghosts are batches of the frontend; Core state, Core code and the game's random stream are not touched, so the
// simulation is the same with or without the relay. Started only for the player's window loop (never for --shot, --video,
// a window script or an offscreen judge window), on by default; --no-relay turns it off, --relay <host[:port]> picks the
// server (default 127.0.0.1:7777).
//
// Wire format (TCP, little-endian), one message = u32 body length + body; body = u8 type + payload:
//   1 client -> server  STATE: str8 map, str16 mesh, f32 x, y, z (actor Location), u16 n, n × (i16 dx, dy, dz)
//                        (mesh points minus Location, in units of 1/Scale)
//   2 server -> client  PEER:  u32 peer id + a STATE payload
//   3 server -> client  LEFT:  u32 peer id
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using HP1.UEScript;

namespace HPEngine.Net
{
    public sealed class HarryRelayClient : IDisposable
    {
        public const int DefaultPort = 7777;
        public const float Scale = 32f;               // 1/32 unit per step: offsets up to ±1024 units
        public const int MaxBody = 1 << 20;
        const double SendInterval = 1.0 / 20.0;       // 20 states per second
        const double StaleSeconds = 3.0;              // a peer with no state for this long is not drawn

        // The running client (Program.Window), null when off.
        public static HarryRelayClient Instance;

        readonly string _host; readonly int _port;
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        readonly CancellationTokenSource _stop = new();
        readonly AutoResetEvent _wake = new(false);
        byte[] _pending;                               // newest unsent STATE message (latest wins)
        double _lastSend = double.NegativeInfinity;
        readonly object _lock = new();
        readonly Dictionary<uint, Peer> _peers = new();

        sealed class Peer
        {
            public string Map, Mesh;
            public UEVector[] Prev, Cur;               // world points of the last two states
            public UEVector PrevLoc, CurLoc;           // their actor Locations
            public double PrevAt, CurAt;               // client clock (s) when they arrived
        }

        public static bool TryParse(string spec, out string host, out int port)
        {
            host = spec; port = DefaultPort;
            int c = spec.LastIndexOf(':');
            if (c > 0 && spec.IndexOf(':') == c)
            {
                host = spec[..c];
                if (!int.TryParse(spec[(c + 1)..], out port) || port <= 0 || port > 65535) return false;
            }
            return host.Length > 0;
        }

        public HarryRelayClient(string host, int port)
        {
            _host = host; _port = port;
            new Thread(Run) { IsBackground = true, Name = "HarryRelay" }.Start();
        }

        public void Dispose() { _stop.Cancel(); _wake.Set(); }

        // The local player's pose of this tick (world points of its MeshPose, the actor's Location). Throttled to SendInterval;
        // encoding happens here, the socket write on the relay thread.
        public void Publish(string map, string mesh, UEVector location, UEVector[] points)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (now - _lastSend < SendInterval || points.Length > ushort.MaxValue) return;
            _lastSend = now;
            byte[] m = Encoding.UTF8.GetBytes(map ?? ""), me = Encoding.UTF8.GetBytes(mesh ?? "");
            if (m.Length > 255 || me.Length > ushort.MaxValue) return;
            int body = 1 + 1 + m.Length + 2 + me.Length + 12 + 2 + points.Length * 6;
            var msg = new byte[4 + body];
            Span<byte> s = msg;
            BinaryPrimitives.WriteInt32LittleEndian(s, body); int o = 4;
            s[o++] = 1;
            s[o++] = (byte)m.Length; m.CopyTo(s[o..]); o += m.Length;
            BinaryPrimitives.WriteUInt16LittleEndian(s[o..], (ushort)me.Length); o += 2; me.CopyTo(s[o..]); o += me.Length;
            BinaryPrimitives.WriteSingleLittleEndian(s[o..], location.x); o += 4;
            BinaryPrimitives.WriteSingleLittleEndian(s[o..], location.y); o += 4;
            BinaryPrimitives.WriteSingleLittleEndian(s[o..], location.z); o += 4;
            BinaryPrimitives.WriteUInt16LittleEndian(s[o..], (ushort)points.Length); o += 2;
            foreach (UEVector p in points)
            {
                BinaryPrimitives.WriteInt16LittleEndian(s[o..], Q(p.x - location.x)); o += 2;
                BinaryPrimitives.WriteInt16LittleEndian(s[o..], Q(p.y - location.y)); o += 2;
                BinaryPrimitives.WriteInt16LittleEndian(s[o..], Q(p.z - location.z)); o += 2;
            }
            Volatile.Write(ref _pending, msg);
            _wake.Set();
        }

        static short Q(float d) => (short)Math.Clamp(MathF.Round(d * Scale), short.MinValue, short.MaxValue);

        // World points of every live peer on this map whose mesh the caller can draw (pointCount(mesh) = that mesh's point
        // count, -1: not drawable) and whose state has that many points, interpolated between its last two states (drawn
        // one state interval behind, the usual network interpolation). Fills bufs[0..count), locs (the interpolated actor
        // Locations) and meshes (cleared first) and returns count.
        public int Ghosts(string map, Func<string, int> pointCount, List<UEVector[]> bufs, List<UEVector> locs, List<string> meshes)
        {
            locs.Clear(); meshes.Clear();
            double now = _clock.Elapsed.TotalSeconds;
            int n = 0;
            lock (_lock)
                foreach (Peer p in _peers.Values)
                {
                    if (p.Cur is null || now - p.CurAt > StaleSeconds || !string.Equals(p.Map, map, StringComparison.OrdinalIgnoreCase)) continue;
                    int numPoints = pointCount(p.Mesh);
                    if (numPoints < 0 || p.Cur.Length != numPoints) continue;
                    meshes.Add(p.Mesh);
                    if (bufs.Count <= n) bufs.Add(new UEVector[numPoints]);
                    if (bufs[n].Length != numPoints) bufs[n] = new UEVector[numPoints];
                    UEVector[] dst = bufs[n++];
                    double span = p.CurAt - p.PrevAt;
                    float t = p.Prev is null || p.Prev.Length != numPoints || span <= 0 || span > 0.5 ? 1f : (float)Math.Clamp((now - p.CurAt) / span, 0, 1);
                    if (t >= 1f) { Array.Copy(p.Cur, dst, numPoints); locs.Add(p.CurLoc); continue; }
                    locs.Add(new UEVector(p.PrevLoc.x + (p.CurLoc.x - p.PrevLoc.x) * t, p.PrevLoc.y + (p.CurLoc.y - p.PrevLoc.y) * t,
                        p.PrevLoc.z + (p.CurLoc.z - p.PrevLoc.z) * t));
                    for (int i = 0; i < numPoints; i++)
                    {
                        UEVector a = p.Prev[i], b = p.Cur[i];
                        dst[i] = new UEVector(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
                    }
                }
            return n;
        }

        void Run()
        {
            bool reported = false;
            while (!_stop.IsCancellationRequested)
            {
                TcpClient tcp = null;
                try
                {
                    tcp = new TcpClient { NoDelay = true };
                    if (!tcp.ConnectAsync(_host, _port, _stop.Token).AsTask().Wait(5000)) throw new TimeoutException("connect timed out");
                    Console.WriteLine($"[Relay] connected to {_host}:{_port}");
                    reported = false;
                    NetworkStream ns = tcp.GetStream();
                    var reader = new Thread(() => Receive(ns)) { IsBackground = true, Name = "HarryRelayRx" };
                    reader.Start();
                    while (!_stop.IsCancellationRequested && reader.IsAlive)
                    {
                        _wake.WaitOne(1000);
                        if (Interlocked.Exchange(ref _pending, null) is { } msg) ns.Write(msg);
                    }
                }
                catch (Exception e)
                {
                    if (!reported) Console.WriteLine($"[Relay] {_host}:{_port} not reachable ({(e is AggregateException ae ? ae.InnerException?.Message : e.Message)}); retrying");
                    reported = true;
                }
                finally { tcp?.Dispose(); lock (_lock) _peers.Clear(); }
                _stop.Token.WaitHandle.WaitOne(2000);
            }
        }

        void Receive(NetworkStream ns)
        {
            try
            {
                var head = new byte[4];
                while (true)
                {
                    ns.ReadExactly(head);
                    int len = BinaryPrimitives.ReadInt32LittleEndian(head);
                    if (len < 1 || len > MaxBody) throw new InvalidDataException($"message length {len}");
                    var body = new byte[len];
                    ns.ReadExactly(body);
                    Handle(body);
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidDataException or EndOfStreamException)
            {
                if (!_stop.IsCancellationRequested) Console.WriteLine($"[Relay] disconnected ({e.Message})");
            }
        }

        void Handle(ReadOnlySpan<byte> b)
        {
            if (b.Length < 5) throw new InvalidDataException("short message");
            uint id = BinaryPrimitives.ReadUInt32LittleEndian(b[1..]);
            if (b[0] == 3) { lock (_lock) _peers.Remove(id); return; }
            if (b[0] != 2) return;   // unknown types are skipped (newer servers)
            if (!TryDecodeState(b[5..], out string map, out string mesh, out UEVector loc, out UEVector[] pts))
                throw new InvalidDataException("bad PEER state");
            double now = _clock.Elapsed.TotalSeconds;
            lock (_lock)
            {
                if (!_peers.TryGetValue(id, out Peer p)) _peers[id] = p = new Peer();
                if (!string.Equals(p.Map, map, StringComparison.OrdinalIgnoreCase)) p.Cur = null;   // travelled: no lerp across maps
                p.Map = map; p.Mesh = mesh;
                p.Prev = p.Cur; p.PrevAt = p.CurAt; p.PrevLoc = p.CurLoc;
                p.Cur = pts; p.CurAt = now; p.CurLoc = loc;
            }
        }

        // A STATE payload (after the type byte) -> map, mesh, Location and world points. Shared with the relay server's tests.
        public static bool TryDecodeState(ReadOnlySpan<byte> s, out string map, out string mesh, out UEVector loc, out UEVector[] pts)
        {
            map = mesh = null; loc = default; pts = null;
            int o = 0;
            if (s.Length < 1) return false;
            int ml = s[o++];
            if (s.Length < o + ml + 2) return false;
            map = Encoding.UTF8.GetString(s.Slice(o, ml)); o += ml;
            int mel = BinaryPrimitives.ReadUInt16LittleEndian(s[o..]); o += 2;
            if (s.Length < o + mel + 14) return false;
            mesh = Encoding.UTF8.GetString(s.Slice(o, mel)); o += mel;
            float x = BinaryPrimitives.ReadSingleLittleEndian(s[o..]), y = BinaryPrimitives.ReadSingleLittleEndian(s[(o + 4)..]),
                z = BinaryPrimitives.ReadSingleLittleEndian(s[(o + 8)..]);
            o += 12;
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return false;
            loc = new UEVector(x, y, z);
            int n = BinaryPrimitives.ReadUInt16LittleEndian(s[o..]); o += 2;
            if (s.Length != o + n * 6) return false;
            pts = new UEVector[n];
            for (int i = 0; i < n; i++, o += 6)
                pts[i] = new UEVector(x + BinaryPrimitives.ReadInt16LittleEndian(s[o..]) / Scale,
                    y + BinaryPrimitives.ReadInt16LittleEndian(s[(o + 2)..]) / Scale, z + BinaryPrimitives.ReadInt16LittleEndian(s[(o + 4)..]) / Scale);
            return true;
        }
    }
}
