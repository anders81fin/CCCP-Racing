using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.Replay;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The recording of a LAN race, made of the single-player replay's own parts: every car's ghost (30 Hz, from the car the machine already poses:
/// its own and each other driver's puppet) and, on the host, the world tape of the actors it simulates (15 Hz, changed parts only).
/// It replaces the packet journal, which stored the whole replicated world 20 times a second (hundreds of MB for one race).
/// The result is a small <c>.lanrace</c> file that the replay viewer opens in the game's own window (RaceScene.ReplayViewer.cs).
/// </summary>
public partial class RaceScene
{
    sealed class LanRaceRec
    {
        public long[] Ids; public string[] Names; public int[] Slots; public Ghost[] Ghosts;
        public int Main; public bool Started, Closed, Tape, WorldOpen; public float Last, WorldLast; public int Round;
        public string Token; public string Path;
    }

    LanRaceRec _lanRace;
    Task<(string Path, string Error)> _lanRaceSave;
    string _lanRaceSaveToken;
    /// <summary>Costs measured by the last recording (ms): the live sampling (ghosts and tape) and the finish on the main thread; the worker's time. Logged once at the end.</summary>
    double _lanRaceLiveMs, _lanRaceTapeMs; int _lanRaceSamples;
    /// <summary>Host: the finished world tape being encoded for the comrades (round, track, duration, the worker). Joiner: the fetch asked once per round, and the job that pairs the tape with the own file.</summary>
    (int Round, string Track, float Duration, Task<byte[]> Job)? _lanWorldEncode;
    int _lanWorldAskedRound = -1, _lanWorldPendingLogged = -1;
    static Task<string> _lanWorldAttach;
    static string _lanWorldAttachLabel;
    /// <summary>The kept copies made of a round's recording (the original's path -> the kept paths): the world is added to them too, so a KEEP before the tape arrives loses nothing.</summary>
    static readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> _lanRaceKept = new();
    internal static bool LanWorldAttachBusy => _lanWorldAttach is { IsCompleted: false };

    /// <summary>
    /// The default recording of a LAN race (2026-12-05, owner's order): the ghost-and-tape file, played in the game's own replay viewer like a solo lap. A joiner's file gets the host's moving world
    /// after the results (LanSession.WorldTape.cs); where that fails it stays the cars alone ("NO WORLD TAPE: CAR ONLY"). CCCP_LAN_RACE_TAPE=0 (or the --lan-journal argument) records the old packet journal instead.
    /// </summary>
    static bool LanRaceTapeOn => OS.GetEnvironment("CCCP_LAN_RACE_TAPE") != "0"
        && !OS.GetCmdlineUserArgs().Any(a => a is "--lan-journal" or "--lan-replay-auto-check" || a.StartsWith("--lan-replay-capture-at="));      // (the journal's own probes need the journal)

    void LanRaceTapeBegin()
    {
        _lanRace = null; _lanRaceSamples = 0; _lanRaceLiveMs = _lanRaceTapeMs = 0; _tapeOn = false; _lanWorldEncode = null;
        var ids = _lanReveal.Grid.Where(_net.Players.ContainsKey).ToArray();
        if (ids.Length == 0 || !ids.Contains(_net.MyId)) { _lanKeep.SourceFailed(_lanReplayRoundToken, "no roster"); LanWorldNone("THE HOST HAS NO WORLD RECORDING"); return; }
        _lanRace = new LanRaceRec
        {
            Ids = ids, Names = ids.Select(i => _net.Players[i].Name).ToArray(), Slots = ids.Select(i => _net.Players[i].Slot).ToArray(),
            Ghosts = ids.Select(_ => new Ghost()).ToArray(), Main = Array.IndexOf(ids, _net.MyId), Token = _lanReplayRoundToken, Round = _net.RoundNumber,
        };
        GD.Print($"LAN race tape: recording {ids.Length} cars{(_net.IsHost ? " and the world" : " (no world: not the host)")}");
    }

    (CarSim Car, CarDamage Damage) LanRaceCarOf(long id)
    {
        if (id == _net.MyId) return (_car, _carVis.Damage);
        return _remote.TryGetValue(id, out var rc) ? (rc.Puppet, rc.Vis?.Damage) : (null, null);
    }

    /// <summary>Every physics tick of a LAN race (LanReplaySample): one sample of each car and the world tape's own sampling.</summary>
    void LanRaceTapeSample()
    {
        var r = _lanRace;
        if (r == null || r.Closed && !r.WorldOpen) return;
        float clock = LanPoseClock;
        if (clock < 0) return;
        if (clock > 1800) { GD.PushWarning("LAN race tape: the duration limit (30 minutes) was reached"); LanRaceTapeFinish(); LanRaceWorldClose(); return; }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!r.Started)
        {
            r.Started = true;
            if (_net.IsHost && _tapeRec != null) { TapeBegin(fromLan: true); r.Tape = _tapeOn; }
            GD.Print($"LAN race tape: started at {clock:F2} s, world tape {(r.Tape ? "on" : "off")} (host {_net.IsHost}, recorder {_tapeRec != null}, state {_state}, run {_run}, index {_tapeIndex?.Count})");
        }
        float day = _dayNight.Active ? _dayNight.Clock : -1;
        for (int i = 0; !r.Closed && i < r.Ids.Length; i++)
        {
            var (car, damage) = LanRaceCarOf(r.Ids[i]);
            if (car == null) continue;
            if (r.Ids[i] == _net.MyId) r.Ghosts[i].Record(clock, car, _maxImpact, 0, 0, day, _impactMaterial, _impactBroke, damage);
            else r.Ghosts[i].Record(clock, car, 0, 0, 0, day, damage: damage);
        }
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (r.Tape && _tapeOn) { _tapeRec.Record(clock); r.WorldLast = clock; }
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _lanRaceLiveMs += (t1 - t0) * f; _lanRaceTapeMs += (t2 - t1) * f; _lanRaceSamples++;
        if (!r.Closed) r.Last = clock;
    }

    /// <summary>The race is over for this machine (or it ends the session, or hits the limit): the ghosts and the tape are copied here and written on a worker.</summary>
    void LanRaceTapeFinish()
    {
        var r = _lanRace;
        if (r == null || r.Closed) return;
        r.Closed = true;
        if (!r.Started || r.Last < 2f) { _lanKeep.SourceFailed(r.Token, "nothing recorded"); _tapeOn = false; LanWorldNone("THE HOST HAS NO WORLD RECORDING"); return; }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float duration = r.Last;
        var copies = r.Ghosts.Select(g => g.CopyWithTime(duration)).ToArray();
        var rec = r.Tape && _tapeOn ? _tapeRec.Snapshot() : null;
        if (_net.IsHost && rec != null) r.WorldOpen = true;      // (the host's world goes on until the results: the comrades' recordings need all of it)
        else _tapeOn = false;
        var header = new LanRaceFile.Header(_track.Id, _records.Signature, LanSession.GameVersion, LanSession.Protocol, _lanReveal.Seed, _net.MyId, _lanReveal.Power, _lanReveal.Obstacles,
            duration, r.Main, r.Ids.Select((id, i) => new LanRaceFile.Car(id, r.Names[i], r.Slots[i])).ToArray(), _dayNight.Active ? _dayNight.Clock : -1);
        string root = _lanReplayRoot = LanRecordingsRoot;
        string path = Path.Combine(root, $"lan-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}{LanRaceFile.Extension}");
        double mainMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        double live = _lanRaceLiveMs, tape = _lanRaceTapeMs; int n = _lanRaceSamples;
        GD.Print($"LAN race tape: finishing {duration:F1} s; live sampling {live / Math.Max(1, n):F3} ms ghosts + {tape / Math.Max(1, n):F3} ms tape per tick ({n} ticks), main-thread hand-over {mainMs:F1} ms");
        _lanRaceSaveToken = r.Token;
        _lanRaceSave = Task.Run(() =>
        {
            try
            {
                long w0 = System.Diagnostics.Stopwatch.GetTimestamp();
                byte[][] ghosts = copies.Select(g => g.ToBytes()).ToArray();
                byte[] tapeBytes = null;
                if (rec != null && LapGhostBytes.Fingerprint(ghosts[header.Main], out _, out _) is ulong fp)
                    { var tape = WorldTapeRecorder.Compress(rec, duration, fp); tape.TrackId = header.Track; tape.Set = 1; tapeBytes = WorldTapeCodec.Encode(tape); }      // (the pairing checks read the track and the record set from the tape: Set 1 as FromLanRace's meta)
                LanRaceFile.Save(path, new LanRaceFile.Data { Header = header, Ghosts = ghosts, Tape = tapeBytes });
                var fi = new FileInfo(path);
                GD.Print($"LAN race tape: wrote {path}: {fi.Length / 1024.0 / 1024.0:F2} MB (ghosts {ghosts.Sum(g => (long)g.Length) / 1024.0 / 1024.0:F2} MB, world tape {(tapeBytes?.Length ?? 0) / 1024.0 / 1024.0:F2} MB) in {(System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F0} ms on the worker");
                return (path, (string)null);
            }
            catch (Exception e) { return ((string)null, e.Message); }
        });
    }

    /// <summary>Per frame (LanReplayPoll): the own race is done, and a finished save is handed to KEEP.</summary>
    void LanRaceTapePoll()
    {
        if (_lanRace is { Closed: false } && _lanDone) { LanRaceTapeSample(); LanRaceTapeFinish(); }
        LanWorldPoll();
        if (_lanRaceSave is not { IsCompleted: true } t) return;
        _lanRaceSave = null;
        var (path, error) = t.Result;
        if (path == null)
        {
            GD.PushWarning("LAN race tape: save failed: " + error);
            if (_lanRaceSaveToken == _lanReplayRoundToken) _lanKeep.SourceFailed(_lanRaceSaveToken, error ?? "save failed");
            _hud?.Alert("REPLAY NOT SAVED", "RECORDING STORAGE IS UNAVAILABLE", 4f, UI.Hud.Red);
            return;
        }
        if (_lanRaceSaveToken != _lanReplayRoundToken) return;
        _lanReplayReady = path;
        _lanKeep.SourceReady(_lanRaceSaveToken, path);
    }

    // ------------------------------------------------------------ the moving world for the comrades (protocol 19, LanSession.WorldTape.cs)

    /// <summary>
    /// Host: the race is over for everyone (LanReplayEnd at the results): the world tape the host has gone on recording is copied here and encoded on a worker, once, as the
    /// one tape of the round. Not at the results (a restart, a leave): the world is dropped, nobody asks for it.
    /// </summary>
    void LanRaceWorldClose()
    {
        var r = _lanRace;
        if (r == null || !r.WorldOpen) return;
        r.WorldOpen = false;
        bool results = _net is { Active: true, IsHost: true } && _net.State == LanSession.Phase.Results && _net.RoundNumber == r.Round && _tapeOn;
        if (!results) { _tapeOn = false; LanWorldNone("THE HOST HAS NO WORLD RECORDING"); return; }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        var rec = _tapeRec.Snapshot();
        _tapeOn = false;
        float duration = Math.Max(r.WorldLast, r.Last);
        string track = _track.Id; int round = r.Round;
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        GD.Print($"LAN race world: closing {duration:F1} s for the comrades, main-thread copy {ms:F1} ms");
        _lanWorldEncode = (round, track, duration, Task.Run(() =>
        {
            var tape = WorldTapeRecorder.Compress(rec, duration, 0); tape.TrackId = track; tape.Set = 1;
            return WorldTapeCodec.Encode(tape);
        }));
    }

    /// <summary>
    /// Host: THE definitive "no world this round" for the comrades (recording off, the old journal, nothing recorded, failed). Until the host has either the tape or this,
    /// the round is PENDING in the session (a comrade's ask is answered WAIT): the answer is never given before the recording choice has been made, nor while the tape is still being encoded.
    /// </summary>
    void LanWorldNone(string why)
    {
        if (_net is { Active: true, IsHost: true }) _net.WorldTapeNone(_net.RoundNumber, LanSession.WorldWhy.NoWorld, why);
    }

    /// <summary>Per frame: the host hands its encoded tape to the session; a comrade asks for it once its own file is saved, and pairs what arrives.</summary>
    void LanWorldPoll()
    {
        if (_net is not { Active: true }) { _lanWorldEncode = null; }
        if (_lanWorldEncode is { } enc && enc.Job.IsCompleted)
        {
            _lanWorldEncode = null;
            if (_net is { Active: true, IsHost: true })
            {
                if (enc.Job.IsCompletedSuccessfully) _net.WorldTapeOffer(enc.Round, enc.Track, enc.Duration, enc.Job.Result);
                else { GD.PushWarning("LAN race world: encoding failed: " + enc.Job.Exception?.GetBaseException().Message); _net.WorldTapeNone(enc.Round, LanSession.WorldWhy.NoWorld, "THE HOST'S WORLD RECORDING FAILED"); }
            }
        }
        if (_net is not { Active: true } && _lanWorldAskedRound >= 0 && _lanWorldPendingLogged != _lanWorldAskedRound)
        { _lanWorldPendingLogged = _lanWorldAskedRound; GD.Print($"LAN race world: round {_lanWorldAskedRound} stays car-only (the session ended before the world arrived)"); }
        if (_net is not { Active: true, IsHost: false } || !LanRaceTapeOn) return;
        int round = _net.RoundNumber;
        // ask: the own recording is on and saved (a failed or absent one asks for nothing), the race is over for everyone
        if (_lanWorldAskedRound != round && _lanRace is { Closed: true, Round: var rr } && rr == round && _lanReplayReady != null && _lanRaceSaveToken == _lanReplayRoundToken
            && _lanReplayReady.EndsWith(LanRaceFile.Extension) && _net.State is LanSession.Phase.Results or LanSession.Phase.Lobby && _net.WorldTapeRequest())
        { _lanWorldAskedRound = round; GD.Print($"LAN race world: asked the host for round {round}'s world"); }
        var w = _net.World;
        if (w.Round != round) return;
        if (w.Phase == LanSession.WorldPhase.Failed) { GD.Print($"LAN race world: round {round} stays car-only ({w.Why}: {w.Reason})"); _net.WorldTapeCancel(); return; }
        if (w.Phase != LanSession.WorldPhase.Done) return;
        if (_lanKeepSave != null || LanWorldAttachBusy) return;      // (a KEEP copy in flight finishes first, so the kept file is known and gets the world too)
        byte[] tape = _net.WorldTapeTake(round);
        if (tape == null || _lanReplayReady == null) return;
        string original = _lanReplayReady;
        _lanWorldAttachLabel = original;
        _lanWorldAttach = Task.Run(() => LanRaceAttachAll(original, tape));
        GD.Print($"LAN race world: round {round} arrived ({tape.Length / 1048576.0:F2} MB), pairing it with {original}");
    }

    /// <summary>Worker: the world goes into the round's recording and into every kept copy made of it; each file is replaced only when whole. Returns the log line.</summary>
    static string LanRaceAttachAll(string original, byte[] tape)
    {
        var paths = new System.Collections.Generic.List<string> { original };
        lock (_lanRaceKept) if (_lanRaceKept.TryGetValue(original, out var kept)) paths.AddRange(kept);
        var done = new System.Collections.Generic.List<string>();
        foreach (var path in paths.Distinct())
        {
            if (!File.Exists(path)) { done.Add($"{Path.GetFileName(path)}: gone"); continue; }
            var res = LanRaceFile.AttachWorld(path, tape, out string why);
            done.Add($"{Path.GetFileName(path)}: {res}{(why != null ? " (" + why + ")" : "")}");
        }
        return string.Join("; ", done);
    }

    /// <summary>Per frame (LanKeepTick): a finished attach is reported; a KEEP made of a round's recording is remembered so the world can follow into it.</summary>
    void LanWorldAttachReport()
    {
        if (_lanWorldAttach is not { IsCompleted: true } t) return;
        _lanWorldAttach = null;
        GD.Print("LAN race world: " + (t.IsCompletedSuccessfully ? t.Result : "attach failed: " + t.Exception?.GetBaseException().Message));
    }

    internal static void LanRaceKeptAdd(string original, string kept)
    {
        if (original == null || kept == null || !original.EndsWith(LanRaceFile.Extension)) return;
        lock (_lanRaceKept) { if (!_lanRaceKept.TryGetValue(original, out var l)) _lanRaceKept[original] = l = new(); l.Add(kept); }
    }
}
