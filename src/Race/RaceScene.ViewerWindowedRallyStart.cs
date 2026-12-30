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
    /// <summary>
    /// A look at the Kolkhoz opening's Hind (HeliArrival.cs): the letters and the DIESEL INFO are marked seen on the fresh profile, so the SOCIALIST RALLY goes straight to the Ilyich first-start tour,
    /// and a picture is taken at chosen seconds of the arrival film (--viewer-windowed=heli-look; the pictures land in the media folder; no checks beyond the film being there).
    /// </summary>
    IEnumerable VwHeliLook()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        _campaign.MarkStorySeen("intro"); _campaign.MarkFuelInfoSeen(FuelGrade.Diesel); _campaign.MarkStorySeen("intro_posting");
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 60 * 30 && !(_tourOpen && BriefingFilm && _droneTour && _heli != null); i++) yield return null;
        VwCheck(_heli != null, $"the arrival film is there (tour {_tourOpen}, film {BriefingFilm}, heli {_heli != null})");
        if (_heli == null) yield break;
        float len = _heli.Duration;
        VwLog("heli-look", ("duration", len), ("walk_start", _heli.Flight.WalkStart), ("follow", _heli.Flight.FollowAt), ("cruise", _heli.Flight.CruiseSec), ("cut", _heli.Flight.CutAt));
        foreach (float at in new[] { 0.5f, 3f, 5.5f, 7.5f, 33f, 36f, 44f, 50f, 57f })
        {
            while (_droneT < at && _heli != null) yield return null;
            if (_heli == null) break;
            VwGrab(GetTree().Root, $"heli-{at:00.0}");
            VwLog("heli-shot", ("t", _droneT), ("heli", _heli.Flight.At(_droneT).Pos), ("eye", _cam.GlobalPosition));
        }
        // the officer's speech: a picture a beat (the captions type themselves out first), Enter between
        for (int i = 0; i < 60 * 40 && !_speechOn; i++)
        {
            if (_droneT - CCCPRacing.Track.HeliArrivalFlight.IntroSec > _heli.Flight.FilmSec - 0.4f) VwLog("speech-pre", ("t", _droneT), ("eye", _cam.GlobalPosition), ("fov", _cam.Fov));
            yield return null;
        }
        for (int i = 0; i < 10 && _speechOn; i++) { VwLog("speech-first", ("beat", _speechBeat), ("age", _speechAge), ("eye", _cam.GlobalPosition), ("fov", _cam.Fov)); yield return null; }
        VwCheck(_speechOn, "the officer's speech begins after the Hind and the walk");
        {
            // the first card, ten seconds: any frame whose camera jumps, or is not the scene's own, is logged (the owner saw the Lenin statue flash in it)
            Vector3 last = _cam.GlobalPosition; int jumps = 0;
            Color prevMean = default; int saved = 0;
            for (int i = 0; i < 600 && _speechOn && _speechBeat == 0; i++)      // (the first card only: it goes on by itself after its reading time)
            {
                yield return null;
                if (_speechBeat != 0) break;      // (the card changed in this frame: its own cut, not a glitch)
                // the whole picture's mean colour each frame: a frame that is not the officer's shot (the statue's greens and greys against the barn's dark red) is saved
                var img = GetViewport().GetTexture().GetImage(); img.Resize(16, 9, Image.Interpolation.Bilinear);
                Color mean = default; for (int y = 0; y < 9; y++) for (int x = 0; x < 16; x++) mean += img.GetPixel(x, y);
                mean /= 144f;
                if (i > 0 && (Math.Abs(mean.R - prevMean.R) + Math.Abs(mean.G - prevMean.G) + Math.Abs(mean.B - prevMean.B)) > 0.08f && saved < 8)
                { saved++; VwLog("speech-glitch", ("frame", i), ("mean", mean), ("prev", prevMean)); VwGrab(GetTree().Root, $"glitch-{i:000}"); }
                prevMean = mean;
                var now = _cam.GlobalPosition;
                if (now.DistanceTo(last) > 0.5f || GetViewport().GetCamera3D() != _cam || _speechBeat != 0)
                { jumps++; VwLog("speech-jump", ("frame", i), ("beat", _speechBeat), ("from", last), ("to", now), ("cam3d_is_ours", GetViewport().GetCamera3D() == _cam)); }
                last = now;
            }
            VwCheck(jumps == 0, $"the first card's camera stays on the officer (jumps {jumps})");
        }
        int before = _speechBeat;      // (the first card has gone on by itself: browse relative to where the speech is)
        _speechBrowse = 1; yield return null; yield return null; _speechBrowse = 1; yield return null; yield return null;
        VwCheck(_speechBeat == before + 2, $"the right arrow goes forward a card (card {_speechBeat + 1}, was {before + 1})");
        _speechBrowse = -1; yield return null; yield return null; _speechBrowse = -1; yield return null; yield return null; _speechBrowse = -1; yield return null; yield return null;
        VwCheck(_speechBeat == 0, $"the left arrow goes back a card and stops at the first (card {_speechBeat + 1})");
        for (int beat = 0; beat < LiaisonSpeech.Beats.Length && _speechOn; beat++)
        {
            bool look = beat == 0 || beat == 6 || beat >= 36;
            for (int i = 0; i < (look ? 100 : 4); i++) yield return null;
            if (look) VwGrab(GetTree().Root, $"speech-{beat + 1:00}");
            VwLog("speech-shot", ("beat", beat + 1), ("sb", _speechBeat), ("eye", _cam.GlobalPosition), ("fov", _cam.Fov));
            if (LiaisonSpeech.Beats[beat].Engine != LiaisonSpeech.CarEngine.Off)
            {
                VwLog("speech-engine", ("beat", beat + 1), ("sb", _speechBeat), ("mode", _speechPrevMode), ("modeAge", _speechModeAge), ("rpm", _car.Rpm), ("throttle", _car.Throttle), ("volume", _snd.Volume), ("off", _speechCarOff), ("crank", _starter?.Cranking ?? false));
                for (int i = 0; i < 150; i++) yield return null;
                VwGrab(GetTree().Root, $"speech-{beat + 1:00}b");
                VwLog("speech-engine", ("beat", beat + 1), ("sb", _speechBeat), ("mode", _speechPrevMode), ("modeAge", _speechModeAge), ("rpm", _car.Rpm), ("throttle", _car.Throttle), ("volume", _snd.Volume), ("off", _speechCarOff), ("crank", _starter?.Cranking ?? false));
            }
            _speechPressed = true;
            yield return null; yield return null;
        }
        for (int i = 0; i < 90; i++) yield return null;
    }

    /// <summary>
    /// The rally's briefing on a fresh profile (docs/rallin-lahtomaarays.md, RaceScene.Briefing.cs), watched to the end with Enter: the opening letter (a fresh press in its first frame is read, a pad button
    /// and its key twin in one frame are one press), ISSUED on the acknowledgement and the diesel under it, the DIESEL INFO with no black card and its name in the first shot, the diesel ticking over under
    /// the posting letter, POSTED, the Ilyich tour with no black card (Enter does nothing in it), its last shot back at the barn, then the loading card, the clutch and the race on the DIESEL. Each part is
    /// marked only at its own end. cards: every fuel and track open (CHOOSE FUEL and CHOOSE TRACK are still asked after the letters).
    /// </summary>
    /// <summary>
    /// Windowed scenario "heli-flow": the real way in. A fresh profile, SOCIALIST RALLY, the telegram acknowledged, then the Kolkhoz opening film by itself: how many times it is set up, and what the speech does with real
    /// Enter presses (one press, one card; the first card shown once).
    /// </summary>
    IEnumerable VwHeliFlow()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (the rally: the telegram)
        for (int i = 0; i < 60 && !StoryActive; i++) yield return null;
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (the page whole)
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (acknowledged: ISSUED)
        // (a track other than the Ilyich was loaded: the world is rebuilt for the film, a new RaceScene: follow it)
        var driver = _vwDrv; var tree = GetTree(); RaceScene r = this;
        for (int i = 0; i < 60 * 150; i++)
        {
            yield return null;
            r = VwFindLive(tree.Root) ?? r;
            if (r._tourOpen && r._heli != null) break;
        }
        r._vwDrv = driver;
        VwCheck(r._heli != null && r.BriefingFilm, $"the telegram goes straight on to the opening film (rebuilt {r != this}, setups {r._droneSetups})");
        for (int i = 0; i < 60 * 120 && !r._speechOn; i++) yield return null;
        VwCheck(r._speechOn, "the speech begins");
        VwLog("flow-first", ("setups", r._droneSetups), ("beat", r._speechBeat), ("sim", r._sc.Sim), ("age", r._speechAge));
        // no Enter: the first card holds for its own time, then the next comes by itself; Enter does nothing; Right browses on, Left back
        int first = r._speechBeat; float hold = LiaisonSpeech.HoldSec(LiaisonSpeech.Beats[0]);
        foreach (var x in r.VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        VwCheck(r._speechBeat == 0, $"Enter does not go on (beat {r._speechBeat})");
        for (int i = 0; i < (int)((hold - 1.2f) * 60); i++) yield return null;
        VwCheck(r._speechBeat == 0, $"the first card is held for its reading time ({hold:F1} s) (beat {r._speechBeat})");
        for (int i = 0; i < 150; i++) yield return null;
        VwLog("flow-auto", ("beat", r._speechBeat), ("hold", hold), ("setups", r._droneSetups));
        VwCheck(r._speechBeat == 1, $"the next card comes by itself (beat {r._speechBeat})");
        foreach (var x in r.VrTap(Key.Right)) yield return x;
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(r._speechBeat == 2, $"Right goes on at once (beat {r._speechBeat})");
        foreach (var x in r.VrTap(Key.Left)) yield return x;
        for (int i = 0; i < 20; i++) yield return null;
        VwCheck(r._speechBeat == 1 && r._droneSetups == 1, $"Left goes back, and the opening was set up once (beat {r._speechBeat}, setups {r._droneSetups})");
    }

    /// <summary>Windowed scenario "diesel-info": I on the DIESEL of CHOOSE FUEL plays the car part of the Kolkhoz speech (cards on by themselves, the starter and idle, the technical data) and ends by itself.</summary>
    IEnumerable VwDieselInfo()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        SetCheatUnlock(true);
        foreach (var id in StoryScript.Ids) _campaign.MarkStorySeen(id);
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Diesel;
        for (int i = 0; i < 20; i++) yield return null;
        foreach (var x in VrTap(Key.I)) yield return x;
        for (int i = 0; i < 30; i++) yield return null;
        var (first, last) = LiaisonSpeech.CarRange();
        VwCheck(_carTourOpen && _ctSpeech && _speechOn && _speechBeat == first, $"I on the DIESEL opens the speech's car part (open {_carTourOpen}, speech {_ctSpeech}, beat {_speechBeat}, first {first})");
        float total = 0; for (int b = first; b <= last; b++) total += LiaisonSpeech.HoldSec(LiaisonSpeech.Beats[b]) * (b == last ? 2f : 1f);
        int frames = 0; int grabbed = 0; int lastBeat = -1;
        for (; frames < 60 * 200 && _carTourOpen; frames++)
        {
            yield return null;
            if (_speechBeat != lastBeat)
            {
                lastBeat = _speechBeat;
                for (int k = 0; k < 90 && _carTourOpen; k++) yield return null;
                if (grabbed < 12 && (_speechBeat == first || _speechBeat == first + 2 || _speechBeat == first + 6 || _speechBeat == last)) { VwGrab(GetTree().Root, $"dinfo-{_speechBeat}"); grabbed++; }
                VwLog("dinfo-beat", ("beat", _speechBeat), ("mode", _speechPrevMode), ("rpm", _car.Rpm), ("off", _speechCarOff));
            }
        }
        VwLog("dinfo-end", ("frames", frames), ("seconds", frames / 60f), ("expected", total));
        VwCheck(!_carTourOpen && !_speechOn && !_ctSpeech && _starter == null, $"the speech ends by itself and leaves nothing on (open {_carTourOpen}, speechOn {_speechOn})");
        VwCheck(_card == TitleCard.RallyFuel || _card == TitleCard.Track, $"back on the fuel card or on to the track card (card {_card})");
    }

    /// <summary>Windowed scenario "kolkhoz-tour": T on the Ilyich's track card plays the film (the Hind, the walk, the speech) without the car's cards; the right arrow browses it to its end.</summary>
    IEnumerable VwKolkhozTour()
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        SetCheatUnlock(true);
        foreach (var id in StoryScript.Ids) _campaign.MarkStorySeen(id);
        foreach (var t in Tracks) _campaign.MarkTourSeen(t.id);
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenTrackCard(MenuItem.Race);
        _cardSel = Array.FindIndex(Tracks, t => t.id == BriefingTrack);
        for (int i = 0; i < 20; i++) yield return null;
        foreach (var x in VrTap(Key.T)) yield return x;
        for (int i = 0; i < 120; i++) yield return null;
        VwCheck(!_droneWait && _heli != null, $"T starts in the Hind's flight with no black card (waiting {_droneWait}, hind {_heli != null})");
        for (int i = 0; i < 60 * 150 && !_speechOn; i++) yield return null;
        VwCheck(_speechOn && _heli != null && _speechNoCar && !_briefingTour, $"T plays the film with the car left out (speech {_speechOn}, hind {_heli != null}, noCar {_speechNoCar})");
        var (first, last) = LiaisonSpeech.CarRange();
        var seen = new System.Collections.Generic.List<int>();
        bool carSeen = false; int firstBeat = _speechBeat;
        for (int n = 0; n < 80 && _tourOpen && _speechOn; n++)
        {
            seen.Add(_speechBeat); if (_speechBeat >= first && _speechBeat <= last) carSeen = true;
            for (int k = 0; k < 6; k++) yield return null;
            if (n == 2) VwGrab(GetTree().Root, "ktour-3");
            _speechBrowse = 1;
            for (int k = 0; k < 6; k++) yield return null;
        }
        VwLog("ktour-seen", ("beats", string.Join(",", seen)), ("tourOpen", _tourOpen));
        VwCheck(!carSeen && seen.Count > 30, $"the car's cards are skipped ({seen.Count} cards seen, car seen {carSeen})");
        VwCheck(!_tourOpen, "Right on the last card ends the tour");
    }

    IEnumerable VwRallyDirect(bool cards = false)
    {
        foreach (var x in VwWaitReady()) yield return x;
        for (int i = 0; i < 600 && !(_state == State.Title && _card == TitleCard.None && !_showLog && !_askName); i++) yield return null;
        for (int i = 0; i < 90; i++) yield return null;
        if (cards) SetCheatUnlock(true);
        else VwCheck(OnlyDieselOpen() && OnlyFirstRallyTrackOpen(), "the fresh profile has DIESEL and the first track only");
        VwCheck(!_campaign.StorySeen("intro") && !_campaign.FuelInfoSeen(FuelGrade.Diesel) && !_campaign.StorySeen("intro_posting") && !_campaign.TourSeen(BriefingTrack), "nothing of the briefing is seen on the fresh profile");
        for (int i = 0; i < 6 && _menu != MenuItem.Single; i++) foreach (var x in VrTap(Key.Left)) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        for (int i = 0; i < 6; i++) yield return null;
        VwCheck(_menuParent == MenuItem.Single && _menu == MenuItem.Race, "the SOCIALIST RALLY is selected");
        // Enter opens the letter; a fresh press arriving in the letter's first frame is read (the first press shows a typing page whole, it never turns an unseen page)
        _vwDrv.SetControl(true);
        Input.ParseInputEvent(VwKey(Key.Enter, true, 0));
        for (int i = 0; i < 30 && !StoryActive; i++) yield return null;
        ulong opened = Engine.GetProcessFrames();
        Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
        Input.ParseInputEvent(VwKey(Key.Enter, true, 0));
        yield return null;
        Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
        yield return null; yield return null;
        _vwDrv.SetControl(false);
        VwCheck(StoryActive && _briefingChain && _hud.StoryPages == 1 && _hud.StoryPage == 0 && !_hud.StoryTyping && _storyPressFrame <= opened + 2,
            $"the opening letter is up and a fresh press in its first frame is read: the page shows whole and does not turn (page {_hud.StoryPage}, typing {_hud.StoryTyping}, opened {opened}, read {_storyPressFrame})");
        VwCheck(_hud.BriefingOn, "the letter shows the briefing's keys (S SKIP BRIEFING, ESC BACK)");
        foreach (var x in VrShot("briefing-intro")) yield return x;
        VwCheck(!_campaign.StorySeen("intro"), "the opening letter is not marked before it is acknowledged");
        // a pad button and the key Steam Input makes of it, in one frame: one press (the telegram's only page is whole, so it is acknowledged: ISSUED)
        _vwDrv.SetControl(true);
        Input.ParseInputEvent(VwPadB(JoyButton.A, true, _driver.Device)); Input.ParseInputEvent(VwKey(Key.Enter, true, 0));
        yield return null;
        Input.ParseInputEvent(VwPadB(JoyButton.A, false, _driver.Device)); Input.ParseInputEvent(VwKey(Key.Enter, false, 0));
        yield return null; yield return null;
        _vwDrv.SetControl(false);
        VwCheck(_storyAcked && _hud.StoryStamp == "ISSUED" && _hud.StoryStamped && _campaign.StorySeen("intro") && !_campaign.FuelInfoSeen(FuelGrade.Diesel), "the acknowledgement lands ISSUED: the letter is read, the car not yet");
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (a second press under the stamp is no second acknowledgement)
        VwCheck(StoryActive && _storyAcked && _hud.StoryPage == 0, "a press under the stamp changes nothing");
        bool knock = false;
        for (int i = 0; i < 400 && StoryActive; i++) { yield return null; knock |= _carTourOpen && StoryActive; }
        VwCheck(knock, "the diesel is started under the ISSUED stamp before the letter goes");
        for (int i = 0; i < 4; i++) yield return null;
        VwCheck(!StoryActive && _carTourOpen && _ctBriefing && !_ctWait && _carTourFuel == FuelGrade.Diesel && _hud.PreviewCardAlpha == 0 && _hud.PreviewTitle == "THE DIESEL",
            $"the DIESEL INFO follows with no black card and the name in its first shot (wait {_ctWait}, alpha {_hud.PreviewCardAlpha}, title {_hud.PreviewTitle})");
        for (int i = 0; i < 30; i++) yield return null;
        foreach (var x in VrShot("briefing-diesel-name")) yield return x;
        float ctWas = _ctT;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(_carTourOpen && _ctT > ctWas, "Enter does nothing in the film");
        _ctT = _ct.Duration - 0.3f;      // (on to the film's end: its own end path)
        for (int i = 0; i < 120 && !(StoryActive && _ctBridge); i++) yield return null;
        VwCheck(StoryActive && _ctBridge && _carTourOpen && _hud.StoryTitle == "YOUR FIRST POSTING" && _campaign.FuelInfoSeen(FuelGrade.Diesel), $"the film's end marks the DIESEL INFO and the posting letter is written over the parked car (bridge {_ctBridge}, title {_hud.StoryTitle})");
        for (int i = 0; i < 90; i++) yield return null;
        VwLog("briefing-bridge", ("volume", _snd.Volume), ("engine", EngineFuel), ("rpm", _car.Rpm));
        VwCheck(_snd.Volume > 0.2f && _snd.Volume < 0.8f && EngineFuel == FuelGrade.Diesel && _car.Rpm > 300, $"the diesel ticks over, quieter, under the posting letter (volume {_snd.Volume:F2}, rpm {_car.Rpm:F0})");
        foreach (var x in VrShot("briefing-posting")) yield return x;
        VwCheck(!_campaign.StorySeen("intro_posting"), "the posting letter is not marked before it is acknowledged");
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (shows page 1 whole)
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (THE SMALL PRINT)
        foreach (var x in VrTap(Key.Enter)) yield return x;      // (shows it whole)
        VwCheck(StoryActive && _hud.StoryPage == 1 && !_storyAcked, "THE SMALL PRINT is up, not yet acknowledged");
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(_storyAcked && _hud.StoryStamp == "POSTED" && _campaign.StorySeen("intro_posting") && !_campaign.TourSeen(BriefingTrack), "the acknowledgement lands POSTED: the posting is read, the track not yet");
        for (int i = 0; i < 20; i++) yield return null;
        foreach (var x in VrShot("briefing-posted")) yield return x;
        for (int i = 0; i < 120 && StoryActive; i++) yield return null;
        VwCheck(!StoryActive && !_carTourOpen && !_briefingChain, "the letters are over: the parked car is gone");
        if (cards)
        {
            VwCheck(_card == TitleCard.RallyFuel && _rallyFuelFirst, "CHOOSE FUEL is still asked while there is a choice");
            for (int i = 0; i < 6 && _cardSel != (int)FuelGrade.Diesel; i++) foreach (var x in VrTap(Key.Left)) yield return x;
            foreach (var x in VrTap(Key.Enter)) yield return x;
            for (int i = 0; i < 6; i++) yield return null;
            VwCheck(_card == TitleCard.Track && !_carTourOpen, "the DIESEL's INFO was seen in the briefing: CHOOSE TRACK is asked");
            for (int i = 0; i < 6 && _cardSel != 0; i++) foreach (var x in VrTap(Key.Left)) yield return x;
            foreach (var x in VrTap(Key.Enter)) yield return x;
        }
        // the Ilyich first-start tour: no black card, the name in the opening shot of the barn; Enter does nothing; its last shot is the barn again with the player's car on the line
        for (int i = 0; i < 60 * 20 && !(_tourOpen && BriefingFilm && _droneTour); i++) yield return null;
        VwCheck(_tourOpen && BriefingFilm && _tourRunMode == MenuItem.Race && !_droneWait && DroneCardAlpha == 0 && !_campaign.TourSeen(BriefingTrack),
            $"the Ilyich tour follows with no black card, not marked yet (tour {_tourOpen}, wait {_droneWait}, alpha {DroneCardAlpha})");
        for (int i = 0; i < 60 && _droneT < 1.2f; i++) yield return null;
        VwCheck(_hud.PreviewTitle != null && _hud.PreviewCardAlpha == 0 && _hud.BriefingOn, $"the track's name is in the opening shot (title {_hud.PreviewTitle})");
        VwLog("briefing-opening", ("eye", _cam.GlobalPosition), ("start", _track.StartPos), ("fov", _cam.Fov));
        foreach (var x in VrShot("briefing-tour-opening")) yield return x;
        foreach (var x in VrTap(Key.Enter)) yield return x;
        VwCheck(_tourOpen && BriefingFilm, "Enter does nothing in the tour");
        for (int i = 0; i < 60 * 10 && _droneT < _droneDelay + 2f; i++) yield return null;
        if (cards) BriefingEndShot(_droneT);      // (the cards variant takes the short way to the last shot; the plain one drives the lap)
        else
        {
            // On to the lap (past the flight's prelude): the bundled take drives it in real time and the finish line itself brings the last shot.
            _sc.Sim = _droneDelay + _droneIntroEnd - 0.3f;
            bool ghost = false; FuelGrade lapFuel = EngineFuel;
            for (int i = 0; i < 60 * 180 && _briefingEndAt < 0 && _tourOpen; i++)
            {
                yield return null;
                if (_droneGhostLap) { ghost = true; lapFuel = EngineFuel; }
            }
            VwLog("briefing-lap", ("take_drove", ghost), ("lap_engine", lapFuel), ("rally_fuel", _rallyFuel), ("end_at", _briefingEndAt));
            VwCheck(_briefingEndAt >= 0 && _tourOpen, $"the tour's lap reaches the finish line and the last shot begins (end at {_briefingEndAt:F1}, take {ghost}, lap engine {lapFuel})");
        }
        for (int i = 0; i < 30; i++) yield return null;
        float atStart = new Vector2(_car.Pos.X - _track.StartPos.X, _car.Pos.Z - _track.StartPos.Z).Length();
        VwLog("briefing-last-shot", ("eye", _cam.GlobalPosition), ("car_from_start", atStart), ("engine", EngineFuel), ("paint", _carVis.FuelPaint));
        VwCheck(_tourOpen && atStart < 1.5f && EngineFuel == _rallyFuel && !_droneGhostLap, $"the last shot: the recorded car gone, the player's {_rallyFuel} on the line ({atStart:F1} m from the start, engine {EngineFuel})");
        foreach (var x in VrShot("briefing-tour-end")) yield return x;
        bool started = false;
        for (int i = 0; i < 60 * 20 && !started; i++) { yield return null; started = _state == State.Countdown || _state == State.Racing || TrackLoadingScreen.Active != null; }
        VwCheck(started && _campaign.TourSeen(BriefingTrack) && !_briefingTour, "the tour's end marks it and the run starts: the loading card");
        foreach (var x in VwBriefingToRace()) yield return x;
        VwBriefingRaceChecks();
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
