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

    /// <summary>A look at Atomgrad-4's opening film (the Hind over the plant's sights, the walk, the speech): the rally's first Atomgrad start as in VwBriefingCrossTrack, then pictures at chosen seconds (--viewer-windowed=heli-look-atomgrad).</summary>
    /// <summary>B on Atomgrad-4's track card: what the LOADING card shows while the tour's world builds (the bar, its progress).</summary>
    IEnumerable VwTourLoadBar()
    {
        foreach (var x in VwWaitReady()) yield return x;
        var tree = GetTree();
        SetCheatUnlock(true);
        foreach (var id in new[] { "intro", "intro_posting", "post_atomgrad" }) _campaign.MarkStorySeen(id);
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Diesel);
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Diesel;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        _lapsRewardIndex = -1;
        _cardSel = Array.FindIndex(Tracks, track => track.id == "atomgrad");
        for (int i = 0; i < 20; i++) yield return null;
        foreach (var x in VrTap(Key.B)) yield return x;
        int seen = 0, grabs = 0; bool anyBar = false; float maxProgress = 0;
        for (int i = 0; i < 60 * 60 && seen < 400; i++)
        {
            yield return null;
            var card = TrackLoadingScreen.Active;
            if (card == null) { if (seen > 0) break; continue; }
            seen++;
            anyBar |= card.BarShown; maxProgress = Math.Max(maxProgress, card.Progress);
            if (seen % 8 == 1) VwLog("load-card", ("n", seen), ("bar", card.BarShown), ("progress", card.Progress));
            if (seen % 40 == 1 && grabs < 6) { VwGrab(tree.Root, $"load-{grabs++}"); }
        }
        VwCheck(seen > 0, $"the LOADING card was up ({seen} frames)");
        VwCheck(anyBar && maxProgress > 0f, $"the card shows a bar that moves (bar {anyBar}, progress {maxProgress:F2})");
    }

    /// <summary>T on Atomgrad-4's track card opens the Hind film by hand (not the old drone tour); Esc closes it back to the card and marks nothing.</summary>
    IEnumerable VwAtomTourByHand()
    {
        foreach (var x in VwWaitReady()) yield return x;
        SetCheatUnlock(true);
        foreach (var id in new[] { "intro", "intro_posting", "post_atomgrad" }) _campaign.MarkStorySeen(id);
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Diesel);
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Diesel;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        _cardSel = Array.FindIndex(Tracks, track => track.id == "atomgrad");
        VwCheck(_card == TitleCard.Track && Tracks[_cardSel].id == "atomgrad", "the track card is on Atomgrad-4");
        _lapsRewardIndex = -1;      // (the awarded silver on the synthetic profile would show a reward card; not what is tested)
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(HasTour("atomgrad"), "Atomgrad-4 has a tour");
        foreach (var x in VrTap(Key.B)) yield return x;
        for (int i = 0; i < 10; i++) yield return null;
        VwCheck(_tourOpen, $"T opened a tour (card {_card}, sel {Tracks[_cardSel].id}, for {_trackFor}, reward {_lapsRewardIndex}, unlock {FuelUnlockActive}, movie {_previewMovie}, state {_state}, frame {Engine.GetProcessFrames()} vs {_cardFrame}, carTour {_carTourOpen})");
        RaceScene live = null;
        for (int i = 0; i < 60 * 60; i++)
        {
            yield return null;
            live = VwFindLive(GetTree().Root);
            if (live != null && live != this && live._tourOpen && live._droneTour && live._heli != null) break;
        }
        VwCheck(_tourOpen && live != null && live._heli != null && live.BriefingAtBarn && !live._droneWait && _tourRunMode == null, $"T on Atomgrad-4 opens the Hind film by hand ({_tourOpen}, live {live != null}, heli {live?._heli != null})");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(live._tourOpen && live._speechOn, $"Esc in the flight skips the arrival, to the speech (open {live._tourOpen}, speech {live._speechOn}, hint {(live._hud.BriefingSkipArrival ? "ARRIVAL" : "BRIEFING")})");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 12; i++) yield return null;
        VwCheck(!live._tourOpen && live._card == TitleCard.Track && !live._campaign.TourSeen("atomgrad"), "the second Esc, in the speech, closes it back to the card and marks nothing");
    }

    /// <summary>Pictures of the rally's CHOOSE FUEL and CHOOSE TRACK cards on a fresh profile (open and closed tracks, the padlocks, the cameras line, the B BRIEFING key) and of the laps' cards.</summary>
    IEnumerable VwTrackCardLook()
    {
        foreach (var x in VwWaitReady()) yield return x;
        var tree = GetTree();
        foreach (var id in new[] { "intro", "intro_posting" }) _campaign.MarkStorySeen(id);
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Diesel);      // (a second track is open: the fuel card is followed by CHOOSE TRACK)
        _lapsRewardIndex = -1;
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        for (int i = 0; i < 30; i++) yield return null;
        VwGrab(tree.Root, "card-1-rally-fuel");
        _cardSel = (int)FuelGrade.Diesel;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        for (int i = 0; i < 400; i++) yield return null;      // (the card's heading types itself out; the new silver's ceremony plays)
        VwLog("reward", ("index", _lapsRewardIndex), ("fuelUnlock", FuelUnlockActive));
        VwGrab(tree.Root, "card-2-rally-track-open");
        int lockedAt = Array.FindIndex(_hud.CardLocked, l => l);
        VwCheck(_card == TitleCard.Track && lockedAt > 0, $"CHOOSE TRACK is up with a closed track in it ({_card}, closed from {lockedAt})");
        if (lockedAt > 0) _cardSel = lockedAt;
        for (int i = 0; i < 60; i++) yield return null;
        VwGrab(tree.Root, "card-3-rally-track-locked");
        VwCheck(_hud.CardNote != null && _hud.CardNote.StartsWith("HIDDEN CAMERAS"), $"a locked track shows its cameras line too ('{_hud.CardNote}')");
        VwLog("card-keys", ("line", _hud.CardKeysLine()));
        // the fuel card with its closed fuels
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 10; i++) yield return null;
        OpenRallyStart();
        for (int i = 0; i < 400; i++) yield return null;
        _cardSel = (int)FuelGrade.Petrol;
        for (int i = 0; i < 30; i++) yield return null;
        VwGrab(tree.Root, "card-4-rally-fuel-locked");
    }

    IEnumerable VwHeliLookAtomgrad(bool speechOnly = false, bool closeUp = false)
    {
        foreach (var x in VwWaitReady()) yield return x;
        var driver = _vwDrv;
        var tree = GetTree();
        SetCheatUnlock(true);
        foreach (var id in new[] { "intro", "intro_posting", "post_atomgrad" }) _campaign.MarkStorySeen(id);
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Diesel);
        _campaign.PresentLaps("atomgrad", true);
        if (closeUp)      // (a decorated comrade: medals of every grade on several tracks and fuels)
        {
            _campaign.Award("ilyich", NormPlan.Medal.Gold, FuelGrade.Petrol); _campaign.Award("ilyich", NormPlan.Medal.Bronze, FuelGrade.Rocket); _campaign.Award("siberia", NormPlan.Medal.Silver, FuelGrade.Diesel);
            _campaign.Award("siberia", NormPlan.Medal.Gold, FuelGrade.Petrol); _campaign.Award("siberia", NormPlan.Medal.Bronze, FuelGrade.Rocket); _campaign.Award("ilyich", NormPlan.Medal.Gold, FuelGrade.Diesel);
            _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Petrol); _campaign.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Sputnik); _campaign.Award("siberia", NormPlan.Medal.Bronze, FuelGrade.Sputnik);
        }
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Diesel;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        _cardSel = Array.FindIndex(Tracks, track => track.id == "atomgrad");
        ChooseTitleCard();
        RaceScene live = null;
        for (int i = 0; i < 60 * 90; i++)
        {
            yield return null;
            live = VwFindLive(tree.Root);
            if (live != null && live != this && live._tourOpen && live._droneTour && live._heli != null) break;
        }
        VwCheck(live != null && live != this && live._heli != null, $"Atomgrad's first start plays the Hind's film (heli {live?._heli != null})");
        if (live == null || live == this || live._heli == null) yield break;
        live._vwDrv = driver;
        float len = live._heli.Duration;
        VwLog("heli-look-atomgrad", ("duration", len), ("cruise", live._heliFlight.CruiseSec), ("landed", live._heliFlight.LandedAt), ("walk_start", live._heliFlight.WalkStart), ("follow", live._heliFlight.FollowAt));
        if (closeUp)
        {
            foreach (float k in new[] { 0.3f, 1.5f, 3.0f })
            {
                live._sc.Sim = CCCPRacing.Track.HeliArrivalFlight.IntroSec + live._heliFlight.CloseUpAt + k;
                for (int i = 0; i < 40; i++) yield return null;
                VwGrab(tree.Root, $"closeup-{k:0.0}");
            }
            yield break;
        }
        if (speechOnly) live._sc.Sim = CCCPRacing.Track.HeliArrivalFlight.IntroSec + live._heliFlight.FilmSec + 0.05f;      // (as SKIP ARRIVAL does)
        foreach (float at in speechOnly ? Array.Empty<float>() : new[] { 0.5f, 3f, 6f, 10f, 16f, 22f, 28f, 34f, 40f, 46f, 52f, 58f, 64f, 70f, 74f, 78f, 84f, 90f, 96f })
        {
            while (live._droneT < at && live._heli != null) yield return null;
            if (live._heli == null) break;
            VwGrab(tree.Root, $"atom-{at:000.0}");
            VwLog("atom-shot", ("t", live._droneT), ("heli", live._heli.Flight.At(live._droneT - CCCPRacing.Track.HeliArrivalFlight.IntroSec).Pos), ("eye", live._cam.GlobalPosition));
        }
        for (int i = 0; i < 60 * 30 && live._speechOn == false && live._heli != null; i++) yield return null;
        if (speechOnly)
        {
            // every card: let the captions type out, a picture, then Right
            for (int n = 0; n < LiaisonSpeech.Beats.Length && live._speechOn; n++)
            {
                int beat = live._speechBeat;
                while (live._speechOn && live._speechBeat == beat && live._speechAge < 3.4f) yield return null;      // (the card's own clock: frames are not seconds in a window)
                VwGrab(tree.Root, $"card-{beat + 1:00}");
                live._speechBrowse = 1;
                yield return null; yield return null;
            }
        }
        else
        for (int k = 0; k < 3 && live._speechOn; k++)
        {
            for (int i = 0; i < 60 * 3; i++) yield return null;
            VwGrab(tree.Root, $"atom-speech-{live._speechBeat}");
        }
        VwCheck(live._speechOn || live._heli == null, "the officer's speech begins after the Hind and the walk");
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
        foreach (var x in VrTap(Key.B)) yield return x;
        for (int i = 0; i < 10; i++) yield return null;
        VwCheck(!_carTourOpen && _card == TitleCard.LapsFuel && !_campaign.FuelInfoSeen(FuelGrade.Diesel) && !_campaign.StorySeen("intro"), "the Stakhanov laps\' CHOOSE FUEL has no briefing: B does nothing and marks nothing");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(_card == TitleCard.Track && _cardSel == 0, $"then CHOOSE TRACK on the first track ({_card}, {_cardSel})");
        foreach (var x in VrTap(Key.B)) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        VwCheck(_tourOpen && BriefingAtBarn && !_droneWait && _tourRunMode == null, "T opens the track's tour by hand: the film without a black card");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(_tourOpen && _speechOn, $"Esc in the hand-opened film's flight skips the arrival, to the speech (open {_tourOpen}, speech {_speechOn})");
        foreach (var x in VrTap(Key.Escape)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(!_tourOpen && _card == TitleCard.Track && !_campaign.TourSeen(BriefingTrack), "the second Esc, in the speech, closes back to the card and marks nothing");
        for (int i = 0; i < 4 && _card != TitleCard.None; i++) { foreach (var x in VrTap(Key.Escape)) yield return x; for (int j = 0; j < 4; j++) yield return null; }
        OpenMenu(MenuItem.Single, MenuItem.Race);
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(_card == TitleCard.None && _menuParent == MenuItem.Single && _menu == MenuItem.Race, "back on the SOCIALIST RALLY row");

        // the letter by the pad's A; the film follows; the pad's B skips the Hind to the speech, Start / VIEW / Esc skip the speech into the run (a single key: the film has no BACK)
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(StoryActive && _briefingChain, "Enter opens the briefing");
        for (int n = 0; n < 6 && !_storyAcked; n++) foreach (var x in VrPad(JoyButton.A)) yield return x;
        VwCheck(_storyAcked && _hud.StoryStamp == "ISSUED", "the pad's A reads the letter to ISSUED");
        for (int i = 0; i < 60 * 40 && !(_tourOpen && BriefingFilm && _heli != null); i++) yield return null;
        VwCheck(_tourOpen && BriefingFilm && !_carTourOpen && !StoryActive && _campaign.StorySeen("intro"), "the opening film plays (no INFO, no posting letter)");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrPad(JoyButton.A)) yield return x;
        VwCheck(_tourOpen && BriefingFilm && !_speechOn, "the pad's A does nothing in the film");
        foreach (var x in VrPad(JoyButton.B)) yield return x;
        for (int i = 0; i < 60 && !_speechOn; i++) yield return null;
        VwCheck(_tourOpen && _speechOn && !_campaign.TourSeen(BriefingTrack), "the pad's B skips the Hind and the walk to the speech, nothing marked yet");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrPad(JoyButton.Start)) yield return x;
        bool started = false;
        for (int i = 0; i < 60 * 20 && !started; i++) { yield return null; started = _state == State.Countdown || _state == State.Racing || TrackLoadingScreen.Active != null; }
        VwCheck(started && _campaign.TourSeen(BriefingTrack), "the pad's Start skips the speech: marked, and the loading card follows");
        foreach (var x in VwBriefingToRace()) yield return x;
        VwBriefingRaceChecks();
    }

    /// <summary>Windowed scenario "telegram-auto": the opening telegram is acknowledged by itself five seconds after it stands written whole, and the film follows; no key is pressed after the Enter that opens it.</summary>
    IEnumerable VwTelegramAuto()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 60 && !StoryActive; i++) yield return null;
        int typing = 0;
        while (StoryActive && _hud.StoryTyping && typing++ < 60 * 40) yield return null;
        VwCheck(StoryActive && !_hud.StoryTyping && !_storyAcked, $"the telegram is written whole and waits ({typing} frames of typing)");
        ulong t0 = Time.GetTicksMsec();      // (real time: the windowed frame rate is not 60)
        while (StoryActive && !_storyAcked && Time.GetTicksMsec() - t0 < 12000) yield return null;
        ulong waited = Time.GetTicksMsec() - t0;
        VwLog("telegram-wait", ("ms", waited), ("acked", _storyAcked), ("stamp", _hud.StoryStamp));
        VwCheck(_storyAcked && _hud.StoryStamp == "ISSUED" && waited >= 4700 && waited <= 6500, $"the ISSUED stamp lands by itself about five seconds after the telegram is written ({waited} ms)");
        for (int i = 0; i < 60 * 40 && !(_tourOpen && BriefingFilm && _heli != null); i++) yield return null;
        VwCheck(_tourOpen && BriefingFilm && _heli != null, "the film follows without a key");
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
