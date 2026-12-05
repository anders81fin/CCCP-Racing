using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace CCCPRacing.Replay;

/// <summary>
/// A recorded LAN race in the single-player replay's own parts: one ghost per car and, when the host recorded it, the world tape that
/// poses the tractors, buses and the rest of the host's world. Small (a few MB) where the packet journal of before was hundreds.
/// The viewer plays it in the game's own replay window (RaceScene.ReplayViewer.cs); Tab changes the car that is followed.
/// File: magic, version, header JSON, then blobs (kind, car index, length, bytes) and a SHA-256 of everything before it.
/// </summary>
public static class LanRaceFile
{
    public const uint Magic = 0x3143524C;      // "LRC1"
    public const int Version = 1;
    public const string Extension = ".lanrace";
    /// <summary>Hard ceiling on a file (a recording of half an hour of six cars is a small fraction of it).</summary>
    public const long MaxFile = 96L << 20;

    public sealed record Car(long Id, string Name, int Slot);
    public sealed record Header(string Track, string RecordsSignature, string GameVersion, int Protocol, int Seed, long LocalId, int Fuel, bool Obstacles,
        float Duration, int Main, Car[] Cars, float DayClock = -1);

    public sealed class Data
    {
        public Header Header;
        /// <summary>One ghost file per car, in <see cref="Header.Cars"/> order.</summary>
        public byte[][] Ghosts;
        /// <summary>The world tape paired with the ghost of the <see cref="Header.Main"/> car, or null (a recording made where the world is not the machine's own).</summary>
        public byte[] Tape;
    }

    /// <summary>Written beside the final name and moved into place only when whole and verified.</summary>
    public static void Save(string path, Data d)
    {
        Validate(d.Header, d.Ghosts);
        string partial = path + ".partial";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            using (var fs = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    byte[] json = JsonSerializer.SerializeToUtf8Bytes(d.Header);
                    w.Write(Magic); w.Write(Version); w.Write(json.Length); w.Write(json);
                    for (int i = 0; i < d.Ghosts.Length; i++) { byte[] z = Pack(d.Ghosts[i]); w.Write((byte)3); w.Write(i); w.Write(z.Length); w.Write(z); }      // (a ghost's damage stream is the bulk and is mostly the same bytes: Brotli takes it down about 14 times)
                    if (d.Tape != null) { w.Write((byte)2); w.Write(-1); w.Write(d.Tape.Length); w.Write(d.Tape); }
                    w.Write((byte)0); w.Write(0); w.Write(0);
                }
                byte[] body = ms.ToArray();
                if (body.Length + 32 > MaxFile) throw new IOException("the LAN recording is over the size limit");
                hash.AppendData(body);
                fs.Write(body); fs.Write(hash.GetHashAndReset()); fs.Flush(true);
            }
            File.Move(partial, path, false);
        }
        finally { try { if (File.Exists(partial)) File.Delete(partial); } catch { } }
    }

    /// <summary>The recording at <paramref name="path"/>; throws <see cref="InvalidDataException"/> for anything damaged, truncated or not ours.</summary>
    public static Data Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < 48 || info.Length > MaxFile) throw new InvalidDataException("not a LAN recording");
        byte[] all = File.ReadAllBytes(path);
        byte[] want = SHA256.HashData(all.AsSpan(0, all.Length - 32));
        if (!CryptographicOperations.FixedTimeEquals(want, all.AsSpan(all.Length - 32))) throw new InvalidDataException("the LAN recording is damaged");
        using var r = new BinaryReader(new MemoryStream(all, 0, all.Length - 32));
        if (r.ReadUInt32() != Magic || r.ReadInt32() != Version) throw new InvalidDataException("the LAN recording is another version");
        int n = r.ReadInt32();
        if (n is < 1 or > 1 << 20) throw new InvalidDataException("bad header");
        var h = JsonSerializer.Deserialize<Header>(r.ReadBytes(n));
        var ghosts = new byte[h?.Cars?.Length ?? 0][];
        byte[] tape = null;
        while (true)
        {
            byte kind = r.ReadByte(); int idx = r.ReadInt32(); int len = r.ReadInt32();
            if (kind == 0) break;
            if (len < 0 || len > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException("truncated blob");
            byte[] bytes = r.ReadBytes(len);
            if (kind == 3 && idx >= 0 && idx < ghosts.Length) ghosts[idx] = Unpack(bytes);
            else if (kind == 2) tape = bytes;
            else throw new InvalidDataException("unknown blob");
        }
        Validate(h, ghosts);
        return new Data { Header = h, Ghosts = ghosts, Tape = tape };
    }

    public enum Attach { Added, HasWorld, Rejected }
    /// <summary>The tape of the whole race's world may differ from the recording's own length by this much of the recording's own length (seconds): the host's race clock and ours differ by a network delay.</summary>
    public const float DurationSlack = 1.5f;

    /// <summary>
    /// A comrade's recording is car-only; the host's finished world tape is paired with its own cars: the tape's header names this recording's main ghost,
    /// its track and its record set (the host's own pairing is for the host's ghost). Null (with the reason) when the tape is not whole, is of another track, or
    /// ends before the recording does. Pure bytes: no Godot, runs on a worker.
    /// </summary>
    public static byte[] PairWorld(Data d, byte[] hostTape, out string why)
    {
        why = null;
        var t = CCCPRacing.Race.WorldTapeCodec.Decode(hostTape);
        if (t == null) { why = "THE WORLD RECORDING IS DAMAGED"; return null; }
        if (t.TrackId != d.Header.Track) { why = "THE WORLD RECORDING IS OF ANOTHER TRACK"; return null; }
        if (t.LapTime + DurationSlack < d.Header.Duration) { why = "THE WORLD RECORDING ENDS BEFORE YOURS"; return null; }
        if (LapGhostBytes.Fingerprint(d.Ghosts[d.Header.Main], out _, out _) is not ulong fp) { why = "YOUR RECORDING IS DAMAGED"; return null; }
        t.GhostFingerprint = fp; t.Set = 1;
        return CCCPRacing.Race.WorldTapeCodec.Encode(t);
    }

    /// <summary>
    /// Adds the world to a car-only recording in place: the file is read and verified, the paired tape is spliced in as one more blob before the end marker (the ghosts' bytes
    /// are not recompressed), the hash is redone, and the new file replaces the old only when whole. A recording that has a world already, or is damaged, stays as it was.
    /// </summary>
    public static Attach AttachWorld(string path, byte[] hostTape, out string why)
    {
        why = null;
        Data d;
        try { d = Read(path); } catch (Exception e) when (e is InvalidDataException or IOException or EndOfStreamException) { why = "THE RECORDING IS DAMAGED"; return Attach.Rejected; }
        if (d.Tape != null) return Attach.HasWorld;
        byte[] tape = PairWorld(d, hostTape, out why);
        if (tape == null) return Attach.Rejected;
        byte[] all = File.ReadAllBytes(path);
        int end = all.Length - 32 - 9;      // the end marker: kind 0, index 0, length 0
        if (all[end] != 0) { why = "THE RECORDING IS DAMAGED"; return Attach.Rejected; }
        string partial = path + ".partial";
        try
        {
            using (var fs = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var ms = new MemoryStream();
                ms.Write(all, 0, end);
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) { w.Write((byte)2); w.Write(-1); w.Write(tape.Length); w.Write(tape); w.Write((byte)0); w.Write(0); w.Write(0); }
                byte[] body = ms.ToArray();
                if (body.Length + 32 > MaxFile) { why = "THE RECORDING WOULD BE TOO LARGE"; return Attach.Rejected; }
                hash.AppendData(body);
                fs.Write(body); fs.Write(hash.GetHashAndReset()); fs.Flush(true);
            }
            if (Read(partial).Tape == null) { why = "THE WORLD WAS NOT ADDED"; return Attach.Rejected; }      // (read back: whole and with its world)
            File.Move(partial, path, true);
            return Attach.Added;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { why = e.Message.ToUpperInvariant(); return Attach.Rejected; }
        finally { try { if (File.Exists(partial)) File.Delete(partial); } catch { } }
    }

    const int MaxGhost = 64 << 20;

    static byte[] Pack(byte[] b)
    {
        using var m = new MemoryStream();
        using (var z = new BrotliStream(m, CompressionLevel.Optimal, true)) z.Write(b);
        return m.ToArray();
    }

    static byte[] Unpack(byte[] b)
    {
        using var z = new BrotliStream(new MemoryStream(b), CompressionMode.Decompress);
        using var m = new MemoryStream(); var buf = new byte[1 << 16]; int n;
        while ((n = z.Read(buf)) > 0) { if (m.Length + n > MaxGhost) throw new InvalidDataException("a ghost is over the size limit"); m.Write(buf, 0, n); }
        return m.ToArray();
    }

    static void Validate(Header h, byte[][] ghosts)
    {
        if (h == null || string.IsNullOrEmpty(h.Track) || h.Cars == null || h.Cars.Length is < 1 or > 6 || ghosts == null || ghosts.Length != h.Cars.Length
            || h.Main < 0 || h.Main >= h.Cars.Length || !float.IsFinite(h.Duration) || h.Duration <= 0)
            throw new InvalidDataException("bad LAN recording header");
        foreach (var g in ghosts) if (g == null || g.Length < 12) throw new InvalidDataException("a car's ghost is missing");
    }
}
