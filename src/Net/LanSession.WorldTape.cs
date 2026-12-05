using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Godot;

namespace CCCPRacing.Net;

/// <summary>
/// The moving world of a LAN race for the comrades' own recordings (docs/lan-race-recording.md). Only the host has the actors the world tape records, so the
/// host records it once; when the race is over for everyone (the results are out, nobody drives any more) a comrade whose own recording is on asks the host for the
/// finished tape, and the host sends it in acknowledged chunks on the bulk channel. The comrade pairs it with its own cars afterwards (RaceScene.LanRaceTape.cs).
/// Nothing moves while anybody races, in the ballot or loading: a transfer exists only in the results of its own round (and the lobby that follows it, until the next
/// ballot, which waits for the transfers like it waits for board sync). Queues are bounded; a refusal tells the asker why, so it never waits for a timeout.
/// </summary>
public partial class LanSession
{
    public const int WorldMaxBytes = 32 << 20, WorldChunkBytes = 16 * 1024;
    const int WorldWindow = 8, WorldChunksPerFrame = 8, WorldMaxServing = 3, WorldRetries = 14;
    static double WorldTimeout = 15; const double WorldRetryDelay = 1.0;

    public enum WorldPhase : byte { None, Asking, Receiving, Done, Failed, Taken }
    public enum WorldWhy : byte { None, Wait, NoWorld, Stale, Busy, Cancelled, Bad, TooBig, NotNow }

    /// <summary>What this machine knows of the world tape of one round: the host's offer, or the comrade's fetch of it.</summary>
    public sealed class WorldFetch
    {
        public int Round; public WorldPhase Phase; public WorldWhy Why; public string Reason; public byte[] Bytes; public string Track; public float Duration;
        public int Tid, Retries; public double NotBefore, Progress; public byte[] Sha; public bool[] Got; public int Count, Received; public byte[] Buffer;
    }

    sealed class WorldOffer { public int Round; public string Track; public float Duration; public byte[] Bytes; public byte[] Sha; public WorldWhy None; public string NoneReason; }
    sealed class WorldServe { public long To; public int Tid, Next, Count, Acked; public bool[] AckedParts; public double Progress; public WorldOffer Offer; }

    WorldOffer _worldOffer;                 // host: this round's tape (or the reason there is none)
    readonly List<WorldServe> _worldServe = new();
    WorldFetch _world = new();              // comrade: the fetch of this round
    public WorldFetch World => _world;
    /// <summary>Counters for the tests.</summary>
    public int WorldChunksSent, WorldChunksIn, WorldRefused, WorldChunksRejected;

    /// <summary>
    /// A transfer may run in the results of its round and after them (CONTINUE to the lobby, END of the session) until the next round's ballot: the round number is what ties it
    /// to its race, so it does not need the reveal (which the way back to the lobby clears). The next ballot, a loading track or a closed session end it; the comrade's file then stays car-only.
    /// </summary>
    bool WorldPhaseOpen => State is Phase.Results or Phase.Lobby or Phase.SessionFinished && RoundNumber > 0;

    /// <summary>The host has transfers or an unanswered ask in hand: the next ballot waits for them (bounded by their own timeouts).</summary>
    public bool WorldBusy => IsHost ? _worldServe.Count > 0 : _world.Phase is WorldPhase.Asking or WorldPhase.Receiving;

    void WorldLog(string s) => GD.Print($"lan-world[{MyName}]: {s}");

    // ------------------------------------------------------------ host: what is on offer

    /// <summary>Host: this round's finished world tape (the scene encoded it). Replaces an earlier offer of the same round; bigger than the limit it is "no world".</summary>
    public void WorldTapeOffer(int round, string track, float duration, byte[] bytes)
    {
        if (!IsHost || round != RoundNumber) return;
        if (bytes == null || bytes.Length < 16) { WorldTapeNone(round, WorldWhy.NoWorld, "THE HOST HAS NO WORLD RECORDING"); return; }
        if (bytes.Length > WorldMaxBytes) { WorldTapeNone(round, WorldWhy.TooBig, "THE WORLD RECORDING IS TOO LARGE"); return; }
        _worldOffer = new WorldOffer { Round = round, Track = track, Duration = duration, Bytes = bytes, Sha = SHA256.HashData(bytes) };
        WorldLog($"offering round {round}: {bytes.Length / 1048576.0:F2} MB, {duration:F1} s");
    }

    /// <summary>Host: there is no world tape this round (the host's own recording is off, it failed, it was too big): asking comrades hear it at once.</summary>
    public void WorldTapeNone(int round, WorldWhy why = WorldWhy.NoWorld, string reason = null)
    {
        if (!IsHost || round != RoundNumber) return;
        _worldOffer = new WorldOffer { Round = round, None = why, NoneReason = reason ?? "THE HOST HAS NO WORLD RECORDING" };
        WorldLog($"no world for round {round}: {why}");
    }

    // ------------------------------------------------------------ comrade: asking

    /// <summary>Comrade: ask the host for this round's world tape (own recording on, own file saved). False: not now (the race is not over, or already asked).</summary>
    public bool WorldTapeRequest()
    {
        if (IsHost || !Active || !InLobby || !WorldPhaseOpen || _world.Round == RoundNumber && _world.Phase != WorldPhase.None) return false;
        _world = new WorldFetch { Round = RoundNumber, Phase = WorldPhase.Asking, Progress = Now };
        WorldAsk();
        return true;
    }

    void WorldAsk()
    {
        _world.Tid = (int)(GD.Randi() & 0x7fffffff); _world.Progress = Now; _world.Phase = WorldPhase.Asking; _world.Buffer = null; _world.Got = null; _world.Received = 0;
        int round = _world.Round, tid = _world.Tid;
        Send(1, Msg.WorldWant, w => { w.Write(round); w.Write(tid); });
    }

    /// <summary>Comrade: the finished tape of the asked round, once (it leaves this object).</summary>
    public byte[] WorldTapeTake(int round)
    {
        if (_world.Round != round || _world.Phase != WorldPhase.Done) return null;
        var b = _world.Bytes; _world.Bytes = null; _world.Phase = WorldPhase.Taken;      // (taken: this round is not asked again)
        return b;
    }

    /// <summary>Comrade: gives the ask up (the own recording was dropped, the scene left).</summary>
    public void WorldTapeCancel()
    {
        if (!IsHost && _world.Phase is WorldPhase.Asking or WorldPhase.Receiving && Active)
        { int tid = _world.Tid; Send(1, Msg.WorldAbort, w => { w.Write(tid); w.Write((byte)WorldWhy.Cancelled); w.Write("CANCELLED"); }); }
        _world = new WorldFetch();
    }

    // ------------------------------------------------------------ packets

    void WorldHostPacket(long from, Msg type, BinaryReader r)
    {
        switch (type)
        {
            case Msg.WorldWant:
            {
                int round = r.ReadInt32(), tid = r.ReadInt32();
                var offer0 = _worldOffer is { } o0 && o0.Round == RoundNumber ? o0 : null;
                WorldWhy refuse; string text;
                if (round != RoundNumber || !WorldPhaseOpen) { refuse = WorldWhy.Stale; text = "STALE REQUEST"; }
                else if (offer0 == null) { refuse = WorldWhy.Wait; text = "NOT READY"; }
                else if (offer0.None != WorldWhy.None) { refuse = offer0.None; text = offer0.NoneReason; }
                else if (_worldServe.Any(s => s.To == from)) { refuse = WorldWhy.Busy; text = "ALREADY SENDING"; }
                else if (_worldServe.Count >= WorldMaxServing) { refuse = WorldWhy.Busy; text = "BUSY"; }
                else { refuse = WorldWhy.None; text = null; }
                if (refuse != WorldWhy.None) { WorldRefused++; Send(from, Msg.WorldAbort, w => { w.Write(tid); w.Write((byte)refuse); w.Write(text.Length > 80 ? text[..80] : text); }); return; }
                var offer = offer0;
                int count = (offer.Bytes.Length + WorldChunkBytes - 1) / WorldChunkBytes;
                _worldServe.Add(new WorldServe { To = from, Tid = tid, Count = count, AckedParts = new bool[count], Progress = Now, Offer = offer });
                Send(from, Msg.WorldInfo, w => { w.Write(offer.Round); w.Write(tid); w.Write(offer.Bytes.Length); w.Write(offer.Sha); w.Write(offer.Duration); w.Write(offer.Track ?? ""); });
                WorldLog($"serving {from}: {offer.Bytes.Length / 1048576.0:F2} MB in {count} chunks");
                return;
            }
            case Msg.WorldAck:
            {
                int tid = r.ReadInt32(), index = r.ReadInt32();
                var s = _worldServe.Find(x => x.To == from && x.Tid == tid);
                if (s != null && index >= 0 && index < s.Count && !s.AckedParts[index]) { s.AckedParts[index] = true; s.Acked++; s.Progress = Now; }
                return;
            }
            case Msg.WorldAbort:
            {
                int tid = r.ReadInt32();
                _worldServe.RemoveAll(x => x.To == from && x.Tid == tid);
                return;
            }
        }
    }

    void WorldClientPacket(Msg type, BinaryReader r)
    {
        switch (type)
        {
            case Msg.WorldInfo:
            {
                int round = r.ReadInt32(), tid = r.ReadInt32(), total = r.ReadInt32(); byte[] sha = r.ReadBytes(32); float duration = r.ReadSingle(); string track = r.ReadString();
                var w = _world;
                if (w.Phase != WorldPhase.Asking || w.Tid != tid || round != w.Round) { WorldChunksRejected++; return; }      // (an old message of an earlier ask or round: ignored, it must not break the fresh transfer)
                if (round != RoundNumber || !WorldPhaseOpen) { WorldChunksRejected++; WorldFail(w, WorldWhy.Stale, "THE ROUND MOVED ON", true); return; }
                if (sha.Length != 32 || total <= 0 || total > WorldMaxBytes || !float.IsFinite(duration) || duration <= 0 || track.Length > 64)
                { WorldChunksRejected++; WorldFail(w, WorldWhy.Bad, "THE WORLD OFFER WAS WRONG", true); return; }
                w.Sha = sha; w.Duration = duration; w.Track = track; w.Count = (total + WorldChunkBytes - 1) / WorldChunkBytes; w.Buffer = new byte[total]; w.Got = new bool[w.Count]; w.Received = 0;
                w.Phase = WorldPhase.Receiving; w.Progress = Now;
                return;
            }
            case Msg.WorldChunk:
            {
                int tid = r.ReadInt32(), index = r.ReadInt32(), n = r.ReadInt32();
                if (n < 0 || n > WorldChunkBytes) throw new InvalidDataException("world chunk length");
                var data = r.ReadBytes(n); if (data.Length != n) throw new EndOfStreamException();
                WorldChunksIn++;
                var w = _world;
                if (w.Phase != WorldPhase.Receiving || w.Tid != tid || w.Round != RoundNumber || !WorldPhaseOpen) { WorldChunksRejected++; return; }
                int want = index == w.Count - 1 ? w.Buffer.Length - (w.Count - 1) * WorldChunkBytes : WorldChunkBytes;
                if (index < 0 || index >= w.Count || n != want) { WorldChunksRejected++; WorldFail(w, WorldWhy.Bad, "THE WORLD ARRIVED DAMAGED", true); return; }
                if (!w.Got[index]) { Buffer.BlockCopy(data, 0, w.Buffer, index * WorldChunkBytes, n); w.Got[index] = true; w.Received++; }
                w.Progress = Now;
                Send(1, Msg.WorldAck, x => { x.Write(tid); x.Write(index); });
                if (w.Received < w.Count) return;
                if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(w.Buffer), w.Sha)) { WorldFail(w, WorldWhy.Bad, "THE WORLD ARRIVED DAMAGED", true); return; }
                w.Bytes = w.Buffer; w.Buffer = null; w.Got = null; w.Phase = WorldPhase.Done;
                WorldLog($"received round {w.Round}: {w.Bytes.Length / 1048576.0:F2} MB");
                return;
            }
            case Msg.WorldAbort:
            {
                int tid = r.ReadInt32(); var why = (WorldWhy)r.ReadByte(); string text = r.ReadString();
                if (text.Length > 80) text = text[..80];
                var w = _world;
                if (w.Tid != tid || w.Phase is not (WorldPhase.Asking or WorldPhase.Receiving)) return;
                if (why == WorldWhy.Wait && w.Retries < WorldRetries || why == WorldWhy.Busy && w.Retries < WorldRetries)
                { w.Retries++; w.Phase = WorldPhase.Asking; w.NotBefore = Now + WorldRetryDelay; w.Tid = -1; w.Buffer = null; w.Got = null; return; }
                WorldFail(w, why, text, false);
                return;
            }
        }
    }

    void WorldFail(WorldFetch w, WorldWhy why, string reason, bool tellHost)
    {
        if (tellHost && Active) { int tid = w.Tid; Send(1, Msg.WorldAbort, x => { x.Write(tid); x.Write((byte)why); x.Write(reason); }); }
        w.Phase = WorldPhase.Failed; w.Why = why; w.Reason = reason; w.Buffer = null; w.Got = null; w.Bytes = null;
        WorldLog($"round {w.Round}: no world ({why}: {reason})");
    }

    // ------------------------------------------------------------ per frame, round change, close

    /// <summary>Every frame (with BoardFrame): the host sends a few chunks, drops what has stalled or gone stale; the comrade retries and times out.</summary>
    void WorldFrame()
    {
        if (!Active) return;
        double now = Now;
        if (IsHost)
        {
            if (_worldOffer != null && _worldOffer.Round != RoundNumber) _worldOffer = null;
            int budget = WorldChunksPerFrame;
            for (int i = _worldServe.Count - 1; i >= 0; i--)
            {
                var s = _worldServe[i];
                if (!Players.ContainsKey(s.To) || !WorldPhaseOpen || s.Offer.Round != RoundNumber) { if (Players.ContainsKey(s.To)) Send(s.To, Msg.WorldAbort, w => { w.Write(s.Tid); w.Write((byte)WorldWhy.Stale); w.Write("THE ROUND MOVED ON"); }); _worldServe.RemoveAt(i); continue; }
                if (s.Acked >= s.Count) { _worldServe.RemoveAt(i); WorldLog($"sent to {s.To}"); continue; }
                if (now - s.Progress > WorldTimeout) { Send(s.To, Msg.WorldAbort, w => { w.Write(s.Tid); w.Write((byte)WorldWhy.Bad); w.Write("TIMED OUT"); }); _worldServe.RemoveAt(i); WorldLog($"transfer to {s.To} timed out"); continue; }
                while (budget > 0 && s.Next < s.Count && s.Next - s.Acked < WorldWindow)
                {
                    int index = s.Next++, off = index * WorldChunkBytes, len = Math.Min(WorldChunkBytes, s.Offer.Bytes.Length - off);
                    Send(s.To, Msg.WorldChunk, w => { w.Write(s.Tid); w.Write(index); w.Write(len); w.Write(s.Offer.Bytes, off, len); }, MultiplayerPeer.TransferModeEnum.Reliable, BoardChannel);
                    WorldChunksSent++; budget--;
                }
            }
            return;
        }
        var f = _world;
        if (f.Phase == WorldPhase.Done && f.Round != RoundNumber) { _world = new WorldFetch(); return; }      // (a finished tape of an old round that nobody took)
        if (f.Phase is WorldPhase.Asking or WorldPhase.Receiving && (f.Round != RoundNumber || !WorldPhaseOpen)) { WorldFail(f, WorldWhy.Stale, "THE ROUND MOVED ON", true); return; }
        if (f.Phase == WorldPhase.Asking && f.Tid == -1 && now >= f.NotBefore) WorldAsk();
        else if (f.Phase is WorldPhase.Asking or WorldPhase.Receiving && f.Tid != -1 && now - f.Progress > WorldTimeout) WorldFail(f, WorldWhy.Bad, "TIMED OUT", true);
    }

    /// <summary>A comrade left: its transfer goes. The round changed or the session closed: every offer and fetch of the old round goes.</summary>
    void WorldPeerGone(long id) => _worldServe.RemoveAll(s => s.To == id);
    void WorldReset() { _worldOffer = null; _worldServe.Clear(); _world = new WorldFetch(); }
}
