using System;
using System.Collections.Generic;
using System.IO;
namespace CCCPRacing.Net;

/// <summary>
/// The moving world on the wire (protocol 22). LanWorld still makes and reads whole states; between the machines only the parts that changed
/// travel. The encoder keeps what it last sent of every part, sends a part that has stopped twice more (a lost packet must not leave it in a wrong place)
/// and goes round all parts in RefreshFrames, so a comrade who missed something, or has just come
/// back to the race, has the whole world again in two seconds. The decoder puts the whole state together again, so that the
/// replicas, the recordings and their seeking work as with whole states.
/// </summary>
public static class LanWorldDelta
{
    const int Magic = 0x3144574C;      // "LWD1"
    const int Node = 4 + 4 + 1 + 48;   // id, mesh, visible, 3 basis columns and the origin: the node record of LanWorld.Capture
    /// <summary>FarEvery: LanWorld.Capture reads a part farther than Far from every car only each fourth time, and one farther than Middle each second time, so they also travel that much more seldom.</summary>
    public const int RefreshFrames = 40, StopEcho = FarEvery + 1, GoneFrames = 60, FarEvery = 4;
    public const float Middle = 80f, Far = 200f, PosStep = 1f / 512f;
    const int Packed = 3 * 3 + 9 * 2;
    /// <summary>A whole state that is not compressed (LanWorld reads both forms).</summary>
    static readonly byte[] RawMark = { 0xFF, (byte)'L', (byte)'W', (byte)'R', (byte)'A', (byte)'W', 0xFF, 0xFF };

    sealed class Sent { public int Mesh; public uint Changed; public bool Visible; public byte[] Pose = new byte[Packed]; public uint Seen; }

    static void Pack(ReadOnlySpan<byte> record, Span<byte> to)
    {
        for (int k = 0; k < 9; k++) BitConverter.TryWriteBytes(to.Slice(k * 2), (Half)BitConverter.ToSingle(record.Slice(9 + k * 4)));
        for (int k = 0; k < 3; k++)
        {
            float f = BitConverter.ToSingle(record.Slice(45 + k * 4));
            int q = float.IsFinite(f) ? (int)Math.Clamp(MathF.Round(f / PosStep), -8388607, 8388607) : 0;
            to[18 + k * 3] = (byte)q; to[19 + k * 3] = (byte)(q >> 8); to[20 + k * 3] = (byte)(q >> 16);
        }
    }
    static float Axis(ReadOnlySpan<byte> pose, int k) => (pose[18 + k * 3] | pose[19 + k * 3] << 8 | (sbyte)pose[20 + k * 3] << 16) * PosStep;

    public sealed class Encoder
    {
        readonly Dictionary<int, Sent> _sent = new();
        readonly Dictionary<int, int> _gone = new();
        uint _frame, _refreshUntil;
        /// <summary>For the log: the parts of the newest state, and how many of them were sent.</summary>
        public int Parts, Changed, TailBytes;
        public void Reset() { _sent.Clear(); _gone.Clear(); _frame = _refreshUntil = 0; }
        /// <summary>Everything again in the next frames (a comrade came back to the race).</summary>
        public void Refresh() { _refreshUntil = _frame + 3; }

        public byte[] Encode(byte[] raw)
        {
            _frame++;
            int n = BitConverter.ToInt32(raw, 0);
            int tail = 4 + n * Node;
            Span<byte> pose = stackalloc byte[Packed];
            using var body = new MemoryStream(); using var w = new BinaryWriter(body);
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                var record = raw.AsSpan(4 + i * Node, Node);
                int id = BitConverter.ToInt32(record), mesh = BitConverter.ToInt32(record.Slice(4)); bool visible = record[8] != 0;
                bool fresh = !_sent.TryGetValue(id, out var s);
                if (fresh) { _sent[id] = s = new Sent(); _gone.Remove(id); }
                s.Seen = _frame;
                Pack(record, pose);
                // A hidden part's place does not matter until it shows.
                bool changed = fresh || s.Mesh != mesh || s.Visible != visible || visible && !pose.SequenceEqual(s.Pose);
                if (changed) { s.Mesh = mesh; s.Visible = visible; pose.CopyTo(s.Pose); s.Changed = _frame; }
                // A part that keeps moving is its own repeat; one that has just stopped is sent twice more.
                else if (_frame - s.Changed != StopEcho && _frame - s.Changed != 2 * StopEcho && _frame > _refreshUntil && (id + _frame) % RefreshFrames != 0) continue;
                w.Write7BitEncodedInt(id); w.Write7BitEncodedInt(mesh << 1 | (s.Visible ? 1 : 0)); w.Write(s.Pose);
                count++;
            }
            foreach (var (id, s) in _sent) if (s.Seen != _frame) _gone[id] = GoneFrames;
            foreach (int id in _gone.Keys) _sent.Remove(id);
            using var all = new MemoryStream(); using (var z = new BinaryWriter(all, System.Text.Encoding.UTF8, true))
            {
                z.Write(Magic); z.Write(count); z.Flush(); w.Flush(); body.WriteTo(all);
                z.Write7BitEncodedInt(_gone.Count); foreach (int id in _gone.Keys) z.Write7BitEncodedInt(id);
                z.Write(raw, tail, raw.Length - tail);
            }
            foreach (int id in new List<int>(_gone.Keys)) if (--_gone[id] <= 0) _gone.Remove(id);
            Parts = n; Changed = count; TailBytes = raw.Length - tail;
            return LanWorld.Pack(all.ToArray());
        }
    }

    public sealed class Decoder
    {
        readonly Dictionary<int, byte[]> _nodes = new();      // id -> the whole-state record
        public void Reset() => _nodes.Clear();

        /// <summary>The whole state after this packet (raw form, for LanWorld.StateIn). Nothing is taken from a packet that does not read whole.</summary>
        public byte[] Decode(byte[] wire)
        {
            byte[] data;
            try { data = LanWorld.Unpack(wire); }
            catch (InvalidOperationException e) { throw new InvalidDataException("world packet: " + e.Message); }      // (what a broken Brotli stream throws: the session drops a bad packet only by the data exceptions)
            using var m = new MemoryStream(data); using var r = new BinaryReader(m);
            if (r.ReadInt32() != Magic) throw new InvalidDataException("world packet");
            int count = r.ReadInt32(); if (count < 0 || count > 20000) throw new InvalidDataException("world parts");
            var fresh = new List<(int id, byte[] record)>(count);
            for (int i = 0; i < count; i++)
            {
                int id = r.Read7BitEncodedInt(), mv = r.Read7BitEncodedInt();
                if (id < 0 || mv < 0) throw new InvalidDataException("world part");
                var pose = r.ReadBytes(Packed); if (pose.Length != Packed) throw new EndOfStreamException();
                var rec = new byte[Node];
                BitConverter.TryWriteBytes(rec.AsSpan(0), id); BitConverter.TryWriteBytes(rec.AsSpan(4), mv >> 1); rec[8] = (byte)(mv & 1);
                for (int k = 0; k < 9; k++) BitConverter.TryWriteBytes(rec.AsSpan(9 + k * 4), (float)BitConverter.ToHalf(pose, k * 2));
                for (int k = 0; k < 3; k++) BitConverter.TryWriteBytes(rec.AsSpan(45 + k * 4), Axis(pose, k));
                fresh.Add((id, rec));
            }
            int gone = r.Read7BitEncodedInt(); if (gone < 0 || gone > 20000) throw new InvalidDataException("world parts gone");
            var lost = new int[gone]; for (int i = 0; i < gone; i++) lost[i] = r.Read7BitEncodedInt();
            foreach (int id in lost) _nodes.Remove(id);
            foreach (var (id, rec) in fresh) _nodes[id] = rec;
            if (_nodes.Count > 20000) { _nodes.Clear(); throw new InvalidDataException("world parts kept"); }
            int tail = (int)m.Position;
            var raw = new byte[RawMark.Length + 4 + _nodes.Count * Node + data.Length - tail];
            RawMark.CopyTo(raw, 0);
            int at = RawMark.Length;
            BitConverter.TryWriteBytes(raw.AsSpan(at), _nodes.Count); at += 4;
            foreach (var rec in _nodes.Values) { rec.CopyTo(raw, at); at += Node; }
            Array.Copy(data, tail, raw, at, data.Length - tail);
            return raw;
        }
    }

    public static bool IsRaw(byte[] b) => b.AsSpan().StartsWith(RawMark);
    public static byte[] RawBody(byte[] b) => b.AsSpan(RawMark.Length).ToArray();
    /// <summary>The form a recording stores: always the compressed whole state.</summary>
    public static byte[] ForStorage(byte[] b) => IsRaw(b) ? LanWorld.Pack(RawBody(b)) : b;
}
