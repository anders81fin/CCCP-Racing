using System;
using System.Linq;
using System.Threading.Tasks;
using CCCPRacing.Audio;
using CCCPRacing.Camera;
using CCCPRacing.Car;
using CCCPRacing.Track;
using CCCPRacing.UI;
using CCCPRacing.Replay;
using CCCPRacing.Net;
using Godot;

namespace CCCPRacing.Race;

/// <summary>Time trial on one track: title/attract mode, countdown, laps, ghost, messages.</summary>
public partial class RaceScene : Node3D
{
    // Failed: the mission has failed (RaceScene.Fate.cs): truck, then the GULAG screen.
    // Finished: the plan is fulfilled (RaceScene.Plan.cs): the car coasts, then the PLAN FULFILLED screen.
    enum State { Title, Countdown, Racing, Paused, Failed, Finished }

    const int Substeps = 2;

    TrackData _track;
    CarParams _params;
    CarSim _car, _ghostCar;
    CarVisual _carVis, _ghostVis;
    TyreEffects _fx;
    bool _followSlurry;
    float _slurryWarp;
    TrafficCones _cones;
    Weather _weather;          // the rainy autumn (null: no weather)
    KgbOfficers _kgb;
    KolkhozWorkers _workers;          // the kolkhoz crews (Props builds them): they fall over when hit
    KnockGroup _guards;               // the dacha's security men, likewise
    Vegetation _vegetation;
    WoodFences _wood;
    Breakables _scenery;
    RescueTractor _rescue;
    float _jetWarnCd, _tankWarnCd, _incomingCd;
    float _drunkCd, _busWarnCd, _busHitCd, _busHeatDent, _busSwerveAt = -1;
    bool _busHeatTest;
    float _tractorWarnCd, _tractorHitCd, _fenceCd, _breakCd;
    bool _offRoadJokeGiven;
    readonly EncounterGate _tankAreaGate = new(6f), _runwayGate = new(4f);
    float _hindInboundAt = -99f;
    static readonly bool RoadWarnDbg = OS.HasEnvironment("ROADWARNDBG");      // (a log of the bus's and the tractor's warning decisions, for the production runs)
    float _roadWarnLog, _roadWarnLogT;
    RoadWarnings.TractorState _tractorStateNow;
    readonly EncounterGate _busGate = new();      // RoadWarnings.cs: once per encounter, armed again when it is over
    readonly TractorGate _tractorGate = new();
    ChaseCamera _cam;
    Hud _hud;
    EngineSound _snd;
    DashChime _chime;      // the dashboard's warning lights (HudWarningLights.cs) sound
    HornSound _horn;
    float _honkLeft;    // the school: a honk that woke someone at once still sounds this long (s)
    bool _mechanicHeld;      // the mechanic has the car in neutral, brakes on
    RadioMusic _radio;
    /// <summary>Already playing under the loading cover; owned by PixelFrame so disabling the race does not pause it.</summary>
    public RadioMusic StartupMusic { get; set; }
    /// <summary>The launch notice can be drawn above the loading cover before the world resumes.</summary>
    public bool StartupIntroVisible => _showLog && _hud?.Mode == HudMode.Intro;
    CarRadio _carRadio;
    LapTimer _timer;
    AutoPilot _ap;
    readonly Ghost _rec = new();

    State _state;
    float _countdown, _lapClock, _clock;
    float _grassCd, _airCd, _crashCd, _slowCd, _slowTime;
    float _missileEvade;
    bool _fenceTest, _flipTest, _autodrive, _wasAirborne, _donut, _pulse, _stomp, _followTractor, _followBabushka, _angryBabushka, _followBus, _followJet, _followTank, _followKozlik, _shotOnShell;
    Vector3 _lastJet;
    float _tractorWarp;
    Vector2? _lookAt;
    int _radioAt = -1, _radioSwitch = -1;
    float _raceClock;
    int _startAt = -1;
    float _babushkaHit, _babushkaDist = 16f;
    float _hornAt = -1, _hornHold = 1f;   // test (--horn-at): the horn sounds this long from this race time
    float _maxImpact;
    bool _impactBirch;
    ImpactMaterial _impactMaterial;
    bool _impactBroke;
    Vector3 _impactLocal, _impactDir;   // where the strongest hit of the tick landed (body frame)
    bool _crashTest;
    Vector2? _shellTree;
    string _crashKind = "wall";
    float _crashKmh;
    Vector2 _crashTarget;
    float _crashBack;
    int _crashRams = int.MaxValue;
    float _apSpeed = 1f, _apCorner = 1f, _launchKmh;
    // Title screen: personal record, bundled demonstration, then autopilot.
    // The replay poses _car itself, so visuals, tyre effects, sound and camera work unchanged.
    float _replayClock;
    float _titleReplayStart;
    bool Replaying => !PresentationActive && _state == State.Title && TitleGhost != null && TitleGhost.Count > 30;
    Ghost _bundledTitleGhost;
    /// <summary>The title shows the bundled lap: always the recorded background take (RaceScene.TitleRec.cs) except while the player watches their own replay; the older demonstration only for a profile with no record.</summary>
    bool BundledTitleReplay => _bundledTitleGhost != null && (BundledTitleOnly || (_bundledRallyTake && !_watching));
    /// <summary>The bundled lap stands in for a profile with no record of its own (the best lap and the record holder of the title are then the demonstration's).</summary>
    bool BundledTitleOnly => _bundledTitleGhost != null && Array.TrueForAll(_ghosts, g => g == null);
    /// <summary>Personal replay takes priority; the bundled lap is title-only.</summary>
    Ghost TitleGhost => BundledTitleReplay ? _bundledTitleGhost : _ghosts[TitleSet];
    /// <summary>Which record set the title replays: the petrol rally's, else Stakhanov's, else the diesel's or the rocket fuel's.</summary>
    int TitleSet => BundledTitleReplay ? 1 : _ghosts[0] != null ? 0 : _ghosts[1] != null ? 1 : _ghosts[2] != null ? 2 : _ghosts[3] != null ? 3 : _ghosts[4] != null ? 4 : 0;
    bool TitleStakhanov => TitleSet == 1;
    // Backfire state: pops queued after lifting off the throttle at high revs.
    float _prevThrottle, _popTimer, _thumpCd, _collisionQuiet;
    int _pops;
    readonly RandomNumberGenerator _rng = new();

    // Command line: -- --start --autodrive --debug --shot=path.png --shot-at=6
    string _shotPath, _recordPath, _recordBus = "Master";
    AudioEffectRecord _recorder;
    float _shotAt = 5f;
    float _voidAt = -1;
    float _clutchKickAt = -1;

    /// <summary>What the scene runs, one at a time: the title (its replay, previews and boards), a rally run,
    /// Stakhanov laps (Training), a LAN race, a school. Set where each starts; the title ends them all.</summary>
    enum RunMode { Title, Rally, Training, Lan, School, Comp }
    RunMode _runMode;
    /// <summary>The kind of run now. A rally's norms are set at its fuel's pace (NormPlan.UseFuel), every other run's at petrol's.</summary>
    RunMode _run
    {
        get => _runMode;
        set
        {
            _runMode = value;
            NormPlan.UseFuel(value == RunMode.Rally ? _rallyFuel : FuelGrade.Petrol);
        }
    }
    /// <summary>Stakhanov laps and the LAN race: the power keys, the empty road, no plan, fuel or engine to lose.</summary>
    bool StakhanovRules => _run is RunMode.Training or RunMode.Lan or RunMode.Comp;
    bool InLanRace => _run == RunMode.Lan;
    bool InSchool => _run == RunMode.School;
    // Training laps (chosen on the title screen): keys 1-4 pick the power (Training.cs); a lap is
    // ranked at the highest power used during it (_lapPeak). A restart keeps the power.
    int _power = Training.DefaultPercent, _powerStart = Training.DefaultPercent, _lapPeak;
    /// <summary>--title-rec=DIR: a take for the title's background. A rally run on the kolkhoz with its moving world and its car damage, no norms, and Stakhanov's fuel keys 1-4 (the diesel
    /// first): each fuel brings the next hour of the day (TitleRecLight). One lap is recorded as a pair (ghost, world tape) with its fuel list into DIR/lap-001, and the game quits.</summary>
    bool _titleRec;
    float _titleRecClock = TitleRecLights[0];
    bool _heroNodded;
    bool? _commentsForce;
    // Title menu (RaceScene.Menu.cs): two levels of rows, plus the replay line under them while a record lap replays.
    bool _replaySelected;
    // Replay focus (_watching): Enter on the replay line hides the title, only the blinking line
    // stays; Enter or Esc brings the title back. The leaderboard and the changelog (Up/Down scroll
    // it) close on any key. The frame numbers keep the press that opens one from closing it, and
    // the press that closes it from also driving the menu. _showLog also covers the TEST VERSION
    // card at launch (a notice, HudMode.Intro).
    bool _watching, _showBoard, _showLog;
    bool _tapeShoot; // Opt-in clean replay capture with the recorded world sound.
    bool _tapeSceneryOpaque; // Capture-only: keep FadeUnder and SeeThrough buildings solid for composed shots.
    bool _tapeShootOverview; // Hold the replay's overview camera for one continuous captured shot.
    ulong _overlayFrame, _overlayExitFrame;
    // Key card (HudKeys.cs): shown when a run starts from the title menu (the countdown waits, the
    // car can rev) and on K, which freezes the countdown or the race like the pause; any press closes it.
    bool _showKeys, _keysCard;
    State _keysFrom;
    ulong _keysFrame;
    // Title world as a faded poster (PosterGrade), colour in replay focus (0..1).
    Godot.Environment _env;
    float _saturation = 1f;
    // Records per run, [0] SOCIALIST RALLY and [1] STAKHANOV LAPS: the record-lap ghost, the best lap,
    // the top-10 board (a qualifying lap stops the game for the name) and the entry added this session
    // (shown highlighted). _best and _board are the current run's; the title always shows the rally's.
    readonly Ghost[] _ghosts = new Ghost[RecordStore.Sets];
    readonly float[] _bestLaps = { -1, -1, -1, -1, -1 };
    readonly Leaderboard[] _boards = new Leaderboard[RecordStore.Sets];
    readonly int[] _boardHighlights = { -1, -1, -1, -1, -1 };
    int RecordSet => _run == RunMode.Rally ? RecordStore.SetOf(_rallyFuel) : StakhanovRules ? 1 : 0;
    Ghost _best { get => _ghosts[RecordSet]; set => _ghosts[RecordSet] = value; }
    Leaderboard _board => _boards[RecordSet];
    // The rally's ghost car drives the best lap of this session (since the game was started), not the
    // record on file: the record still makes the title's replay. Stakhanov laps race the record.
    Ghost _sessionGhost;
    /// <summary>The Socialist Rally's session best lap (the top-left BEST): the fastest valid ranked lap since this run's start or restart; -1 before the first. Not the leaderboard record (_timer.BestLap keeps that, seeded from the files),
    /// and not stored in a save: a resumed rally starts a fresh session best.</summary>
    float _sessionBest = -1f;
    Ghost RaceGhost => _run == RunMode.Training ? StakhanovFuelGhost : StakhanovRules ? _best : _sessionGhost;
    Leaderboard _rallyBoard => _boards[0];
    int _boardPage;                     // the leaderboard screen shows one board: 0 rally, 1 Stakhanov
    int _boardTrack;                    // ...of this track (Tracks); other tracks' boards are read from file
    string _boardTrackArg;
    float _replayNextAt = -1;
    static bool _replayNextDone;
    string _boardPath;
    string _entryName = "";       // the name being typed on the title (RaceScene.Name.cs)
    // Test (--lap-done-at, RaceScene.Plan.cs): set while a test lap completes.
    bool _fakeLap;
    bool _noRecord;
    // Test: synthetic key presses (--key-at, --watch-exit-at), released 0.1 s later.
    readonly System.Collections.Generic.List<(float at, Key key, bool pressed)> _keyQueue = new();

    // Ghost, leaderboard and track signature; --data-dir moves them (tests).
    RecordStore _records;
    string _dataDir;
    string GhostPath => _records.GhostForSet(RecordSet);

    public override void _ExitTree()
    {
        MoverBlockers.Clear(); MoverBlockers.ClearGhosts(); MoverBlockers.ClearTrain();      // (a static list of the cars the vehicles yield to: not carried into the next scene)
        if (LanPlaybackSource!=null) { _lanExportUi?.Dispose();LanPlaybackReleaseAccess();ViewerExit();LanPlaybackSource.Dispose();Props.ReleaseCache();return; }
        if (ViewerMode) { ViewerExit(); return; }      // RaceScene.Viewer.cs: nothing of the live world's is saved, flushed or reset
        LabExit(); PressureRelease();
        if(InstructionTrack==null) LanReplayShutdownAccess();_lanReplayCapture?.Dispose();
        DetachLan();
        TapeExit(); Props.ReleaseCache();
        FadeUnder.Off = false; SeeThrough.Off = false;
    }       // the shared meshes of the props (RaceScene leaves the tree on a track change and at the quit)

    // While a menu-started run is loading (TrackLoadingScreen), the world build yields at
    // checkpoints when its work budget is spent; the world does not run until it is whole.
    bool _booting;
    int _viewerDiagFrames;
    public bool Booting => _booting;

    const int LoadingWorkSliceMs = 25, BootWorkSliceMs = 80;      // (the launch card: a longer slice, so a phone's frames do not take much of the build; the bar still moves several times a second)
    bool _bootCard;
    readonly System.Diagnostics.Stopwatch _loadingWorkSlice = new();

    // Builders offer checkpoints, not mandatory frames. Share one work budget across all
    // phases, and start the next slice after the frame so rendering/waiting is not build work.
    async Task LoadingFrame([System.Runtime.CompilerServices.CallerLineNumber] int profLine = 0)
    {
        StallWatch.Load(_trackId, _loadSteps, profLine);
        if (AudioMix.Closing) throw new OperationCanceledException("Application shutdown");
        if (_booting) LoadStep();      // RaceScene.LoadProgress.cs: one more checkpoint for the loading card's bar
        if (!_booting || _loadingWorkSlice.ElapsedMilliseconds < (_bootCard ? BootWorkSliceMs : LoadingWorkSliceMs)) { LoadProf.Checkpoint(profLine, false); return; }   // LOADPROF
        LoadProf.Checkpoint(profLine, true);   // LOADPROF
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (AudioMix.Closing) throw new OperationCanceledException("Application shutdown");
        LoadProf.Resume();   // LOADPROF
        if(LanPlaybackSource!=null && !_lanPlaybackExternallyDriven && !LanPlaybackCheckAccess()) throw new OperationCanceledException("LAN replay access ended");
        if (ViewerMode) ViewerBuildCheckpoint();      // RaceScene.Viewer.cs: a cancelled viewer stops building here
        _loadingWorkSlice.Restart();
    }

    public override async void _Ready()
    {
        LoadProf.Boot("RaceScene _Ready");
        if (!ViewerMode && InstructionTrack == null && CCCPRacing.Track.TrackCheck.FromCommandLine() is int trackCheckExit) { SetProcess(false); SetPhysicsProcess(false); GetTree().Quit(trackCheckExit); return; }      // --validate-track=: a custom track's check for its author's agent, then out (Track/TrackCheck.cs)
        if (!ViewerMode && InstructionTrack == null) StallWatch.ContextProvider = () => $"state {_state}, card {_card}, menu {_menu}/{_menuParent}, hidden {_titleMenuHidden}, settings {_hud?.SettingsOpen}/{_hud?.VisualOpen}/{_hud?.MixerOpen}, booting {_booting}, loading card {TrackLoadingScreen.Active != null}";
        if (!ViewerMode && InstructionTrack == null) { StallWatch.Start(OS.GetUserDataDir()); AudioDiag.Install(this); }      // (the watchdog thread, once: StallWatch.cs)
        if (!ViewerMode && LanPlaybackSource == null && InstructionTrack == null && CCCPRacing.Race.ExportChild.Active) CCCPRacing.Race.ExportChild.Begin(this);      // the MP4 exporter child (ExportChild.cs)
        try { await BuildWorld(); }
        catch (Exception e) when (!ViewerMode && LanPlaybackSource == null && TrackSource.IsCustom(_trackId) && e is not OperationCanceledException) { HandleCustomLoadFailure(e); }      // (RaceScene.CustomTracks.cs: a plain catch, the filter must not change state before the build's own cleanup has run)
        catch (OperationCanceledException) when (AudioMix.Closing) { }
        catch (OperationCanceledException) when (LanPlaybackSource!=null && _lanPlaybackClosing) {CCCPRacing.Audio.AudioMix.Quit(this);}
        catch (Exception e) when (LanPlaybackSource!=null) {GD.PushError("LAN replay build failed: "+e.Message);CCCPRacing.Audio.AudioMix.Quit(this, 2);}
        catch (Exception e) when (ViewerMode && e is ObjectDisposedException) { }      // a viewer freed under its own build (RaceScene.Viewer.cs)
        catch (Exception e) when (ViewerMode) { ViewerError = "the viewer world could not be built: " + e.Message; GD.PushError(ViewerError); }
        finally { if (ViewerMode) ViewerBuildDone = true; }
    }

    /// <summary>
    /// Build the world in dependency order, preserving the sliced loading checkpoints.
    /// Every await stays under this method's caller (_Ready's try), where the one OperationCanceledException catch is. _booting is read live at each checkpoint, as before.
    /// </summary>
    async Task BuildWorld()
    {
        var def = BuildBoot();                                      // the loading state, the audio setup, the track definition
        Node3D props = await BuildGround(def);                      // track, terrain, props, runway, water, vegetation
        BuildEnvironment();                                         // sky and sun
        await BuildCarAndWorldKit(def, props);                      // the car and its ghost, effects, scenery, rescue, fate, plan, cards
        await BuildActors(def, props);                              // every moving actor, then KeepWorld
        await BuildCameraHudAudioTimer();                           // camera, HUD, sound, the lap timer
        var (start, training, watch, board, intro) = ApplyCommandLine();      // the test and tool flags, after the world exists

        if (_recordPath != null)
        {
            _recorder = new AudioEffectRecord { Format = AudioStreamWav.FormatEnum.Format16Bits };
            if (AudioServer.GetBusIndex(_recordBus) < 0)
            {
                // A test bus (e.g. "Jet", which CCCP_JET_DEBUG routes the jet sounds to) feeding Master.
                AudioServer.AddBus();
                AudioServer.SetBusName(AudioServer.BusCount - 1, _recordBus);
                AudioServer.SetBusSend(AudioServer.BusCount - 1, "Master");
            }
            AudioServer.AddBusEffect(AudioServer.GetBusIndex(_recordBus), _recorder);
            _recorder.SetRecordingActive(true);
        }

        LoadProf.Mark("setup 538..files");
        if (ViewerMode || LanPlaybackSource!=null) ViewerInitFiles();      // RaceScene.Viewer.cs: no record, profile or campaign file is read or written
        else await LoadPlayerFiles();
        if (_importTakeDir != null && !ViewerMode) { ImportTitleTake(_importTakeDir); AudioMix.Quit(this); return; }

        LoadProf.Mark("files");
        if (LanPlaybackSource!=null) { }
        else if (ViewerMode) await ViewerEnter();      // RaceScene.Viewer.cs: the lap plays in this private world, no menu, radio or run
        else if (start && !_tapeReloaded) { _run = training ? RunMode.Training : RunMode.Rally; SetRunCamera(); MenuPlayed(training ? MenuItem.Training : MenuItem.Race); NewRunPower(); _carRadio.SetOn(RadioPreference(), false); DefaultComments(); EnterCountdown(); if (_keysCard) ShowKeys(); }
        else
        {
            EnterTitle();
            if (training) MenuPlayed(MenuItem.Training);
            if (watch) EnterWatch();
            if (board) EnterBoard();
            if (intro && !(watch || board || _hud.Clean)) EnterIntro();
        }

        if (!ViewerMode && LanPlaybackSource==null) { bool sliced=_booting;_booting=true;await InitLan();_booting=sliced; CompArgs(); }     // RaceScene.Lan.cs; --lan-host / --lan-join go straight to the lobby
        if (_gaiChaseTest) _kozlik?.GuardAtTrap(); // Command-line flags are parsed after world construction.
        // (the dosimetrist is built with the world, before the world-tape index: RaceScene.WorldBuild.cs)
        // People and the speed sign fall over when the car hits them (Knockdown), not a wall.
        foreach (var k in _trap?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        foreach (var k in _dosimetrist?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        foreach (var k in _kgb?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        foreach (var k in _drunksAll?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        foreach (var k in _columnAll?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);      // the prisoners and their guards
        _workers = FindChild("KolkhozWorkers", true, false) as KolkhozWorkers;      // the field crews, loaders and anglers
        foreach (var k in _workers?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        if (_campGate != null)
        {
            foreach (var k in _campGate.Knocks()) _scenery.AddKnock(k.Item1, k.Item2);
            _scenery.Restarted += _campGate.Reset;
        }
        _guards = FindChild("DachaGuards", true, false) as KnockGroup;           // the dacha's security men
        foreach (var k in _guards?.Knocks() ?? Array.Empty<(int, Func<Vector3, bool>)>()) _scenery.AddKnock(k.Item1, k.Item2);
        LoadProf.Mark("knocks+misc 704..DayNight");
        InitDayNight();   // RaceScene.DayNight.cs: last, the world is all there
        LoadProf.Mark("InitDayNight");
        if (_booting)
            foreach (var _ in _dayNight.CollectInitialSteps()) await LoadingFrame();
        LoadProf.Mark("CollectInitialSteps tail");
        InitMinimap();    // RaceScene.Minimap.cs
        if (_state == State.Countdown) LabRunStarts();      // (a --start run began its countdown before the lab existed)
        LoadProf.Mark("InitMinimap");
        if (LoadProf.On && (_booting || !ViewerMode)) { LoadProf.Boot("world built (title ready)"); LoadProf.Report(_track.Id); if (LoadProf.Quit) CCCPRacing.Audio.AudioMix.Quit(this); }   // LOADPROF (the title's own build is not sliced, so it reports too)
        LoadStepsEnd();      // RaceScene.LoadProgress.cs
        _booting = false;
        if (LanPlaybackSource!=null) { LanPlaybackEnter();return; }
        if (InstructionTrack != null)
        {
            _showLog = _askName = false;
            if (ViewerMode) return;      // replay viewer: a plain world, no lesson (RaceScene.Viewer.cs)
            EnterSchool(_instructionCourse, true, _instructionChapter);
            return;
        }
        SchoolFlagStart();
        if(FinishLanWorldRebuild()) return;
        ResumeAfterReload();   // RaceScene.Tracks.cs: a track change comes back to its card
        StartTrackPreviewMovie();
        StartCarTourFromArgs();      // RaceScene.CarTour.cs: --car-tour=<fuel>
        CheatSelfTestFromArgs();      // RaceScene.Cheat.cs: --cheat-test
        StartTourCapture();

        // Test: let the tractor plough for a while before the first frame.
        for (float t = 0; _tractor != null && t < _tractorWarp; t += 1f / 60f) _tractor.Tick(1f / 60f);
        for (float t = 0; _slurry != null && t < _slurryWarp; t += 1f / 60f) _slurry.Tick(1f / 60f);
    }

    // ------------------------------------------------------------ states

    void PlaceAtStart()
    {
        ClearCarFeedback();
        TapeFxReset();
        TapeRelease();        // the title replay's tape lets go of its parts before the world is reset
        PrepareReplayCamera();
        _wrongWay = 0;
        _hud.WrongWay = false;
        ApplyWorld(_state == State.Countdown && StakhanovRules && (!InLanRace || !_lanReveal.Obstacles));     // Stakhanov laps: an empty road
        LoadProf.Mark("PlaceAtStart: after ApplyWorld");
        _scenery.Reset();                                        // before --crash picks its target
        LoadProf.Mark("PlaceAtStart: after scenery.Reset");
        _cones?.Reset();
        _trap?.Reset();
        _dosimetrist?.Reset();
        _workers?.ResetKnocks();      // knocked-over workers stand again
        _guards?.ResetKnocks();
        if (_startAt >= 0)
            _car.Reset(_track.CenterPos(_startAt) + Vector3.Up * 0.7f, TrackData.YawFor(_track.CenterDir(_startAt)));
        else
            _car.Reset(_track.StartPos, _track.StartYaw);
        if (InLanRace) LanPlaceOnGrid();
        if (_fenceTest)
        {
            var (mid, dir) = _wood.NearestSpan(new Vector2(_car.Pos.X, _car.Pos.Z));
            var n = new Vector2(-dir.Y, dir.X);
            Vector2 from = mid - n * 30f;
            _car.Reset(new Vector3(from.X, _track.MeshHeight(from.X, from.Y) + 0.7f, from.Y), TrackData.YawFor(n));
        }
        if (_crashTest) AimAtObstacle();
        _car.Neutral = _car.Clutch = false;
        _carVis.Damage?.Reset();
        _fx.Clear();
        LoadProf.Mark("PlaceAtStart: after fx.Clear");
        ResetActors();      // not the ones out of the world: Reset puts their collision circles back on the road
        LoadProf.Mark("PlaceAtStart: after ResetActors");
        if (_gaiChaseTest) _kozlik?.GuardAtTrap();
        ResetGaiChase();
        _wood.Reset();
        LoadProf.Mark("PlaceAtStart: after wood.Reset");
        _rescue.Reset();
        LoadProf.Mark("PlaceAtStart: after rescue.Reset");
        if (OS.HasEnvironment("WORLDDBG")) WorldStrays();
        ResetFate(_state == State.Countdown && (!StakhanovRules || InLanRace));    // a restart repairs the engine too
        LoadProf.Mark("PlaceAtStart: after ResetFate");
        ResetRevenge();
        ResetPlan(_state == State.Countdown && !StakhanovRules && _tapeSessionLapsDir == null);    // trailer lap sessions have no finite norm window
        LoadProf.Mark("PlaceAtStart: after ResetPlan");
        ResetCards();
        LoadProf.Mark("PlaceAtStart: after ResetCards");
        ResetFuel(_state == State.Countdown && !StakhanovRules);    // ...and the fuel
        ResetDose(_state == State.Countdown && !StakhanovRules);    // ...and the dose
        _ap = new AutoPilot(_track) { Aggression = _apSpeed, CornerGrip = _apCorner };
        LoadProf.Mark("PlaceAtStart: after AutoPilot");
        _cam.Snap(_car.Pos);
        if (InComp) CompPlaceRound(_compCentre);      // the competition's grid (RaceScene.Comp.cs)
    }

    void EnterTitle()
    {
        _replayCamera.Reset();
        _demoCameraClock = 0;
        _state = State.Title;
        _hud.Mode = HudMode.Title;
        _titleReplayStart = TapeStart(TitleReplayStart());
        _replayClock = _titleReplayStart;
        if (TrackLoadingScreen.Active is not { HasMusic: true }) _radio.Play();     // (a loading card already carries the music on)
        TitleStationApply();     // RaceScene.TitleStation.cs: the menu's song as chosen in SETTINGS > SOUNDS (the theme by default)
        _carRadio.Suspend(true);
        _timer.Stop();
        _ghostVis.Visible = false;
        _run = RunMode.Title;     // the title replay runs in the full rally world
        ResetMenu();             // the top row, on the parent of the mode played last
        _titleMenuHidden = false;
        _ceremonyDue = true;     // RaceScene.FuelCeremony.cs: a new fuel's ceremony, then the SPUTNIK test pilots' programme, once the title is clear (not under the launch cards, the archive or a loading card)
        TitleSoundApply();       // RaceScene.TitleRec.cs: music only, or the recorded background lap's sounds at half volume
        if (_menuSingleTest) OpenMenu(MenuItem.Single);
        _watching = _showBoard = _boardScoped = _showLog = _showFiles = _showLessons = _showKeys = _replaySelected = false;
        SetSaturation(1f);     // the menu's world is in its own colour (the poster filter, PosterGrade, was taken off by the owner's order of 2026-11-23)
        ApplyTrainingPower();
        PlaceAtStart();
        _ap.Aggression = 0.9f;
        if (Replaying)
        {
            TitleGhost.Rewind();
            TitleGhost.Apply(_replayClock, _car, 0);
            TapeReplayEnter();
            _cam.Snap(_car.Pos);
        }
        if (_tapeShoot)
        {
            if (!Replaying || _tapePlayer == null)
            {
                GD.PushError("Tape shoot requires a compatible saved ghost and world tape for this track");
                CCCPRacing.Audio.AudioMix.Quit(this, 1);
            }
            else if ((_tapeShootIlyichPlan || _tapeShootIlyichPlanV2 || _tapeShootIlyichPlanV3)
                && (_trackId != "ilyich" || _tapeCameraMarks.Length != (_tapeShootIlyichPlanV3 ? 8 : 6)
                || _tapeCameraMarks[0] < 1f || _tapeCameraMarks[^1] >= TitleGhost.Duration - 1f
                || Enumerable.Range(1, _tapeCameraMarks.Length - 1).Any(i => _tapeCameraMarks[i] - _tapeCameraMarks[i - 1] < 1f)))
            {
                GD.PushError("Ilyich tape camera plan needs increasing marks inside this lap");
                CCCPRacing.Audio.AudioMix.Quit(this, 1);
            }
            else GD.Print($"tape shoot: replay begins at movie frame {Engine.GetProcessFrames()}, tape clock {_replayClock:F3}");
        }
        else if (_track.Id == "ilyich")
        {
            // With no saved lap, the autopilot starts far enough along for the barn to leave the camera.
            _car.Reset(_track.CenterPos(130) + Vector3.Up * 0.7f, TrackData.YawFor(_track.CenterDir(130)));
            _cam.Snap(_car.Pos);
        }
    }

    /// <summary>Begin the Ilyich title replay once the start barn has left the camera view.</summary>
    float TitleReplayStart()
    {
        if (_track.Id != "ilyich" || TitleGhost == null || TitleGhost.Count <= 30) return 0f;
        Vector2 line = _track.Center[0], along = _track.CenterDir(0);
        for (int i = 0; i < TitleGhost.Count; i++)
        {
            Vector3 p = TitleGhost.Sample(i / Ghost.SampleRate).Origin;
            if ((new Vector2(p.X, p.Z) - line).Dot(along) >= 130f) return i / Ghost.SampleRate;
        }
        return 0f;
    }

    /// <summary>Enter on the replay line: replay focus, the replay carries on in colour with only the line over it.</summary>
    void EnterWatch()
    {
        if (!Replaying) return;
        _watching = _replaySelected = true;
        TitleSoundApply();
        _overlayFrame = Engine.GetProcessFrames();
        _hud.Mode = HudMode.Watch;
    }

    /// <summary>Key card over the countdown, the race or the pause menu; freeze: the game stops under it like the pause.</summary>
    void ShowKeys(bool freeze = false)
    {
        _showKeys = true;
        _keysFrame = Engine.GetProcessFrames();
        _keysFrom = _state;
        if (freeze) _state = State.Paused;
        _hud.Mode = HudMode.Keys;
    }

    void CloseKeys()
    {
        _showKeys = false;
        _overlayExitFrame = Engine.GetProcessFrames();
        _state = _keysFrom;
        _hud.Mode = _state == State.Paused ? HudMode.Paused : _state == State.Countdown ? HudMode.Countdown : HudMode.Race;
    }

    /// <summary>The world's colour: 1 its own, 0 the title's faded poster look (PosterGrade), between them a fade.</summary>
    void SetSaturation(float s)
    {
        _saturation = s;
        PosterGrade.Apply(_env, 1f - s);      // off in colour, so the picture is exactly as without it
    }

    /// <summary>Title menu LEADERBOARD: the board of honour over the title replay.</summary>
    void EnterBoard()
    {
        _showBoard = true;
        _boardScoped = false;      // (the office board is the unrestricted one)
        _boardReplaySelected = 0;
        _boardTrack = Math.Max(0, Array.FindIndex(Tracks, t => t.id == (_boardTrackArg ?? _trackId)));
        string bid = Tracks[_boardTrack].id;
        _boardPage = BoardPageWithLaps(bid, _boardPage);
        _menu = MenuItem.Board;
        _overlayFrame = Engine.GetProcessFrames();
        _hud.Mode = HudMode.Board;
    }

    /// <summary>PARTY OFFICE CREDITS: the credits file in the changelog's panel (closes like it).</summary>
    void EnterCredits()
    {
        _showLog = true;
        _menu = MenuItem.Credits;
        _overlayFrame = Engine.GetProcessFrames();
        _hud.Mode = HudMode.Changelog;
        _hud.ResetChangelog(credits: true);
    }

    /// <summary>At launch: the TEST VERSION card (version and a notice); it closes like the CHANGELOG screen.</summary>
    void EnterIntro()
    {
        _showLog = true;
        _overlayFrame = Engine.GetProcessFrames();
        _hud.Mode = HudMode.Intro;
        _hud.ResetChangelog();
    }

    /// <summary>
    /// Raw input from the window (PixelFrame forwards it; the game viewport gets none itself).
    /// On the leaderboard, in the changelog and on the key card any key, mouse or joypad button
    /// press closes it (in the changelog Up/Down, the wheel and the d-pad scroll); replay focus
    /// ends on Enter or Esc only; in the title's name question it is the typing.
    /// </summary>
    public void RawInput(InputEvent e)
    {
        if(LanPlaybackSource!=null) {if(!_lanPlaybackExternallyDriven) LanPlaybackInput(e);return;}
        if (ViewerMode) return;      // a viewer takes no input of its own; the session owner drives it
        if (StakhanovBoardRawInput(e)) return;
        if (_replayViewer is { State: not ReplayViewerState.Closed } rv) { rv.RouteInput(e); return; }      // an open viewer owns the input: the frozen live scene gets none (RaceScene.ReplayViewer.cs)
        if (TrackCardBoardsRawInput(e)) return;        // RaceScene.TrackCardBoards.cs: CHOOSE TRACK's read-only boards, before the office board's replay keys
        if (_showBoard && LeaderboardReplayInput(e)) return;
        if (_lanLeaveAsk) { if (!PadRawInput(e)) LanLeaveRawInput(e); return; }
        if (TrackLoadingScreen.Active != null) return;
        if (_instructionPlayer != null) { _instructionPlayer.RawInput(e); return; }
        if (ResignInput(e)) return;                    // RaceScene.Resign.cs: quitting is a resignation
        if (BriefingRawInput(e)) return;               // RaceScene.Briefing.cs: the rally's briefing takes BACK (Esc, B, Start, VIEW) and SKIP BRIEFING (S, X) in its letters and films
        if (DroneCardInput(e)) return;                // RaceScene.DroneTour.cs: any key starts the tour's flight
        if (CarTourRawInput(e)) return;                // RaceScene.CarTour.cs: any key starts a car's tour from its black card
        if (CheatCodeInput(e)) return;                 // RaceScene.Cheat.cs: the Konami code opens every fuel and track
        if (StoryInput(e)) return;                     // RaceScene.Story.cs: the Ministry's letter takes every key
        if (DuckCeremonyInput(e) || SputnikCeremonyInput(e) || FuelCeremonyInput(e)) return;                // RaceScene.FuelCeremony.cs: a newly opened fuel's ceremony takes every key
        if (CompRawInput(e) || CardInput(e) || PadRawInput(e) || GulagInput(e) || PlanInput(e) || LanKeepRawInput(e) || LanRawInput(e)) return;      // LanKeep: the KEEP question after a LAN race (RaceScene.LanKeep.cs)
        if (e is InputEventKey labKey && LabKeyInput(labKey)) return;      // RaceScene.Lab.cs
        if (RecordingsRawInput(e)) return;             // RaceScene.Recordings.cs: the RECORDINGS list, KEEP and its name field
        if (SchoolChapterInput(e)) return;
        if (_state == State.Paused && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (_hud.RallyExitOpen)
            {
                if (_hud.RallyExitRowAt(_hud.GetLocalMousePosition()) is >= 0 and var exitRow) ChooseRallyExit(exitRow);
            }
            else if (_hud.VisualOpen)
            {
                if (_hud.CameraHintOpen) CloseCameraHint();
                else if (_hud.VisualRowAt(_hud.GetLocalMousePosition()) is >= 0 and var visualRow) ChooseVisual(visualRow, toggleValue: _hud.VisualSwitchValueAt(visualRow, _hud.GetLocalMousePosition()));
            }
            else if (_hud.ReplayListOpen)
            {
                if (_replayOpenTask == null && _hud.ReplayRowAt(_hud.GetLocalMousePosition()) is >= 0 and var replayRow) { _hud.ReplayList.Selected = replayRow; ChooseReplayRow(replayRow); }
            }
            else if (_hud.MixerOpen)
            {
                if (_hud.MixerRowAt(_hud.GetLocalMousePosition()) is >= 0 and var mixerRow) ChooseMixer(mixerRow, toggleValue: _hud.MixerSwitchValueAt(mixerRow, _hud.GetLocalMousePosition()));
            }
            else if (_hud.SettingsOpen)
            {
                if (_hud.SettingsRowAt(_hud.GetLocalMousePosition()) is >= 0 and var settingsRow) ChooseSettings(settingsRow, _hud.SettingsSwitchValueAt(settingsRow, _hud.GetLocalMousePosition()));
            }
            else if (_hud.PauseNormsOpen) ClosePauseNorms();
            else if (_hud.PauseRowAt(_hud.GetLocalMousePosition()) is >= 0 and var row)
            {
                _hud.PauseSelection = row;
                PauseChoose(row);
            }
            return;
        }
        if (_askName)
        {
            if (e is InputEventKey { Pressed: true } key) NameAskKey(key);
            return;
        }
        if (FilesInput(e) || LessonsInput(e)) return;      // RaceScene.Files.cs, .SchoolMenu.cs
        bool press = e is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true }
            or InputEventJoypadButton { Pressed: true };
        if (_showKeys)
        {
            if (press && Engine.GetProcessFrames() > _keysFrame) CloseKeys();
            return;
        }
        // Stakhanov laps: 1-4 pick the power (the rally is always 100 %).
        if (press && (StakhanovRules || _titleRec) && _state is (State.Countdown or State.Racing or State.Paused)
            && e is InputEventKey pk && PowerKey(pk) is > 0 and var n && n <= Training.LapsCount)
        {
            SetPower(Training.PercentForKey(n));
            return;
        }
        if (!(_watching || _showBoard || _showLog) || Engine.GetProcessFrames() <= _overlayFrame) return;
        if (_showLog && LogScroll(e) is int rows)
        {
            _hud.ScrollChangelog(rows);
            return;
        }
        if (!press || _hud.Mode == HudMode.Intro && e is InputEventKey { Keycode: Key.Alt }) return;   // Alt(+Enter) keeps the card
        if (_watching && e is not InputEventKey { Keycode: Key.Enter or Key.KpEnter or Key.Escape, AltPressed: false }) return;
        _watching = _showBoard = _showLog = false;
        TitleSoundApply();
        _overlayExitFrame = Engine.GetProcessFrames();
        _hud.Mode = HudMode.Title;      // the replay just carries on behind the menu
    }

    /// <summary>Rows to scroll the changelog by for this event (held arrows repeat), or null when it is not a scroll.</summary>
    static int? LogScroll(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Keycode: Key.Up } => -1,
        InputEventKey { Pressed: true, Keycode: Key.Down } => 1,
        InputEventKey { Pressed: true, Keycode: Key.Pageup } => -10,
        InputEventKey { Pressed: true, Keycode: Key.Pagedown } => 10,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp } => -3,
        InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown } => 3,
        InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp } => -1,
        InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadDown } => 1,
        InputEventKey { Keycode: Key.Up or Key.Down or Key.Pageup or Key.Pagedown } => 0,   // releases
        InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } => 0,
        _ => null,
    };

    void QueueKey(float at, Key key, float hold = 0.1f)
    {
        _keyQueue.Add((at, key, true));
        _keyQueue.Add((at + hold, key, false));
    }

    void EnterCountdown()
    {
        _sessionLapArchives.Clear(); _sessionLapOrder.Clear(); _sessionLapSequence = 0; _lastLapId = null; _watchTask = null;
        _replayListTask = null; _replayInfos.Clear(); _replayKnownLaps = -1;
        _sessionBest = -1f;      // a run's start or a restart opens a new session; a norm advancing, a pause or a viewer visit never reaches here
        if (!InLanRace) { _sessionGhost = null; _timer.ClearLast(); }      // ...and so do its ghost (born with the first valid lap) and LAST: nothing of the previous run (e.g. before the gulag) carries over
        StakhanovSessionReset();
        _state = State.Countdown;
        _hud.Mode = HudMode.Countdown;
        _startRevLeft = !InLanRace && !InSchool && !InComp ? StartRevDuration : 0;
        _hud.ReserveStartMessages(8.5f + _startRevLeft);
        _hud.SetPauseNorms(false);
        _hud.TitleNotice = null;     // shown on the title until the first race
        _radio.Stop();
        AudioMix.MuteSfx(false);
        _carRadio.Suspend(false);
        _countdown = 3f;
        _falseStart = false;
        _startClutchAccepted = false;
        _timer.Stop();
        _ghostVis.Visible = false;
        _snd.Volume = 0.8f;
        LabRunStarts();      // RaceScene.Lab.cs: a lab run or a normal one
        _lapPeak = _power;       // a restart keeps the chosen power
        LapFuelsReset();
        if (!_planRestart) DayNightNewRun();     // a restart request keeps the time of day
        ApplyTrainingPower();
        PlaceAtStart();
    }

    /// <summary>Engine power (Stakhanov: the chosen power) and the run's record set (best lap).</summary>
    void ApplyTrainingPower()
    {
        ApplyFuelEngine();
        if (_labRun) LabApplyFuelPreset();      // (a fuel switched mid-run in LAB: the new fuel's own preset becomes the sliders, not the last fuel's)
        if (_powerTape?.Driven == true)
        { _timer.BestLap = _run == RunMode.Training ? FuelBestLap() : _bestLaps[RecordSet]; return; }
        // Stakhanov: the chosen power; the rally: the fuel's (50, 100 or 200 %), or OCTANE BOOSTER's 3.5 times that while a golden can lasts.
        bool boost = !StakhanovRules && _boostLeft > 0;
        FuelGrade? tg = _run is RunMode.Training or RunMode.Lan or RunMode.Comp ? Training.GradeOf(_power) : null;      // Stakhanov laps: the four powers are the four fuels
        _hud.PowerLabel = tg is FuelGrade g0 ? FuelGrades.Names[(int)g0] : "";
        int pct = tg is FuelGrade g1 ? FuelGrades.PhysicsPercent(g1) : StakhanovRules ? _power : boost ? BoostPercent : RallyPercent;
        _hud.PowerRank = tg is FuelGrade g3 ? (int)g3 + 1 : (int)Math.Clamp(MathF.Round(pct / 100f * 2f), 0, 4);      // (the power blocks: the fuel's place on the ladder, 1-4)
        _car.PowerScale = pct / 100f * EnginePower;
        _car.TurboGain = boost ? 0f : _run == RunMode.Rally ? FuelGrades.TurboGainFor(_rallyFuel) : tg is FuelGrade g2 ? FuelGrades.TurboGainFor(g2) : 0f;      // (OCTANE BOOSTER's nitro takes the place of the turbo while it lasts)
        _car.Overdrive = StakhanovRules || boost ? Training.Overdrive(pct) : 0f;
        _cam.MaxLead = _car.Overdrive > 0 ? 8f : float.PositiveInfinity;    // keeps the car on screen at 380 km/h
        _carVis.Golden = boost;   // LAN: every car keeps its own colour
        _timer.BestLap = _run == RunMode.Training ? FuelBestLap() : _bestLaps[RecordSet];
    }

    FuelGrade? _engineFuelApplied;

    /// <summary>The fuel whose engine the car has now: the rally's, or (in a replay, the title's demonstration) the one the recorded lap was driven on; petrol otherwise.</summary>
    FuelGrade EngineFuel => _droneTour && _briefingEndAt >= 0 ? _rallyFuel : _droneGhostLap && BundledFuelNow() is FuelGrade takeFuel ? takeFuel : _droneTour && _droneCuts != null ? TourStartFuel : CarTourActive ? _carTourFuel : CarOnShow ? ShowCarFuel : (_run is RunMode.Training or RunMode.Lan or RunMode.Comp) && !Replaying && !ViewerMode ? Training.GradeOf(_power) ?? FuelGrade.Petrol : Replaying || ViewerMode ? ViewerFuelNow() ?? BundledFuelNow() ?? TitleSet switch { 2 => FuelGrade.Diesel, 3 => FuelGrade.Rocket, 4 => FuelGrade.Sputnik, _ => FuelGrade.Petrol } : _run == RunMode.Rally ? _rallyFuel : FuelGrade.Petrol;

    /// <summary>The car's engine for the fuel (the diesel's, FuelGrades.ApplyEngine); a lab run's sliders are the owner's, a lab diesel's come from the LAB preset.</summary>
    static readonly Color FuelOlive = new(0.33f, 0.37f, 0.2f), FuelRed = new(0.78f, 0.05f, 0.05f), FuelWhite = new(0.93f, 0.94f, 0.95f);      // diesel: the duty officer's UAZ olive (KozlikPatrol)

    void ApplyFuelEngine()
    {
        _engineFuelApplied = EngineFuel;
        int wing = EngineFuel switch { FuelGrade.Diesel => 3, FuelGrade.Rocket => 1, FuelGrade.Sputnik => 2, _ => 0 };      // the rear wing: the duck-tail lip, low, middle, high
        if (_carVis != null) FuelGrades.ApplyVisual(_carVis, EngineFuel);
        if (_ghostVis != null) _ghostVis.Wing = wing;
        if (_carVis != null) _carVis.FuelPaint = _run is RunMode.Lan or RunMode.Comp ? null : EngineFuel switch { FuelGrade.Diesel => FuelOlive, FuelGrade.Rocket => FuelRed, FuelGrade.Sputnik => FuelWhite, _ => null };
        _carVis?.Repaint();      // (the paint materials are shared by every car of the game: this car's colour is put on them now, whoever painted them last)
        if (_params != null && !_labRun) FuelGrades.ApplyEngine(_params, EngineFuel);
        else if (_params != null) _params.Gears = FuelGrades.GearsFor(EngineFuel);      // (the gears are not LAB sliders: they follow the fuel there too)
    }

    /// <summary>A run started from the title (or --start): Stakhanov laps begin on the CHOOSE FUEL card's fuel (start), else at 100 % (or --power).</summary>
    void NewRunPower(int? start = null)
    {
        _power = _lapPeak = _run == RunMode.Training && start is int chosen ? chosen : _powerStart;
        if (_run == RunMode.Training && Training.GradeOf(_power) is FuelGrade sg && FuelLocked(sg)) _power = _lapPeak = Training.PercentForKey((int)OpenFuel(sg) + 1);      // a closed fuel does not start the laps
        _heroNodded = false;
    }

    /// <summary>Number keys 1-9 (also the keypad) as 1..9, else 0.</summary>
    static int PowerKey(InputEventKey k) =>
        k.PhysicalKeycode is >= Key.Key1 and <= Key.Key9 ? (int)(k.PhysicalKeycode - Key.Key0)
        : k.Keycode is >= Key.Kp1 and <= Key.Kp9 ? (int)(k.Keycode - Key.Kp0) : 0;

    /// <summary>
    /// Stakhanov laps, keys 1-4: the power changes at once, the lap's peak rises with it and the
    /// confirmation shows even with the comments off. The first switch to 200 % or more earns the nod.
    /// </summary>
    void SetPower(int pct)
    {
        if (_run == RunMode.Training && Training.GradeOf(pct) is FuelGrade lg && FuelLocked(lg))
        {
            _hud.ShowAlways(FuelGrades.Names[(int)lg] + " IS CLOSED", $"SILVER ON {FuelTracksText(lg)} IN THE RALLY ON {FuelGrades.Names[(int)FuelKey(lg).Value]} OPENS IT", 3f, Hud.Red);
            return;
        }
        if (_titleRec && Training.GradeOf(pct) is FuelGrade take) _rallyFuel = take;      // (the rally's car is the fuel's: its engine, gears, kit and voice)
        _power = pct;
        _lapPeak = Math.Max(_lapPeak, pct);
        LapFuelsNote();
        ApplyTrainingPower();
        _hud.ShowAlways(_run == RunMode.Training ? Training.FuelName(pct) : $"{Training.FuelName(pct)} {pct}%", _run == RunMode.Training && Training.GradeOf(pct) is FuelGrade jg ? FuelGrades.CardLine((int)jg) : Training.Joke(pct), 2f, pct < 100 ? Hud.Red : pct == 100 ? Hud.Gold : Hud.Green);
        if (Training.Hero(pct) && !_heroNodded)
        {
            _heroNodded = true;
            _kgb.Say("ГЕРОЙ ТРУДА!", approve: true, duration: 4f);    // hero of labour: the supervisor nods
        }
    }

    void StartRacing()
    {
        if (_radioAt > 0) { _carRadio.Select(_radioAt - 1); _radioAt = -1; }
        _state = State.Racing;
        _car.Neutral = false;     // the driver's clutch stays held until they release it
        if (InComp) { CompGo(); return; }      // SOCIALIST COMPETITION: no timer, no tape, no records (RaceScene.Comp.cs)
        if (_launchKmh > 0) _car.Vel = _car.Forward * (_launchKmh / 3.6f);
        _timer.Start(keepLaps: _norms.Enabled && _runClock > 0);    // a restart request: the run goes on
        if (_falseStart)
        {
            _timer.Void();
            int startMetre = _track.NearestCenter(new Vector2(_car.Pos.X, _car.Pos.Z), out _);
            if (startMetre < _track.Center.Length / 2) _timer.PutAt(startMetre);
            _hud.Alert(FalseStartAlert, "COMPLETE THIS LAP TO TRY AGAIN", 4f, Hud.Red, urgent: true);
        }
        _lapClock = 0;
        LapFuelsReset();
        _lapPad = false;
        _lapBoost = _boostLeft > 0;
        _rec.Clear();
        TapeBegin();
        _rec.Record(0, _car, 0, 0, 0, _dayNight.Active ? _dayNight.Clock : -1, damage: _carVis.Damage);
        if (_babushkaHit != 0) _babushkas?.AimCar(_car, 0, _babushkaHit / 3.6f, _babushkaDist);
        StartRevengeTests();
        StartFuelTests();
        StartDoseTests();
        if (_flipTest)
        {
            _car.Rot = new Basis(_car.Forward, MathF.PI) * _car.Rot;
            _car.Pos += Vector3.Up * 1.2f;
        }
        if (_norms.OnLastLap) _goAlert = LastLapAlert(_goAlert?.text, MedalSaves);      // (shown once the lights and the GO text are gone)
        if (InLanRace) LanStarted();
    }

    void OnLap(float time, bool record)
    {
        DayNightLap();
        DoseAtLine();
        if (InLanRace) { LanLap(time); return; }     // a LAN race never touches the records
        _kgb.LogLap(time, record);
        if (OS.HasEnvironment("LAPDBG")) GD.Print($"lap {time:F2} s, flicks {_car.Flicks}{(StakhanovRules ? $" at {_lapPeak}%" : "")}, driven with {(_lapPad ? "a pad" : "the keys")}");
        // Each run has its own records: a Stakhanov lap at any power is ranked at the highest power
        // used during it; the next lap starts from the power chosen now.
        bool fake = _fakeLap;
        if (_run == RunMode.Training) record = StakhanovFuelRecord(time, fake);      // (the Stakhanov laps race and break the best of their own fuel: RaceScene.FuelGhosts.cs)
        StakhanovSessionLap(time, _timer.LastLapRanked, false, fake);
        TapeLapReport(time, record, fake);
        if (!fake) TapeSaveSessionLap(time);
        if (record && !fake && !StakhanovRules)     // a test lap (--lap-done-at) never becomes the ghost
        {
            _best = _rec.CopyWithTime(time);
            if (!NoRecords) TapeSaveRecord(time);      // the ghost, with its world tape as a pair when one was recorded (RaceScene.Tape.cs)
            else _tapes[RecordSet] = new TapeSlot { Ghost = _best };
        }
        StakhanovFuelGhostLap(time, fake);      // RaceScene.FuelGhosts.cs
        _bestLaps[RecordSet] = _timer.BestLap;
        if (_run == RunMode.Rally && !fake && _timer.LastLapRanked && time > 0 && (_sessionBest < 0 || time < _sessionBest)) _sessionBest = time;      // (the same validity as a record lap: not void, not unranked, not a test lap)
        if (!StakhanovRules && !fake && _timer.LastLapRanked && (_sessionGhost == null || time < _sessionGhost.LapTime))
        {
            _sessionGhost = _rec.CopyWithTime(time);       // the session's best lap: the next laps race it
        }
        LapArchiveCapture(time, record && !fake ? LapKind.Record : LapKind.Normal, _timer.LastLapRanked, fake);
        if (!fake) ConcreteLapDone();
        _rec.Clear();
        TapeBegin();
        _rec.Record(0, _car, 0, 0, 0, _dayNight.Active ? _dayNight.Clock : -1, damage: _carVis.Damage);
        _lapClock = 0;
        LapFuelsReset();
        string lap = "LAP " + LapTimer.Format(time) + (StakhanovRules ? "  " + (_run == RunMode.Training ? Training.FuelShort(_lapPeak) : _lapPeak + "%") : "");
        // A top-10 lap by a human driver stops the game for the name; the autopilot is not asked.
        int rank = _timer.LastLapRanked && (!_autodrive || fake) ? _board.RankFor(time, _lapPeak) : 0;
        if (rank > 0)
            BoardLap(time, record);      // under the name given at the start (RaceScene.Name.cs)
        else if (record)
            _hud.Show(Slogans.Pick(Slogans.Record), lap, 3.5f, Hud.Gold, plain: "RECORD LAP", plainSub: lap);
        else if (!CardsOn)
            _hud.Show(Slogans.Pick(Slogans.Lap), lap, 3f, Hud.Paper, StakhanovRules ? Prio.Important : Prio.Nice, plain: "LAP DONE", plainSub: lap);   // Stakhanov: the lap time is the point
        _lapPeak = _power;
        _lapPad = false;
        _lapBoost = _boostLeft > 0;
        PlanLap(time, _timer.LastLapRanked);
        TapeLapDone();
    }

    void OnVoidLap(float time)
    {
        DayNightLap();
        DoseAtLine();
        if (InLanRace) { LanLap(time); return; }
        // A rescued or false-start lap still contains useful trailer action.
        // Keep it only in an opt-in session, never in the player's records.
        TapeSaveSessionLap(time, ranked: false);
        StakhanovSessionLap(time, false, true, _fakeLap);
        _kgb.LogLap();
        if (!CardsOn) _hud.Show("LAP NOT COUNTED", "VOID LAP " + LapTimer.Format(time), 3f, Hud.Red);
        _lapPeak = _power;
        _lapPad = false;
        _lapBoost = _boostLeft > 0;
        PlanLap(time, false);
        LapArchiveCapture(time, LapKind.Void, false, false);
        if (!_fakeLap) ConcreteLapDone();
        _rec.Clear();     // a rescued lap never becomes the ghost
        TapeBegin();
        _lapClock = 0;
        LapFuelsReset();
        if (_tapeSessionLapsDir != null) TapeLapDone();
    }

    /// <summary>Seconds on the roof before the rescue is done for the driver.</summary>
    const float AutoRescue = 5f;
    bool _roofHinted;

    /// <summary>R while racing: back onto the road, but the lap no longer counts.</summary>
    void CallMechanic()
    {
        _scRescued = true;       // the driving school's R lesson
        if (InLanRace)
        {
            // (the host counts and refuses for real; this machine counts the same asks, with the host's three-second pause, to say how many are left)
            bool pause = LanRaceClock - _lanRescueAsked < 3;
            if (!pause && !TakeRescue()) return;
            if (!pause) _lanRescueAsked = LanRaceClock;
            _net.RequestRescue();         // host retains the validated checkpoint progress
            _hud.Show("BACK ON THE ROAD", RescuesLeftText() + " - THE CLOCK KEEPS RUNNING", 2.5f, Hud.Red, plain: "BACK ON THE ROAD");
            return;
        }
        if (!TakeRescue()) return;
        Rescue(0);
        _timer.Void();
        _hud.Show("LAP VOID", "BACK ON THE ROAD" + (RescuesLeftText() is { } left ? " - " + left : ""), 2.5f, Hud.Red, Prio.Critical);
    }

    float _wrongWay;      // seconds the car has been driving the course backwards (>0) or forwards again (<0)

    /// <summary>
    /// Driving the course the wrong way round: after a moment the HUD says so, big and blinking, until
    /// the car runs the right way again for a moment. A spin or a short reverse does not count.
    /// </summary>
    void WrongWayTick(float dt)
    {
        int i = _timer.Progress;
        float along = new Vector2(_car.Vel.X, _car.Vel.Z).Dot(_track.CenterDir(i));
        if (along < -3f) _wrongWay = Math.Max(0f, _wrongWay) + dt;
        else if (along > 2f) _wrongWay = Math.Min(0f, _wrongWay) - dt;
        bool on = _hud.WrongWay ? _wrongWay > -0.8f : _wrongWay > 1.5f;
        if (on != _hud.WrongWay && OS.HasEnvironment("LAPDBG")) GD.Print($"wrong way {(on ? "ON" : "off")} at {_clock:F1} s, road metre {i}");
        _hud.WrongWay = on;
    }

    void Rescue(float penalty)
    {
        _rescue.Reset();
        // Back onto the stretch of road the car was on (followed from the lap's progress, so a
        // hairpin's other leg or a nearby stretch never steals it), a few metres back.
        int i = _timer.RescueMetre(new Vector2(_car.Pos.X, _car.Pos.Z));
        if (OS.HasEnvironment("RESCUEDBG")) GD.Print($"rescue: car at ({_car.Pos.X:F0},{_car.Pos.Z:F0}), road metre {i} (global nearest {_track.NearestCenter(new Vector2(_car.Pos.X, _car.Pos.Z), out _)}, progress {_timer.Progress})");
        i = (i - 6 + _track.Center.Length) % _track.Center.Length;
        _car.Reset(_track.CenterPos(i) + Vector3.Up * 0.7f, TrackData.YawFor(_track.CenterDir(i)));
        if (penalty > 0)
        {
            _timer.AddPenalty(penalty);
            _hud.Show(Slogans.Pick(Slogans.Flip), $"+{penalty:0} SEC", 3f, Hud.Red, plain: "ROLLED OVER", plainSub: $"+{penalty:0} SEC");
        }
    }

    // ------------------------------------------------------------ simulation

    /// <summary>
    /// One physics tick as named phases, in exactly the order the old single body ran (RaceScene.Physics.cs, RaceScene.CarControl.cs). The order is part of the world-tape contract
    /// (docs/replay-tape.md section 3: TapeTestTick, the replay branch, then the live ticks, then _rec.Record and TapeRecord) and of the world-trace baseline: do not reorder.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!PhysicsGates(delta, out float dt)) return;
        if (_droneGhostLap) { DroneGhostLapTick(dt); return; }      // (the track tour's lap flown by the bundled take: RaceScene.DroneTour.cs)
        if (Replaying) { ReplayPhysicsTick(dt); return; }
        if (InComp) { CompPhysicsTick(dt); return; }      // SOCIALIST COMPETITION: its own tick (RaceScene.Comp.cs)
        if (DoseServiceActive && _state == State.Racing) { DoseServiceStep(dt); return; }
        SelectCarControls(dt);                      // who drives the car this tick (RaceScene.CarControl.cs)
        if (!PreStepSpecials(dt)) return;           // the LAN authority takes the tick over from here
        PreStepWorldTick(dt);
        CarStepResult step = StepCar(dt);
        PostStepFeedback(dt, step);
        UpsideDownRescue();
        LapClockAndRecord(dt, step);
    }

    /// <summary>Babushka hits: a soft knock in the car; one in the lens cracks the screen.</summary>
    void BabushkaFeedback()
    {
        if (_babushkas == null) return;
        if (Replaying && _tapePlayer?.Covers("Babushkas:" + _babushkas.Name) == true) return;
        if (_babushkas.HitsThisTick > 0)
        {
            float k = Math.Clamp(_babushkas.HitSpeedThisTick / 28f, 0f, 1f);
            _snd.BodyHit(0.35f + 0.65f * k);
            _snd.Thump(0.3f + 0.4f * k);
            _snd.Impact(2f + 3f * k);
            _cam.Shake(0.15f + 0.35f * k);
            Rumb(0.4f, 0.2f + 0.4f * k, 0.12f + 0.08f * k, "babushka");
        }
        if (_babushkas.LensHitThisTick)
        {
            _snd.Thump(1f);
            _snd.Impact(6f);
            _cam.Shake(1.2f);
            Rumb(0.5f, 0.7f, 0.3f, "babushka in the lens");
            _hud.LensSplat(_babushkas.LensScarf, Babushkas.LensHold, _trackId=="bonus", _babushkas.LensSeedThisTick);
        }
    }

    /// <summary>
    /// Wooden fences: the car crashing through one, or the drunk tractorist ploughing one down
    /// within earshot.
    /// </summary>
    void FenceFeedback()
    {
        if (Replaying && _tapeWood) return;
        if (_tractor != null)
        {
            var tv = _tractor.Forward2D * _tractor.Speed;
            if (_wood.Smash(_tractor.Position2D, 1.5f, new Vector3(tv.X, 0, tv.Y)) > 0)
            {
                float d = _tractor.Position2D.DistanceTo(new Vector2(_car.Pos.X, _car.Pos.Z));
                if (d < 60f) _snd.Crack(0.5f * (1f - d / 60f) + 0.1f);
            }
        }
        if (_bus is { FencesBrokenThisTick: > 0 })
        {
            float d = _bus.Position2D.DistanceTo(new Vector2(_car.Pos.X, _car.Pos.Z));
            if (d < 60f) _snd.Crack(0.5f * (1f - d / 60f) + 0.1f);
        }
        if (_wood.CrackStrength <= 0) return;
        if (OS.HasEnvironment("FENCEDBG")) GD.Print($"fence crack {_wood.CrackStrength:F2} at {_clock:F2} s");
        _snd.Crack(_wood.CrackStrength);
        _cam.Shake(0.25f + 0.35f * _wood.CrackStrength);
        Rumb(0.25f + 0.25f * _wood.CrackStrength, 0.3f * _wood.CrackStrength, 0.1f, "fence");
        if (_state == State.Racing && _fenceCd <= 0)
        {
            _hud.Show(Slogans.Pick(Slogans.Fence), "THE CHAIRMAN WILL HEAR OF THIS", 2.5f, Hud.Red, Prio.Nice);
            _fenceCd = 10f;
        }
    }

    /// <summary>A tree or pole felled by something else (a tank, a shell): its crack, if within earshot.</summary>
    void RemoteCrack(Vector3 p)
    {
        float d = p.DistanceTo(_car.Pos);
        if (d < 80f) _snd.Crack(0.6f * (1f - d / 80f) + 0.1f);
    }

    /// <summary>Tanks push over whatever tree or pole their hull touches.</summary>
    void TankCrush()
    {
        if (_tanks == null || !_tanks.Visible) return;
        foreach (int i in _tanks.HullObstacles)
        {
            var hull = _track.Obstacles[i];
            if (_scenery.Crush(hull) > 0) RemoteCrack(new Vector3(hull.Center.X, _car.Pos.Y, hull.Center.Y));
        }
    }

    /// <summary>Trees, poles and walls the car has knocked down: the crack, the thud, a word from the Ministry.</summary>
    void SceneryFeedback()
    {
        if (_scenery.KnockedThisTick > 0 && _knockCd <= 0)
        {
            // Any figure the bumper sends flying (the militia, the officers, the workers, the men at the stop, the drunks): the same dull tump as a babushka.
            float k = Math.Clamp(_scenery.KnockSpeed / 25f, 0.1f, 1f);
            _snd.BodyHit(0.3f + 0.6f * k);
            _cam.Shake(0.1f + 0.25f * k);
            Rumb(0.3f, 0.15f + 0.3f * k, 0.1f, "knocked over");
            _knockCd = 0.2f;
        }
        _knockCd -= 1f / 60f;
        if (_scenery.ThumpStrength > 0)
        {
            if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"scenery thump {_scenery.ThumpStrength:F2} at {_clock:F2} s, car {_car.Speed * 3.6f:F0} km/h");
            _snd.Thump(_scenery.ThumpStrength);
            _cam.Shake(0.1f + 0.2f * _scenery.ThumpStrength);
            Rumb(0.3f, 0.4f * _scenery.ThumpStrength, 0.1f, "scenery thump");
        }
        if (_scenery.BrokeKind is not { } kind) return;
        if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"broke {kind} ({_scenery.CrackStrength:F2}) at {_clock:F2} s, impact {_maxImpact:F1}");
        // The contact voice already contains this fracture; keep separate sounds
        // for other scenery activity without adding a second main body hit.
        if (!(_impactBroke && _maxImpact > 3))
        {
            if (kind == "wall") _snd.Thump(0.8f);
            else _snd.Crack(_scenery.CrackStrength);
        }
        _cam.Shake(0.3f + 0.4f * _scenery.CrackStrength);
        if (_state == State.Racing && _breakCd <= 0)
        {
            string[] words = kind switch { "pole" => Slogans.PoleDown, "wall" => Slogans.WallDown, "birch" => Slogans.BirchDown, _ => Slogans.TreeDown };
            _hud.Show(Slogans.Pick(words), null, 2.5f, Hud.Red, Prio.Nice);
            _breakCd = 8f;
            _crashCd = Math.Max(_crashCd, 4f);   // not the generic crash line on top
        }
    }

    /// <summary>
    /// The record lap only stores how hard each hit was, not where: a rolled car takes it on the
    /// roof, otherwise the end it was driving with.
    /// </summary>
    void ReplayDamage(float impact)
    {
        if (impact <= 0 || _carVis.Damage == null) return;
        if (_car.Up.Y < 0.3f) _carVis.Damage.Hit(impact, new Vector3(0, 0.9f, -0.2f), Vector3.Down, _car, _fx);
        else if (_car.ForwardSpeed >= 0) _carVis.Damage.Hit(impact, new Vector3(0, -0.05f, -2.05f), Vector3.Back, _car, _fx);
        else _carVis.Damage.Hit(impact, new Vector3(0, -0.05f, 2.05f), Vector3.Forward, _car, _fx);
    }

    /// <summary>
    /// Test (--crash): puts the car 40 m north of the nearest stone wall (or --crash-target: pole,
    /// tree, sapling: 60 m out, 30 m with --launch, from any side) with a clear run-up, facing it,
    /// so the crushed front and windscreen (or what breaks) show.
    /// </summary>
    void AimAtObstacle()
    {
        bool wall = _crashKind == "wall";
        float runUp = wall ? 40f : _launchKmh > 0 ? 30f : 60f;
        float breakAt = _crashKind switch { "pole" => Breakables.PoleBreak, "tree" => Breakables.BigTreeBreak, "sapling" => Breakables.SmallTreeBreak, _ => Breakables.WallBreak };
        var start = new Vector2(_car.Pos.X, _car.Pos.Z);
        Obstacle? best = null;
        Vector2 bestDir = Vector2.Zero;
        foreach (var o in _track.Obstacles)
        {
            if (o.BreakAt != breakAt || o.Velocity != Vector2.Zero) continue;
            if (wall && Math.Abs(o.Radius - 0.45f) > 0.01f) continue;       // stone walls: low, the car stays in view
            if (best is { } b && b.Center.DistanceTo(start) <= o.Center.DistanceTo(start)) continue;
            // The classic wall test from the north only; the rest from whichever side is clear, north first.
            for (int k = 0; k < (wall ? 1 : 8); k++)
            {
                float ang = k * MathF.PI / 4f;
                var dir = new Vector2(MathF.Sin(ang), MathF.Cos(ang));      // travel direction, (0, 1) = south
                Vector2 from = o.Center - dir * runUp, to = o.Center - dir * (o.Radius + 2.5f);
                bool clear = from.X > 10 && from.Y > 10 && from.X < _track.WorldSize - 10 && from.Y < _track.WorldSize - 10;
                for (float d = 0; clear && d < runUp - 2f; d += 2f)
                {
                    Vector2 p = from + dir * d, p2 = p + dir * 2f;
                    clear = _track.Sample(p.X, p.Y).Surface is not (SurfaceType.Field or SurfaceType.Mud or SurfaceType.Puddle or SurfaceType.Pothole or SurfaceType.Water or SurfaceType.Shallow)
                        && (wall || Math.Abs(_track.MeshHeight(p2.X, p2.Y) - _track.MeshHeight(p.X, p.Y)) < 0.25f);   // no ditch or bank on the way
                }
                foreach (var q in _track.Obstacles)
                {
                    if (!clear) break;
                    Vector2 ab = to - from;
                    float t = Math.Clamp((q.Center - from).Dot(ab) / ab.LengthSquared(), 0f, 1f);
                    // Keep well clear of roofs and trees too, so the camera sees the car.
                    if (q.Center.DistanceTo(o.Center) > 3f && q.Center.DistanceTo(from + ab * t) < q.Radius + (wall ? 5f : 2f)) clear = false;
                }
                foreach (var run in _track.Fences)                                // no fence in the way either
                    foreach (var fp in run.Points)
                    {
                        if (!clear || wall) break;
                        Vector2 ab = to - from, q2 = new(fp.X, fp.Z);
                        float t = Math.Clamp((q2 - from).Dot(ab) / ab.LengthSquared(), 0f, 1f);
                        if (q2.DistanceTo(from + ab * t) < 3f) clear = false;
                    }
                if (clear) { best = o; bestDir = dir; break; }
            }
        }
        if (best is not { } target) return;
        Vector2 at = target.Center - bestDir * runUp;
        _crashTarget = target.Center;
        _car.Reset(new Vector3(at.X, _track.MeshHeight(at.X, at.Y) + 0.7f, at.Y), TrackData.YawFor(bestDir));
        if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"crash test: {_crashKind} r {target.Radius:F2} at {target.Center}, from {at}");
    }

    /// <summary>Test (--babushka-hit): cruise at the test speed, steering at babushka 0 until 60 m out (before she can hear a horn), then straight on.</summary>
    void BabushkaCruise()
    {
        float steer = 0;
        if (_babushkas != null)
        {
            Vector2 to = _babushkas.WalkerPosition(0) - new Vector2(_car.Pos.X, _car.Pos.Z);
            if (to.Length() > 60f) steer = Math.Clamp(new Vector2(_car.Forward.X, _car.Forward.Z).AngleTo(to) * 2f, -1f, 1f);
        }
        _car.SetControls(_car.ForwardSpeed * 3.6f < Math.Abs(_babushkaHit), false, steer, false);
    }

    /// <summary>Test (--crash): flat out at the target, back off after each hit (or break) and ram it again.</summary>
    void CrashDrive(float dt)
    {
        _crashBack -= dt;
        if ((_maxImpact > 4f || _scenery.BrokeKind != null) && _crashBack <= 0) { _crashBack = 1.6f; _crashRams--; }
        Vector2 to = _crashTarget - new Vector2(_car.Pos.X, _car.Pos.Z);
        var fwd = new Vector2(_car.Forward.X, _car.Forward.Z);
        float steer = Math.Clamp(fwd.AngleTo(to) * 2f, -1f, 1f);
        if (_crashRams <= 0) _car.SetControls(false, _car.ForwardSpeed > 1.5f, 0f, true);
        else if (_crashBack > 0) _car.SetControls(false, true, 0f, false);
        else _car.SetControls(_crashKmh <= 0 || _car.ForwardSpeed * 3.6f < _crashKmh, false, steer, false);
    }

    /// <summary>Potholes, slab joints and crashes: thumps, bangs and camera jolts.</summary>
    float _bankThumpCd;

    /// <summary>
    /// In a snow bank: powder sprays off the bank side as long as the car ploughs, a burst and a
    /// soft thump when it runs in (the dents and the shake come from a hard hit's impact share).
    /// </summary>
    void SnowbankFeedback()
    {
        float hit = _car.SnowbankHit, plough = _car.SnowbankPlough;
        SiberiaBankFeedback(plough);
        _car.SnowbankHit = _car.SnowbankPlough = 0;
        float dt = (float)GetPhysicsProcessDeltaTime();
        _bankThumpCd -= dt;
        if (plough > 0.3f)
        {
            Vector3 away = _car.SnowbankPoint - _car.Pos;
            away.Y = 0;
            _fx.SnowSpray(_car.SnowbankPoint, plough, _car.Vel, away.LengthSquared() > 1e-4f ? away.Normalized() : Vector3.Zero, dt);
        }
        if (hit < 1.5f || _bankThumpCd > 0) return;
        _bankThumpCd = 0.35f;
        _fx.SnowPuff(_car.SnowbankPoint, hit, _car.Vel);
        _snd.Thump(Math.Clamp(0.2f + hit * 0.05f, 0f, 0.8f));
    }

    float _knockCd;
    bool _landedNow;
    float _landCd, _fallBefore;

    /// <summary>
    /// The car comes down after a jump (live: the air time before it met the ground, and the spike in the springs): the mass should be felt. A deep boom
    /// and the body's crunch, the camera slammed, the pad's weight, a ring of dust or snow and clods thrown up from the wheels.
    /// </summary>
    void LandingFeedback(float suspHit)
    {
        // A real jump only: racing (not the start's countdown, a rescue or a placement), a good second in the air and coming down fast. The straight's bumps are
        // a few tenths of a second and a few m/s.
        if (_state != State.Racing || _rescue.Active) return;
        if (!(_airBefore > 0.6f && _car.AirTime == 0f && _fallBefore > 3f)) return;
        float kAir = Math.Clamp((_airBefore - 0.6f) / 1.0f, 0f, 1f), kSus = Math.Clamp((suspHit - 3f) / 10f, 0f, 1f);
        float k = Math.Max(kAir, kSus);
        if (OS.HasEnvironment("LANDDBG")) GD.Print($"landing: air {_airBefore:F2} s, fall {_fallBefore:F1} m/s, spring spike {suspHit:F2}, strength {k:F2}, {_car.Speed * 3.6f:F0} km/h");
        Landed(k);
    }

    /// <summary>The landing's sound, camera, dust and pad, once.</summary>
    void Landed(float k)
    {
        if (_landCd > 0 || k <= 0.05f) return;
        _landCd = 0.5f; _landedNow = true;
        _snd.Landing(k);
        _cam.Shake(0.35f + 0.65f * k);
        _fx.Landing(_car, k);
    }

    void HitFeedback(float dt, float pothole, float suspHit)
    {
        _thumpCd -= dt;
        _landCd -= dt;
        if (pothole > 0f)
        {
            // Pothole: a deep thump with a rattle from the Pyatyorka's front end, camera jolts.
            _snd.Thump(Math.Clamp(0.5f + pothole * 0.4f, 0f, 1f));
            _snd.Impact(2f + pothole * 4f);
            _cam.Shake(Math.Min(0.8f, 0.15f + pothole * 0.3f));
            Rumb(Math.Min(0.8f, 0.35f + pothole * 0.3f), Math.Min(0.4f, pothole * 0.15f), 0.1f, $"pothole {pothole:F2}");
            _thumpCd = 0.1f;
        }
        else if (Replaying && !_landedNow && suspHit >= 8f && _landCd <= 0f)
        {
            // A ghost's replay has no air time of its own: only a very hard spike in the springs is a landing (the bumps of the road are far below it).
            Landed(Math.Clamp((suspHit - 8f) / 10f + 0.2f, 0.2f, 1f));
        }
        else if (suspHit > 0f && _thumpCd <= 0f)
        {
            // Slab joints and small bumps: just a muffled tump through the springs.
            _snd.Thump(Math.Clamp(0.15f + suspHit * 0.12f, 0f, 0.45f));
            Rumb(Math.Clamp(0.12f + suspHit * 0.06f, 0f, 0.3f), 0f, 0.05f, $"bump {suspHit:F2}");
            _thumpCd = 0.09f;
        }

        if (_maxImpact > 3f)
        {
            var response = CollisionResponse.Of(_maxImpact, _params.Mass);
            _collisionQuiet = Math.Max(_collisionQuiet, response.Duration + .15f);
            _snd.ClearDrivetrain(); _snd.ClearBackfire();
            _snd.Collision(_maxImpact, _params.Mass, _impactMaterial, _impactBroke);
            if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"feedback: collision {_maxImpact:F2} m/s at {(Replaying ? _replayClock : _raceClock):F3}");
            if (!ViewerMode) AudioMix.Duck(AudioMix.Diesel, 2f + 5f * response.Weight, response.Duration);      // (a viewer must not duck the shared buses)
            if (!ViewerMode && !Replaying && _state == State.Racing) _carRadio.ImpactDuck(response.Weight);
            _cam.Collision(_maxImpact, _params.Mass, _car.Pos);
            float k = response.Weight;
            Rumb(0.3f + 0.4f * k, 0.25f + 0.75f * k, 0.1f + 0.25f * k, $"crash {_maxImpact:F1} m/s");
        }
    }

    /// <summary>
    /// Lifting off at high revs makes the tuned Pyatyorka crackle: 2-5 bangs with a flame and a
    /// small camera jolt each. Also works while revving on the start line.
    /// </summary>
    ulong _heardPowerUpshifts;

    void ClearCarFeedback()
    {
        _snd.ClearCollision(); _cam.ClearCollision(); _snd.ClearDrivetrain(); _snd.ClearBackfire();
        _collisionQuiet = 0; _pops = 0; _popTimer = 0; _prevThrottle = 0; _popArmed = false; _antiLagWas = false;
        _heardPowerUpshifts = _car?.PowerUpshifts ?? 0;
    }

    void UpdateBackfire(float dt)
    {
        float throttle = _car.Throttle, rpm = _car.Rpm;
        _collisionQuiet = Math.Max(0, _collisionQuiet - dt);
        if (_collisionQuiet > 0)
        {
            if (OS.HasEnvironment("DAMAGEDBG") && (_pops > 0 || _prevThrottle > .6f && throttle < .1f))
                GD.Print($"feedback: suppress exhaust burst during collision recovery at {(Replaying ? _replayClock : _raceClock):F3}");
            // A crash can throw the driver off the throttle at high revs. Do not
            // misread that recovery as an intentional 2–5-shot exhaust burst.
            _pops = 0; _popTimer = 0; _prevThrottle = throttle; _popArmed = false;
            _heardPowerUpshifts = _car.PowerUpshifts;
            return;
        }

        if (_heardPowerUpshifts != _car.PowerUpshifts)
        {
            _heardPowerUpshifts = _car.PowerUpshifts;
            if (!Replaying && _state == State.Racing && !InSchool)
            {
                float shiftStrength = _car.PowerUpshiftStrength;
                _snd.PowerShift(shiftStrength);
                _fx.ExhaustFlame(_car, shiftStrength * 0.7f, FuelGrades.PipeXs(EngineFuel));
                _cam.Shake(0.1f * shiftStrength);
            }
        }

        // Armed by a firm pedal at high revs, fired when the pedal comes off, however slowly (a metered lift or the engine brake): the old "0.6 to 0.1 in one tick" missed most of them.
        if (throttle > 0.6f && rpm > _params.Redline * 0.35f) _popArmed = true;      // (a share of the redline: the diesel and the tall gears reach 3200 only very fast)
        if (_popArmed && throttle < 0.3f)
        {
            _popArmed = false;
            if (rpm > _params.Redline * 0.3f && _pops == 0) PopBurst(rpm);
        }
        _prevThrottle = throttle;

        // The Sputnik's anti-lag: with the pedal up and the turbo still spinning or the revs high, the pipe keeps crackling, small bangs, now and then a bigger one with a flame.
        bool antiLag = AntiLagActive(throttle, rpm) && _pops == 0;
        bool replayed = Replaying || ViewerMode;
        if (antiLag)
        {
            // A replay's crackle is the same every time: it starts at the beginning of the beat and draws from a generator seeded by the replay's clock at that moment.
            if (!_antiLagWas && replayed) { SeedReplayBackfire(2); _antiLagBeat = 0; }
            var rng = BackfireRng;
            _antiLagTimer -= dt;
            if (_antiLagTimer <= 0)
            {
                float load = Math.Clamp((rpm / _params.Redline - 0.4f) / 0.5f, 0f, 1f);
                _antiLagBeat = (_antiLagBeat + 1) % 5;      // the five-cylinder's beat: four quick ones and a longer breath
                bool big = rng.Randf() < (_antiLagBeat == 4 ? 0.5f : 0.08f);
                float s = Math.Clamp(0.3f + 0.4f * load * rng.RandfRange(0.5f, 1f), 0.3f, 0.7f);
                if (big) { _snd.Explosion(0.55f + 0.25f * load); _fx?.ExhaustFlame(_car, 1f, FuelGrades.PipeXs(EngineFuel)); if (!replayed) _cam?.Shake(0.05f * load); }      // (a replay's camera is not shaken by it)
                else { _snd.Bang(s); if (rng.Randf() < 0.5f) _fx?.ExhaustFlame(_car, 0.5f, FuelGrades.PipeXs(EngineFuel)); }
                _antiLagTimer = AntiLagPattern.Gap(_antiLagBeat, load, rng.RandfRange(0.85f, 1.15f));
            }
        }
        else _antiLagTimer = 0.05f;
        _antiLagWas = antiLag;

        if (_pops <= 0) { _popBoom = false; return; }
        if (throttle > 0.5f) { _pops = 0; _popBoom = false; return; }
        _popTimer -= dt;
        if (_popTimer > 0) return;
        var popRng = BackfireRng;
        float strength = _popStrength * popRng.RandfRange(0.6f, 1f);
        if (_popBoom) _snd.Explosion(strength); else _snd.Bang(strength);
        if (_popBoom) { _fx?.ExhaustFlame(_car, 1f, FuelGrades.PipeXs(EngineFuel)); _cam?.Shake(0.12f * strength); }
        if (_pops == 1) _popBoom = false;
        if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"feedback: exhaust pop at {(Replaying ? _replayClock : _raceClock):F3}");
        _cam?.Shake(0.06f * strength);
        _fx?.ExhaustFlame(_car, strength, FuelGrades.PipeXs(EngineFuel));
        _pops--;
        _popTimer = popRng.RandfRange(0.06f, 0.22f);
    }

    bool SputnikOverrun(float throttle, float rpm) =>
        EngineFuel == FuelGrade.Sputnik && _collisionQuiet <= 0 && throttle < 0.15f && rpm > _params.Redline * 0.4f;

    bool AntiLagActive(float throttle, float rpm) =>
        (Replaying || ViewerMode || _state == State.Racing || CarTourActive) && SputnikOverrun(throttle, rpm);

    /// <summary>The generator of the exhaust's bangs: the scene's own in live play (its draws are what they always were), a generator of the replay's own in a replay and the viewer.</summary>
    /// <summary>The engine's held whistle (the sound's AntiLag): the anti-lag's own rule, never in a pause.</summary>
    bool AntiLagWhistle(bool paused) => !paused && AntiLagActive(_car.Throttle, _car.Rpm);

    RandomNumberGenerator BackfireRng => Replaying || ViewerMode ? _replayBackfireRng : _rng;
    readonly RandomNumberGenerator _replayBackfireRng = new();
    bool _antiLagWas;

    /// <summary>Seeds the replay's generator from the replay's clock (to the millisecond) and a salt for the kind of burst: a physics tick is fixed, so the same replay gives the same seed every time it plays.</summary>
    void SeedReplayBackfire(int salt) => _replayBackfireRng.Seed = unchecked((ulong)(long)MathF.Round(_replayClock * 1000f) * 0x9E3779B97F4A7C15UL ^ (ulong)salt * 0xC2B2AE3D27D4EB4FUL);

    bool _popArmed;
    float _antiLagTimer;
    int _antiLagBeat;

    /// <summary>The SPUTNIK's wastegate: a puff of white from the thin pipe beside the fat one, as the throttle is lifted with the turbo spinning (the blow-off's sound is the engine's).</summary>
    void WastegatePuff()
    {
        float boost = Math.Clamp(_car.Boost, 0f, 1f);
        if (boost < 0.2f) return;
        Vector3 tip = _car.Pos + _car.Rot * new Vector3(0.60f, -0.30f, 2.02f);
        for (int i = 0; i < 4; i++)
            _fx?.Smoke(tip, _car.Vel * 0.6f + _car.Rot * new Vector3(_rng.RandfRange(-0.3f, 0.5f), _rng.RandfRange(0.2f, 0.6f), _rng.RandfRange(2.5f, 4.5f)),
                new Color(0.9f, 0.92f, 0.95f), 0.5f + 0.3f * boost, 0.12f, 0.8f + 0.5f * boost, _rng.RandfRange(0.35f, 0.6f));
    }
    void PopBurst(float rpm)
    {
        if (EngineFuel == FuelGrade.Sputnik) WastegatePuff();
        // On a full lift, let Sputnik's anti-lag supply the exhaust crackle instead of queuing an explosion burst ahead of it.
        if (AntiLagActive(0f, rpm)) return;
        if (Replaying || ViewerMode) SeedReplayBackfire(1);      // (a replay's pops are the same every time: seeded by the replay's clock at the lift)
        var rng = BackfireRng;
        _pops = rng.RandiRange(2, 5);
        _popTimer = rng.RandfRange(0.03f, 0.12f);
        _popStrength = Math.Clamp(rpm / (_params.Redline * 0.93f), 0.5f, 1f);
        if ((EngineFuel == FuelGrade.Rocket && _car.Boost > 0.2f) || (EngineFuel == FuelGrade.Sputnik && _car.TurboGain > 0f)) { _pops += 2; _popStrength = 1f; _popBoom = true; }      // (the Sputnik's lift always detonates again: the owner's order of 2026-11-27)
    }
    float _popStrength = 1f;
    bool _popBoom;      // this burst is the rocket fuel's: every pop an explosion

    void OnShell(Vector3 p, float distToCar)
    {
        if(LanWorldHit(p,0)) return;
        if (OS.HasEnvironment("TANKDBG")) GD.Print($"shell lands at {_clock:F2} s");
        if (_scenery.Blast(p, Breakables.ShellReach) > 0) RemoteCrack(p);
        if (_shellTree is Vector2 st && _shotAt > 1e8f)
        {
            GD.Print($"shell-tree: shell landed {new Vector2(p.X, p.Z).DistanceTo(st):F1} m from the tree at {_clock:F2} s");
            _shotAt = _clock + 3f;
        }
        if (_shotOnShell && _followTank && _tanks?.FirstTank is Vector2 ft && new Vector2(p.X, p.Z).DistanceTo(ft) < 35f)
        {
            _shotAt = _clock + 0.12f;
            _shotOnShell = false;
        }
        float d = p.DistanceTo(_car.Pos);
        if (d < 60f) _cam.Shake(Math.Clamp(1.2f - d / 50f, 0.15f, 1.2f));
        if (d < 45f) Rumb(0.35f * (1f - d / 45f), 0.9f * MathF.Pow(1f - d / 45f, 1.5f), 0.15f + 0.2f * (1f - d / 45f), $"shell {d:F0} m");
        if (_state != State.Racing) return;
        if (distToCar < 12f)
        {
            _car.Blast(p, 1f);
            if (distToCar <= EngineHealth.ShellLethal) DestroyCar(p, "TANK SHELL");
            else
            {
                HealthChanged(_health.Damage(EngineHealth.ShellDamage(distToCar), "shell", distToCar));
                // The shell has landed and the car is still there: a reaction to the near miss, not "INCOMING!" after the hit (the owner's order of 2026-11-21). No warning ahead of it: the tank's aim at the car is not reliable
                // enough to announce.
                if (_incomingCd <= 0 && _state == State.Racing && _hud.Show("THAT WAS CLOSE!", distToCar < 5f ? "FRIENDLY FIRE, TOVARISH" : "ACCURACY: ACCORDING TO PLAN", 2f, Hud.Red, Prio.Important, urgent: true, plain: "SHELL NEAR MISS!")) _incomingCd = 6f;
            }
        }
    }

    void ShowHindWarning(Vector3 p)
    {
        AddChild(new ExerciseWarningSound {Position=p});
        // Only when the car is where the run is aimed (the target is the middle of the impact line): not for a Hind that attacks the far end of the range. Once per run.
        if(_state==State.Racing && p.DistanceTo(_car.Pos)<130 && _clock - _hindInboundAt > 25f && _hud.Show("HIND: INBOUND","AMBER LIGHTS MARK THE FIRING LINE",3,Hud.Gold,Prio.Important,urgent:true))
            _hindInboundAt = _clock;
    }

    void OnHindWarning(Vector3 p)
    {
        if(InLanRace && _net.IsHost) _net.SendEffect(p,4);
        ShowHindWarning(p);
    }

    void TankBlastFeel(Vector3 muzzle)
    {
        if(_state!=State.Racing) return;
        float distance=muzzle.DistanceTo(_car.Pos);
        // The shot is felt far out and hits like a wall close in: a camera slam, a white-out and a ringing in the ears.
        if(distance<150) _cam.Shake(2.4f*MathF.Pow(1-distance/150,1.3f));
        if(distance<75) _cam.Blast(MathF.Pow(1-distance/75,1.2f));
        if(distance<120) Rumb(.6f+.4f*(1-distance/120),1f*(1-distance/120)+.15f,.25f+.4f*(1-distance/120),"tank muzzle blast");
        if(distance<50)
        {
            float k=1-distance/50;
            AddChild(new CCCPRacing.UI.BlastFlash {Strength=.6f*k});
            AddChild(new EarRingSound {Level=k});
        }
        if(distance<110)
        {
            float strength=1-distance/110;
            if (!ViewerMode)
            {
                AudioMix.Duck(AudioMix.Engine,14*strength,.9f);
                AudioMix.Duck(AudioMix.Diesel,10*strength,.9f);
                if (!Replaying && _state == State.Racing) _carRadio.ImpactDuck(strength);
            }
        }
    }

    void HindStrikeFeel(Vector3 p)
    {
        if(_state!=State.Racing) return;
        float distance=ProjectileHits.Distance(_car,p);
        if (distance < 32) _cam.Shake(.24f * MathF.Pow(1-distance/32,1.4f));
        if (distance < 18) Rumb(.08f,.3f*(1-distance/18),.06f,"Hind cannon strike");
    }

    void OnHindCannon(Vector3 p)
    {
        HindStrikeFeel(p);
        if(LanWorldHit(p,3)) return;
        if (_state != State.Racing) return;
        if(_scenery.Blast(p,1.2f)>0) RemoteCrack(p);
        float distance = ProjectileHits.Distance(_car,p);
        float damage=EngineHealth.CannonDamage(distance);
        if(damage<=0) return;
        _carVis.Damage?.Hit(10f,_car.Rot.Transposed()*(p-_car.Pos),(_car.Pos-p).Normalized(),_car,_fx);
        if(damage>=1) DestroyCar(p,"MI-24");
        else HealthChanged(_health.Damage(damage,"MI-24 cannon",distance));
    }

    void OnJetCrash(Vector3 p)
    {
        if(LanWorldHit(p,1)) return;
        if (OS.HasEnvironment("JETDBG")) GD.Print($"Balalaika crash at {_clock:F1} s, ({p.X:F0},{p.Z:F0})");
        if (_scenery.Blast(p, Breakables.BlastReach) > 0) RemoteCrack(p);
        float d = p.DistanceTo(_car.Pos);
        if (d < 160f) _cam.Shake(Math.Clamp(2.2f - d / 70f, 0.3f, 2f));
        if (d < 130f) Rumb(0.3f * (1f - d / 130f), 0.9f * (1f - d / 130f), 0.35f, $"jet crash {d:F0} m");
        if (_state == State.Racing && d <= EngineHealth.JetLethal) DestroyCar(p, _trackId == "bonus" ? "MI-24" : "MIK-21");
        else if (_state == State.Racing) HealthChanged(_health.Damage(EngineHealth.JetDamage(d), "jet", d));
    }

    /// <summary>Test: flat out on full lock as a missile closes in: towards running square across
    /// its path, or, already crossing it, hard away from the side it comes from.</summary>
    void MissileEvade()
    {
        foreach (var m in _jets.Missiles)
        {
            if (!m.Alive || _car.Pos.DistanceTo(m.Pos) > m.Vel.Length() * _missileEvade) continue;
            Vector2 fwd = new Vector2(_car.Forward.X, _car.Forward.Z).Normalized(), right = new Vector2(_car.Right.X, _car.Right.Z).Normalized();
            Vector2 across = new Vector2(-m.Vel.Z, m.Vel.X).Normalized();
            if (across.Dot(fwd) < 0) across = -across;                   // whichever perpendicular is nearer the nose
            float err = MathF.Atan2(across.Dot(right), across.Dot(fwd));
            float away = right.Dot(new Vector2(m.Pos.X - _car.Pos.X, m.Pos.Z - _car.Pos.Z)) > 0 ? -1f : 1f;
            _car.SetControls(true, false, Math.Abs(err) > 0.3f ? Math.Sign(err) : away, false);
            return;
        }
    }

    /// <summary>A Balalaika's missile went off: shake, and throw the car about if it was close.</summary>
    void OnMissile(Vector3 p, float distToTarget)
    {
        if(LanWorldHit(p,2)) return;
        if (_scenery.Blast(p, Breakables.BlastReach) > 0) RemoteCrack(p);
        float d = p.DistanceTo(_car.Pos);
        if (OS.HasEnvironment("MISSILEDBG")) GD.Print($"missile boom at {_clock:F2} s, {d:F1} m from the car, car {_car.Vel.Length() * 3.6f:F0} km/h");
        if (d < 90f) _cam.Shake(Math.Clamp(1.8f - d / 45f, 0.2f, 1.8f));
        if (d < 60f) Rumb(0.35f * (1f - d / 60f), MathF.Pow(1f - d / 60f, 1.5f), 0.2f + 0.25f * (1f - d / 60f), $"missile {d:F0} m");
        if (_state != State.Racing) return;
        if (d < 12f) _car.Blast(p, 1.5f);
        MissileHitsCar(p, distToTarget, d);
    }

    /// <summary>The bus's news (ditch, fire, spare bus), only while you are racing.</summary>
    void BusComment(string title, string sub, Color color)
    {
        if (_state == State.Racing && !PlanHasCar && !FateHasCar && !FuelHasCar) _hud.Show(title, sub, 3f, color, Prio.Nice);
    }

    const float BusHeatRange = 4f, BusHeatDamage = 0.025f;   // m from the burning bus; health per second right beside it

    /// <summary>Test (--bus-heat): the car parked beside the burning bus.</summary>
    void ParkByFire()
    {
        Vector2 cp = new(_car.Pos.X, _car.Pos.Z);
        _bus.FireDistance(cp, out Vector2 hot);
        Vector2 away = (cp - hot).Normalized();
        Vector2 p = hot + away * 2f;
        _car.Reset(new Vector3(p.X, _track.MeshHeight(p.X, p.Y) + 0.55f, p.Y), TrackData.YawFor(new Vector2(-away.Y, away.X)));
    }

    /// <summary>Too close to the burning bus: the engine suffers a little and the paint blisters now and then.</summary>
    void BusFireHeat(float dt)
    {
        if (_bus == null || _state != State.Racing || FateHasCar) return;
        float d = _bus.FireDistance(new Vector2(_car.Pos.X, _car.Pos.Z), out Vector2 hot);
        if (d > BusHeatRange) { _busHeatDent = 1f; return; }
        HealthChanged(_health.Damage(BusHeatDamage * Math.Max(0.3f, 1f - d / BusHeatRange) * dt, "BUS FIRE"));
        if ((_busHeatDent -= dt) > 0) return;
        _busHeatDent = 2.5f;
        if (OS.HasEnvironment("BUSDBG")) GD.Print($"bus fire: the car {d:F1} m from it at {_clock:F1} s, health {_health.Health * 100:F1}%");
        Vector3 at = new(hot.X, _car.Pos.Y + 0.3f, hot.Y);
        _carVis.Damage?.Hit(5.5f, _car.Rot.Transposed() * (at - _car.Pos), (_car.Pos - at).Normalized(), _car, _fx);
    }

    /// <summary>The political officer comments on your driving.</summary>
    void Commentary(float dt)
    {
        _incomingCd -= dt;
        _fenceCd -= dt;
        _breakCd -= dt;
        _tankWarnCd -= dt;
        // The tank exercise: once per visit to the range, and only while a tank is near enough to matter (the owner's order of 2026-11-21): not every 40 s for as long as the car is somewhere inside the rectangle.
        bool tankNear = false;
        if (_tanks != null && _track.TankRange is { } rng && _car.Pos.X > rng.X0 && _car.Pos.X < rng.X1 && _car.Pos.Z > rng.Z0 && _car.Pos.Z < rng.Z1)
        {
            var hulls = new System.Collections.Generic.List<(Vector2 p, float r)>(); _tanks.HullCircles(hulls);
            Vector2 c2 = new(_car.Pos.X, _car.Pos.Z);
            foreach (var (hp, _) in hulls) if (hp.DistanceTo(c2) < 170f) { tankNear = true; break; }
        }
        if (_tankAreaGate.Due(tankNear, dt) && _hud.Show("TANK EXERCISE IN PROGRESS!", "ACCURACY: ACCORDING TO PLAN", 2.5f, Hud.Gold, Prio.Important, urgent: true, plain: "TANK EXERCISE IN PROGRESS!")) _tankAreaGate.Spend();

        _jetWarnCd -= dt;
        bool onBusyRunway = (_jets?.RunwayBusyAt(new Vector2(_car.Pos.X, _car.Pos.Z)) ?? false) || (_hinds?.RunwayBusyAt(new Vector2(_car.Pos.X, _car.Pos.Z)) ?? false);
        if (_runwayGate.Due(onBusyRunway, dt) && _hud.Show(_hinds != null ? "MI-24 HIND TAKING OFF!" : "MIK TAKING OFF!", "CLEAR THE RUNWAY, TOVARISH", 2.5f, Hud.Red, Prio.Critical, urgent: true)) _runwayGate.Spend();      // (once per time on the runway, again at the next)

        _drunkCd -= dt;
        if (_drunks is { HitThisTick: true } && _drunkCd <= 0)
        {
            _drunkCd = 6f;
        }
        if (_bus != null)
        {
            _busWarnCd -= dt;
            _busHitCd -= dt;
            Vector2 cp = new(_car.Pos.X, _car.Pos.Z);
            float bd = _bus.Position2D.DistanceTo(cp);
            bool headOn = (cp - _bus.Position2D).Dot(_bus.Forward2D) > 0 && _car.Vel.Dot(new Vector3(_bus.Forward2D.X, 0, _bus.Forward2D.Y)) < -3f;
            if (bd < 6f && _maxImpact > 2f && _busHitCd <= 0)
            {
                _busHitCd = 8f;
                _busWarnCd = 20f;
            }
            // The Ilyich bus (the owner's order of 2026-11-21): up to 85 m from the nose (100 until 2026-11-23, a little too early), inside a 120 degree cone along the road's own direction, coming towards the car on the stretch of road ahead and in view (not across a
            // bend, behind a crest or a building). Once per encounter; the next one after it has passed.
            Vector2 carHeading = new(-_car.Rot.Z.X, -_car.Rot.Z.Z);
            if (carHeading.LengthSquared() < 1e-4f) carHeading = Vector2.Down;
            carHeading = carHeading.Normalized();
            var busV = RoadWarnings.Ahead(_track, _car.Pos, carHeading, _bus.Position2D, _bus.Forward2D, RoadWarnings.BusRange, RoadWarnings.BusHalfAngle, true, RoadWarnings.BusProbes, _bus.Position2D, 6f);
            bool oncoming = busV.Ahead && _bus.Forward2D.Dot(RoadWarnings.RoadForward(_track, cp, carHeading, out _)) < -0.3f;
            if (RoadWarnDbg && (_roadWarnLog -= dt) <= 0f && bd < 130f) { _roadWarnLog = 1f; GD.Print($"roadwarn bus t={_clock:F1} car ({_car.Pos.X:F0},{_car.Pos.Z:F0}) {_car.Speed * 3.6f:F0} km/h, bus ({_bus.Position2D.X:F0},{_bus.Position2D.Y:F0}) {bd:F0} m: {busV}, oncoming {oncoming}"); }
            if (_busGate.Due(oncoming, dt) && !(bd < 6f && _maxImpact > 2f))
            {
                if (RoadWarnDbg) GD.Print($"roadwarn bus WARN t={_clock:F1} car ({_car.Pos.X:F0},{_car.Pos.Z:F0}) bus ({_bus.Position2D.X:F0},{_bus.Position2D.Y:F0}) {busV}");
                if (_hud.Show("BUS! KEEP RIGHT, TOVARISH!", "IT RUNS AGAINST THE RACE", 2.5f, Hud.Gold, Prio.Critical, urgent: true, plain: "BUS! KEEP RIGHT", plainSub: "IT RUNS AGAINST THE RACE")) _busGate.Spend();
            }
        }

        _kozlik?.Commentary(dt, _car, _hud);

        if (_babushkas is { HitsThisTick: > 0 } b)
        {
            _hud.Show(_trackId=="bonus"?"TROOPER DOWN!":Slogans.Pick(Babushkas.HitSlogans), _trackId=="bonus"?"HE WILL REPORT TO THE COMMANDER":"SHE WILL TELL THE WHOLE VILLAGE", 2.5f, Hud.Red, plain: _trackId=="bonus"?"SUPPLY TROOPER HIT":"BABUSHKA HIT");
        }
        if (_babushkas is { LensHitThisTick: true })
            _hud.Show(_trackId=="bonus"?"HE IS UNHARMED.":"SHE IS UNHARMED.", "THE CAMERA IS NOT.", 3f, Hud.Red, Prio.Nice);

        if (_tractor != null)
        {
            _tractorWarnCd -= dt;
            _tractorHitCd -= dt;
            float d = _tractor.Position2D.DistanceTo(new Vector2(_car.Pos.X, _car.Pos.Z));
            if (d < 5.5f && _maxImpact > 2f && _tractorHitCd <= 0)
            {
                _tractorHitCd = 8f;
                _tractorWarnCd = 20f;
            }
            else
            {
                // The drunk tractor: up to 50 m, a 140 degree cone along the road, the body or the plough in view; TRACTOR AHEAD! when it (or its plough) already stands on the road, TRACTOR CROSSING! when it is on its way
                // onto it and the car gets there about when it does; one that ploughs at the side says nothing. Each state once per encounter.
                Vector2 tHeading = new(-_car.Rot.Z.X, -_car.Rot.Z.Z);
                tHeading = tHeading.LengthSquared() < 1e-4f ? Vector2.Down : tHeading.Normalized();
                var tState = RoadWarnings.Tractor(_track, _car.Pos, tHeading, _car.Speed, _tractor.Position2D, _tractor.Forward2D, _tractor.Speed, _tractor.Position2D - _tractor.Forward2D * 3.5f, out _);
                if (RoadWarnDbg && (_roadWarnLogT -= dt) <= 0f && d < 90f) { _roadWarnLogT = 1f; GD.Print($"roadwarn tractor t={_clock:F1} car ({_car.Pos.X:F0},{_car.Pos.Z:F0}) {_car.Speed * 3.6f:F0} km/h, tractor ({_tractor.Position2D.X:F0},{_tractor.Position2D.Y:F0}) {d:F0} m speed {_tractor.Speed:F1}: {tState}"); }
                _tractorStateNow = tState;
                var due = _tractorGate.Due(tState, dt);
                if (due != RoadWarnings.TractorState.None)
                {
                    // A tractor on or coming onto the road is a danger like the bus: Critical, shown at once and over a less important message (a production run queued the CROSSING behind Kozlik's warning and
                    // it expired unseen: the car was past the tractor when its turn came).
                    bool shown = due == RoadWarnings.TractorState.Ahead
                        ? _hud.Show("TRACTOR AHEAD!", _tractor.Dozing ? "HE IS SLEEPING AT THE WHEEL" : "HE HAS HAD HIS 300 GRAMS", 2.5f, Hud.Gold, Prio.Critical, urgent: true, plain: "TRACTOR AHEAD!")
                        : _hud.Show("TRACTOR CROSSING!", "HE HAS HAD HIS 300 GRAMS", 2.5f, Hud.Gold, Prio.Critical, urgent: true, plain: "TRACTOR CROSSING!");
                    if (shown) _tractorGate.Given(due);
                }
            }
        }

        _grassCd -= dt; _airCd -= dt; _crashCd -= dt; _slowCd -= dt;

        if (_car.OffRoadTime <= 0f) _offRoadJokeGiven = false;      // (back on the road: the next run off it may have its joke)
        if (_car.OffRoadTime > 2.5f && !_offRoadJokeGiven && _grassCd <= 0)
        {
            bool snow = Array.Exists(_car.Wheels, w => w.Contact && w.Surface == SurfaceType.DeepSnow);
            // once per continuous run off the road, the snow's and the grass's alike (the owner's order of 2026-11-21): a new one only after the car has been back on the road
            if (_hud.Show(Slogans.Pick(snow ? Slogans.Snow : Slogans.Grass), null, 2f, Hud.Paper, Prio.Nice)) { _offRoadJokeGiven = true; _grassCd = 12f; }
            else _grassCd = 1.5f;      // (not shown now (a busy or dangerous moment): asked again in a moment, not every frame)
        }
        bool air = _car.AirTime > 0.45f;
        if (air && !_wasAirborne && _airCd <= 0)
        {
            _hud.Show(Slogans.Pick(Slogans.Air), null, 2f, Hud.Gold, Prio.Nice);
            _airCd = 8f;
        }
        _wasAirborne = air;
        if (_maxImpact > 7f && _crashCd <= 0)
        {
            _crashCd = 6f;
        }
        _slowTime = _car.Speed < 3f && !(_drunks is { MechanicUp: true })
            && !GameplayCinematicCamera.RoadForward(_track, _car.Pos).HasValue ? _slowTime + dt : 0;
        if (_slowTime > 6f && _slowCd <= 0)
        {
            // The action and what it costs in the heading, the joke below (the owner's order of 2026-11-21): the right key or button, and the lap's fate by the rules of this run (a LAN race keeps its clock and its lap).
            string key = _padMode ? "B" : "R", cost = InLanRace ? "THE CLOCK KEEPS RUNNING" : "LAP VOID";
            _hud.Show($"STUCK? PRESS {key}: {cost}", Slogans.Pick(Slogans.Slow), 2.5f, Hud.Paper, plain: $"STUCK? PRESS {key}", plainSub: cost,
                stillValid: () => _slowTime > 3f);      // (asked again when it comes off the queue: a car that has got going again is not told it is stuck)
            _slowCd = 15f;
        }
    }

    // ------------------------------------------------------------ frame

    bool _bootFrameLogged;

    public override void _Process(double delta)
    {
        if (LoadProf.On && !_bootFrameLogged && !_booting && !ViewerMode) { _bootFrameLogged = true; LoadProf.Boot("first frame after the build"); }
        StallWatch.Beat();      // (the watchdog: a main thread that goes quiet is reported with what it was doing)
        if(LanPlaybackSource!=null) {if(!_lanPlaybackExternallyDriven) {if(!LanPlaybackCheckAccess()) return;if(!_booting) {LanExportTick();LanExportUiProbe();LanPlaybackFrame((float)delta);}}return;}
        if(!ViewerMode && InstructionTrack==null) LanReplayPoll();
        if (_booting) return;
        if (InstructionTrack != null && GetParent() is SubViewport lessonViewport
            && lessonViewport.GetParent() is Viewport raceViewport)
            PixelFrame.Mirror(lessonViewport, raceViewport);      // (the window's size and VISUALS > RENDERING: the parent's framebuffer and logical size)
        float dt = (float)delta;
        if (OS.HasEnvironment("FPSDBG") && (int)(_clock / 5f) != (int)((_clock + dt) / 5f))
            GD.Print($"fps {Engine.GetFramesPerSecond():0} at {_clock + dt:F0} s, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, car ({_car.Pos.X:F0},{_car.Pos.Z:F0}) {_car.Speed * 3.6f:F0} km/h, road m {_timer.Progress}");
        _clock += dt;
        LabFrame(dt);
        if (ViewerMode) { long vt = LoadProf.On ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; ViewerFrame(dt); if (LoadProf.On && ++_viewerDiagFrames <= 12) GD.Print($"LOADPROF viewer _Process #{_viewerDiagFrames}: {(System.Diagnostics.Stopwatch.GetTimestamp() - vt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F1} ms"); return; }      // RaceScene.Viewer.cs: the camera, effects and sound of the replay only
        
        TapeMeasureFrame(dt);
        for (int i = _keyQueue.Count - 1; i >= 0; i--)
            if (_clock >= _keyQueue[i].at && !_lanKeep.OwnsInput)      // (scripted keys wait while the KEEP question is answered by its probe)
            {
                var (_, key, pressed) = _keyQueue[i];
                _keyQueue.RemoveAt(i);
                // Printable keys carry their character too, so --key-at can type a name.
                long uni = key is >= Key.A and <= Key.Z or >= Key.Key0 and <= Key.Key9 or Key.Space or Key.Minus ? (long)key : 0;
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = pressed ? uni : 0, Pressed = pressed });
            }
        PadFrame(dt);
        bool opaqueTapeScenery = _tapeShoot && _tapeSceneryOpaque;
        FadeUnder.Off = opaqueTapeScenery;
        FadeUnder.Car = _car.Pos;     // the start barn's roof goes see-through over the car
        SeeThrough.Car = _car.Pos;    // ...and a building between the camera and the car
        SeeThrough.Off = opaqueTapeScenery || (_droneTour && (_trackId != "bonus" || _droneStartT < 0));
        ArchiveAtLaunch();      // RaceScene.Files.cs: the KGB ARCHIVE before the main menu
        TrackChainTick(dt);      // (development only: RaceScene.DevHooks.cs)
        LapsRewardFrame(dt);
        PoligonDustFrame();      // RaceScene.PoligonDust.cs
        FuelUnlockFrame(dt);      // RaceScene.FuelUnlock.cs
        FuelCeremonyFrame(dt);
        SputnikCeremonyFrame(dt);
        DuckCeremonyFrame(dt);
        AfterCeremoniesFrame();      // (the cards a return from a run waits to open)
        FinaleTestFrame();      // (--finale-test, RaceScene.Story.cs)
        StoryFrame();      // (an acknowledged stamp's hold, RaceScene.Story.cs)
        BriefingFrame();      // (the rally's briefing, RaceScene.Briefing.cs)
        GalleryFrame(dt);
        HandleInput();
        if (TrackLoadingScreen.Active != null)
        {
            if(TrackLoadingScreen.Active.IsLan) {LanFrame(dt);LanHud();}
            return;
        }
        if (WaitForStartClutch())
        {
            UpdateHud();
            UpdateSound(dt);
            return;     // the world, effects and countdown wait for the driver's own clutch
        }
        SchoolFrame(dt);
        TrackPreviewFrame(dt);
        CarTourFrame(dt);
        _cam.ShakeEnabled = !PresentationActive && (!InSchool || SchoolLetsDrive);
        LanFrame(dt);
        CompFrame(dt);

        // The title's world is a faded poster, fading to colour in replay focus.
        float sat = 1f;      // (no poster filter on the title any more: the owner's order of 2026-11-23)
        if (_saturation != sat) SetSaturation(_state != State.Title ? 1f : Mathf.MoveToward(_saturation, sat, dt / 0.5f));

        if (_state == State.Countdown)
        {
            if (!_showKeys && !InLanRace && !StartRevving) _countdown -= dt;     // preparation and the key card hold the lights; LAN uses the host clock
            if (_countdown <= 0) StartRacing();
        }
        else if (_state == State.Racing && _countdown > -1f)
        {
            _countdown -= dt;
        }

        if (_tapeShoot && Replaying && TitleGhost?.HasDamage == true)
            TitleGhost.ApplyDamage(_replayClock, _carVis.Damage, _fx);
        _carVis.Sync(_car, _track);
        _carRadio.CarPos = _car.Pos;
        LastNormRadio();
        LastNormComment();
        PressureFrame(dt);      // RaceScene.NormPressure.cs
        PrepareReplayCamera();
        PrepareGameplayCamera();
        if (_followTank && _tanks?.FirstTank is Vector2 tp0)
            _cam.Follow(new Vector3(tp0.X, _track.MeshHeight(tp0.X, tp0.Y), tp0.Y), Vector3.Zero, dt * 20f);
        else if (_followJet && (_jets != null || _hinds != null))
        {
            if ((_hinds?.FirstJet ?? _jets?.FirstJet) is Vector3 mp) _lastJet = mp;
            _cam.Follow(_lastJet == Vector3.Zero ? _car.Pos : _lastJet, Vector3.Zero, dt * 20f);
        }
        else if (_followKozlik && _kozlik != null)
        {
            var up = _kozlik.Position2D;
            _cam.Follow(new Vector3(up.X, _track.MeshHeight(up.X, up.Y), up.Y), Vector3.Zero, dt * 20f);
        }
        else if (_followBus && _bus != null)
        {
            var bp = _bus.Focus2D;
            _cam.Follow(new Vector3(bp.X, _track.MeshHeight(bp.X, bp.Y), bp.Y), Vector3.Zero, dt * 20f);
        }
        else if (_lookAt is Vector2 look)
            _cam.Follow(new Vector3(look.X, _track.MeshHeight(look.X, look.Y), look.Y), Vector3.Zero, dt * 20f);
        else if (_followBabushka && _babushkas != null)
        {
            if (_angryBabushka) _babushkas.Enrage(0, 1f);
            var bp = _babushkas.WalkerPosition(0);
            _cam.Follow(new Vector3(bp.X, _track.MeshHeight(bp.X, bp.Y), bp.Y), Vector3.Zero, dt * 20f);
        }
        else if (_followSlurry && _slurry != null)
        {
            var sp = _slurry.Position2D;
            _cam.Follow(new Vector3(sp.X, _track.MeshHeight(sp.X, sp.Y), sp.Y), Vector3.Zero, dt * 20f);
        }
        else if (_followTractor && _tractor != null)
        {
            var tp = _tractor.Position2D;
            _cam.Follow(new Vector3(tp.X, _track.MeshHeight(tp.X, tp.Y), tp.Y), Vector3.Zero, dt * 20f);
        }
        else if (InComp && _state is State.Countdown or State.Racing)
            CompCamera(dt);      // the leader's car (RaceScene.Comp.cs)
        else if (LanSpectated() is { } spectated)
            _cam.FollowDrive(spectated.Puppet.Pos, spectated.Puppet.Vel, dt);      // the wrecked driver watches the others (RaceScene.RescueLimit.cs)
        else if (!SchoolCamera(dt) && !FateCamera(dt) && !PlanCamera(dt) && !ReplayCamera(dt) && !GameplayCamera(dt))
        {
            // The Party Meeting (pause) holds the view still: the frozen car keeps its last velocity, which the look-ahead would go on following, so the picture behind the menu drifted and jerked.
            if (_state != State.Paused)
            {
                CameraFeel(dt);           // RaceScene.CameraFeel.cs: speed, ground and jumps in the view
                _cam.FollowDrive(_car.Pos, _car.Vel, dt);
            }
        }
        CameraBoostProbe();      // (test hook, RaceScene.ViewerCameraBoostTest.cs)
        bool frozen = _state is State.Paused || SchoolFrozen;
        _fx.Tick(frozen ? 0f : dt, _cam.GlobalTransform.Basis, LensThin);
        LensFx(frozen ? 0f : dt);

        var raceGhost = RaceGhost;
        bool ghost = (_state is State.Racing or State.Paused) && raceGhost != null && _lapClock < raceGhost.Duration && !InLanRace && !InSchool;
        _ghostVis.Visible = ghost;
        if (ghost)
        {
            raceGhost.Apply(_lapClock, _ghostCar, frozen ? 0 : dt);
            _ghostVis.Sync(_ghostCar, _track);
        }

        UpdateHud();
        ResignTick(dt);
        DayNightFrame(dt);
        CardFrame(dt);
        WatchTick(dt);      // RaceScene.WatchLap.cs
        SpeedTrapFrame();
        UpdateSound(dt);
        AudioMix.Tick(dt);
        Screenshot();
    }

    void HandleInput()
    {
        if (CompOwns && !CompPaused) return;      // SOCIALIST COMPETITION reads the keys itself (CompRawInput), except in its Party Meeting
        // Replay focus, the leaderboard, the key card and the name entry listen to raw input only; the
        // press that ended them is swallowed here (Enter/Esc would otherwise start, pause or quit).
        if (_watching || _showBoard || _showLog || _showFiles || _showLessons || _showKeys || CardShown || _gulag || _planScreen || _askName || _resignOut >= 0 || _recordingsOpen || _keepNameOpen || _lanKeep.OwnsInput || _hud.StakhanovBoardOpen) return;      // modal screens own the keys, including the paused Stakhanov board
        if (Engine.GetProcessFrames() <= _overlayExitFrame + 1) return;
        if (FuelCeremonyActive || SputnikCeremonyActive || StoryActive) return;
        if(LanSession.Current?.LeavePrompt is {ConsumedFrame:>0} leave && Engine.GetProcessFrames()<=leave.ConsumedFrame+1) return;
        if (TitleHideInput()) return;      // RaceScene.TitleMusic.cs: Space hides or shows the main menu, over its rows and cards
        if (LanInput() || TitleCardInput() || SchoolInput()) return;
        bool alt = Input.IsKeyPressed(Key.Alt);
        switch (_state)
        {
            case State.Title:
                if (TitleSettingsOpen)
                {
                    SyncPauseHud();      // (the screens read the scene: the same SETTINGS as the Party Meeting's)
                    _ = VisualInput(alt) || MixerInput(alt) || SettingsInput(alt);
                    break;
                }
                if (_replayNextAt > 0 && _clock >= _replayNextAt)
                {
                    _replayNextAt = -1;
                    _replayNextDone = true;
                    SwitchReplayTrack(1);
                }
                if (Input.IsActionJustPressed("start") && !alt) TitleStart();
                else if (Input.IsActionJustPressed("pause") && !MenuBack()) OpenMenu(MenuItem.Office, MenuItem.Quit);      // (Esc on the top row: PARTY OFFICE opens with RESIGN selected; the resignation itself is Enter on it)
                // Menu: Left/A and Right/D move along the row.
                else if (Input.IsActionJustPressed("steer_left")) TitleSide(-1);
                else if (Input.IsActionJustPressed("steer_right")) TitleSide(1);
                break;
            case State.Countdown:
            case State.Racing:
                if (Input.IsActionJustPressed("pause")) { _state = State.Paused; _hud.Mode = HudMode.Paused; _hud.PauseSelection = PauseStartRow; }
                else if (Input.IsActionJustPressed("keys")) ShowKeys(freeze: true);
                else if (_state == State.Racing && !PlanHasCar && !FateHasCar && !FuelHasCar && (Input.IsActionJustPressed("rescue") || (_voidAt > 0 && _clock >= _voidAt)))
                {
                    _voidAt = -1;
                    CallMechanic();
                }
                break;
            case State.Paused:
                PauseInput(alt);
                break;
            case State.Failed:
                FateInput();
                break;
            case State.Finished:
                PlanSkip();
                break;
        }
        GameplayCameraInput();
        if (Input.IsActionJustPressed("watch_lap")) WatchKey();      // RaceScene.WatchLap.cs
        if (Input.IsActionJustPressed("watch_this_lap")) PauseShortcut(PauseRowId.WatchThisLap);
        if (Input.IsActionJustPressed("browse_laps")) PauseShortcut(PauseRowId.BrowseLaps);
        if (Input.IsActionJustPressed("norms_board")) PauseShortcut(PauseRowList(_norms.Enabled, 0, StakhanovBoardAvailable).Contains(PauseRowId.Leaderboards) ? PauseRowId.Leaderboards : PauseRowId.Norms);
        if (Input.IsActionJustPressed("debug")) _hud.ShowDebug = !_hud.ShowDebug;
        if (_state is State.Countdown or State.Racing or State.Paused && Input.IsActionJustPressed("minimap") && !InSchool) ToggleMinimap();
        if (_state is State.Countdown or State.Racing or State.Paused && _hud.LanSpectate == null && Input.IsActionJustPressed("comments"))      // (Tab changes the watched car while out of a LAN race)
            _hud.SetComments(!_hud.Comments, confirm: true);

        // Car radio: in the car only (the title screen has its own music), not while typing a name.
        if (_state is not (State.Title))
        {
            if (Input.IsActionJustPressed("radio_toggle")) { _carRadio.Toggle(); RememberRadio(); }
            if (Input.IsActionJustPressed("radio_volume_down")) _carRadio.StepVolume(-1);
            if (Input.IsActionJustPressed("radio_volume_up")) _carRadio.StepVolume(1);
        }
    }

    /// <summary>A run from the title: the rally is commented, Stakhanov laps are quiet (TAB toggles; a restart keeps it).</summary>
    void DefaultComments() => _hud.SetComments(_commentsForce ?? !StakhanovRules, confirm: false);

    void UpdateHud()
    {
        if (_state == State.Racing)
            _hud.Mode = _countdown > -1f ? HudMode.Countdown : HudMode.Race;
        _hud.Countdown = _countdown;
        _hud.StartRevving = StartRevving;
        _hud.StartClutchWaiting = StartClutchWaiting || (LanGridWaiting && !_car.Clutch);
        _hud.LanGridWaiting = LanGridWaiting;
        _hud.LanGridReady = _lanReadyCount;
        _hud.StartClutchPrompt = _state == State.Countdown && !StartRevving && !InSchool && !InComp;
        _hud.FalseStart = _falseStart && _state == State.Countdown;
        _hud.TitleReplay = Replaying;
        _hud.RecordTrack = TrackName(_trackId) + TitleSet switch { 1 => " STAKHANOV", 2 => " DIESEL", 3 => " JET FUEL", 4 => " SPUTNIK", _ => "" };
        // The message rule (UI/HudMessages.cs): clocks stop under a pause or a card; no jokes in danger.
        _hud.Frozen = _state is State.Paused || SchoolFrozen || StartClutchWaiting;
        _hud.Danger = _state == State.Racing && (_hud.MissileMarks.Count > 0 || _tanks is { Chasing: true } || _jets is { RevengeActive: true }
                      || _norms.OnLastLap || _tank.Low || _dry || FateHasCar);
        _hud.Bubbles.Clear();
        foreach (var (pos, text) in ActorShouts())
            if (!_cam.IsPositionBehind(pos))
                _hud.Bubbles.Add((_cam.UnprojectPosition(pos), text));
        if (_rad != null)
            foreach (var (pos, text) in DoseShouts())
                if (!_cam.IsPositionBehind(pos))
                    _hud.Bubbles.Add((_cam.UnprojectPosition(pos), text));
        if (_trap != null)
            foreach (var (pos, text) in _trap.ActiveShouts())
                if (!_cam.IsPositionBehind(pos))
                    _hud.Bubbles.Add((_cam.UnprojectPosition(pos), text));
        foreach (var (pos, text) in _truck.ActiveShouts())
            if (!_cam.IsPositionBehind(pos))
                _hud.Bubbles.Add((_cam.UnprojectPosition(pos), text));
        _hud.LapTime = _timer.Running ? _timer.LapTime : 0;
        _hud.SessionBestLap = _sessionBest;
        _hud.BestIsSession = _run == RunMode.Rally && _state != State.Title && !InSchool && !InLanRace && !ViewerMode;
        _hud.BestLap = _state == State.Title && BundledTitleOnly ? TitleGhost.LapTime : _state == State.Title && TitleSet != 0 ? _bestLaps[TitleSet] : _timer.BestLap;
        _hud.LastLap = _timer.LastLap;
        _hud.LapVoid = _state == State.Countdown ? _falseStart : _timer.LapVoid;
        _hud.LastLapVoid = _timer.LastLapVoid;
        StakhanovSessionHud();
        StakhanovBoardHud();
        _hud.Lap = _timer.LapsDone + 1;
        _hud.Training = StakhanovRules;
        { var gh = RaceGhost; _hud.GhostLap = StakhanovRules && gh != null && (_state is State.Racing or State.Paused) && _lapClock < gh.Duration && !InLanRace && !InSchool ? (gh.LapTime > 0 ? gh.LapTime : gh.Duration) : -1f; }      // (the GHOST row of the lap panel)
        MenuHud();
        int page = _showBoard ? _boardPage : RecordSet;
        string boardTrack = _showBoard ? Tracks[_boardTrack].id : _trackId;
        bool built = boardTrack == _trackId;
        _hud.Board = built ? _boards[page].Entries : OtherBoard(boardTrack, page).Entries;
        _hud.BoardHighlight = built ? _boardHighlights[page] : -1;
        _hud.BoardStakhanov = page == 1;
        _hud.BoardFuels = new[] { 2, 0, 3, 4 }.Select(f => new Hud.FuelBoard(
            f switch { 2 => "DIESEL", 3 => "JET FUEL", 4 => "SPUTNIK", _ => "PETROL" }, BoardFor(boardTrack, f),
            built ? _boardHighlights[f] : -1,
            SpeedText(f switch { 2 => "rally_diesel", 3 => "rally_rocket", 4 => "rally_sputnik", _ => "rally" }, boardTrack))).ToArray();
        _hud.BoardSelected = _boardReplaySelected;
        _hud.BoardReplayNotice = _showBoard ? BoardReplayStatus() : "";
        _hud.BoardFuel = page switch { 2 => "DIESEL", 3 => "JET FUEL", 4 => "SPUTNIK", 0 => "PETROL", _ => "" };
        _hud.BoardTrack = TrackName(boardTrack);
        _hud.BoardSpeed = SpeedText(page switch { 1 => "stakhanov", 2 => "rally_diesel", 3 => "rally_rocket", 4 => "rally_sputnik", _ => "rally" }, boardTrack);
        _hud.BoardScoped = false;
        if (BoardScoped) TrackCardBoardsHud();      // RaceScene.TrackCardBoards.cs: the track card's own boards replace every field above
        _hud.Pad = _padMode;
        _hud.PadConnected = _padMode || Input.GetConnectedJoypads().Count > 0;
        _hud.Rumble = _rumble.Enabled;
        // The comments keep clear of the car: where it is on the screen and which way it goes down it.
        if (_state is State.Countdown or State.Racing or State.Paused or State.Finished or State.Failed && !_cam.IsPositionBehind(_car.Pos))
        {
            Vector2 at = _cam.UnprojectPosition(_car.Pos), ahead = _cam.UnprojectPosition(_car.Pos + _car.Vel * 0.25f);
            _hud.CarOnScreen = at;
            _hud.CarScreenDy = (ahead.Y - at.Y) * 4f;
        }
        else _hud.CarOnScreen = null;
        _hud.GameplayCameraName = GameplayCameraAllowed ? GameplayCameraName : null;
        _hud.CameraUnlocksMissing = GameplayCameraAllowed && HasUndiscoveredCameras;
        _hud.CameraSomeFound = HasDiscoveredCamera;
        _hud.CapitalistLuxuriesEnabled = PixelFrame.NativeActive || _aaMode != 0 || _softLevel != 0;
        if (_state != State.Paused) _padLost = false;
        _hud.PadLost = _padLost;
        // The record holder: the board's top name when it holds the record time.
        var holderBoard = _state == State.Title ? _boards[TitleSet] : _board;
        _hud.RecordHolder = _state == State.Title && BundledTitleOnly ? "ANTTI" : holderBoard.Entries.Count > 0 && _hud.BestLap > 0 && Math.Abs(holderBoard.Entries[0].Time - _hud.BestLap) < 0.005f
            ? holderBoard.Entries[0].Name : null;
        _hud.EntryName = _entryName;
        RecordingsTick();      // (every frame in every state: the physics tick does not run in the Party Meeting)
        _hud.KeepNameOpen = _keepNameOpen; _hud.KeepName = _keepName;
        _hud.ReplayDeleteOpen = _replayDeleteId != null;
        _hud.ReplayDeleteConfirm = _replayDeleteConfirm;
        _hud.NameAsk = _askName && _state == State.Title;
        _hud.NameAskSub = $"A NEW PERSONNEL FILE - NO. {_askFile}";
        _hud.FileLabel = FileLabel();
        _hud.PowerScale = _car.PowerScale;
        FateHud();
        RevengeHud();
        PlanHud();
        FuelHud();
        if (_rad != null) DoseHud();
        SchoolHud();     // after the plan and fuel: the school draws over (and mocks) them
        MinimapHud();
        _hud.SpeedKmh = Math.Abs(_car.ForwardSpeed) * 3.6f;
        _hud.Gear = _car.Neutral ? 0 : _car.Gear;
        _hud.Clutch = _state is State.Countdown or State.Racing && _car.Clutch;
        // The tachometer starts at zero RPM; a running idle must light its lowest bars.
        _hud.RpmFrac = _snd.EngineLevel > 0
            ? (StartClutchWaiting ? _params.IdleRpm : _car.Rpm) / _params.Redline : 0;

        if (_hud.ShowDebug)
        {
            var l = _hud.DebugLines;
            l.Clear();
            Vector2I vs = (Vector2I)GetViewport().GetVisibleRect().Size;
            var frame = GetParent()?.GetParent() as PixelFrame;
            l.Add($"FPS {Engine.GetFramesPerSecond():0}  RES {vs.X}X{vs.Y} X{frame?.PixelScale ?? 1}{((frame?.RenderScale ?? 1) > 1 ? " NATIVE" : "")}");
            l.Add($"RPM {_car.Rpm:0}  THR {_car.Throttle:0.00}  GEAR {_car.Gear}");
            l.Add($"CLUTCH {(_car.Clutch ? "IN" : _car.Neutral ? "NEUTRAL" : _car.ClutchKick > 0 ? "DUMP" : "OUT")}");
            l.Add($"ROLL {Mathf.RadToDeg(MathF.Asin(Math.Clamp(_car.Right.Y, -1, 1))):0}  PITCH {Mathf.RadToDeg(MathF.Asin(Math.Clamp(_car.Forward.Y, -1, 1))):0}");
            l.Add($"SLIDE {_car.Slide:0.00}  AIR {_car.AirTime:0.0}");
            l.Add($"SURFACE {_car.Wheels[2].Surface.ToString().ToUpperInvariant()}");
            l.Add($"GATE {_timer.NextGate}  PROG {_timer.Progress}");
            l.Add($"FX {_fx.ParticleCount}  SPIN {(_car.Wheels[2].Spinning ? 1 : 0)}{(_car.Wheels[3].Spinning ? 1 : 0)}  LAT {_car.Wheels[2].SlipLat:0.0}");
            for (int i = 0; i < 4; i++) _hud.WheelLoads[i] = _car.Wheels[i].Load;
        }
        LanHud();
        CompHud();
    }

    bool _titleMixerSounds;

    void UpdateSound(float dt)
    {
        bool paused = _state is State.Paused || SchoolFrozen || StartClutchWaiting || (InComp && _compGone[0]);      // (a wiped comrade's engine is silent)
        _hindsAll?.SetAudioPaused(paused || !InWorld(Actors.Jets));
        _btrAll?.SetAudioPaused(paused || !InWorld(Actors.Btr));
        _kozlikAll?.SetAudioPaused(paused);      // (the bear's gun: a pause in the middle of a burst left it firing behind the menu)
        // During a lock the dashboard stays visible. Resume from the current lights
        // after it clears, so a fault that has already gone never sounds late.
        if (_chime != null)
        {
            bool driving = !paused && _state == State.Racing && !Replaying && !ViewerMode;
            bool missile = _missileWarn is { Rate: > 0 };
            _chime.SetLive(driving && !InSchool && !_rescue.Active, missile);
            if (_chime.Live) _chime.Lights(_hud.WarningLevels());
            _carRadio.EventMix(dt, driving, missile, _chime);
        }
        bool titleMixer = _state == State.Title && _hud.MixerOpen;      // SOUNDS from the main menu: the same demonstrations as in the Party Meeting, over the menu's video
        if ((_state == State.Paused || titleMixer) && MixerPreview(dt))
        {
            if (titleMixer) { AudioMix.MuteSfx(false); _titleMixerSounds = true; }      // (the menu keeps the world's sound off: the demonstration needs it on)
            _snd.Volume = 0.8f;
            return;
        }
        if (_titleMixerSounds && _state == State.Title && !_hud.MixerOpen)
        {
            _titleMixerSounds = false;
            _carRadio.SetPreview(false); DropMixerTractor();
            TitleSoundApply();      // the menu's own sound again
        }
        // The fuel's voice: the rally's own, or (in a replay, the title's demonstration) the one the recorded lap was driven on; a nitro only in a live run.
        ApplyLivery();      // RaceScene.Livery.cs
        ApplyCarStars();      // RaceScene.CarStars.cs
        if (_engineFuelApplied != EngineFuel) ApplyFuelEngine();      // (a replay, the viewer or the title shows the car of the lap's fuel: its redline on the tachometer too)
        _snd.TurboSpool = _params.TurboSpool;
        _snd.FiveCylinder = EngineFuel == FuelGrade.Sputnik;
        // A replay provides the recorded throttle and revs for the held whistle and the crackle (AntiLagActive).
        _snd.AntiLag = AntiLagWhistle(paused);
        // The five-cylinder shows: the whole car trembles in a beat of five at idle and the fat pipe glows under boost (cosmetic only: RaceScene.cs, CarVisual.cs).
        bool five = EngineFuel == FuelGrade.Sputnik && !paused;
        _carVis.Shudder = paused || _speechCarOff ? 0f : Math.Clamp(1f - (_car.Rpm - _params.IdleRpm) / 2500f, 0f, 1f) * (_car.Throttle < 0.4f ? 1f : 0.35f) * FuelGrades.IdleShudder(EngineFuel);      // (every engine trembles at idle, the others half as hard as the Sputnik's five)
        _carVis.PipeGlow(five ? Math.Clamp(_car.Boost * 0.9f, 0f, 1f) : 0f);
        _snd.Grade = EngineFuel == FuelGrade.Sputnik ? (int)FuelGrade.Rocket : (int)EngineFuel;      // (the Sputnik has the jet fuel's voice)
        _snd.Boosted = !paused && !Replaying && !ViewerMode && _boostLeft > 0;
        _snd.Rpm = paused ? _params.IdleRpm : _car.Rpm;
        _snd.Throttle = paused ? 0 : _car.Throttle;
        _snd.Slide = paused ? 0 : _car.Slide;
        _snd.Loose = _car.LooseSurface;
        _snd.Ice = _car.OnIce;
        _snd.Enclosure=paused?0:_track.MaintenanceHall?.Enclosure(new(_car.Pos.X,_car.Pos.Z)) ?? 0;
        _snd.Ground = _car.GroundSurface ?? _snd.Ground;      // in the air: as it was
        _snd.Scrape = paused ? 0 : _car.BodyScrape;
        _snd.Limiter = !paused && _car.Limiter;
        _snd.Speed = paused ? 0 : _car.Speed;
        _snd.Drivetrain(_car.Gear, _car.Clutch, _car.Neutral, _car.Throttle, _car.Rpm,
            !paused && _collisionQuiet <= 0 && (_state == State.Racing || Replaying));
        _snd.Gear = _car.Gear;
        _snd.Driven = _car.Neutral || _car.Clutch ? 0f : 1f;
        _snd.Airborne = _car.AirTime > 0.1f;
        // Brakes squeal hardest at speed and give one last "iik" as the car stops.
        float brakeSpeed = Math.Clamp((_car.Speed - 1f) / 9f, 0f, 1f);
        bool honk = !paused && _state is State.Countdown or State.Racing or State.Failed or State.Finished
                    && !_watching && !_showBoard && !_showLog && !_showKeys && !_gulag && !_planScreen && (_driver.Read().Horn && SchoolLetsHonk || _sc.Horn);
        // In the school one honk can end the step on the same tick (the mechanic wakes at once): it still sounds.
        _honkLeft = honk && InSchool ? 0.6f : Math.Max(0f, _honkLeft - dt);
        _horn.Pressed = honk || !paused && _honkLeft > 0f
                        || _state == State.Racing && _hornAt >= 0 && _raceClock >= _hornAt && _raceClock < _hornAt + _hornHold;
        _snd.BrakeSqueal = paused || _state == State.Countdown ? 0 : Math.Max(_car.Brake, _car.Handbrake * 0.5f) * brakeSpeed;
        TitleIdleGate(dt);
    }

    float _titleGate = 1f;

    /// <summary>The title's background lap is silent while its car idles (waiting at the line, or standing still): the engine fades out in 0.4 s and back in 0.25 s when the car drives. Only the title's replay: a race, the car tour and the Party Meeting keep their engine.</summary>
    void TitleIdleGate(float dt)
    {
        bool idle = _state == State.Title && Replaying && !_hud.MixerOpen && !CarTourActive
                    && _car.Speed < 2f && _car.Throttle < 0.2f;
        _titleGate = Mathf.MoveToward(_titleGate, idle ? 0f : 1f, dt / (idle ? 0.4f : 0.25f));
        _snd.Gate = _titleGate;
    }

    void Screenshot()
    {
        if (_recordPath != null && _clock >= _shotAt)
        {
            _recorder.SetRecordingActive(false);
            var wav = _recorder.GetRecording();
            wav?.SaveToWav(_recordPath);
            GD.Print(wav == null ? "No audio recorded" : $"Audio saved to {_recordPath}");
            _recordPath = null;
            if (_shotPath == null) CCCPRacing.Audio.AudioMix.Quit(this);
        }
        if (_shotPath == null || _clock < _shotAt) return;
        GetViewport().GetTexture().GetImage().SavePng(_shotPath);
        GetTree().Root.GetTexture().GetImage().SavePng(_shotPath.Replace(".png", "_full.png"));
        GD.Print($"Screenshot saved to {_shotPath}");
        _shotPath = null;
        CCCPRacing.Audio.AudioMix.Quit(this);
    }
}
