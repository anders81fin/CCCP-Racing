using System.Linq;
using System;
using CCCPRacing.Track;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The title's cards before a run: the track card, the rally's TIME OF DAY (where its day starts; the light then goes on lap by
/// lap), and the Stakhanov laps' TIME OF DAY (where it starts; the light always goes on lap by lap).
/// A rally starts after its track and its fuel, always at DAY (the SOCIALIST RALLY has no time-of-day card; the day then goes on lap by lap). No TRACK INSTRUCTIONS question: the rally schools stay, EnterSchool.
/// </summary>
public partial class RaceScene
{
    enum TitleCard { None, Track, LapsTime, RallyFuel, RallyResume, LapsFuel, Custom }

    TitleCard _card;
    int _cardSel;
    ulong _cardFrame;
    static string _newRallyTrack;       // new rally replaces this save when loading completes
    FuelGrade _savedRallyFuel;

    // The Stakhanov laps' CHOOSE FUEL card (never saved): the pick waits here until TIME OF DAY is chosen, then rides through a track's
    // rebuild in the static (a new RaceScene parses --power again) and is taken once by PrepareRun. The last one opens the card next time.
    FuelGrade _lapsFuelPick;
    static FuelGrade? _lapsFuelStart, _lapsFuelLast;

    /// <summary>
    /// The SOCIALIST RALLY asks for the car first and the track after it: CHOOSE FUEL, then CHOOSE TRACK (the tracks are opened by the medals on any fuel, so what a diesel opened is open
    /// on the petrol too). _rallyFuelPicked: the fuel is chosen already; _rallyTrackHighlight: the track the card should come up on.
    /// </summary>
    bool _rallyFuelFirst, _rallyFuelPicked;
    int _rallyTrackHighlight = -1;

    /// <summary>The STAKHANOV LAPS ask for the car first as well: CHOOSE FUEL, then CHOOSE TRACK, then the time of day.</summary>
    bool _lapsFuelFirst, _lapsFuelPicked;
    int _lapsTrackHighlight = -1;      // the track card of the Stakhanov laps comes up on the track it was left on (Esc from the next card)

    void OpenLapsStart()
    {
        _trackFor = MenuItem.Training;
        _lapsFuelFirst = true; _lapsFuelPicked = false; _lapsTrackHighlight = -1;
        _chosenRunTrack = null;
        OpenCard(TitleCard.LapsFuel);
    }

    void OpenRallyStart(int highlightTrack = -1)
    {
        if (PlayRallyIntro(() => OpenRallyStart(highlightTrack))) return;      // (the Ministry's opening letter, once a profile: RaceScene.Story.cs)
        _trackFor = MenuItem.Race;
        _rallyTrackHighlight = highlightTrack;
        _rallyFuelFirst = true; _rallyFuelPicked = false;
        _chosenRunTrack = null;
        OpenCard(TitleCard.RallyFuel);
    }

    /// <summary>Only the first track is open for the rally (the others are locked by the medals; the cheat opens all): CHOOSE TRACK has nothing to choose.</summary>
    bool OnlyFirstRallyTrackOpen() => Enumerable.Range(1, Tracks.Length - 1).All(i => Locked(i, MenuItem.Race));

    /// <summary>Only DIESEL is open.</summary>
    bool OnlyDieselOpen() => Enumerable.Range(1, FuelGrades.Count - 1).All(g => FuelLocked((FuelGrade)g));

    /// <summary>
    /// SINGLE PLAYER > SOCIALIST RALLY on a profile that has nothing to choose (DIESEL and the first track only): no CHOOSE FUEL or CHOOSE TRACK; the DIESEL INFO plays the first time, and the run follows it.
    /// True when it took the Enter.
    /// </summary>
    bool TryRallyDirectStart()
    {
        if (_campaign == null || !OnlyDieselOpen()) return false;
        _rallyFuel = FuelGrade.Diesel;
        if (!OnlyFirstRallyTrackOpen()) return false;
        if (PlayRallyIntro(() => TryRallyDirectStart())) return true;      // (the letter first; its end starts the rally as the Enter would have)
        OpenRallyStart();
        _cardSel = (int)FuelGrade.Diesel;
        _cardAuto = true;      // (nothing was chosen on a card: a briefing's BACK goes to the SOCIALIST RALLY row)
        try { ChooseTitleCard(); } finally { _cardAuto = false; }
        return true;
    }

    /// <summary>The rally begins on the fuel chosen: a new rally starts at DAY, and a saved one on the track is replaced.</summary>
    void StartRallyRun()
    {
        _rallyFuelFirst = _rallyFuelPicked = false;
        _rallyPhase = DayNight.Phase.Day;      // a new SOCIALIST RALLY always starts at DAY, whatever an earlier mode or run left here (the cycle then goes on lap by lap)
        if (RallyResume.Exists(FileDir, _chosenRunTrack ?? _trackId, _rallyFuel)) _newRallyTrack = _chosenRunTrack ?? _trackId;      // (a saved rally is the track's and the fuel's: another fuel's stays)
        StartRun(MenuItem.Race);
    }

    /// <summary>Before either run its time of day (RaceScene.DayNight.cs).</summary>
    void AskOrRun(MenuItem mode)
    {
        if (mode == MenuItem.Training) { OpenCard(_lapsFuelPicked ? TitleCard.LapsTime : TitleCard.LapsFuel); return; }     // Stakhanov laps: the fuel came first, then the track and the time of day (a track card reached without the fuel asks for it here)
        if (mode == MenuItem.Race)
        {
            _newRallyTrack = null;
            if (!_rallyFuelPicked) { OpenCard(TitleCard.RallyFuel); return; }      // (the track card was reached without the fuel: the fuel after the track; a saved rally is the track's AND the fuel's, so it is looked for after the fuel)
            if (RallyResume.Exists(FileDir, _chosenRunTrack ?? _trackId, _rallyFuel)) OpenCard(TitleCard.RallyResume);
            else StartRallyRun();
            return;
        }
        StartRun(mode);
    }

    /// <summary>INSTRUCTIONS, TOVARISH? before a rally (YES first until the track's school has been seen), or the track card.</summary>
    void OpenCard(TitleCard c)
    {
        if (c == TitleCard.RallyResume) _savedRallyFuel = _rallyFuel;      // (the saved rally is on the fuel that was chosen)
        _card = c;
        _cardSel = c switch
        {
            TitleCard.Track => 0,
            TitleCard.Custom => _customSel,
            TitleCard.LapsTime => (int)_lapsPhase,
            TitleCard.RallyFuel => (int)(_rallyFuel = OpenFuel(FuelGrades.Load(_records.Dir))),
            TitleCard.LapsFuel => (int)OpenFuel(_lapsFuelLast ?? Training.GradeOf(_powerStart) ?? FuelGrade.Petrol),
            _ => 0,
        };
        _cardFrame = Engine.GetProcessFrames();
        if (CardDbg) GD.Print($"title card: {c}, selection {_cardSel}{(c == TitleCard.RallyFuel ? ", " + FuelCardLine() : c == TitleCard.LapsFuel ? ", " + LapsFuelLine() : "")}");
    }

    /// <summary>The title's card has the keys: Left/Right choose, Enter goes, Esc back to the menu.</summary>
    bool TitleCardInput()
    {
        if (_card == TitleCard.None || _state != State.Title) return false;
        if (_lapsRewardIndex >= 0) return true;
        if (FuelUnlockActive) { if (_fuelUnlockAge >= Hud.FuelUnlockBreak + 0.8f && (Input.IsActionJustPressed("start") || Input.IsActionJustPressed("pause"))) EndFuelUnlock(true); return true; }      // (the padlock; Enter or Esc skips the end of it)
        if (Engine.GetProcessFrames() <= _cardFrame) return true;
        if (_previewMovie) return true;      // --tour-movie: no menu controls
        if (_card == TitleCard.Custom) return CustomCardInput();      // the list of the player's own tracks (RaceScene.CustomTracks.cs)
        if (CarTourInput()) return true;     // a car's tour is up (RaceScene.CarTour.cs)
        if (TourInput()) return true;        // a track's tour is up (RaceScene.TrackPreview.cs)
        if (_card == TitleCard.Track && _trackFor == MenuItem.Race && Input.IsActionJustPressed("tour")) { _briefingTour = false; OpenTour(); return true; }      // (a tour by hand is never a briefing's)
        if (TrackCardBoardsOffered && Input.IsActionJustPressed("track_boards")) { OpenTrackCardBoards(); return true; }      // L / X: the highlighted track's boards (RaceScene.TrackCardBoards.cs)
        if (_card is TitleCard.RallyFuel && Input.IsActionJustPressed("info")) { OpenCarTour(); return true; }      // the car of the highlighted fuel (the Stakhanov laps' CHOOSE FUEL has the INFO too)
        // One step at a time: the track card has more than two.
        if (Input.IsActionJustPressed("steer_left")) _cardSel = Math.Max(0, _cardSel - 1);
        else if (Input.IsActionJustPressed("steer_right")) _cardSel = Math.Min(CardCount - 1, _cardSel + 1);
        else if (Input.IsActionJustPressed("pause")) CardBack();
        else if (Input.IsActionJustPressed("start") && !Input.IsKeyPressed(Key.Alt))
        {
            if (_card is TitleCard.RallyFuel or TitleCard.LapsFuel && FuelLocked((FuelGrade)_cardSel)) return true;      // (the card says what opens it)
            ChooseTitleCard();
        }
        return true;
    }

    /// <summary>
    /// Esc / B on a card: ONE step back along the choices of the chain (the owner's order, 2026-11-19), the choices already made kept: the track card goes back to the fuel (the fuel chosen is the one
    /// selected), TIME OF DAY back to the track chosen (the pick stays), SAVED RALLY back to the track chosen; and forward again the track card stands on the track it was left on. The first card of a
    /// chain, and a card with nothing before it (a direct route: the tour or the unlock lead to the track card, the LAN's track card), goes back to the menu, as before.
    /// </summary>
    void CardBack()
    {
        int chosen = Math.Max(0, Array.FindIndex(Tracks, t => t.id == _chosenRunTrack));
        switch (_card)
        {
            case TitleCard.Track when _trackFor == MenuItem.Race && _rallyFuelPicked:
                _rallyTrackHighlight = _cardSel;      // (forward again: the track card on this track)
                _rallyFuelFirst = true; _rallyFuelPicked = false;
                OpenCard(TitleCard.RallyFuel);      // (the fuel chosen was saved: it is the one selected)
                return;
            case TitleCard.Track when _trackFor == MenuItem.Training && _lapsFuelPicked:
                _lapsTrackHighlight = _cardSel;
                _lapsFuelFirst = true; _lapsFuelPicked = false;
                OpenCard(TitleCard.LapsFuel);
                _cardSel = (int)_lapsFuelPick;      // (the fuel picked on the way here)
                return;
            case TitleCard.RallyResume:
                OpenTrackCard(MenuItem.Race); _cardSel = chosen;
                return;
            case TitleCard.LapsTime:
                OpenTrackCard(MenuItem.Training); _cardSel = chosen;      // (the fuel pick stays: _lapsFuelPicked)
                return;
            case TitleCard.RallyFuel when !_rallyFuelFirst:      // (the fuel asked after the track: back to the track)
                OpenTrackCard(MenuItem.Race); _cardSel = chosen;
                return;
            case TitleCard.LapsFuel when !_lapsFuelFirst:
                OpenTrackCard(MenuItem.Training); _cardSel = chosen;
                return;
        }
        _card = TitleCard.None;
        _rallyFuelFirst = _rallyFuelPicked = _lapsFuelFirst = _lapsFuelPicked = false;
        _rallyTrackHighlight = _lapsTrackHighlight = -1;
    }

    void ChooseTitleCard()
    {
        var c = _card;
        BriefingNoteOpener(c);      // (a briefing that this choice starts goes back to this card: RaceScene.Briefing.cs)
        _card = TitleCard.None;
        _overlayExitFrame = Engine.GetProcessFrames();
        if (c == TitleCard.Track) TrackChosen(_cardSel);
        else if (c == TitleCard.RallyFuel)
        {
            _rallyFuel = (FuelGrade)_cardSel; FuelGrades.Save(_records.Dir, _rallyFuel);
            // The first time this fuel is chosen on this profile: its briefing (the Ministry's letter, ISSUED and its INFO, RaceScene.Briefing.cs), then the start on the Kolkhoz
            // with no CHOOSE TRACK, as before; BACK comes back to this card. An old profile's marks (the letter and the INFO seen) skip it.
            if (_rallyFuelFirst && PlayFuelBriefing(_rallyFuel, () => { _rallyFuelFirst = false; _rallyFuelPicked = true; TrackChosen(0); })) return;
            if (_rallyFuelFirst)
            {
                // The car first, the track next.
                _rallyFuelFirst = false; _rallyFuelPicked = true;
                if (OnlyFirstRallyTrackOpen()) { TrackChosen(0); return; }      // (only the Kolkhoz open: nothing to choose, the run starts on the Kolkhoz)
                OpenTrackCard(MenuItem.Race);
                if (_rallyTrackHighlight >= 0 && _lapsRewardIndex < 0) _cardSel = _rallyTrackHighlight;
                _rallyTrackHighlight = -1;
                return;
            }
            _rallyFuelPicked = true;      // (the fuel asked after the track: the saved rally of this track on this fuel, if any, is asked about first)
            if (RallyResume.Exists(FileDir, _chosenRunTrack ?? _trackId, _rallyFuel)) OpenCard(TitleCard.RallyResume);
            else StartRallyRun();
        }
        else if (c == TitleCard.RallyResume)
        {
            if (_cardSel == 0)
            {
                _rallyFuel = _savedRallyFuel;
                StartRun(MenuItem.Race);
            }
            else if (_rallyFuelPicked) StartRallyRun();      // (a new rally on the fuel chosen first)
            else OpenCard(TitleCard.RallyFuel);
        }
        else if (c == TitleCard.LapsFuel)
        {
            _lapsFuelPick = (FuelGrade)_cardSel;
            if (_lapsFuelFirst) { _lapsFuelFirst = false; _lapsFuelPicked = true; OpenTrackCard(MenuItem.Training); if (_lapsTrackHighlight >= 0 && _lapsRewardIndex < 0) _cardSel = _lapsTrackHighlight; _lapsTrackHighlight = -1; return; }      // the car first, the track next (on the track it was left on)
            OpenCard(TitleCard.LapsTime);
        }      // (Esc on TIME OF DAY drops the pick)
        else if (c == TitleCard.LapsTime)
        {
            _lapsPhase = (DayNight.Phase)_cardSel;      // the light then always goes on, lap by lap
            bool free = TrackLoadingScreen.Active == null && _replayViewer is not { State: not ReplayViewerState.Closed };      // (StartRun's own guard: a refused start leaves no pick behind)
            if (free) _lapsFuelStart = _lapsFuelLast = _lapsFuelPick;
            _lapsFuelFirst = _lapsFuelPicked = false;
            StartRun(MenuItem.Training);
        }
    }

    /// <summary>The Stakhanov laps' CHOOSE FUEL line: the fuel's own line (no rally medals here), or what opens it.</summary>
    string LapsFuelLine()
    {
        var g = (FuelGrade)Math.Clamp(_cardSel, 0, FuelGrades.Count - 1);
        return FuelLocked(g) ? FuelLockedLine(g) : FuelGrades.CardLine((int)g);
    }

    string FuelLockedLine(FuelGrade g) => $"SILVER ON {FuelTracksText(g)} REQUIRED";      // (the fuel and the rally are in the key fuel's own cards)

    /// <summary>The power the card's fuel starts this run on (taken once), or null: --power or 100 (NewRunPower).</summary>
    int? TakeLapsFuelStart()
    {
        var g = _lapsFuelStart;
        _lapsFuelStart = null;
        return g is FuelGrade f ? Training.PercentForKey((int)f + 1) : null;      // (the Sputnik is its own 201, not the jet fuel's 200)
    }

    // The FUEL card's line: the power and the chosen track's norms at that pace.
    (string track, int fuel, string text) _fuelLine;

    /// <summary>The fuel that has to win a silver on every track needed (FuelTracks) in the rally to open this one: PETROL needs it on DIESEL, JET FUEL on PETROL, SPUTNIK on JET FUEL (null: open).</summary>
    static FuelGrade? FuelKey(FuelGrade g) => g switch { FuelGrade.Petrol => FuelGrade.Diesel, FuelGrade.Rocket => FuelGrade.Petrol, FuelGrade.Sputnik => FuelGrade.Rocket, _ => null };

    /// <summary>The tracks that need a rally silver on the key fuel to open this one: the three plan tracks for PETROL, all four for JET FUEL and SPUTNIK.</summary>
    static System.Collections.Generic.IEnumerable<string> FuelTracks(FuelGrade g) => Tracks.Select(t => t.id).Take(g == FuelGrade.Petrol ? 3 : Tracks.Length);

    string FuelTracksText(FuelGrade g) { int n = FuelTracks(g).Count(); return n < Tracks.Length ? $"{n} FIRST TRACKS" : $"{n} TRACKS"; }

    /// <summary>The key fuel's silvers are all there (the cheat does not count).</summary>
    bool FuelOpenByMedals(FuelGrade g) => FuelKey(g) is not FuelGrade k || FuelTracks(g).All(t => _campaign.BestOn(t, k) >= NormPlan.Medal.Silver);

    bool FuelLocked(FuelGrade g) => !CheatUnlock && !FuelOpenByMedals(g);

    /// <summary>The fuel the card opens on: the saved one, or the best open one below it.</summary>
    FuelGrade OpenFuel(FuelGrade g) { while (FuelLocked(g)) g = FuelKey(g).Value; return g; }

    string FuelCardLine()
    {
        if (FuelLocked((FuelGrade)Math.Clamp(_cardSel, 0, FuelGrades.Count - 1)))
            return FuelLockedLine((FuelGrade)Math.Clamp(_cardSel, 0, FuelGrades.Count - 1));
        string track = _chosenRunTrack ?? _trackId;
        int sel = Math.Clamp(_cardSel, 0, FuelGrades.Count - 1);
        if (_fuelLine.text == null || _fuelLine.track != track || _fuelLine.fuel != sel)
        {
            _fuelLine = (track, sel, FuelGrades.CardLine(sel));      // (gears, torque, revs and mass and nothing else; the medal is on the car's technical data)
        }
        return _fuelLine.text;
    }

    int CardCount => _card switch { TitleCard.Custom => Math.Max(1, _customList.Count), TitleCard.Track => Tracks.Length, TitleCard.LapsTime => LapsPhases.Length, TitleCard.RallyFuel => FuelGrades.Count, TitleCard.LapsFuel => Training.LapsCount, _ => 2 };

    void CardHud()
    {
        _hud.CardTitle = _card switch
        {
            TitleCard.None => null,
            TitleCard.Track => "CHOOSE TRACK",
            TitleCard.LapsTime => "TIME OF DAY",
            TitleCard.RallyFuel or TitleCard.LapsFuel => "CHOOSE FUEL",
            TitleCard.RallyResume => "SAVED RALLY",
            TitleCard.Custom => "CHOOSE TRACK",      // (the row above says CUSTOM TRACKS: its hint card, as for the other modes)
            _ => null,
        };
        _hud.CardSub = _card switch
        {
            TitleCard.Track => TrackCardSub(),
            TitleCard.LapsTime => "THE STAKHANOV LAPS START AT",
            TitleCard.RallyFuel => FuelCardLine(),
            TitleCard.LapsFuel => LapsFuelLine(),
            TitleCard.RallyResume => _cardSel == 0
                ? "CONTINUE WITH " + FuelGrades.Names[(int)_savedRallyFuel]
                : "CHOOSE FUEL FOR A NEW RALLY",
            _ => null,
        };
        _hud.CardOptions = _card switch
        {
            TitleCard.Track => Array.ConvertAll(Tracks, t => t.name),   // a locked one says so under it (TrackCardSub)
            TitleCard.LapsTime => LapsPhases,
            TitleCard.RallyFuel or TitleCard.LapsFuel => FuelGrades.Names,
            TitleCard.RallyResume => new[] { "CONTINUE", "NEW RALLY" },
            _ => Array.Empty<string>(),
        };
        _hud.CardNote = (_card == TitleCard.LapsFuel || _card == TitleCard.Custom && _customList.Count > 0)     // the laps' keys still switch the fuel on the move (RaceScene.cs PowerKey, RaceScene.Pad.cs PadPower): on a custom track too, with the fuels opened in the rally
            ? _padMode ? "D-PAD UP/DOWN SWITCHES FUEL WHILE DRIVING" : "KEYS 1-4 SWITCH FUEL WHILE DRIVING"
            : _card == TitleCard.Track && _trackFor == MenuItem.Race && HiddenCamerasNote() is { } cameras ? cameras      // (the rally's track card: how many of the track's hidden cameras this file has found)
            : null;
        _hud.CardSelection = _cardSel;
        _hud.CustomRows = null;
        if (_card == TitleCard.Custom) CustomCardHud();      // the vertical list of the player's own tracks (RaceScene.CustomTracks.cs)
        _hud.CardLocked = _card == TitleCard.Track ? LockedNow()
            : _card is TitleCard.RallyFuel or TitleCard.LapsFuel ? Enumerable.Range(0, FuelGrades.Names.Length).Select(i => FuelLocked((FuelGrade)i)).ToArray()      // (a closed fuel is dark with a padlock, as a closed track is)
            : null;
        if (_card == TitleCard.Track && _trackFor != MenuItem.Lan)
            for (int i = 1; i < Tracks.Length; i++)
                if (!CheatUnlock && !_campaign.LapsPresented(Tracks[i].id, _trackFor == MenuItem.Race)) _hud.CardLocked[i] = true;
        _hud.LapsRewardSource = _lapsRewardIndex >= 0 ? _lapsRewardSource : null;
        _hud.LapsRewardAge = _lapsRewardAge;
        _hud.CardTour = _card == TitleCard.Track && _trackFor == MenuItem.Race && HasTour(Tracks[Math.Clamp(_cardSel, 0, Tracks.Length - 1)].id)
            || _card is TitleCard.RallyFuel;      // (the rally's CHOOSE FUEL: the fuel's car tour, B BRIEFING; the Stakhanov laps have neither that nor a track tour)
        _hud.CardInfo = _card is TitleCard.RallyFuel;      // (the fuel card's car tour is called INFO, on I / the pad's Y)
        _hud.CardBoards = TrackCardBoardsOffered;
    }

    /// <summary>Every menu-started run shows its controls while loading, then waits for a press.</summary>
    void StartRun(MenuItem mode)
    {
        if (TrackLoadingScreen.Active != null || _replayViewer is { State: not ReplayViewerState.Closed }) return;      // (a run cannot start under an open replay viewer)
        // A track's first start on this profile in the rally: its briefing, the Ministry's posting letter to POSTED (RaceScene.Briefing.cs). A saved run on the track has seen its letter.
        if (mode == MenuItem.Race && !_labMode && !RallyResume.Exists(FileDir, _chosenRunTrack ?? _trackId, _rallyFuel) && PlayTrackBriefing(_chosenRunTrack ?? _trackId, () => StartRun(mode))) return;
        // (after the posting letter, or at once where the opening letter is the track's letter: the Kolkhoz): the track's first-start tour, the briefing's last part, until it is seen
        if (mode == MenuItem.Race && FirstTourDue(mode)) { BeginFirstTour(mode); return; }
        var screen = TrackLoadingScreen.Show(GetTree(), _padMode);
        screen.AdoptMusic(_radio);      // the title music goes on over the card
        ProcessMode = ProcessModeEnum.Disabled;
        BeginLoadingRun(screen, mode);
    }

    async void BeginLoadingRun(TrackLoadingScreen screen, MenuItem mode)
    {
        await screen.PresentLoadingHeading();
        string target = _chosenRunTrack ?? _trackId;
        if (target != _trackId || _forceReload)
        {
            _forceReload = false;
            _trackId = target;
            _loadingRunMode = mode;
            var error = GetTree().ReloadCurrentScene();
            if (error != Error.Ok)
            {
                _loadingRunMode = null;
                _newRallyTrack = null;
                _lapsFuelStart = null;
                ProcessMode = ProcessModeEnum.Inherit;
                screen.Cancel();
                GD.PushError($"Cannot load track: {error}");
            }
            return;
        }
        FinishLoadingRun(mode);
    }

    void FinishLoadingRun(MenuItem mode)
    {
        _showLog = _askName = false;
        PrepareRun(mode);
        if (mode == MenuItem.Race) RestoreRallyRun();
        UpdateHud();
        ProcessMode = ProcessModeEnum.Disabled;
        Audio.AudioMix.MuteSfx(true);
        _carRadio.Suspend(true);
        TrackLoadingScreen.Active?.Loaded(() =>
        {
            CoverSetsProcessMode(ProcessModeEnum.Inherit);
            _overlayExitFrame = Engine.GetProcessFrames();
            Audio.AudioMix.MuteSfx(false);
            _carRadio.Suspend(false);
            ConsumeRallyCheckpoint();
            // (no norms table here: the Socialist Rally goes straight into its countdown; NORMS AND MEDALS stays in the Party Meeting and the target card shows the current norm)
        });
    }

    void ConsumeRallyCheckpoint()
    {
        if (_resumeStale)
        {
            _resumeStale = false;
            _hud.Alert("SAVED RALLY DISCARDED", "THE NORMS CHANGED AFTER IT WAS SAVED. NEW RALLY FROM NORM 1", 5f, Hud.Red, urgent: true);
        }
        if (!_resumeLoaded && _newRallyTrack != _trackId) return;
        var error = RallyResume.Clear(FileDir, _trackId, _rallyFuel);
        if (error != Error.Ok)
        {
            GD.PushError($"Cannot consume rally checkpoint: {error}");
            _hud.Alert("SAVE COULD NOT BE REMOVED", "SAVING THIS RALLY WILL REPLACE IT", 5f, Hud.Red, urgent: true);
        }
        _resumeLoaded = false;
        _newRallyTrack = null;
    }

    void PrepareRun(MenuItem mode)
    {
        MenuPlayed(mode);
        if (!_labMode) PlayerFiles.Touch(_records.Dir, _file);     // the file's last played (a lab run leaves no mark)
        _runMedal = NormPlan.Medal.None;
        _rallyNextOpenedThisRun = false;
        _run = mode == MenuItem.Training ? RunMode.Training : RunMode.Rally;
        SetRunCamera();
        NewRunPower(mode == MenuItem.Training ? TakeLapsFuelStart() : null);
        _carRadio.SetOn(RadioPreference(), false);
        DefaultComments();
        EnterCountdown();
    }
}
