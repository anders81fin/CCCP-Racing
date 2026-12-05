using System;
using System.IO;
using System.Linq;
using CCCPRacing.Net;
using CCCPRacing.Race;
using CCCPRacing.Replay;
using Godot;
namespace CCCPRacing.Tests;

/// <summary>
/// --lan-world-tests: the moving world of a LAN race for a comrade's own recording (LanSession.WorldTape.cs, LanRaceFile.AttachWorld). The session half runs the production
/// packet handlers over the in-process wire; the file half runs the production pairing on real ghost and tape bytes. Real ENet and scene reloads: tools/net/lan_smoke.py.
/// </summary>
public partial class PhysicsTest
{
    const int WorldRound = 7;
    static byte[] WorldBlob(int n, int seed) { var b = new byte[n]; new Random(seed).NextBytes(b); return b; }

    static LanSession.BoardNet WorldNet(int clients, LanSession.Phase phase = LanSession.Phase.Results)
    {
        var net = new LanSession.BoardNet(new[] { "HOST" }.Concat(Enumerable.Range(1, clients).Select(i => "C" + i)).ToArray());
        foreach (var p in net.Peers.Values) p.WorldFixture(WorldRound, phase);
        LanSession.WorldFixtureTimeout(15);
        return net;
    }

    void LanWorldTests()
    {
        // 1. the ordinary transfer: two comrades, the same bytes, chunked, acknowledged; the ballot waits while it runs
        {
            var net = WorldNet(2); var blob = WorldBlob(700_000, 1);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 90f, blob);
            Check(net.Peers[2].WorldTapeRequest() && net.Peers[3].WorldTapeRequest(), "LAN world: both comrades ask in the results");
            net.Host.WorldFixture(WorldRound, LanSession.Phase.Lobby);
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Done && net.Peers[3].World.Phase == LanSession.WorldPhase.Done);
            net.Pump(maxSteps: 20); var a = net.Peers[2].WorldTapeTake(WorldRound); var b = net.Peers[3].WorldTapeTake(WorldRound);
            Check(a != null && b != null && a.SequenceEqual(blob) && b.SequenceEqual(blob), "LAN world: the tape arrives whole and identical to both comrades");
            Check(net.Host.WorldChunksSent == 2 * ((blob.Length + LanSession.WorldChunkBytes - 1) / LanSession.WorldChunkBytes) && !net.Host.WorldBusy && net.MaxPacket < 40_000, $"LAN world: 16 KB acknowledged chunks, nothing left serving ({net.Host.WorldChunksSent} sent, biggest packet {net.MaxPacket})");
            Check(net.Peers[2].WorldTapeTake(WorldRound) == null && net.Peers[2].World.Phase == LanSession.WorldPhase.Taken, "LAN world: a tape is taken once");
        }
        // 2. CONTINUE straight from the results (the way back to the lobby clears the reveal) and the ballot waits for the running transfer
        {
            var net = WorldNet(1); var blob = WorldBlob(500_000, 2);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, blob);
            Check(net.Peers[2].WorldTapeRequest(), "LAN world: asks");
            net.Pump(maxSteps: 1);      // the want reaches the host and the first chunks leave
            net.Host.BackToLobby();
            net.Peers[2].WorldFixture(WorldRound, LanSession.Phase.Lobby);
            Check(net.Host.Reveal == null && net.Host.State == LanSession.Phase.Lobby && net.Host.WorldBusy && !net.Host.StartBallot(), "LAN world: CONTINUE does not cut the transfer, and the next ballot waits for it");
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Done);
            net.Pump(maxSteps: 20);
            Check(net.Peers[2].World.Phase == LanSession.WorldPhase.Done && net.Peers[2].WorldTapeTake(WorldRound)?.SequenceEqual(blob) == true && !net.Host.WorldBusy, "LAN world: the transfer ends in the lobby without any traffic of the next race");
        }
        // 3. the ballot of the next race, or its track loading, ends a transfer: the comrade is told, nothing half-written is delivered, the host is free
        {
            var net = WorldNet(1); var blob = WorldBlob(600_000, 3);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, blob);
            net.Peers[2].WorldTapeRequest();
            net.Pump(maxSteps: 1);
            net.Peers[2].WorldFixture(WorldRound, LanSession.Phase.Ballot); net.Host.WorldFixture(WorldRound, LanSession.Phase.Ballot);
            net.Pump();
            var w = net.Peers[2].World; GD.Print($"  (ballot case: phase {w.Phase} why {w.Why} serving {net.Host.WorldServing} bytes {w.Bytes?.Length})");
            Check(w.Phase == LanSession.WorldPhase.Failed && w.Why == LanSession.WorldWhy.Stale && w.Bytes == null && net.Peers[2].WorldTapeTake(WorldRound) == null && net.Host.WorldServing == 0, "LAN world: the next ballot ends the transfer visibly (car-only fallback), no partial tape, the host serves nothing");
            var net2 = WorldNet(1); net2.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, blob); net2.Peers[2].WorldTapeRequest(); net2.Pump(maxSteps: 1);
            net2.Peers[2].WorldFixture(WorldRound + 1, LanSession.Phase.Loading); net2.Host.WorldFixture(WorldRound + 1, LanSession.Phase.Loading);
            net2.Pump();
            Check(net2.Peers[2].World.Phase == LanSession.WorldPhase.Failed && net2.Host.WorldServing == 0, "LAN world: a new round's loading ends the old transfer");
        }
        // 4. the session ends or the comrade leaves mid-transfer: the host drops it; a closed comrade session has no fetch left
        {
            var net = WorldNet(2); var blob = WorldBlob(600_000, 4);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, blob);
            net.Peers[2].WorldTapeRequest(); net.Peers[3].WorldTapeRequest(); net.Pump(maxSteps: 1);
            Check(net.Host.WorldServing == 2, "LAN world: two transfers run");
            net.Leave(3);
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Done); net.Pump(maxSteps: 20);
            Check(net.Host.WorldServing == 0 && net.Peers[2].World.Phase == LanSession.WorldPhase.Done, "LAN world: a comrade leaving drops only its own transfer");
            var net2 = WorldNet(1); net2.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, blob); net2.Peers[2].WorldTapeRequest(); net2.Pump(maxSteps: 1);
            net2.Peers[2].BoardFixtureClose();
            Check(net2.Peers[2].World.Phase == LanSession.WorldPhase.None && net2.Peers[2].WorldTapeTake(WorldRound) == null, "LAN world: a closed session leaves no fetch behind");
        }
        // 5. the host has no world (its own recording off, it failed, too large): said at once, no retry storm
        {
            var net = WorldNet(1);
            net.Host.WorldTapeNone(WorldRound, LanSession.WorldWhy.NoWorld, "THE HOST DOES NOT RECORD THE WORLD");
            net.Peers[2].WorldTapeRequest(); net.Pump();
            var w = net.Peers[2].World;
            Check(w.Phase == LanSession.WorldPhase.Failed && w.Why == LanSession.WorldWhy.NoWorld && w.Retries == 0 && w.Bytes == null, "LAN world: a host with no world answers at once and the comrade does not retry");
            var big = WorldNet(1); big.Host.WorldTapeOffer(WorldRound, "ilyich", 60f, new byte[LanSession.WorldMaxBytes + 1]); big.Peers[2].WorldTapeRequest(); big.Pump();
            Check(big.Peers[2].World.Why == LanSession.WorldWhy.TooBig, "LAN world: a tape over the size limit is not offered");
        }
        // 6. the host's tape is not ready yet: the comrade waits and asks again, bounded; it gets the tape when it appears
        {
            var net = WorldNet(1); var blob = WorldBlob(80_000, 6);
            net.Peers[2].WorldTapeRequest(); net.Pump(maxSteps: 3);
            Check(net.Peers[2].World.Phase == LanSession.WorldPhase.Asking && net.Host.WorldRefused >= 1, "LAN world: not ready is answered with WAIT, the comrade keeps asking");
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 30f, blob);
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Done, seconds: 20);
            Check(net.Peers[2].World.Retries >= 1 && net.Peers[2].WorldTapeTake(WorldRound)?.SequenceEqual(blob) == true, "LAN world: the retried ask gets the tape");
        }
        // 6b. pending is not none: a comrade that asks while the host still encodes is told WAIT (never NoWorld); a definitive none ends the wait
        {
            var net = WorldNet(1);
            net.Peers[2].WorldTapeRequest(); net.Pump(maxSteps: 3);
            Check(net.Peers[2].World.Phase == LanSession.WorldPhase.Asking && net.Peers[2].World.Why == LanSession.WorldWhy.None, "LAN world: an ask before the host's tape is ready is pending, not NoWorld");
            net.Host.WorldTapeNone(WorldRound, LanSession.WorldWhy.NoWorld, "THE HOST'S WORLD RECORDING FAILED");
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Failed, seconds: 20);
            Check(net.Peers[2].World.Why == LanSession.WorldWhy.NoWorld, "LAN world: the definitive answer ends the wait");
        }
        // 7. bounded queue: five comrades, three at a time, the rest told BUSY and retrying; a second ask from one comrade is refused and does not spoil its running transfer
        {
            var net = WorldNet(5); var blob = WorldBlob(300_000, 7);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 30f, blob);
            for (int i = 2; i <= 6; i++) net.Peers[i].WorldTapeRequest();
            net.Pump(maxSteps: 2);
            Check(net.Host.WorldServing <= 3 && net.Host.WorldRefused >= 2, $"LAN world: at most three transfers at once, the others refused BUSY ({net.Host.WorldServing} serving, {net.Host.WorldRefused} refused)");
            net.Host.OnPacket(2, LanSession.WorldWantFixture(WorldRound, 12345));      // a duplicate ask from a comrade already served
            net.Pump(until: () => Enumerable.Range(2, 5).All(i => net.Peers[i].World.Phase == LanSession.WorldPhase.Done), seconds: 30); net.Pump(maxSteps: 20);
            Check(Enumerable.Range(2, 5).All(i => net.Peers[i].WorldTapeTake(WorldRound)?.SequenceEqual(blob) == true) && net.Host.WorldServing == 0, "LAN world: every comrade gets the whole tape in the end; the duplicate ask did not break anything");
        }
        // 8. a stale ask, a stale offer, forged and old messages
        {
            var net = WorldNet(1); var blob = WorldBlob(100_000, 8);
            net.Host.WorldTapeOffer(WorldRound - 1, "ilyich", 30f, blob);      // an offer of another round is not kept
            net.Host.OnPacket(2, LanSession.WorldWantFixture(WorldRound - 1, 5)); net.Pump();
            Check(net.Host.WorldServing == 0 && net.Peers[2].World.Phase == LanSession.WorldPhase.None && net.Host.WorldRefused == 1, "LAN world: an ask for another round is refused");
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 30f, blob);
            net.Peers[2].WorldTapeRequest();
            // an old WorldInfo (another ask's tid, then another round) must not break the fresh transfer
            net.Peers[2].OnPacket(1, LanSession.WorldInfoFixture(WorldRound, net.Peers[2].WorldTid + 1, 1000, new byte[32], 5f, "ilyich"));
            net.Peers[2].OnPacket(1, LanSession.WorldInfoFixture(WorldRound - 1, net.Peers[2].WorldTid, 1000, new byte[32], 5f, "ilyich"));
            Check(net.Peers[2].World.Phase == LanSession.WorldPhase.Asking && net.Peers[2].World.Why == LanSession.WorldWhy.None, "LAN world: an old WorldInfo (other ask or round) is ignored");
            net.Pump(until: () => net.Peers[2].World.Phase == LanSession.WorldPhase.Done);
            Check(net.Peers[2].WorldTapeTake(WorldRound)?.SequenceEqual(blob) == true, "LAN world: the fresh transfer finishes after the old messages");
            Check(net.Peers[2].WorldTapeRequest() == false, "LAN world: a round is asked for once");
        }
        // 9. damaged and partial: a changed byte fails the hash; a lost chunk times out; neither delivers anything
        {
            var net = WorldNet(1); var blob = WorldBlob(200_000, 9);
            net.Host.WorldTapeOffer(WorldRound, "ilyich", 30f, blob); bool flipped = false;
            net.Filter = (f, t, b) => { if (!flipped && LanSession.IsWorldChunk(b) && b.Length > 100) { b[b.Length - 5] ^= 0x40; flipped = true; } return true; };
            net.Peers[2].WorldTapeRequest(); net.Pump();
            Check(net.Peers[2].World.Phase == LanSession.WorldPhase.Failed && net.Peers[2].World.Why == LanSession.WorldWhy.Bad && net.Peers[2].World.Bytes == null && net.Peers[2].WorldTapeTake(WorldRound) == null, "LAN world: a changed byte is caught by the hash and nothing is delivered");
            var net2 = WorldNet(1); net2.Host.WorldTapeOffer(WorldRound, "ilyich", 30f, blob); int seen = 0;
            net2.Filter = (f, t, b) => !(LanSession.IsWorldChunk(b) && ++seen == 4);
            LanSession.WorldFixtureTimeout(0.4);
            net2.Peers[2].WorldTapeRequest(); net2.Pump(until: () => net2.Peers[2].World.Phase == LanSession.WorldPhase.Failed, seconds: 10);
            LanSession.WorldFixtureTimeout(15);
            Check(net2.Peers[2].World.Phase == LanSession.WorldPhase.Failed && net2.Peers[2].World.Bytes == null && net2.Host.WorldServing == 0, "LAN world: a lost chunk times out into the car-only fallback, the host's transfer is dropped");
        }
        LanWorldFileTests();
    }

    void LanWorldFileTests()
    {
        string root = Path.Combine(Path.GetTempPath(), "cccp-lan-world-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var rig = new LapRig(this, 2, 2);
            var g0 = rig.Drive(6f, 100, 1f); var g1 = rig.Drive(6.4f, 120, 1f);
            var rigTape = rig.Rec;      // (the recorder holds the last lap: the tape's own pairing is irrelevant, the file pairs it again)
            byte[] HostTape(string track, float lap) { var t = WorldTapeRecorder.Compress(rigTape.Snapshot(), lap, 123456789UL); t.TrackId = track; t.Set = 1; return WorldTapeCodec.Encode(t); }
            var header = new LanRaceFile.Header("ilyich", "sig", "t", 19, 1, 2, 50, true, 6f, 0, new[] { new LanRaceFile.Car(2, "ME", 1), new LanRaceFile.Car(1, "HOST", 0) });
            string path = Path.Combine(root, "own.lanrace");
            LanRaceFile.Save(path, new LanRaceFile.Data { Header = header, Ghosts = new[] { g0.ToBytes(), g1.ToBytes() } });
            byte[] before = File.ReadAllBytes(path);
            Check(LanRaceFile.Read(path).Tape == null, "LAN world file: the comrade's file starts car-only");
            // rejected: another track, a tape that ends before the recording, damaged bytes: the file is untouched, nothing is left beside it
            var r1 = LanRaceFile.AttachWorld(path, HostTape("siberia", 7f), out string w1);
            var r2 = LanRaceFile.AttachWorld(path, HostTape("ilyich", 3f), out string w2);
            var r3 = LanRaceFile.AttachWorld(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, out string w3);
            Check(r1 == LanRaceFile.Attach.Rejected && r2 == LanRaceFile.Attach.Rejected && r3 == LanRaceFile.Attach.Rejected && File.ReadAllBytes(path).SequenceEqual(before) && !File.Exists(path + ".partial"),
                $"LAN world file: another track, a short tape and damaged bytes are refused with the file untouched ({w1}; {w2}; {w3})");
            // a longer tape (the host's results come after ours), paired to our own ghost
            var ok = LanRaceFile.AttachWorld(path, HostTape("ilyich", 9f), out _);
            var data = LanRaceFile.Read(path);
            var tape = data.Tape == null ? null : WorldTapeCodec.Decode(data.Tape);
            bool paired = tape != null && LapGhostBytes.Fingerprint(data.Ghosts[0], out _, out _) is ulong fp && tape.GhostFingerprint == fp && tape.TrackId == "ilyich" && tape.Set == 1;
            Check(ok == LanRaceFile.Attach.Added && paired && data.Ghosts.Length == 2 && data.Ghosts[0].SequenceEqual(g0.ToBytes()), "LAN world file: the world is paired with the comrade's own ghost (fingerprint, track, set); the cars are unchanged");
            var src = LapSource.FromLanRace(data, "own", "OWN", DateTime.UtcNow, "p");
            Check(src != null && src.Meta.HasTape && src.Cars.Count == 2, "LAN world file: the viewer's source has the world");
            Check(LanRaceFile.AttachWorld(path, HostTape("ilyich", 9f), out _) == LanRaceFile.Attach.HasWorld, "LAN world file: a recording with a world keeps it");
            // a kept copy made before the world arrived gets it too, an old journal is not touched
            string kept = Path.Combine(root, "kept.lanrace");
            LanRaceFile.Save(kept, new LanRaceFile.Data { Header = header, Ghosts = new[] { g0.ToBytes(), g1.ToBytes() } });
            Check(LanRaceFile.AttachWorld(kept, HostTape("ilyich", 9f), out _) == LanRaceFile.Attach.Added && LanRaceFile.Read(kept).Tape != null, "LAN world file: a kept copy made earlier gets the world as well");
            string journal = Path.Combine(root, "old.lanreplay"); File.WriteAllBytes(journal, new byte[100]);
            Check(LanRaceFile.AttachWorld(journal, HostTape("ilyich", 9f), out _) == LanRaceFile.Attach.Rejected && File.ReadAllBytes(journal).Length == 100, "LAN world file: an old journal is never rewritten");
            Check(LanRaceFile.AttachWorld(Path.Combine(root, "gone.lanrace"), HostTape("ilyich", 9f), out _) == LanRaceFile.Attach.Rejected, "LAN world file: a recording deleted meanwhile is simply refused");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
