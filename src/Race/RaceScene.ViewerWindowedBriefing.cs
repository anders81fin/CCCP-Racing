using System;
using System.Collections;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

// Windowed scenarios of the rally's briefing (RaceScene.Briefing.cs; --viewer-windowed-only=rallystart, with "rally-direct" and "rally-newfuel" in RaceScene.ViewerWindowedRallyStart.cs):
// "rally-briefing-back": INFO and TOUR opened by hand mark nothing; BACK by the pad's B, Start and VIEW and by Esc leaves the briefing to the SOCIALIST RALLY row and the next Enter goes on at the
// part left unfinished; BACK in the Ilyich tour leaves it unmarked; the pad's X skips the rest into the run.
// "rally-briefing-skip": S in the opening letter's first frame skips the whole briefing of a start with nothing to ask: every part marked, no film, straight to the loading card; the countdown still waits
// for the driver's clutch, and the race is on the DIESEL.
public partial class RaceScene
{
    IEnumerable VwBriefingCrossTrack()
    {
        foreach (var x in VwWaitReady()) yield return x;
        var driver = _vwDrv;
        var tree = GetTree();
        SetCheatUnlock(true);
        foreach (var id in new[] { "intro", "intro_posting" }) _campaign.MarkStorySeen(id);
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Rocket;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(StoryActive && _briefingChain && !_campaign.FuelInfoSeen(FuelGrade.Rocket), "first Jet Fuel choice opens its letter without marking its film");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        VwCheck(_card == TitleCard.RallyFuel && _cardSel == (int)FuelGrade.Rocket && !_campaign.FuelInfoSeen(FuelGrade.Rocket), "back restores the Jet Fuel choice without acknowledging it");

        _campaign.MarkStorySeen(StoryScript.FuelOf(FuelGrade.Rocket));
        _campaign.MarkFuelInfoSeen(FuelGrade.Rocket);
        _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Diesel);
        _campaign.PresentLaps("atomgrad", true);
        foreach (var x in VrTap(Key.Enter)) yield return x;
        _cardSel = Array.FindIndex(Tracks, track => track.id == "atomgrad");
        ChooseTitleCard();
        VwCheck(StoryActive && !_campaign.StorySeen("post_atomgrad"), "first Atomgrad start opens its posting before the world changes");
        for (int i = 0; i < 8 && StoryActive; i++) foreach (var x in VrTap(Key.Enter)) yield return x;
        RaceScene rebuilt = null;
        for (int i = 0; i < 60 * 90; i++)
        {
            yield return null;
            rebuilt = VwFindLive(tree.Root);
            if (rebuilt != null && rebuilt != this && rebuilt._tourOpen && rebuilt._droneTour && !rebuilt._droneWait) break;
        }
        bool loaded = rebuilt != null && rebuilt != this && rebuilt._tourOpen && rebuilt._droneTour && !rebuilt._droneWait;
        VwCheck(loaded && _trackId == "atomgrad" && _rallyFuel == FuelGrade.Rocket, "Atomgrad reload opens its automatic tour with the selected Jet Fuel");
        if (!loaded) yield break;
        rebuilt._vwDrv = driver;
        foreach (var x in rebuilt.VrTap(Key.Escape)) yield return x;
        VwCheck(rebuilt._card == TitleCard.Track && Tracks[rebuilt._cardSel].id == "atomgrad" && _rallyFuel == FuelGrade.Rocket
            && !rebuilt._campaign.TourSeen("atomgrad"), "back after the reload restores the Atomgrad choice and keeps the tour unfinished");
    }

    bool _vbCountdown, _vbRacing, _vbWaitedForClutch;

    /// <summary>From the loading card to the race: TRACK READY's key, then the clutch held from 90 frames into the countdown and let go at GO (marked as the script's own input).</summary>
    IEnumerable VwBriefingToRace()
    {
        _vbCountdown = _vbRacing = false; _vbWaitedForClutch = true;
        int readyFor = 0, controlOff = -1, countdownFrames = 0; bool clutchHeld = false;
        for (int f = 0; f < 60 * 90 && !_vbRacing; f++)
        {
            yield return null;
            if (TrackLoadingScreen.Active is { IsReady: true } && ++readyFor == 30)
            {
                _vwDrv.SetControl(true); controlOff = f + 5;
                Input.ParseInputEvent(VwKey(Key.Enter, true, 0)); Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
            }
            if (_state == State.Countdown) { _vbCountdown = true; countdownFrames++; }
            if (_state == State.Racing && !clutchHeld) _vbWaitedForClutch = false;      // (the race began without the driver's clutch)
            if (_state == State.Countdown && !clutchHeld && countdownFrames >= 90)
            {
                clutchHeld = true; _vwDrv.SetControl(true); controlOff = f + 5;
                Input.ParseInputEvent(VwKey(Key.Shift, true, 0));
            }
            else if (_state == State.Racing && clutchHeld)
            {
                clutchHeld = false; _vwDrv.SetControl(true); controlOff = f + 5;
                Input.ParseInputEvent(VwKey(Key.Shift, false, 0));
                _vbRacing = true;
            }
            if (controlOff >= 0 && f >= controlOff) { _vwDrv.SetControl(false); controlOff = -1; }
        }
        _vwDrv.SetControl(false);
        VwLog("briefing-race", ("countdown", _vbCountdown), ("racing", _vbRacing), ("waited_for_clutch", _vbWaitedForClutch), ("fuel", _rallyFuel), ("engine", EngineFuel));
    }

    /// <summary>The race after a briefing: the clutch was waited for, and the car is the rally's DIESEL whatever fuel the tour's recorded lap had (its engine, paint and gears).</summary>
    void VwBriefingRaceChecks()
    {
        VwCheck(_vbCountdown && _vbRacing && _vbWaitedForClutch, $"the countdown waited for the driver's clutch and the race started (countdown {_vbCountdown}, racing {_vbRacing}, waited {_vbWaitedForClutch})");
        VwCheck(_run == RunMode.Rally && _rallyFuel == FuelGrade.Diesel && EngineFuel == FuelGrade.Diesel && _carVis.FuelPaint == FuelOlive && _params.Gears.AsSpan().SequenceEqual(FuelGrades.GearsFor(FuelGrade.Diesel)),
            $"the race is on the DIESEL chosen, not the tour lap's fuel (rally {_rallyFuel}, engine {EngineFuel}, gears {string.Join(", ", _params.Gears)})");
        VwCheck(!_briefingChain && !_briefingTour && !_hud.BriefingOn, "nothing of the briefing is left over in the race");
    }

    /// <summary>BACK after it: the briefing is gone and the SOCIALIST RALLY row is up (the Esc or B was not also the menu's back), nothing of the part on screen marked.</summary>
    IEnumerable VwBriefingBackCheck(string how)
    {
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(!_briefingChain && !StoryActive && !_carTourOpen && !_tourOpen && _card == TitleCard.None && _state == State.Title && TrackLoadingScreen.Active == null
            && _menuParent == MenuItem.Single && _menu == MenuItem.Race,
            $"{how} goes back to the SOCIALIST RALLY row (chain {_briefingChain}, card {_card}, menu {_menuParent}/{_menu})");
    }

    IEnumerable VwBriefingBack()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        VwCheck(OnlyDieselOpen() && OnlyFirstRallyTrackOpen(), "the fresh profile has DIESEL and the first track only");
        // INFO and TOUR opened by hand (the Stakhanov laps' CHOOSE FUEL and CHOOSE TRACK) mark nothing of the briefing
        OpenMenu(MenuItem.Single, MenuItem.Training);
        for (int i = 0; i < 4; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(_card == TitleCard.LapsFuel, $"the Stakhanov laps ask for the fuel ({_card})");
        for (int i = 0; i < 6 && _cardSel != (int)FuelGrade.Diesel; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.I)) yield return x;
        VwCheck(_carTourOpen && !_ctBriefing && _ctWait, "I opens the DIESEL's INFO by hand, on its black card");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (releases the card)
        for (int i = 0; i < 60; i++) yield return null;
        VwCheck(_carTourOpen && !_ctWait, "a key releases the INFO's black card (by hand it keeps its card)");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(!_carTourOpen && _card == TitleCard.LapsFuel && !_campaign.FuelInfoSeen(FuelGrade.Diesel) && !_campaign.StorySeen("intro"), "the INFO by hand closes back to the card and marks nothing");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(_card == TitleCard.Track && _cardSel == 0, $"then CHOOSE TRACK on the first track ({_card}, {_cardSel})");
        foreach (var x in VrTap(Key.T)) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        VwCheck(_tourOpen && !BriefingFilm && _droneWait, "T opens the track's tour by hand, on its black card");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(!_tourOpen && _card == TitleCard.Track && !_campaign.TourSeen(BriefingTrack), "the TOUR by hand closes back to the card and marks nothing");
        for (int i = 0; i < 4 && _card != TitleCard.None; i++) { foreach (var x in VrTap(Key.Escape)) yield return x; for (int j = 0; j < 4; j++) yield return null; }
        OpenMenu(MenuItem.Single, MenuItem.Race);
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(_card == TitleCard.None && _menuParent == MenuItem.Single && _menu == MenuItem.Race, "back on the SOCIALIST RALLY row");

        // the letter by the pad's A, then BACK by the pad's B in the car's film
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(StoryActive && _briefingChain, "Enter opens the briefing");
        for (int n = 0; n < 6 && !_storyAcked; n++) foreach (var x in VrPad(JoyButton.A)) yield return x;
        VwCheck(_storyAcked && _hud.StoryStamp == "ISSUED", "the pad's A reads the letter to ISSUED");
        for (int i = 0; i < 400 && StoryActive; i++) yield return null;
        VwCheck(_carTourOpen && _ctBriefing, "the DIESEL INFO plays");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrPad(JoyButton.B)) yield return x;
        foreach (var x in VwBriefingBackCheck("the pad's B in the car's film")) yield return x;
        VwCheck(_campaign.StorySeen("intro") && !_campaign.FuelInfoSeen(FuelGrade.Diesel), "the letter read stays read, the film left unfinished is not marked");
        // the next Enter goes on at the film (the letter read is not shown again); Start, VIEW and Esc are BACK as well
        foreach (var (key, pad, how) in new (Key, JoyButton, string)[] { (Key.None, JoyButton.Start, "the pad's Start"), (Key.None, JoyButton.Back, "the pad's VIEW"), (Key.Escape, JoyButton.Invalid, "Esc") })
        {
            foreach (var x in VrTap(Key.Enter)) yield return x;
            for (int i = 0; i < 4; i++) yield return null;
            VwCheck(_carTourOpen && _ctBriefing && !StoryActive && !_ctWait, $"Enter goes on at the unfinished film, no letter again, no black card (before {how})");
            for (int i = 0; i < 20; i++) yield return null;
            if (key != Key.None) foreach (var x in VrTap(key)) yield return x;
            else foreach (var x in VrPad(pad)) yield return x;
            foreach (var x in VwBriefingBackCheck(how)) yield return x;
        }
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(_state == State.Title && _menuParent == MenuItem.Single && !_showFiles, "the Esc that went back did not go further back in the menu");

        // on to the tour: the film to its end, the posting by the pad, then BACK in the tour
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 4; i++) yield return null;
        _ctT = _ct.Duration - 0.3f;
        for (int i = 0; i < 120 && !(StoryActive && _ctBridge); i++) yield return null;
        VwCheck(StoryActive && _hud.StoryTitle == "YOUR FIRST POSTING", "the film's end goes on to the posting letter");
        for (int n = 0; n < 6 && !_storyAcked; n++) foreach (var x in VrPad(JoyButton.A)) yield return x;
        VwCheck(_storyAcked && _hud.StoryStamp == "POSTED", "the pad's A reads the posting to POSTED");
        for (int i = 0; i < 60 * 20 && !(_tourOpen && BriefingFilm && _droneTour); i++) yield return null;
        VwCheck(_tourOpen && BriefingFilm, "the Ilyich tour plays");
        for (int i = 0; i < 90; i++) yield return null;
        foreach (var x in VrPad(JoyButton.A)) yield return x;
        VwCheck(_tourOpen && BriefingFilm, "the pad's A does nothing in the tour");
        foreach (var x in VrPad(JoyButton.B)) yield return x;
        foreach (var x in VwBriefingBackCheck("the pad's B in the tour")) yield return x;
        VwCheck(!_campaign.TourSeen(BriefingTrack) && _tourRunMode == null && !_briefingTour, "the tour left unfinished is not marked and no run starts");
        for (int i = 0; i < 60; i++) yield return null;
        VwCheck(_state == State.Title && TrackLoadingScreen.Active == null, "still on the title a second later");

        // the next Enter goes straight to the tour (the letters are read); the pad's X skips it into the run
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 60 * 20 && !(_tourOpen && BriefingFilm); i++) yield return null;
        VwCheck(_tourOpen && BriefingFilm && !StoryActive && !_carTourOpen, "Enter goes on at the unfinished tour");
        for (int i = 0; i < 60; i++) yield return null;
        foreach (var x in VrPad(JoyButton.X)) yield return x;
        bool started = false;
        for (int i = 0; i < 60 * 20 && !started; i++) { yield return null; started = _state == State.Countdown || _state == State.Racing || TrackLoadingScreen.Active != null; }
        VwCheck(started && _campaign.TourSeen(BriefingTrack), "the pad's X skips the tour: marked, and the loading card follows");
        foreach (var x in VwBriefingToRace()) yield return x;
        VwBriefingRaceChecks();
    }

    /// <summary>Windowed scenario "wreck-respawn": in the rally a destroyed car costs two laps and a new one stands on the start line after ten seconds; with one lap left the wreck ends the plan.</summary>
    IEnumerable VwWreckRespawn()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        _vwDrv.SetControl(true);
        Input.ParseInputEvent(VwKey(Key.Enter, true, 0));
        for (int i = 0; i < 30 && !StoryActive; i++) yield return null;
        Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
        Input.ParseInputEvent(VwKey(Key.S, true, 0)); yield return null;
        Input.ParseInputEvent(VwKey(Key.S, false, 0)); yield return null;
        _vwDrv.SetControl(false);
        foreach (var x in VwBriefingToRace()) yield return x;
        for (int i = 0; i < 120; i++) yield return null;
        _car.Reset(_track.CenterPos(300) + Vector3.Up * 0.7f, CCCPRacing.Track.TrackData.YawFor(_track.CenterDir(300)));      // (out on the road: the new car must not simply stay where it is)
        for (int i = 0; i < 30; i++) yield return null;
        int left = _norms.Left;
        DestroyCar(_car.Pos + _car.Forward * 1.2f + Vector3.Up * 0.2f, "TEST SHELL");
        for (int i = 0; i < 30; i++) yield return null;
        VwCheck(_wreck && _state == State.Racing && _norms.Left == left - 2, $"a destroyed car costs two laps and the run goes on (wreck {_wreck}, state {_state}, laps {left} -> {_norms.Left})");
        for (int i = 0; i < 60 * 11; i++) yield return null;
        float away = _car.Pos.DistanceTo(_track.StartPos);
        VwCheck(!_wreck && _state == State.Racing && away < 4f && _health.Health > 0.99f, $"a new Pyatyorka stands on the start line (wreck {_wreck}, {away:F1} m from it, health {_health.Health:F2})");
        // one lap left: the next wreck has no lap to pay for
        for (int i = 0; i < 60 * 4; i++) yield return null;      // (the new car's grace period: direct hits only dent)
        _norms.Penalize(_norms.Left - 1);
        DestroyCar(_car.Pos + _car.Forward * 1.2f + Vector3.Up * 0.2f, "TEST SHELL");
        for (int i = 0; i < 60 * 12; i++) yield return null;
        VwLog("wreck-end", ("state", _state), ("planStop", _planStop), ("left", _norms.Left));
        VwCheck(_planStop || _state == State.Failed, $"with no lap left the wreck ends the plan (planStop {_planStop}, state {_state})");
    }

    IEnumerable VwBriefingSkip()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        VwCheck(OnlyDieselOpen() && OnlyFirstRallyTrackOpen() && !_campaign.StorySeen("intro"), "a fresh profile with DIESEL and the first track only");
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(_menuParent == MenuItem.Single && _menu == MenuItem.Race, "the SOCIALIST RALLY is selected");
        // Enter opens the letter; S arrives in its first frame
        _vwDrv.SetControl(true);
        Input.ParseInputEvent(VwKey(Key.Enter, true, 0));
        for (int i = 0; i < 30 && !StoryActive; i++) yield return null;
        Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
        Input.ParseInputEvent(VwKey(Key.S, true, 0));
        yield return null;
        Input.ParseInputEvent(VwKey(Key.S, false, 0));
        yield return null;
        _vwDrv.SetControl(false);
        VwCheck(_campaign.StorySeen("intro") && _campaign.FuelInfoSeen(FuelGrade.Diesel) && _campaign.StorySeen("intro_posting") && _campaign.TourSeen(BriefingTrack),
            "S in the letter's first frame skips the whole briefing of this start: every part marked");
        VwCheck(!StoryActive && !_carTourOpen && !_briefingChain, "no letter or film is left");
        bool film = false, started = false;
        for (int i = 0; i < 60 * 20 && !started; i++)
        {
            yield return null;
            film |= _tourOpen || _carTourOpen || StoryActive;
            started = _state == State.Countdown || _state == State.Racing || TrackLoadingScreen.Active != null;
        }
        VwCheck(started && !film, "straight to the loading card: no tour, no film");
        foreach (var x in VwBriefingToRace()) yield return x;
        VwBriefingRaceChecks();
    }
}
