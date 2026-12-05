using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CCCPRacing.Replay;
using Godot;

namespace CCCPRacing.Race;

// Windowed scenario "lanrace" (--viewer-windowed-only=lanrace, the file in $LANRACE_FILE): a ghost-and-tape LAN recording (RaceScene.LanRaceTape.cs) opens in the
// game's own replay viewer in this window, plays, follows each car in turn (Tab) and seeks; every phase is timed on its own and the world tape's coverage is logged.
public partial class RaceScene
{
    IEnumerable VwLanRace()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 60; i++) yield return null;
        string path = VlArg("--vw-lanrace");
        VwCheck(path != null && File.Exists(path), $"the recording exists ({path})");
        var sw = Stopwatch.StartNew();
        var data = LanRaceFile.Read(path);
        double readMs = sw.Elapsed.TotalMilliseconds;
        var src = LapSource.FromLanRace(data, "lanrace-test", "TEST", DateTime.UtcNow, "");
        VwCheck(src != null, "the recording is a lap source");
        int cars = data.Header.Cars.Length;
        VwLog("lanrace-file", ("bytes", new FileInfo(path).Length), ("cars", cars), ("duration", data.Header.Duration), ("tape", data.Tape?.Length ?? 0), ("readMs", readMs));
        if (OS.GetCmdlineUserArgs().Contains("--vw-compare-replay-open"))
        {
            foreach (var x in VwCompareReplayOpen(path, data, src)) yield return x;
            yield break;
        }
        // ---- open: the wall time from the call to the first playable frame
        ulong frames0 = Engine.GetProcessFrames(); sw.Restart();
        var session = OpenReplayViewer(src, out string error);
        VwCheck(session != null, $"the viewer opens ({error})");
        if (session == null) yield break;
        double callMs = sw.Elapsed.TotalMilliseconds;
        foreach (var x in VrUntil(() => session.State == ReplayViewerState.Playing || session.Error != null, 60 * 90, "the viewer is playing")) yield return x;
        double openMs = sw.Elapsed.TotalMilliseconds;
        VwLog("lanrace-open", ("callMs", callMs), ("totalMs", openMs), ("frames", Engine.GetProcessFrames() - frames0));
        var s = session.Scene;
        VwCheck(session.State == ReplayViewerState.Playing && session.Error == null, "no viewer error");
        VwCheck(s.ViewerCarCount == cars, $"the viewer has all the cars ({s.ViewerCarCount}/{cars})");
        VwCheck(s.ViewerHasTape == (data.Tape != null), $"the world tape is {(data.Tape != null ? "playing" : "absent")} as recorded");
        foreach (var x in VrShot("lanrace-1-open")) yield return x;
        // ---- play 4 s: the clock and the followed car move
        s.ViewerSeek(s.ViewerDuration * 0.3f);      // (the start grid stands still for the first seconds)
        for (int i = 0; i < 10; i++) yield return null;
        float c0 = s.ViewerClock; var p0 = s.ViewerCarPosition;
        for (int i = 0; i < 240; i++) yield return null;
        VwCheck(s.ViewerClock > c0 + 2f, $"the replay clock runs ({c0:F2} to {s.ViewerClock:F2})");
        bool anyMoved = s.ViewerCarPosition.DistanceTo(p0) > 5f;      // (a host that did not finish, a DNF, may stand still: some car must move)
        // ---- the world tape: what it covers and what it fires
        var events = s.ViewerTapeEvents();
        VwLog("lanrace-tape", ("events", events.Count), ("byType", string.Join(",", events.GroupBy(e => e.Type).Select(g => $"{g.Key}={g.Count()}"))), ("liveInstances", s.ViewerLiveInstanceIds().Length), ("fx", s.ViewerFxCount));
        // ---- Tab: every car in turn; the followed car jumps to that car's own place and plays on from it
        var seen = new HashSet<string>();
        for (int k = 0; k < cars; k++)
        {
            string name = s.ViewerCarName; seen.Add(name);
            var at = s.ViewerCarPosition; float clock = s.ViewerClock;
            sw.Restart(); s.ViewerNextCar(); double tabMs = sw.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 90; i++) yield return null;
            VwLog("lanrace-tab", ("from", name), ("to", s.ViewerCarName), ("ms", tabMs), ("moved", s.ViewerCarPosition.DistanceTo(at)), ("clock", s.ViewerClock - clock));
            VwCheck(cars < 2 || s.ViewerCarName != name, $"Tab follows another car ({name} to {s.ViewerCarName})");
            var q0 = s.ViewerCarPosition; for (int i = 0; i < 120; i++) yield return null; anyMoved |= s.ViewerCarPosition.DistanceTo(q0) > 5f;
            VwCheck(s.ViewerClock > clock, "the clock goes on across the switch");
            if (k == 0) foreach (var x in VrShot("lanrace-2-other-car")) yield return x;
        }
        VwCheck(anyMoved, "a followed car moves");
        VwCheck(seen.Count == cars, $"every car was followed ({seen.Count}/{cars}: {string.Join(", ", seen)})");
        // ---- seek: both ways, timed
        foreach (float f in new[] { 0.5f, 0.9f, 0.1f, 0f })
        {
            sw.Restart(); s.ViewerSeek(s.ViewerDuration * f); double seekMs = sw.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 20; i++) yield return null;
            VwLog("lanrace-seek", ("to", f), ("ms", seekMs), ("clock", s.ViewerClock));
            VwCheck(MathF.Abs(s.ViewerClock - s.ViewerDuration * f) < 2f, $"seek to {f:P0} lands at the clock ({s.ViewerClock:F1} of {s.ViewerDuration:F1})");
        }
        foreach (var x in VrShot("lanrace-3-seeked")) yield return x;
        // ---- close: the title comes back
        bool restored = false; session.Restored += () => restored = true;
        session.Close();
        foreach (var x in VrUntil(() => restored, 60 * 20, "the viewer is closed and the title is back")) yield return x;
        VwCheck(_replayViewer == null && _state == State.Title, "the title is as before");
    }

    // Same track, own-car samples and world tape. Reverse the order on the second pair to expose warm-cache bias.
    IEnumerable VwCompareReplayOpen(string path, LanRaceFile.Data data, LapSource lan)
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cccp-replay-open-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string ghostPath = System.IO.Path.Combine(dir, "ghost.bin");
        string tapePath = System.IO.Path.Combine(dir, "tape.bin");
        try
        {
            File.WriteAllBytes(ghostPath, data.Ghosts[data.Header.Main]);
            File.WriteAllBytes(tapePath, data.Tape);
            foreach (bool multi in new[] { false, true, true, false })
            {
                var watch = Stopwatch.StartNew();
                var src = multi
                    ? LapSource.FromLanRace(LanRaceFile.Read(path), lan.Meta.Id, lan.Meta.Name, lan.Meta.RecordedUtc, lan.Meta.Profile)
                    : new LapSource(lan.Meta with { Mode = "rally" }, File.ReadAllBytes(ghostPath), File.ReadAllBytes(tapePath));
                double readMs = watch.Elapsed.TotalMilliseconds;
                var session = OpenReplayViewer(src, out string error);
                double callMs = watch.Elapsed.TotalMilliseconds - readMs;
                VwCheck(session != null, $"the {(multi ? "LAN" : "solo")} comparison opens ({error})");
                if (session == null) yield break;
                foreach (var x in VrUntil(() => session.State == ReplayViewerState.Playing || session.Error != null, 60 * 90, "comparison replay is playing")) yield return x;
                VwLog("replay-open-comparison", ("mode", multi ? "lan" : "solo"), ("readMs", readMs), ("callMs", callMs), ("firstPlayingMs", watch.Elapsed.TotalMilliseconds));
                VwCheck(session.State == ReplayViewerState.Playing && session.Error == null && session.Scene.ViewerHasTape, "comparison reaches a playing frame with the world tape");
                session.Close();
                foreach (var x in VrUntil(() => _replayViewer == null, 60 * 20, "comparison returned to the title")) yield return x;
                foreach (var x in VwFrames(60)) yield return x;
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>The recording as a player meets it: kept in the personnel file, opened from PARTY OFFICE > KGB FILES > R (the normal RECORDINGS list) in this window, Tab and the pad's R3 follow the cars, B and Esc go back.</summary>
    IEnumerable VwLanRaceList()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 60; i++) yield return null;
        string path = VlArg("--vw-lanrace");
        VwCheck(path != null && File.Exists(path), "the recording exists");
        { var cfg = new ConfigFile(); cfg.Load(FileDir + "settings.cfg"); cfg.SetValue("driver", "name", "TESTER"); cfg.Save(FileDir + "settings.cfg"); }      // (a file with no name is no driver: the archive's R does nothing)
        string lanDir = WorldTapeFile.Real(Net.LanKeptList.DirOf(FileDir)); Directory.CreateDirectory(lanDir);
        File.Copy(path, Path.Combine(lanDir, "KEPT-20261205-120000" + LanRaceFile.Extension), true);
        File.WriteAllBytes(Path.Combine(lanDir, "OLDJOURNAL-20261104-120000.lanreplay"), new byte[2048]);      // (the journal of before still lists, beside the new kind)
        foreach (var x in VrToOfficeRecordings()) yield return x;
        var rows = _hud.ReplayList.Rows;
        int row = Array.FindIndex(rows, r => r.Title == "LAN  KEPT");
        VwCheck(row >= 0 && rows[row].Selectable && rows[row].Detail.Contains("KEPT  2026-12-05 12:00"), $"the new recording is a row of the list ({string.Join(" | ", rows.Select(r => r.Title))})");
        VwCheck(rows.Any(r => r.Title == "LAN  OLDJOURNAL"), "the old journal is listed too");
        VwLog("lanrace-list", ("rows", string.Join(" | ", rows.Select(r => r.Title + " / " + r.Detail))));
        _hud.ReplayList.Selected = row;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var x in VrTap(Key.Enter)) yield return x;
        foreach (var x in VrUntil(() => _replayViewer is { State: ReplayViewerState.Playing }, 60 * 90, "the recording plays in this window")) yield return x;
        VwLog("lanrace-list-open", ("ms", sw.Elapsed.TotalMilliseconds));
        var s = _replayViewer.Scene;
        VwCheck(_lanReplayViewerPid <= 0 && s.ViewerCarCount == LanRaceFile.Read(path).Header.Cars.Length, $"no other process, {s.ViewerCarCount} cars in the viewer");
        for (int i = 0; i < 60; i++) yield return null;
        string a = s.ViewerCarName;
        foreach (var x in VrTap(Key.Tab)) yield return x;
        for (int i = 0; i < 10; i++) yield return null;
        VwCheck(s.ViewerCarName != a, $"Tab follows the other car ({a} to {s.ViewerCarName})");
        string b = s.ViewerCarName;
        foreach (var x in VrPad(JoyButton.RightStick)) yield return x;
        for (int i = 0; i < 10; i++) yield return null;
        VwCheck(s.ViewerCarName != b, $"the pad's R3 follows the next car ({b} to {s.ViewerCarName})");
        foreach (var x in VrShot("lanrace-list-pad")) yield return x;
        // B goes back to the list (the contract: B is back everywhere)
        foreach (var x in VrPad(JoyButton.B)) yield return x;
        foreach (var x in VrUntil(() => _replayViewer == null && _hud.ReplayListOpen && _recordingsOpen && !_replayLooking, 60 * 20, "B leaves the viewer, the list is back")) yield return x;
        // and Esc, from a second opening
        _hud.ReplayList.Selected = Array.FindIndex(_hud.ReplayList.Rows, r => r.Title == "LAN  KEPT");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        foreach (var x in VrUntil(() => _replayViewer is { State: ReplayViewerState.Playing }, 60 * 90, "the recording plays again")) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrTap(Key.Escape)) yield return x;
        foreach (var x in VrUntil(() => _replayViewer == null && _hud.ReplayListOpen && _recordingsOpen && !_replayLooking, 60 * 20, "Esc leaves the viewer, the list is back")) yield return x;
        // the old journal row opens its own window as before: only its answer is checked here (the file is not a journal, so it must say so, not crash)
        _hud.ReplayList.Selected = Array.FindIndex(_hud.ReplayList.Rows, r => r.Title == "LAN  OLDJOURNAL");
        VwCheck(_hud.ReplayList.Selected >= 0, "the old journal row can be selected");
        // out: Esc to the archive, Esc to the office
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(!_recordingsOpen && _state == State.Title, "Esc leaves the list for the archive");
    }
}
