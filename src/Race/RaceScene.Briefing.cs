using System;
using CCCPRacing.Track;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The Socialist Rally's start briefings as one presentation (docs/rallin-lahtomaarays.md). One controller, three kinds of start, each part with the profile's existing mark:
/// - Opening (the first rally): the opening letter ("intro", ends with ISSUED), the DIESEL INFO (fuel_info_seen Diesel: the car's tour, opened under the stamp with no black card, the name in its first
///   shot; the Ilyich has no posting letter, the opening telegram covers it) and the Ilyich first-start tour (tour_seen ilyich: no black card, the name in the opening
///   shot of the barn, the last shot back at the barn with the player's own car on the line), then the usual loading card and the driver's clutch.
/// - Fuel (a fuel chosen for the first time on CHOOSE FUEL): the fuel's letter ("fuel_petrol" etc., ends with ISSUED; the engine wakes under the stamp in its own voice), the fuel's INFO with no black
///   card, then the start on the Ilyich as before (a saved rally there is still asked).
/// - Track (a track's first rally start): its posting letter ("post_atomgrad" etc., ends with POSTED) and its first-start tour (tour_seen: no black card, the name over its opening seconds; the scene is
///   rebuilt on the track for it), then the run. The familiar car is not shown again.
/// - A part is marked seen when it ends by itself; a briefing starts at its first part not yet seen, so a part left by BACK or a closed game is shown again (and old profiles' marks still count).
/// - BACK (Esc, the pad's B, Start, VIEW) leaves the briefing to the choice that opened it (_briefingOpener: the SOCIALIST RALLY row, CHOOSE FUEL or CHOOSE TRACK), with the fuel and track kept.
/// - SKIP BRIEFING (S, the pad's X) marks the remaining parts of this start (a tour only when the start goes there with nothing to ask) and goes on as the end of the briefing would: an open fuel or
///   track card or a saved rally is still asked, a start already decided goes to the loading card. Nothing is pressed for the driver: no throttle, no clutch, no clock.
/// - A/Enter reads the letters on (one press per frame, also in a page's first frame); in the films it does nothing. INFO and TOUR opened by hand never mark the briefing's parts.
/// </summary>
public partial class RaceScene
{
    const string BriefingTrack = "ilyich";
    enum BriefingKind { Opening, Fuel, Track }
    /// <summary>A briefing's letters are running (its letters and its car's INFO).</summary>
    bool _briefingChain;
    BriefingKind _briefingKind;
    /// <summary>This briefing's parts: the car's letter (ISSUED) and its fuel, the posting letter (POSTED); null where the kind has none.</summary>
    string _briefingCarLetter, _briefingPostLetter;
    FuelGrade? _briefingFuel;
    /// <summary>What follows the letters: the start, as the card's or the row's Enter would go on (the cards, or the run).</summary>
    Action _briefingThen;
    /// <summary>The first-start tour belongs to the briefing (survives the reload that builds the track, as _tourRunMode does), and its track.</summary>
    static bool _briefingTour;
    static string _briefingTourTrack = BriefingTrack;
    /// <summary>The car's INFO was opened by the briefing; _ctBridge: its film is over and the car ticks over under the posting letter.</summary>
    bool _ctBriefing, _ctBridge;
    /// <summary>Seconds the briefing's car has run under its letter's stamp (the engine's wake-up, CarTourThrottle).</summary>
    float _ctStampT;
    /// <summary>One BACK or SKIP per process frame (a pad button and its twin).</summary>
    ulong _briefingKeyFrame;
    /// <summary>The Ilyich tour's opening (seconds of the barn before the flight) and its last shot (seconds back at the barn after the finish line); the other tracks' name stays over the flight's first seconds.</summary>
    const float BriefingOpenSec = 3.5f, BriefingEndSec = 3.0f;
    /// <summary>The Kolkhoz opening's Hind (HeliArrival.cs): it brings the comrade before the barn shot; null where there is none.</summary>
    HeliArrival _heli;
    /// <summary>The seconds before the flight: the Hind's arrival (when it is there) and the barn shot.</summary>
    float BriefingOpening => (_heli?.Duration ?? 0f) + BriefingOpenSec;

    /// <summary>The tour's lap is over and the last shot holds on the barn (the tour's clock when it began; -1: not yet).</summary>
    float _briefingEndAt = -1f;
    /// <summary>After the ISSUED thud the engine starts under the stamp for this long before the cut to the car.</summary>
    const ulong StampKnockMsec = 350;
    /// <summary>The idle under the posting letter: the volume the parked diesel settles to.</summary>
    const float BridgeVolume = 0.3f;

    /// <summary>
    /// The card the briefing went back to (static: a track's tour is played on the rebuilt scene). Card None: the SOCIALIST RALLY row. Taken whenever a rally card is chosen by the player
    /// (ChooseTitleCard, the hand tour's Enter); a start with nothing to choose (TryRallyDirectStart) and the opening letter have the row.
    /// </summary>
    readonly record struct BriefingOpenerState(TitleCard Card, int Sel, bool FuelFirst, bool FuelPicked, int TrackHighlight, string ChosenTrack);
    static BriefingOpenerState _briefingOpener;
    /// <summary>The card is chosen by the game, not by the player (a start with nothing to choose): the opener stays the row.</summary>
    bool _cardAuto;

    /// <summary>A briefing letter or film is on the screen.</summary>
    bool BriefingPresentation => _state == State.Title && (_briefingChain || _briefingTour && _tourOpen);

    /// <summary>A first-start tour is playing as its briefing's last part.</summary>
    bool BriefingFilm => _briefingTour && _tourRunMode != null;

    /// <summary>The briefing's tour on the Ilyich: it opens on the barn and its last shot is the barn again (fitted to the Ilyich's start, the pilot).</summary>
    /// <summary>2026-12-30: the T TOUR of the Ilyich, opened by hand, is the same film (the Hind, the walk and the speech) without the car's cards (_speechNoCar).</summary>
    /// <summary>2026-12-31: Atomgrad-4's first start is the Hind's film too (its own flight and speech, HeliPlan.Atomgrad); its T TOUR stays the drone's.</summary>
    bool BriefingAtBarn => (BriefingFilm && HeliPlan.For(_trackId) != null) || (_tourOpen && !_briefingTour && _tourRunMode == null && HeliPlan.For(_trackId) != null);

    /// <summary>The opening's start goes to the Ilyich with nothing to ask (only DIESEL and the first track open, no saved rally there).</summary>
    bool BriefingStartDecided => OnlyDieselOpen() && OnlyFirstRallyTrackOpen() && !RallyResume.Exists(FileDir, BriefingTrack, _rallyFuel);

    /// <summary>The opener as the player chose it now (ChooseTitleCard, the tour's Enter).</summary>
    void BriefingNoteOpener(TitleCard c)
    {
        if (c is not (TitleCard.RallyFuel or TitleCard.Track or TitleCard.RallyResume) || c != TitleCard.RallyFuel && _trackFor != MenuItem.Race) return;
        _briefingOpener = _cardAuto ? default : new BriefingOpenerState(c, _cardSel, _rallyFuelFirst, _rallyFuelPicked, _rallyTrackHighlight, _chosenRunTrack);
    }

    /// <summary>
    /// The SOCIALIST RALLY's opening briefing if a part of its letters is due on this profile; <paramref name="then"/> follows when they are over or skipped. True when it started (the caller waits).
    /// </summary>
    bool PlayRallyIntro(Action then)
    {
        if (!BriefingFree) return false;
        // 2026-12-30 (owner): the telegram is followed at once by the Kolkhoz opening film (the Hind, the walk, the officer's speech with the car's presentation); the DIESEL INFO and the posting letter are not
        // shown any more (the speech tells what they told), and are marked seen with the telegram so that nothing asks for them later.
        if (!BeginBriefing(BriefingKind.Opening, "intro", null, null, then)) return false;
        _campaign.MarkFuelInfoSeen(FuelGrade.Diesel);
        _briefingOpener = default;      // (opened from the SOCIALIST RALLY row)
        return true;
    }

    /// <summary>A fuel chosen on CHOOSE FUEL for the first time: its letter, ISSUED and its INFO; <paramref name="then"/> starts on the Ilyich as before. True when it started.</summary>
    bool PlayFuelBriefing(FuelGrade fuel, Action then)
    {
        string letter = StoryScript.For(StoryScript.FuelOf(fuel)) != null ? StoryScript.FuelOf(fuel) : null;
        return BeginBriefing(BriefingKind.Fuel, letter, fuel, null, then);
    }

    /// <summary>A track's first rally start: its posting letter and POSTED (the tour follows from StartRun: FirstTourDue). True when it started.</summary>
    bool PlayTrackBriefing(string track, Action then)
    {
        string letter = StoryScript.PostingOf(track);
        if (StoryScript.For(letter) == null) return false;      // (the Ilyich's posting is the opening's)
        return BeginBriefing(BriefingKind.Track, null, null, letter, then);
    }

    bool BriefingFree => !_briefingChain && _story == null && _campaign != null && !ViewerMode && !_previewMovie && InstructionTrack == null && _state == State.Title;

    bool BriefingLettersDue(string carLetter, FuelGrade? fuel, string postLetter) =>
        carLetter != null && !_campaign.StorySeen(carLetter) || fuel is FuelGrade f && !_campaign.FuelInfoSeen(f) || postLetter != null && !_campaign.StorySeen(postLetter);

    bool BeginBriefing(BriefingKind kind, string carLetter, FuelGrade? fuel, string postLetter, Action then)
    {
        if (!BriefingFree || !BriefingLettersDue(carLetter, fuel, postLetter)) return false;
        _briefingChain = true;
        _briefingKind = kind; _briefingCarLetter = carLetter; _briefingFuel = fuel; _briefingPostLetter = postLetter;
        _briefingThen = then;
        BriefingLog($"starts ({kind}: {carLetter ?? "-"}, {fuel?.ToString() ?? "-"}, {postLetter ?? "-"})");
        if (carLetter != null && !_campaign.StorySeen(carLetter) && PlayStory(carLetter, BriefingCar, markAtEnd: true)) return true;
        BriefingCar();
        return true;
    }

    /// <summary>The car's INFO, unless it is open already (under the ISSUED stamp), seen, or not a part of this briefing.</summary>
    void BriefingCar()
    {
        if (!_briefingChain || _carTourOpen) return;
        if (_briefingFuel is not FuelGrade fuel || _campaign.FuelInfoSeen(fuel)) { BriefingPosting(); return; }
        OpenBriefingCarTour();
        if (!_carTourOpen) BriefingPosting();      // (the tour could not open: on with the letter)
    }

    void OpenBriefingCarTour()
    {
        var fuel = _briefingFuel ?? FuelGrade.Diesel;
        _card = TitleCard.RallyFuel; _cardSel = (int)fuel; _rallyFuel = fuel;
        _ctAfter = null; _ctThenChoose = false;
        OpenCarTour();
        if (!_carTourOpen) { _card = TitleCard.None; return; }
        _ctBriefing = true; _ctBridge = false; _ctStampT = 0;
        ReleaseCarTourCard();      // (no black card: the name is in the first shot)
        BriefingLog($"{fuel} info opens");
    }

    /// <summary>Under the acknowledged stamp (RaceScene.Story.cs StoryFrame): after ISSUED the car is started and wakes up in its own voice before the letter goes (the cut to the car).</summary>
    void BriefingUnderStamp(ulong age)
    {
        if (!_briefingChain || _briefingCarLetter == null || _storyId != _briefingCarLetter || age < StampKnockMsec || _carTourOpen) return;
        if (_briefingFuel is not FuelGrade fuel || _campaign.FuelInfoSeen(fuel)) return;
        OpenBriefingCarTour();
    }

    /// <summary>
    /// The engine's wake-up under the ISSUED stamp (CarTourThrottle; about 0.75 s before the cut): the diesel's knock at idle, the petrol's rise to the revs, the jet fuel's throttle held so the turbo
    /// wakes, the Sputnik's five cylinders at idle.
    /// </summary>
    float BriefingStampThrottle() => _carTourFuel switch
    {
        FuelGrade.Petrol => _ctStampT < 0.45f ? Mathf.SmoothStep(0f, 0.75f, _ctStampT / 0.45f) : 0f,
        FuelGrade.Rocket => _ctStampT > 0.1f ? 1f : 0f,
        _ => 0f,
    };

    /// <summary>The car's film ended by itself: it is seen; before a posting letter the car stays parked and ticking over under it.</summary>
    void BriefingCarDone()
    {
        if (_briefingFuel is FuelGrade fuel) _campaign.MarkFuelInfoSeen(fuel);
        BriefingLog($"{_briefingFuel} info seen");
        if (_briefingPostLetter != null && !_campaign.StorySeen(_briefingPostLetter))
        {
            _ctBridge = true;
            _ctT = _ct.Duration;
            if (PlayStory(_briefingPostLetter, BriefingLettersDone, markAtEnd: true)) return;
        }
        BriefingLettersDone();
    }

    void BriefingPosting()
    {
        if (!_briefingChain) return;
        if (_briefingPostLetter != null && !_campaign.StorySeen(_briefingPostLetter) && PlayStory(_briefingPostLetter, BriefingLettersDone, markAtEnd: true)) return;
        BriefingLettersDone();
    }

    /// <summary>The letters are over: the parked car goes, the start goes on as the card's or the row's Enter would (the cards, or the run and its first tour).</summary>
    void BriefingLettersDone()
    {
        CloseBriefingCarTour();
        _briefingChain = false;
        var then = _briefingThen; _briefingThen = null;
        _card = TitleCard.None;
        BriefingLog("letters done");
        then?.Invoke();
    }

    void CloseBriefingCarTour()
    {
        bool open = _carTourOpen && _ctBriefing;
        _ctBriefing = _ctBridge = false;
        if (!open) return;
        _ctAfter = null; _ctThenChoose = false;
        CloseCarTour();
        _card = TitleCard.None;
    }

    /// <summary>BACK: the briefing goes, nothing more is marked; the choice that opened it is up again (its fuel and track kept).</summary>
    void BriefingBack()
    {
        ulong frame = Engine.GetProcessFrames();
        if (_briefingChain)
        {
            _briefingChain = false; _briefingThen = null;
            DropStory();
            CloseBriefingCarTour();
            _card = TitleCard.None;
            BriefingReopen();
            BriefingLog("back from the letters");
        }
        else if (_briefingTour && _tourOpen)
        {
            _tourRunMode = null; _briefingTour = false;      // (first: closing the tour must not start the run)
            _hud.TourBeforeRun = false;
            CloseTour();
            StopTrackPreview();
            _card = TitleCard.None;
            BriefingReopen();
            BriefingLog("back from the tour");
        }
        TitleSoundApply();
        _overlayExitFrame = frame;      // (the Esc is not also the menu's Esc)
    }

    /// <summary>The choice that opened the briefing, as it was: the SOCIALIST RALLY row, or its card with the selection and the fuel and track already chosen.</summary>
    void BriefingReopen()
    {
        _rallyFuelFirst = _rallyFuelPicked = false;
        if (_menuParent != MenuItem.Single || _menu != MenuItem.Race) OpenMenu(MenuItem.Single, MenuItem.Race);
        var o = _briefingOpener;
        if (o.Card == TitleCard.None) return;      // (the row)
        _trackFor = MenuItem.Race;
        _rallyFuelFirst = o.FuelFirst; _rallyFuelPicked = o.FuelPicked; _rallyTrackHighlight = o.TrackHighlight; _chosenRunTrack = o.ChosenTrack;
        OpenCard(o.Card);      // (CHOOSE FUEL comes up on the fuel saved when it was chosen; no unlock reward is replayed on CHOOSE TRACK)
        _cardSel = Math.Clamp(o.Sel, 0, CardCount - 1);
        BriefingLog($"back on {o.Card} at {_cardSel}");
    }

    /// <summary>The track this start's skip may mark the tour of (the start goes there with nothing to ask), or null.</summary>
    string BriefingSkipTour() => _briefingKind switch
    {
        BriefingKind.Opening => BriefingStartDecided ? BriefingTrack : null,
        BriefingKind.Fuel => !RallyResume.Exists(FileDir, Tracks[0].id, _rallyFuel) ? Tracks[0].id : null,      // (a new fuel starts on the first track: TrackChosen(0))
        _ => _chosenRunTrack ?? _trackId,      // (the posting comes in StartRun: the start is decided)
    };

    /// <summary>SKIP BRIEFING: the remaining parts of this start are marked, and the start goes on as the briefing's end would.</summary>
    void BriefingSkip()
    {
        _overlayExitFrame = Engine.GetProcessFrames();
        if (_briefingChain)
        {
            if (_briefingCarLetter != null) _campaign.MarkStorySeen(_briefingCarLetter);
            if (_briefingFuel is FuelGrade fuel) _campaign.MarkFuelInfoSeen(fuel);
            if (_briefingPostLetter != null) _campaign.MarkStorySeen(_briefingPostLetter);
            if (BriefingSkipTour() is { } track && HasTour(track)) _campaign.MarkTourSeen(track);      // (the start goes there: its tour is a part of this briefing; an open card is still asked)
            DropStory();
            BriefingLog("skipped (letters)");
            BriefingLettersDone();
            return;
        }
        if (_briefingTour && _tourOpen)
        {
            _campaign.MarkTourSeen(_briefingTourTrack);
            BriefingLog($"skipped (tour of {_briefingTourTrack})");
            CloseTour();      // (the first-start tour's own end: the run starts, the loading card and the clutch as always)
        }
    }

    /// <summary>
    /// Raw input while the briefing is up, before the letter's, the films' and the pad's own handling: BACK and SKIP BRIEFING. Other keys go on (the letter's pages; the films take none).
    /// The pad's buttons are read here as buttons: in the car's film the pad is in the title's context, where X and VIEW mean nothing.
    /// </summary>
    bool BriefingRawInput(InputEvent e)
    {
        if (!BriefingPresentation) return SpeechRawInput(e);      // (the T TOUR's speech takes the arrows too)
        if (SpeechRawInput(e)) return true;
        if (e is InputEventJoypadButton jb) PadSeen(jb.Device, jb.Pressed);
        else if (e is InputEventKey { Pressed: true } k0 && k0.Device != PadKeyDevice) _padMode = false;
        bool back = e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.Start or JoyButton.Back };
        bool skip = !_briefingHeliFilm && (e is InputEventKey { Pressed: true, Echo: false } sk && (sk.Keycode == Key.S || sk.PhysicalKeycode == Key.S) && !sk.AltPressed && !sk.CtrlPressed
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X });
        if (_briefingHeliFilm && back) { back = false; skip = true; }      // (the opening film has one key: Esc / B / Start / VIEW skip)
        if (!back && !skip) return false;      // (the letter's pages; in the films A/Enter does nothing: CarTourInput, TourInput)
        if (_previewReload) return true;      // (the track is being built for the tour: a moment)
        ulong frame = Engine.GetProcessFrames();
        if (frame <= _briefingKeyFrame || _briefingPending != 0) return true;
        _briefingKeyFrame = frame;
        _briefingPending = back ? 1 : 2;      // (done in the frame's processing, BriefingFrame: a run is started there, as the menus start it, not inside an input callback)
        return true;
    }

    /// <summary>The player's medals for the comrade's breast: the best of every track and fuel, by fuel and then track (RaceScene.Tracks order), bronze or better.</summary>
    System.Collections.Generic.List<NormPlan.Medal> MedalPins() => MedalPins(_campaign);

    static System.Collections.Generic.List<NormPlan.Medal> MedalPins(Campaign campaign)
    {
        var pins = new System.Collections.Generic.List<NormPlan.Medal>();
        if (campaign == null) return pins;
        foreach (FuelGrade fuel in Enum.GetValues<FuelGrade>())
            foreach (var t in Tracks)
                if (campaign.BestOn(t.id, fuel) is var m && m >= NormPlan.Medal.Bronze) pins.Add(m);
        return pins;
    }

    /// <summary>The Hind's film is in its flight and walk (the speech has not begun): a key skips the arrival.</summary>
    bool HeliArrivalOn => _briefingHeliFilm && !_speechOn && _heliFlight != null;

    void SkipHeliArrival() => _sc.Sim = HeliArrivalFlight.IntroSec + _heliFlight.FilmSec + 0.05f;

    /// <summary>BACK (1) or SKIP BRIEFING (2) pressed, done in this frame's processing.</summary>
    int _briefingPending;

    /// <summary>Per frame: BACK or SKIP pressed, the HUD's briefing hints; a chain left with nothing on the screen (the title went away under it) is dropped.</summary>
    void BriefingFrame()
    {
        if (_briefingPending != 0)
        {
            int what = _briefingPending; _briefingPending = 0;
            if (BriefingPresentation)
            {
                if (what == 1) BriefingBack();
                else if (HeliArrivalOn) SkipHeliArrival();      // (SKIP ARRIVAL: the Hind and the walk are over, on to the officer's first words)
                else BriefingSkip();
            }
        }
        _hud.BriefingOn = BriefingPresentation && !(_ctBridge && _story == null);
        _hud.BriefingSkipArrival = _briefingHeliFilm && !_speechOn;
        _hud.BriefingHeliFilm = _briefingHeliFilm;
        if (_briefingChain && (_state != State.Title || _story == null && !_carTourOpen))
        {
            BriefingLog("dropped (nothing on the screen)");
            _briefingChain = false; _briefingThen = null;
            CloseBriefingCarTour();
        }
    }

    // ------------------------------------------------------------ the Ilyich tour's first and last shot

    /// <summary>The barn and the start straight in the driving direction: the crane of the tour's lap from the barn (CinematicTour.cs IlyichLapShots[0]), k 0..1 from high to low.</summary>
    void BriefingBarnPose(float k, out Vector3 eye, out Vector3 target, out float fov)
    {
        Vector3 start = _track.StartPos;
        Vector2 d = _track.CenterDir(SchoolScript.Wrap(_track, 5));
        Vector3 forward = new(d.X, 0, d.Y), right = new(-d.Y, 0, d.X);
        float back = Mathf.Lerp(18f, 13f, k), side = Mathf.Lerp(-13f, -8f, k), up = Mathf.Lerp(16f, 8f, k);
        eye = start - forward * back + right * side + Vector3.Up * up;
        eye.Y = Math.Max(eye.Y, _track.MeshHeight(eye.X, eye.Z) + 2.8f);
        target = start + Vector3.Up * 0.65f + forward * 10f;
        fov = 55f;
    }

    /// <summary>The camera of the opening and of the last shot (true: it has the camera this frame).</summary>
    bool BriefingBarnCamera(float dt)
    {
        if (!BriefingAtBarn) return false;
        float k;
        if (_briefingHeliFilm) return HeliFilmCamera(dt);      // (the Hind's film and the officer's speech: RaceScene.LiaisonSpeech.cs)
        float heli = _heli?.Duration ?? 0f;
        if (_briefingEndAt >= 0) k = 1f;      // the last shot: where the opening came to rest
        else if (_droneT < _droneDelay) k = Mathf.SmoothStep(0, 1, Math.Clamp((_droneT - heli) / BriefingOpenSec, 0f, 1f));
        else return false;
        BriefingBarnPose(k, out Vector3 eye, out Vector3 target, out float fov);
        _droneAnglesReady = false;      // (the gimbal starts afresh at the cut to the flight)
        _cam.Scenic(_car.Pos, eye - _car.Pos, dt);
        _cam.Fov = fov; _cam.Near = 0.2f; _cam.Far = 600f;
        _cam.GlobalTransform = new Transform3D(Basis.LookingAt(target - eye, Vector3.Up), eye);
        _cam.ListenAt(eye, (target - eye).Normalized());
        return true;
    }

    /// <summary>The seconds of the tour's start the track's name is shown over (the Ilyich's barn shot; the other tracks' flight).</summary>
    float BriefingNameUntil => _heli != null ? 5f : BriefingAtBarn ? _droneDelay : BriefingOpenSec;

    /// <summary>
    /// The tour's lap crossed the finish line: back to the barn, the recorded car leaves the picture and the player's own car waits on the line (its fuel is the rally's: EngineFuel), engine ticking over.
    /// </summary>
    void BriefingEndShot(float t)
    {
        if (_briefingEndAt >= 0) return;
        _briefingEndAt = t;
        _droneGhostLap = false;
        _car.Reset(_track.StartPos, _track.StartYaw);
        _car.SetControls(false, false, 0f, true);
        _car.Brake = 1;
        _sc.Caption = "";
        BriefingLog($"tour: the last shot at {t:F1} s");
    }

    void BriefingLog(string what)
    {
        if (OS.HasEnvironment("BRIEFINGDBG")) GD.Print($"briefing: {what}");
    }
}
