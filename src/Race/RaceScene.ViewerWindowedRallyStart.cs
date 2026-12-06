using System;
using System.Collections;
using System.Linq;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

// Windowed scenario "rally-start" (--viewer-windowed-only=rallystart): the real title menu to a Socialist Rally, fresh and resumed (a saved rally on a temporary profile): no NORMS AND MEDALS table before the countdown, the
// countdown then the race follow, the saved rally's progress is restored and its save consumed; the table stays in the Party Meeting by hand.
public partial class RaceScene
{
    /// <summary>A profile with only DIESEL and the first track: SOCIALIST RALLY has no CHOOSE FUEL or CHOOSE TRACK; the DIESEL INFO plays at once and the run follows it (the owner's order, 2026-11-29).</summary>
    IEnumerable VwRallyDirect(bool cards = false)
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        if (cards) SetCheatUnlock(true);      // (every fuel and track open: CHOOSE FUEL comes, but a fuel chosen for the first time still goes straight to the Kolkhoz after its INFO)
        else VwCheck(OnlyDieselOpen() && OnlyFirstRallyTrackOpen(), "the fresh profile has DIESEL and the first track only");
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(_menuParent == MenuItem.Single && _menu == MenuItem.Race, "the SOCIALIST RALLY is selected");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        // the Ministry's opening letter comes first (RaceScene.Story.cs): two pages, then the DIESEL INFO, then two pages, then the Kolkhoz T TOUR
        VwCheck(StoryActive && _hud.StoryOn && _hud.StoryPages == 2 && _hud.StoryPage == 0, $"the opening letter is up first (story {_story != null}, pages {_hud.StoryPages})");
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (too early: the page takes no key for a moment, so that it is read)
        VwCheck(StoryActive && _hud.StoryPage == 0, "a key at once does not turn the page");
        for (int i = 0; i < 40; i++) yield return null;
        foreach (var x in VrShot("story-intro")) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(StoryActive && _hud.StoryPage == 1, "a key turns to page 2");
        for (int i = 0; i < 40; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(!StoryActive && _carTourOpen && _card == TitleCard.RallyFuel && _carTourFuel == FuelGrade.Diesel, $"after page 2 the DIESEL INFO plays (tour {_carTourOpen}, card {_card})");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(!_carTourOpen && StoryActive && _hud.StoryPages == 2 && _hud.StoryPage == 0, "Esc ends the INFO and the letter goes on with its pages 3 and 4");
        for (int i = 0; i < 40; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 40; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(!StoryActive && !_hud.StoryOn, "the last page ends the letter");
        if (cards)
        {
            VwCheck(_card == TitleCard.RallyFuel && _rallyFuelFirst, "CHOOSE FUEL comes while there is a choice");
            foreach (var x in VrTap(Key.Enter)) yield return x;
            for (int i = 0; i < 6; i++) yield return null;
        }
        // the Kolkhoz is started on this profile for the first time: its T TOUR plays after the letter (the Kolkhoz has no letter of its own); Esc skips it into the run
        for (int i = 0; i < 60 * 20 && !(_tourOpen && _tourRunMode == MenuItem.Race); i++) yield return null;
        VwCheck(_tourOpen && _tourRunMode == MenuItem.Race && _hud.TourBeforeRun && _campaign.TourSeen(Tracks[0].id), $"the track's first start plays its tour (tour {_tourOpen}, run after {_tourRunMode})");
        for (int i = 0; i < 90; i++) yield return null;
        foreach (var x in VrShot("tour-before-run")) yield return x;
        foreach (var x in VrTap(Key.Escape)) yield return x;
        VwCheck(!_tourOpen && _tourRunMode == null, "Esc skips the tour");
        bool started = false;
        for (int i = 0; i < 60 * 60 && !started; i++) { yield return null; started = _state == State.Countdown || _state == State.Racing || TrackLoadingScreen.Active != null; }
        VwCheck(started, "the run starts straight after the tour");
    }

    IEnumerable VwRallyStart(bool resume)
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        VwCheck(_state == State.Title && _menuParent == null, "the title's top row is up");
        string dir = FileDir; string track = _trackId;
        if (resume)
        {
            var point = new RallyResume.Checkpoint(3, 2, 9, 1, 123.5f, 9, 6);
            VwCheck(RallyResume.Save(dir, track, ResumeSignature, point, FuelGrade.Petrol) == Error.Ok && RallyResume.Exists(dir, track), "a saved rally (step 3, 2 laps left) is on the temporary profile");
        }
        foreach (var t in Tracks) _campaign.MarkTourSeen(t.id);      // (a track's first start plays its tour: VwRallyDirect)
        foreach (var id in StoryScript.Ids) _campaign.MarkStorySeen(id);      // (the Ministry's letters: VwRallyDirect)
        foreach (FuelGrade g in Enum.GetValues<FuelGrade>()) _campaign.MarkFuelInfoSeen(g);      // (the first INFO goes straight on to the run: VwRallyDirect; here the track card is tested)
        SetCheatUnlock(true);      // (a profile with only DIESEL and the first track has no cards to choose from, see VwRallyDirect; the code opens them so that the cards are tested)
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        VwCheck(_menu == MenuItem.Single, "the cursor is on SINGLE PLAYER");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(_menuParent == MenuItem.Single && _menu == MenuItem.Race, "the SOCIALIST RALLY is selected");
        foreach (var x in VrTap(Key.Enter)) yield return x;      // the rally asks for the car first (CHOOSE FUEL), then the track
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(_card == TitleCard.RallyFuel && _rallyFuelFirst, "CHOOSE FUEL comes first");
        foreach (var x in VrTap(Key.Enter)) yield return x;      // the fuel
        for (int i = 0; i < 6; i++) yield return null;
        VwLog("cam-lens", ("where", "tour-open-or-skipped"), ("tour", _carTourOpen), ("fov", _cam.Fov), ("near", _cam.Near), ("far", _cam.Far));
        VwCheck(!_carTourOpen && _card == TitleCard.Track, "a fuel whose INFO has been seen goes on to the track card");
        if (_carTourOpen) { foreach (var x in VrTap(Key.Escape)) yield return x; for (int i = 0; i < 6; i++) yield return null; }      // (Esc skips it: on to the track card)
        VwLog("cam-lens", ("where", "track-card"), ("fov", _cam.Fov), ("near", _cam.Near), ("far", _cam.Far));
        VwCheck(_card == TitleCard.Track && !_carTourOpen, "then the track card");
        VwCheck(_hud.CardNote == $"HIDDEN CAMERAS {_cameraDiscoveries.FoundOn(Tracks[_cardSel].id)} / {CameraDiscoveries.HiddenOn(Tracks[_cardSel].id)}" && CameraDiscoveries.HiddenOn(Tracks[_cardSel].id) == 3, $"the rally's track card says how many hidden cameras were found ('{_hud.CardNote}')");
        if (!resume) foreach (var x in VtbTrackCardBoards(false)) yield return x;      // L LEADERBOARDS on the card (RaceScene.ViewerWindowedTrackBoards.cs), back on KOLKHOZ
        foreach (var x in VrTap(Key.Enter)) yield return x;      // the track
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(resume ? _card == TitleCard.RallyResume : _card == TitleCard.None, $"after the track: {(resume ? "SAVED RALLY" : "the run starts")}, no second fuel card and no time of day ({_card})");
        if (resume) VwCheck(!_hud.CardBoards, "L LEADERBOARDS belongs to CHOOSE TRACK only, not the next card");
        if (resume) foreach (var x in VrTap(Key.Enter)) yield return x;      // CONTINUE
        bool modal = false, countdown = false, racing = false; int frames = 0;
        int readyFor = 0, controlOff = -1; bool clutchHeld = false;
        for (; frames < 60 * 90 && !racing; frames++)
        {
            yield return null;
            // the loading card waits for a key when the track is ready (TRACK READY - PRESS ANY KEY): the script presses it itself, marked as its own input (held for a few frames), so nobody has to help it along
            if (TrackLoadingScreen.Active is { IsReady: true } && ++readyFor == 30)
            {
                _vwDrv.SetControl(true); controlOff = frames + 5;
                Input.ParseInputEvent(VwKey(Key.Enter, true, 0)); Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
                VwLog("press-any-key", ("frame", frames));
            }
            // the start waits for the driver's clutch (HOLD CLUTCH - SHIFT: the countdown does not run on its own for a human driver): the script holds it from the countdown on and lets go at GO, like a player, again marked as its own input
            if (_state == State.Countdown && !clutchHeld)
            {
                clutchHeld = true; _vwDrv.SetControl(true); controlOff = frames + 5;
                Input.ParseInputEvent(VwKey(Key.Shift, true, 0));
                VwLog("clutch-held", ("frame", frames));
            }
            else if (_state == State.Racing && clutchHeld)
            {
                clutchHeld = false; _vwDrv.SetControl(true); controlOff = frames + 5;
                Input.ParseInputEvent(VwKey(Key.Shift, false, 0));
            }
            if (controlOff >= 0 && frames >= controlOff) { _vwDrv.SetControl(false); controlOff = -1; }
            modal |= _hud.PauseNormsOpen;
            if (_state == State.Countdown) countdown = true;
            if (_state == State.Racing && countdown) racing = true;
        }
        VwLog("rally-start", ("resume", resume), ("frames", frames), ("modal_seen", modal), ("countdown_seen", countdown), ("racing", racing), ("norm_step", _norms.Step), ("norm_left", _norms.Left), ("used", _norms.Used));
        VwCheck(!modal, "no NORMS AND MEDALS table was shown before the countdown");
        VwCheck(countdown && racing, $"the countdown ran and the race started ({frames} frames)");
        // the overhead camera stands at its usual distance after the fuel's INFO tour and the card chain (a bug report: the directed and classic views were zoomed very close to the car on KOLKHOZ)
        VwLog("cam-lens", ("where", "race-start"), ("fov", _cam.Fov), ("near", _cam.Near), ("far", _cam.Far));
        VwCheck(Math.Abs(_cam.Fov - 45f) < 0.5f && _cam.Near > 0.4f, $"the race drives with the game's own lens, not a title shot's or a tour's (fov {_cam.Fov:F1}, near {_cam.Near:F2})");
        float camDist = 0;
        foreach (int wait in new[] { 0, 30, 60, 120, 240 })
        {
            for (int i = 0; i < wait; i++) yield return null;
            camDist = (_cam.GlobalPosition - _car.Pos).Length();
            VwLog("camera-after-start", ("after_frames", wait), ("distance", camDist), ("fov", _cam.Fov), ("near", _cam.Near), ("speed_kmh", _car.Vel.Length() * 3.6f), ("directed", CCCPRacing.Camera.ChaseCamera.DirectedLead));
        }
        VwCheck(camDist > 25f, $"the camera is at its usual distance after the start (distance {camDist:F1} m, fov {_cam.Fov:F1})");
        if (resume)
        {
            VwCheck(_norms.Step == 3 && _norms.Left == 1 && _norms.Used == 9, $"the saved rally's progress is restored, one lap paid for the break (2 saved) (step {_norms.Step}, {_norms.Left} laps left, {_norms.Used} used)");
            VwCheck(!RallyResume.Exists(dir, track), "the saved rally was consumed at the start (as before)");
        }
        else VwCheck(_norms.Step == 0 && _norms.Left == NormPlan.WindowLaps, "a fresh rally starts at norm 1 with its five laps");
        for (int i = 0; i < 60; i++) yield return null;
        foreach (var x in VrShot(resume ? "rallystart-resumed-race" : "rallystart-fresh-race")) yield return x;
        // the table stays in the Party Meeting by hand: NORMS AND MEDALS opens, ESC closes it and the race is still paused
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(_state == State.Paused && _hud.PauseRowIds.Contains(PauseRowId.Norms), "the Party Meeting has NORMS AND MEDALS");
        for (int i = 0; i < 12 && _hud.PauseSelection != PauseRowIndex(PauseRowId.Norms); i++) foreach (var x in VrTap(Key.Up)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(_hud.PauseNormsOpen && _state == State.Paused, "the norms table opens by hand");
        foreach (var x in VrShot(resume ? "rallystart-resumed-table" : "rallystart-fresh-table")) yield return x;
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 8; i++) yield return null;
        VwCheck(!_hud.PauseNormsOpen && _state == State.Paused, "ESC closes the table back to the Party Meeting, the race still paused");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 8; i++) yield return null;
        VwCheck(_state == State.Racing, "ESC in the Party Meeting continues the race");
        // where the "foreign" input counter came from: the events that arrived that were not marked as this script's (kind and count)
        VwLog("foreign-breakdown", ("events", string.Join(" ", _vwDrv.Arrivals.Where(a => !a.Sentinel).GroupBy(a => a.What).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key}x{g.Count()}"))), ("frames_span", _vwDrv.Arrivals.Count == 0 ? "-" : $"{_vwDrv.Arrivals.Min(a => (long)a.Frame)}-{_vwDrv.Arrivals.Max(a => (long)a.Frame)}"));
    }
}
