using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Audio;
using CCCPRacing.Camera;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.Track;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// SOCIALIST COMPETITION (MULTIPLAYER > SOCIALIST COMPETITION): two to four comrades race on ONE screen, Micro Machines style, on the empty road of the track the title shows.
/// The camera follows the leader (the most progress along the centre line); a car wholly out of the picture for 0.3 s is out of the round, the last one in wins it.
/// Two players pull a rope of 8 red stars, three or four play to 5 points (the rules are CompMatch.cs). Everybody drives the same fuel, drawn by the lottery drum.
/// All the cars are real: the player's own CarSim and, for the others, RemoteCar puppets that this scene steps itself (LAN's puppets and paint), with LAN's car-to-car contacts (CarContacts).
/// Nothing here touches the records: no timer, no ghost, no boards. Phase 1: the empty Stakhanov world.
/// Flags: --comp-players=N (joins N comrades at once; the ones past the keyboards are autopilots), --comp-autodrive (every comrade an autopilot of its own pace).
/// </summary>
public partial class RaceScene
{
    /// <summary>One comrade at the screen: the keyboard's left half (WASD, Space), its right half (arrows, Enter) or a pad.</summary>
    sealed class CompSlot
    {
        public int Kind;      // 0 left half, 1 right half, 2 pad (Device), 3 autopilot (tests)
        public int Device = -1;
        public bool Ready;
        public DriverInput Pad;
        public AutoPilot Ap;
        public string Name = "";      // what is shown and used: the base name, with a digit if another comrade has the same
        public string Base = "";      // what the comrade typed or chose, or the colour's own name
        public bool NameSet;      // (the comrade chose or typed a name: it stays, whoever leaves)
    }

    static readonly string[] CompNames = { "OLIVE", "RED", "BLUE", "WHITE" };
    /// <summary>The names a pad chooses from (D-pad left and right); the keyboard types its own.</summary>
    static readonly string[] CompPresets = { "KOLYA", "VANYA", "MASHA", "DASHA", "PETYA", "SASHA", "NATASHA", "ZHENYA", "BORIS", "IGOR" };
    const int CompNameMax = 8;
    CompSlot _compFocusSlot;      // the keyboard comrade whose name the typing edits (TAB: the next); found by the slot itself, so a pad leaving does not move it

    /// <summary>The focus goes to the next keyboard comrade after this one who is not ready (or stays if there is none).</summary>
    void CompFocusNext(bool anyKeyboard)
    {
        int from = Math.Max(0, _compSlots.IndexOf(_compFocusSlot));
        for (int n = 1; n <= _compSlots.Count; n++)
        {
            var s = _compSlots[(from + n) % _compSlots.Count];
            if (s.Kind is CompKeysLeft or CompKeysRight && (anyKeyboard || !s.Ready)) { _compFocusSlot = s; return; }
        }
    }

    /// <summary>No two comrades with one name: typed names keep theirs (the later of two gets a digit), a colour's own name that a typed one took gets a digit.</summary>
    void CompUniqueNames()
    {
        var names = CompUnique(_compSlots.Select(s => s.Base).ToArray(), _compSlots.Select(s => !s.NameSet ? 2 : s.Kind == CompPadKind ? 1 : 0).ToArray());
        for (int i = 0; i < _compSlots.Count; i++) _compSlots[i].Name = names[i];
    }

    /// <summary>The names as shown: rank 0 (typed on the keyboard) keeps its name first, then rank 1 (chosen on a pad), then rank 2 (the colour's own); a later one with a taken name gets a digit.</summary>
    internal static string[] CompUnique(string[] names, int[] rank)
    {
        var result = (string[])names.Clone();
        var used = new HashSet<string>();
        foreach (int pass in new[] { 0, 1, 2 })
            for (int i = 0; i < names.Length; i++)
            {
                if (rank[i] != pass) continue;
                string baseName = names[i], name = baseName;
                for (int d = 2; used.Contains(name); d++)
                {
                    string tail = d.ToString();
                    name = (baseName.Length + tail.Length > CompNameMax ? baseName[..(CompNameMax - tail.Length)] : baseName) + tail;
                }
                result[i] = name;
                used.Add(name);
            }
        return result;
    }

    /// <summary>One key of name typing: a letter or digit is added (the first one replaces the colour's own name), BACKSPACE removes one. Returns whether the key was a name key.</summary>
    internal static bool CompNameKey(ref string name, ref bool set, Key key)
    {
        char c = key >= Key.A && key <= Key.Z ? (char)('A' + (key - Key.A)) : key >= Key.Key0 && key <= Key.Key9 ? (char)('0' + (key - Key.Key0)) : '\0';
        if (key == Key.Backspace)
        {
            name = name.Length > 0 ? name[..^1] : "";
            set = true;
            return true;
        }
        if (c == '\0') return false;
        if (!set) { name = ""; set = true; }
        if (name.Length < CompNameMax) name += c;
        return true;
    }
    const int CompKeysLeft = 0, CompKeysRight = 1, CompPadKind = 2, CompAutoKind = 3;

    bool InComp => _run == RunMode.Comp;
    /// <summary>The Party Meeting over a race: the ordinary pause menu reads the keys (CompRawInput lets them through).</summary>
    bool CompPaused => InComp && _state == State.Paused && _compPage == CompPage.None;
    /// <summary>The competition owns the keys and the world: its pages (join, the drum, the winner, the leave question) and its races.</summary>
    bool CompOwns => _compPage != CompPage.None || InComp;

    CompPage _compPage, _compLeaveBack;
    readonly List<CompSlot> _compSlots = new();
    CompMatch _comp;
    int _compPower = 100, _compSeed, _compDrumWinner;
    readonly float[] _compHitCar = new float[4];
    readonly Rumble[] _compRumble = new Rumble[4];      // one per pad that joined: its own car's kicks (no pad that did not join ever shakes)
    int[] _compOffered = Array.Empty<int>();
    float _compT;
    double _compRoundEndAt = -1;
    readonly float[] _compProgress = new float[CompMatch.MaxPlayers];
    readonly int[] _compLastIndex = new int[CompMatch.MaxPlayers];
    readonly bool[] _compGone = new bool[CompMatch.MaxPlayers];
    float _compSafetyStart;
    int _compCentre;
    float _compHit;
    int _compAutoPlayers;
    bool _compAutoDrive, _compAutoEntered;
    string _compShots;
    float _compQuitAt = -1, _compPauseAt = -1;
    int _compPauseStep;
    ulong _compPauseNext;
    int[] _compScore;
    double _compReadyAt = -1;      // test: the joined slots press READY at this game time
    double _compLogAt;
    readonly List<(double at, string tag)> _compShotQueue = new();

    CarSim CompCar(int i) => i == 0 ? _car : _remote[i].Puppet;
    int CompPlayers => _comp?.Players ?? _compSlots.Count;

    /// <summary>The flags of the test runs, read once.</summary>
    void CompArgs()
    {
        foreach (string a in CmdArgs())
        {
            if (a.StartsWith("--comp-players=")) _compAutoPlayers = Math.Clamp(int.TryParse(a["--comp-players=".Length..], out int np) ? np : 2, 2, CompMatch.MaxPlayers);
            else if (a.StartsWith("--camera-distance=") && int.TryParse(a["--camera-distance=".Length..], out int cdv)) _camDistTest = Math.Clamp(cdv, 0, CamDistMax);      // (test: the CAMERA DISTANCE step for this run, not saved)
            else if (a.StartsWith("--comp-pause-at=")) _compPauseAt = float.TryParse(a["--comp-pause-at=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pa) ? pa : -1f;      // (test: the Party Meeting opens at this game time, then a scripted walk through SETTINGS and VISUALS with screenshots, and the run ends)
            else if (a == "--comp-autodrive") _compAutoDrive = true;
            else if (a.StartsWith("--comp-shots=")) _compShots = a["--comp-shots=".Length..];
            else if (a.StartsWith("--comp-score=")) _compScore = a["--comp-score=".Length..].Split(':').Select(x => int.TryParse(x, out int v) ? Math.Clamp(v, 0, 99) : 0).ToArray();      // (test: the scores the match starts with, e.g. 7:1 so that one round ends it)
            else if (a.StartsWith("--comp-quit-at=")) _compQuitAt = float.TryParse(a["--comp-quit-at=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float qa) ? qa : -1f;      // (test: the run ends after S s of the game clock, with a log line a second)
        }
    }

    // ------------------------------------------------------------ the title's entry and the join screen

    /// <summary>MULTIPLAYER > SOCIALIST COMPETITION: the join screen over the title's world.</summary>
    void EnterComp()
    {
        _compSlots.Clear();
        _compPage = CompPage.Join;
        _compT = 0;
        _hud.Mode = HudMode.Comp;
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    /// <summary>The keyboard half or pad that pressed its accept button: joins, or (already in) toggles READY.</summary>
    void CompAccept(int kind, int device)
    {
        var slot = _compSlots.Find(s => s.Kind == kind && s.Device == device);
        if (slot == null)
        {
            if (_compSlots.Count >= CompMatch.MaxPlayers) return;
            int i = _compSlots.Count;
            slot = new CompSlot { Kind = kind, Device = device, Name = CompNames[i], Base = CompNames[i], Pad = kind == CompPadKind ? new DriverInput { Device = device, Keys = false } : null };
            _compSlots.Add(slot);
            if (kind is CompKeysLeft or CompKeysRight && (_compFocusSlot == null || _compFocusSlot.Ready || !_compSlots.Contains(_compFocusSlot))) _compFocusSlot = slot;      // (a comrade already typing keeps the keys)
            CompUniqueNames();
            return;
        }
        CompNameSettle(slot);
        slot.Ready = !slot.Ready;
        CompUniqueNames();
        if (slot.Ready && slot == _compFocusSlot) CompFocusNext(false);      // (the typing moves on to a comrade who is not ready)
        CompCheckReady();
    }

    /// <summary>The names follow the places (the colours do): after someone leaves, the rest close up.</summary>
    void CompRename()
    {
        for (int i = 0; i < _compSlots.Count; i++) if (!_compSlots[i].NameSet) _compSlots[i].Base = CompNames[i];
        if (_compFocusSlot == null || !_compSlots.Contains(_compFocusSlot)) _compFocusSlot = _compSlots.Find(s => s.Kind is CompKeysLeft or CompKeysRight);
        CompUniqueNames();      // (a digit that a gone comrade's name caused goes with it)
    }

    /// <summary>A pad's D-pad: the next (or previous) of the ready-made names that no one else has.</summary>
    void CompPresetStep(CompSlot slot, int step)
    {
        int at = Array.IndexOf(CompPresets, slot.Base);
        for (int n = 0; n < CompPresets.Length; n++)
        {
            at = ((at < 0 ? (step > 0 ? -1 : 0) : at) + step + CompPresets.Length) % CompPresets.Length;
            string pick = CompPresets[at];
            if (_compSlots.Any(o => o != slot && o.Base == pick)) continue;
            slot.Base = pick; slot.NameSet = true;
            CompUniqueNames();
            return;
        }
    }

    /// <summary>The ready press: an emptied name goes back to the colour's own.</summary>
    void CompNameSettle(CompSlot slot)
    {
        if (slot.Base.Length > 0) return;
        slot.NameSet = false;
        slot.Base = slot.Name = CompNames[Math.Max(0, _compSlots.IndexOf(slot))];
    }

    /// <summary>Everyone in and ready (two at least): the lottery drum.</summary>
    void CompCheckReady()
    {
        if (_compSlots.Count < CompMatch.MinPlayers || _compSlots.Any(s => !s.Ready)) return;
        CompBeginDrum();
    }

    /// <summary>The lottery drum draws the fuel everyone drives (only the fuels this file has opened).</summary>
    void CompBeginDrum()
    {
        int mask = LanUnlocksNow().Fuels;
        var offered = new List<int>();
        for (int g = 0; g < Training.LapsCount; g++) if ((mask >> g & 1) != 0) offered.Add(Training.PercentForKey(g + 1));
        if (offered.Count == 0) offered.Add(Training.DefaultPercent);
        _compOffered = offered.ToArray();
        _compSeed = (int)(Time.GetTicksUsec() & 0x7fffffff);
        _compDrumWinner = LanBallot.Draw(_compOffered.Length, _compSeed);
        _compPower = _compOffered[_compDrumWinner];
        _compPage = CompPage.Drum;
        _compT = 0;
        CompShotIn(LanBallot.DrumSpin * 0.45, "drum_spin");
        CompShotIn(LanBallot.DrumSpin + LanBallot.DrumHold - 0.4, "drum_done");
    }

    /// <summary>Raw events while the competition owns the keys: the join screen, the question, the winner screen, and Esc / Start in a race.</summary>
    bool CompRawInput(InputEvent e)
    {
        if (!CompOwns) return false;
        if (CompPaused) return false;
        if (e is InputEventJoypadMotion) return true;      // (the pads are read by polling in a race; nothing else may act on them here)
        bool key = e is InputEventKey { Pressed: true, Echo: false } or InputEventKey { Pressed: true, Echo: true, Keycode: Key.Backspace };      // (holding BACKSPACE repeats)
        var k = e as InputEventKey;
        var b = e as InputEventJoypadButton;
        bool padPress = b is { Pressed: true };
        if (!key && !padPress) return e is InputEventKey or InputEventJoypadButton;
        bool esc = key && k.Keycode == Key.Escape;
        bool enter = key && k.Keycode is Key.Enter or Key.KpEnter;
        bool start = padPress && b.ButtonIndex == JoyButton.Start, a = padPress && b.ButtonIndex == JoyButton.A, back = padPress && b.ButtonIndex == JoyButton.B, view = padPress && b.ButtonIndex == JoyButton.Back;      // (VIEW goes one screen back like B and Esc)
        switch (_compPage)
        {
            case CompPage.Join:
                if (esc || view || (back && !_compSlots.Any(s => s.Kind == CompPadKind && s.Device == b.Device))) { CompExit(); break; }
                if (back) { _compSlots.RemoveAll(s => s.Kind == CompPadKind && s.Device == b.Device); CompRename(); break; }
                if (key && k.Keycode == Key.Space) CompAccept(CompKeysLeft, -1);
                else if (enter) CompAccept(CompKeysRight, -1);
                else if (a) CompAccept(CompPadKind, b.Device);
                else if (start) CompCheckReady();
                else if (key && k.Keycode == Key.Tab)
                {
                    CompFocusNext(true);
                }
                else if (key && !k.CtrlPressed && !k.AltPressed && !k.MetaPressed)
                {
                    var fs = _compFocusSlot;
                    if (fs == null || fs.Ready || fs.Kind is not (CompKeysLeft or CompKeysRight)) CompFocusNext(false);      // (the key that found the focus moved is not typed into the next comrade)
                    else
                    {
                        string nm = fs.Base; bool st = fs.NameSet;
                        if (CompNameKey(ref nm, ref st, k.Keycode)) { fs.Base = fs.Name = nm; fs.NameSet = st; }      // (shown as typed; the digit for a taken name comes at the ready press)
                    }
                }
                else if (padPress && b.ButtonIndex is JoyButton.DpadLeft or JoyButton.DpadRight)
                {
                    var ps = _compSlots.Find(s => s.Kind == CompPadKind && s.Device == b.Device);
                    if (ps != null && !ps.Ready) CompPresetStep(ps, b.ButtonIndex == JoyButton.DpadRight ? 1 : -1);
                }
                break;
            case CompPage.Drum:
                if (esc || back || start || view) CompExit();
                break;
            case CompPage.Winner:
                if (esc || back || start || view) CompExit();
                else if (enter || a || (key && k.Keycode == Key.Space)) CompRematch();
                break;
            case CompPage.Leave:
                if (esc || back || start || view) CompLeaveCancel();      // CANCEL: the race goes on (or the Party Meeting is still there)
                else if (key && k.Keycode is Key.Up or Key.Down or Key.W or Key.S || padPress && b.ButtonIndex is JoyButton.DpadUp or JoyButton.DpadDown) _hud.Comp.LeaveSel = 1 - _hud.Comp.LeaveSel;
                else if (enter || a) { if (_hud.Comp.LeaveSel == 0) CompExit(); else CompLeaveCancel(); }
                break;
            default:      // in a race
                if ((esc || start) && _state is State.Countdown or State.Racing)      // the Party Meeting: the race stands still
                {
                    _state = State.Paused; _hud.Mode = HudMode.Paused; _hud.PauseSelection = PauseStartRow;
                    _overlayExitFrame = Engine.GetProcessFrames();      // (this Esc must not also close it)
                }
                break;
        }
        return true;
    }

    void CompLeaveCancel()
    {
        _compPage = _compLeaveBack;
        if (InComp && _state == State.Paused) _hud.Mode = HudMode.Paused;
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    /// <summary>The Party Meeting's EXIT in a competition: the question first (the match is lost for everyone).</summary>
    void CompAskLeave()
    {
        _compLeaveBack = CompPage.None;
        _compPage = CompPage.Leave;
        _compT = 0;
        _hud.Comp.LeaveSel = 1;
        _hud.Mode = HudMode.Comp;
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    /// <summary>Back to the title's MULTIPLAYER row on this mode; a race in progress is dropped.</summary>
    void CompExit()
    {
        CompCleanup();
        MenuPlayed(MenuItem.Comp);
        EnterTitle();
        OpenMenu(MenuItem.Multi, MenuItem.Comp);
        _overlayExitFrame = Engine.GetProcessFrames();      // the Esc or Enter that left does nothing else on the title
    }

    /// <summary>Everything a competition changed goes back: the puppets, the paint, the hidden car, the HUD.</summary>
    void CompCleanup()
    {
        for (int i = 0; i < _compRumble.Length; i++) { _compRumble[i]?.Stop("comp over"); _compRumble[i] = null; }
        foreach (var rc in _remote.Values) rc.Free();
        _remote.Clear();
        _carVis.Repaint(null);
        _carVis.Visible = true;
        _car.Clutch = false;
        _run = RunMode.Title;
        _comp = null;
        _compPage = CompPage.None;
        _compRoundEndAt = -1;
        _hud.CompOn = false;
        _hud.ClearAlert();
    }

    void CompRematch()
    {
        CompCleanup();
        EnterTitle();      // (the drum turns over the title's world, as the first time: not over the finished race's state)
        _overlayExitFrame = Engine.GetProcessFrames();
        CompBeginDrum();      // one spin per match: a rematch spins again
        _hud.Mode = HudMode.Comp;
    }

    // ------------------------------------------------------------ the match

    /// <summary>The drum has spoken: the cars, the first countdown.</summary>
    void CompStart()
    {
        int n = _compSlots.Count;
        CompUniqueNames();
        _run = RunMode.Comp;
        SetRunCamera();
        _comp = new CompMatch(n);
        CompRumbleSetup();
        if (_compScore != null) for (int i = 0; i < n && i < _compScore.Length; i++) _comp.Score[i] = _compScore[i];
        _compPage = CompPage.None;
        _compRoundEndAt = -1;
        _power = _lapPeak = _compPower;
        ApplyTrainingPower();      // player one's car gets the drawn fuel's engine, power and turbo, as the comrades' cars do
        _heroNodded = true;
        _carRadio.SetOn(false, false);      // (the radio's keys are the comrades' own; it stays off in this mode)
        _hud.SetComments(false, confirm: false);
        _hud.CompOn = true;
        _carVis.Repaint(LanRace.Paint[0]);
        _carVis.Visible = true;
        for (int i = 1; i < n; i++)
        {
            var rc = new RemoteCar(i, _compSlots[i].Name, i, i, _params, _track, this, _fx);
            rc.ConfigureFuel(_compPower);
            rc.Puppet.Obstacles = _track.Obstacles;      // (a puppet has no world of its own: the same trees, walls, banks and edge as player one's car)
            rc.Puppet.Banks = _track.Banks;
            rc.Puppet.WorldMax = _car.WorldMax;
            rc.Puppet.BreakObstacle = _scenery.TryBreak;
            if (rc.Vis.Damage != null) rc.Vis.Damage.Enabled = false;
            rc.Buffer.Add(Snapshot.Standing(_track.CenterPos(0), 0, 0f, _params.IdleRpm));
            _remote[i] = rc;
        }
        for (int i = 0; i < n; i++)
        {
            _compGone[i] = false;
            _compSlots[i].Ap = null;
            if (_compSlots[i].Kind == CompAutoKind || _compAutoDrive)
                _compSlots[i].Ap = new AutoPilot(_track) { Aggression = new[] { 0.95f, 0.55f, 0.8f, 0.4f }[i], CornerGrip = _apCorner };
        }
        _compCentre = LanRace.GridCenter(_track, 0);
        EnterCountdown();      // PlaceAtStart puts the cars on the grid (CompPlaceRound)
        _carRadio.Suspend(true);      // (after it: the countdown lifts a suspension; the radio's keys are the comrades' own)
        _hud.ClearMessages();
        CompShotIn(1.0, "countdown");
        CompShotIn(6.0, "race");
        CompShotIn(14.0, "later");
    }

    /// <summary>The grid of a round: a 2x2 block (two across, the next row 6 m back) on the centre line at this index, facing along the road; the cars stand held.</summary>
    void CompPlaceRound(int centre)
    {
        int loop = _track.Center.Length, n = _comp.Players;
        _compCentre = centre;
        _compCamInit = false;      // (a new round: the camera starts on its field)
        for (int k = 0; k < n; k++)
        {
            int i = CompMatch.GridRow(centre, k, loop);
            Vector2 dir = _track.CenterDir(i), right = new(-dir.Y, dir.X);
            Vector2 p = _track.Center[i] + right * (k % 2 == 0 ? -LanRace.Column : LanRace.Column);
            var pos = new Vector3(p.X, _track.MeshHeight(p.X, p.Y) + 0.7f, p.Y);
            var car = CompCar(k);
            car.Reset(pos, TrackData.YawFor(dir));
            car.Neutral = false;
            car.Clutch = true;
            car.SetControls(false, false, 0f, false);
            if (k > 0) { var rc = _remote[k]; rc.Buffer.Clear(); rc.Vis.Visible = true; rc.Health.Reset(true); }
            _compGone[k] = false;
            _compProgress[k] = 0;
            _compLastIndex[k] = _track.NearestCenter(new Vector2(pos.X, pos.Z), out _);
        }
        _carVis.Visible = true;
        _compSafetyStart = 0;
        Vector3 mid = _track.CenterPos(centre);
        _cam.Snap(mid);
    }

    /// <summary>GO: the clutches out, the round is on. (StartRacing hands over here.)</summary>
    void CompGo()
    {
        for (int i = 0; i < _comp.Players; i++) { CompCar(i).Clutch = false; CompCar(i).Neutral = false; }
        _hud.Alert("GO!", $"ROUND {_comp.Round}", 1.5f, Hud.Gold);
    }

    /// <summary>The next round on the leader's spot after the winner has had its moment.</summary>
    void CompNextRound()
    {
        _comp.BeginRound();
        _compRoundEndAt = -1;
        CompPlaceRound(_compCentre);
        _state = State.Countdown;
        _countdown = 1.8f;
        _hud.Mode = HudMode.Countdown;
        _hud.ClearAlert();
    }

    /// <summary>The controls of comrade i this tick: its keyboard half, its pad, or its autopilot.</summary>
    void CompDrive(int i, float dt)
    {
        var car = CompCar(i);
        var slot = _compSlots[i];
        car.Neutral = false;
        if (slot.Ap != null) { slot.Ap.Drive(car, dt); return; }
        DriveControls c;
        switch (slot.Kind)
        {
            case CompKeysLeft:
                c = new DriveControls
                {
                    Throttle = Input.IsPhysicalKeyPressed(Key.W) ? 1f : 0f, Brake = Input.IsPhysicalKeyPressed(Key.S) ? 1f : 0f,
                    Steer = (Input.IsPhysicalKeyPressed(Key.D) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(Key.A) ? 1f : 0f),
                    Handbrake = Input.IsPhysicalKeyPressed(Key.Space),
                };
                break;
            case CompKeysRight:
                c = new DriveControls
                {
                    Throttle = Input.IsPhysicalKeyPressed(Key.Up) ? 1f : 0f, Brake = Input.IsPhysicalKeyPressed(Key.Down) ? 1f : 0f,
                    Steer = (Input.IsPhysicalKeyPressed(Key.Right) ? 1f : 0f) - (Input.IsPhysicalKeyPressed(Key.Left) ? 1f : 0f),
                    Handbrake = Input.IsPhysicalKeyPressed(Key.Enter) || Input.IsPhysicalKeyPressed(Key.KpEnter),
                };
                break;
            default:
                c = slot.Pad.Read();
                break;
        }
        car.SetControls(c.Throttle, c.Brake, c.Steer, c.Handbrake, c.PadSteer);
    }

    /// <summary>One physics tick of a competition (replaces the whole tick of the other runs, RaceScene._PhysicsProcess).</summary>
    void CompPhysicsTick(float dt)
    {
        if (_comp == null || _compPage != CompPage.None || _state is not (State.Countdown or State.Racing)) return;
        bool racing = _state == State.Racing;
        int n = _comp.Players;
        _maxImpact = 0; _impactMaterial = ImpactMaterial.Unknown; _impactBroke = false;
        float suspHit = 0, pothole = 0, speedIn = _car.Speed;
        Vector3 before = _car.Pos, nose = _car.Pos + _car.Forward * 2.11f;
        var live = new List<int>(n);
        for (int i = 0; i < n; i++)
        {
            if (_compGone[i]) continue;
            live.Add(i);
            if (racing) CompDrive(i, dt);
            else { CompCar(i).Clutch = true; CompCar(i).SetControls(false, false, 0f, false); }
        }
        PreStepWorldTick(dt);
        float top = 0;
        foreach (int i in live) top = Math.Max(top, CompCar(i).Speed);
        int steps = CarContacts.Steps(dt, top, Substeps);
        _compHit = 0;
        System.Array.Clear(_compHitCar);
        for (int s = 0; s < steps; s++)
        {
            foreach (int i in live)
            {
                var car = CompCar(i);
                car.Step(dt / steps, !racing);
                if (i == 0)
                {
                    if (car.LastImpact > _maxImpact) { _impactLocal = car.LastImpactLocal; _impactDir = car.LastImpactDir; _impactBirch = car.LastImpactBirch; _impactMaterial = car.LastImpactMaterial; _impactBroke = car.LastImpactBroke; }
                    _maxImpact = Math.Max(_maxImpact, car.LastImpact);
                    suspHit = Math.Max(suspHit, car.SuspensionHit);
                    pothole = Math.Max(pothole, car.PotholeBangStep);
                }
            }
            for (int a = 0; a < live.Count; a++)
                for (int b = a + 1; b < live.Count; b++)
                {
                    float hit = CarContacts.Resolve(CompCar(live[a]), CompCar(live[b]));
                    if (hit > _compHit) _compHit = hit;
                    _compHitCar[live[a]] = Math.Max(_compHitCar[live[a]], hit);
                    _compHitCar[live[b]] = Math.Max(_compHitCar[live[b]], hit);
                    if (hit > 1f && (live[a] == 0 || live[b] == 0)) _maxImpact = Math.Max(_maxImpact, hit);
                }
        }
        foreach (int i in live) _wood.Smash(CompCar(i));
        foreach (int i in live)
        {
            if (i == 0) continue;
            _scenery.JoltsOther(CompCar(i), true);
            _cones?.Touch(CompCar(i));      // (the world's own ticks follow player one's car; the comrades' cars knock the cones and the bushes too)
            _vegetation.Tick(dt, CompCar(i));
        }
        CompContactFeedback();
        PostStepFeedback(dt, new CarStepResult(suspHit, pothole, speedIn, before, nose));
        foreach (int i in live)
        {
            if (i == 0) continue;
            var rc = _remote[i];
            rc.TickEngine(dt);
            _fx.Emit(rc.Puppet, dt, rc.FxSlot);
            LanCarSmoke(rc.Puppet, rc.Fuel, rc.FxSlot, dt);
        }
        if (racing) CompRoundTick(dt, live);
    }

    /// <summary>A contact between the cars: the clang, the shake (scaled by the blow).</summary>
    void CompContactFeedback()
    {
        if (_compHit <= 1.5f) return;
        float k = Math.Clamp(_compHit / 12f, 0.1f, 1f);
        _snd.BodyHit(0.4f + 0.6f * k);
        _snd.Impact(2f + 5f * k);
        _cam.Shake(0.15f + 0.5f * k);
        for (int i = 0; i < _comp.Players; i++)
        {
            float ki = Math.Clamp(_compHitCar[i] / 12f, 0.1f, 1f);
            if (_compHitCar[i] > 1.5f) CompRumb(i, 0.4f, 0.2f + 0.5f * ki, 0.12f, "contact");
        }
    }

    /// <summary>A kick for the pad of this comrade only (a keyboard player or a pad that did not join feels nothing).</summary>
    void CompRumb(int slot, float weak, float strong, float duration, string cause)
    {
        if (slot < 0 || slot >= _compSlots.Count || _compRumble[slot] == null || !RumbleLive) return;
        _compRumble[slot].Kick(weak, strong, duration, cause);
    }

    /// <summary>Per frame: keeps each joined pad's motors on its kick; everything off when the race is not live.</summary>
    void CompRumbleTick()
    {
        for (int i = 0; i < _compRumble.Length; i++)
        {
            if (_compRumble[i] == null) continue;
            if (InComp && RumbleLive) _compRumble[i].Update(); else _compRumble[i].Stop("comp not live");
        }
    }

    void CompRumbleSetup()
    {
        for (int i = 0; i < _compRumble.Length; i++)
        {
            _compRumble[i]?.Stop("comp setup");
            _compRumble[i] = null;
            if (i < _compSlots.Count && _compSlots[i].Kind == CompPadKind)
            {
                var r = new Rumble { Device = _compSlots[i].Device };
                r.SetEnabled(_rumble.Enabled);      // (no settings path: this copy is never saved)
                _compRumble[i] = r;
            }
        }
    }

    /// <summary>The round's bookkeeping: progress, the leader, who is out of the picture, the safety rule.</summary>
    void CompRoundTick(float dt, List<int> live)
    {
        int loop = _track.Center.Length;
        foreach (int i in live)
        {
            var p = CompCar(i).Pos;
            int idx = _track.NearestCenter(new Vector2(p.X, p.Z), out _);
            _compProgress[i] += CompMatch.ProgressStep(_compLastIndex[i], idx, loop);
            _compLastIndex[i] = idx;
        }
        int leader = CompLeader();
        if (_comp.RoundOver) return;
        Span<bool> inPicture = stackalloc bool[CompMatch.MaxPlayers];
        for (int i = 0; i < _comp.Players; i++) inPicture[i] = _compGone[i] || i == leader || CompInPicture(CompCar(i).Pos);      // (the camera frames the leader; it is never wiped for being ahead: only those behind it leave the picture)
        bool decided = _comp.Tick(dt, inPicture);
        for (int i = 0; i < _comp.Players; i++)
            if (_comp.Out[i] && !_compGone[i]) CompEliminate(i);
        if (!decided && _compProgress[leader] >= CompMatch.SafetyLaps * loop && _comp.Alive == _comp.Players) decided = _comp.SafetyWin(leader);
        if (decided) CompRoundEnded(leader);
    }

    /// <summary>The leader: the most progress along the road among the cars still in.</summary>
    int CompLeader()
    {
        int best = -1;
        for (int i = 0; i < CompPlayers; i++)
            if (!_compGone[i] && (best < 0 || _compProgress[i] > _compProgress[best])) best = i;
        return Math.Max(best, 0);
    }

    /// <summary>At least part of the car is in the picture (its centre within half a car of the frame).</summary>
    bool CompInPicture(Vector3 pos)
    {
        Vector3 head = pos + Vector3.Up * 0.8f;
        if (_cam.IsPositionBehind(head)) return false;
        var sp = _cam.UnprojectPosition(head);
        var size = _hud.GetViewportRect().Size;
        const float half = 14f;
        return sp.X > -half && sp.X < size.X + half && sp.Y > -half && sp.Y < size.Y + half;
    }

    /// <summary>A car out of the picture is out of the round: wiped, still, hidden until the next round.</summary>
    void CompEliminate(int i)
    {
        _compGone[i] = true;
        var car = CompCar(i);
        GD.Print($"comp: {_compSlots[i].Name} wiped at t {_clock:F1}; leader {CompLeader()}, progress {string.Join(" ", Enumerable.Range(0, _comp.Players).Select(k => _compProgress[k].ToString("F0") + (_compGone[k] ? "x" : "")))}, reach {_compReach:F1}");
        car.Vel = car.AngVel = Vector3.Zero;
        car.SetControls(false, false, 0f, false);
        if (i == 0) _carVis.Visible = false; else _remote[i].Vis.Visible = false;
        if (i != 0) _remote[i].Sound.Volume = 0;
        _hud.Alert($"{_compSlots[i].Name} IS WIPED", "OUT OF THE PICTURE", 1.8f, LanRace.TagFor(i), Prio.Important);
    }

    void CompRoundEnded(int leader)
    {
        _compRoundEndAt = _clock + 2.8;
        GD.Print($"comp: round {_comp.Round} decided: winner {(_comp.RoundWinner >= 0 ? _compSlots[_comp.RoundWinner].Name : "none")}, scores {string.Join(":", _comp.Score)}, over {_comp.Over}");
        // the next round starts where the front of the field was (the winner of the round, if it was in front)
        int w = _comp.RoundWinner;
        var at = w >= 0 ? CompCar(w).Pos : CompCar(leader).Pos;
        _compCentre = _track.NearestCenter(new Vector2(at.X, at.Z), out _);
        if (w >= 0)
        {
            string name = _compSlots[w].Name;
            string sub = _comp.TugOfWar ? $"{name} TAKES A STAR" : $"{name} SCORES";
            _hud.Alert(_comp.Over ? $"{name} WINS THE COMPETITION" : $"ROUND {_comp.Round}: {name}", _comp.Over ? "HERO OF SOCIALIST COMPETITION" : sub, 2.6f, LanRace.TagFor(w), Prio.Critical);
        }
        else _hud.Alert("NOBODY LEFT", "THE ROUND IS PLAYED AGAIN", 2.4f, Hud.Red, Prio.Critical);
        CompShotIn(0.8, "round_end");
    }

    /// <summary>Per frame: the page clock, the pause between the rounds, the test automation and the screenshots.</summary>
    void CompFrame(float dt)
    {
        if (_compAutoPlayers > 0 && !_compAutoEntered && _state == State.Title && !_booting && TrackLoadingScreen.Active == null && _clock > 1.5f && !LanCheckerBusy)
        {
            _compAutoEntered = true;
            EnterComp();
            for (int i = 0; i < _compAutoPlayers; i++)
            {
                int kind = _compAutoDrive || i >= 2 ? CompAutoKind : i == 0 ? CompKeysLeft : CompKeysRight;
                _compSlots.Add(new CompSlot { Kind = kind, Name = CompNames[i], Base = CompNames[i], Ready = false });
            }
            CompShotIn(0.8, "join");
            _compReadyAt = _clock + 1.6;      // (the join screen is seen for a moment, then everybody is READY)
        }
        CompPauseScript();
        for (int i = _compShotQueue.Count - 1; i >= 0; i--)
        {
            if (_clock < _compShotQueue[i].at) continue;
            if (_compShots != null && DisplayServer.GetName() != "headless") { string path = $"{_compShots}/comp_{_compShotQueue[i].tag}.png"; GetViewport().GetTexture().GetImage().SavePng(path); GD.Print($"comp: screenshot {path}"); }
            _compShotQueue.RemoveAt(i);
        }
        if (_compQuitAt > 0 && _clock >= _compQuitAt) { GD.Print($"comp: quitting at {_clock:F1} s ({(_comp == null ? "no match" : $"round {_comp.Round}, scores {string.Join(":", _comp.Score)}")})"); AudioMix.Quit(this); return; }
        if (_comp != null && _clock >= _compLogAt)
        {
            _compLogAt = _clock + 1;
            if (_compShots != null || _compQuitAt > 0)
                GD.Print($"comp: t {_clock:F0} state {_state} round {_comp.Round} scores {string.Join(":", _comp.Score)} out {string.Join("", _comp.Out.Select(o => o ? 1 : 0))} progress {string.Join(" ", Enumerable.Range(0, _comp.Players).Select(i => _compProgress[i].ToString("F0")))} speeds {string.Join(" ", Enumerable.Range(0, _comp.Players).Select(i => (CompCar(i).Speed * 3.6f).ToString("F0")))} power {_compPower}");
        }
        if (_compReadyAt > 0 && _clock >= _compReadyAt && _compPage == CompPage.Join)
        {
            _compReadyAt = -1;
            foreach (var s in _compSlots) s.Ready = true;
            CompCheckReady();
        }
        if (!CompOwns) return;
        _compT += dt;
        if (_compPage == CompPage.Drum && _compT >= LanBallot.DrumSpin + LanBallot.DrumHold) CompStart();
        if (_compRoundEndAt > 0 && _clock >= _compRoundEndAt && _compPage == CompPage.None && _comp != null)
        {
            _compRoundEndAt = -1;
            if (_comp.Over) { _compPage = CompPage.Winner; _compT = 0; CompShotIn(0.5, "winner"); }
            else CompNextRound();
        }
    }

    bool LanCheckerBusy => _lanPage != LanPage.None;

    /// <summary>Test: the Party Meeting in real time (the game clock stands still in it): open, shot, SETTINGS, shot, VISUALS, shot, end.</summary>
    void CompPauseScript()
    {
        if (_compPauseAt < 0 || !InComp) return;
        if (_compPauseStep == 0)
        {
            if (_clock < _compPauseAt || _state != State.Racing) return;
            _showLog = false;      // (a test starts past the TEST VERSION card, which would keep the keys)
            _state = State.Paused; _hud.Mode = HudMode.Paused; _hud.PauseSelection = PauseStartRow; _overlayExitFrame = Engine.GetProcessFrames();
            _compPauseStep = 1; _compPauseNext = Time.GetTicksMsec() + 900;
            return;
        }
        if (Time.GetTicksMsec() < _compPauseNext) return;
        _compPauseNext = Time.GetTicksMsec() + 700;
        void Tap(Key key) { Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true }); Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false }); }
        void Shot(string tag) { if (_compShots != null && DisplayServer.GetName() != "headless") GetViewport().GetTexture().GetImage().SavePng($"{_compShots}/comp_{tag}.png"); }
        switch (_compPauseStep++)
        {
            case 1: Shot("pause"); Tap(Key.Down); break;
            case 2: Tap(Key.Enter); break;
            case 3: Shot("pause_settings"); Tap(Key.Down); break;
            case 4: Tap(Key.Enter); break;
            case 5: Shot("pause_visuals"); Tap(Key.Escape); break;
            case 6: Tap(Key.Escape); break;
            case 7: Tap(Key.Down); break;
            case 8: Tap(Key.Down); break;
            case 9: Tap(Key.Enter); break;
            case 10: Shot("pause_leave"); GD.Print($"comp: leave page {_compPage} sel {_hud.Comp.LeaveSel}"); Tap(Key.Up); break;
            case 11: GD.Print($"comp: leave sel after Up {_hud.Comp.LeaveSel}"); Tap(Key.Escape); break;
            case 12: GD.Print($"comp: pause script done, state {_state}, page {_compPage}"); Tap(Key.Escape); break;
            case 13: GD.Print($"comp: after the last ESC the state is {_state}"); AudioMix.Quit(this); break;
        }
    }

    void CompShotIn(double seconds, string tag)
    {
        if (_compShots != null) _compShotQueue.Add((_clock + seconds, tag));
    }

    /// <summary>The camera's subject: the leader (or the car the leader left behind when it is out).</summary>
    CarSim CompCameraCar() => CompCar(CompLeader());

    /// <summary>
    /// The camera keeps the whole field in the picture for as long as it is reasonable: it aims at the middle of the live cars,
    /// held to the road (the middle may stray only a little from the centre line), but never so far behind the leader that the
    /// leader is near the edge. When the field is too spread to fit, the cars at the back leave the picture (and the round);
    /// the camera not racing ahead of them leaves the one who has almost gone a chance to sprint back.
    /// </summary>
    void CompCamera(float dt)
    {
        int lead = CompLeader();
        var lp = CompCar(lead).Pos;
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue, sumY = 0;
        var vel = Vector3.Zero;
        int n = 0;
        for (int i = 0; i < CompPlayers; i++)
        {
            if (_compGone[i]) continue;
            var c = CompCar(i);
            minX = Math.Min(minX, c.Pos.X); maxX = Math.Max(maxX, c.Pos.X);
            minZ = Math.Min(minZ, c.Pos.Z); maxZ = Math.Max(maxZ, c.Pos.Z);
            sumY += c.Pos.Y; vel += c.Vel; n++;
        }
        if (n == 0) { _cam.FollowDrive(lp, Vector3.Zero, dt); return; }
        var t = new Vector2((minX + maxX) / 2f, (minZ + maxZ) / 2f);
        float reach = CompViewReach(lp.Y, out Vector2 view);      // the picture's nearest edge from its middle, in metres on the ground; where the middle is now
        float allow = reach * 0.6f;
        var lead2 = new Vector2(lp.X, lp.Z);
        if (view == Vector2.Zero) view = lead2;
        t = CompCamRoad(t, allow, lead2);
        // the target glides: when the others leave the picture the middle of the field moves to the leader, but over a second or two, not in one jump
        var v2 = new Vector2(vel.X, vel.Z) / n;
        if (!_compCamInit) { _compCamT = t; _compCamInit = true; }
        else
        {
            var adv = _compCamT + v2 * dt;      // (it moves with the cars; only the difference is eased)
            _compCamT = adv + (t - adv) * (1f - MathF.Exp(-1.6f * dt));
        }
        var g = CompCamRoad(_compCamT, allow, lead2);
        // the leader is held in the picture as it is now (the camera lags behind the target): pull harder if it nears the edge
        var out2 = lead2 - view;
        if (out2.Length() > allow) g += out2.Normalized() * (out2.Length() - allow);
        _compCamT = g;
        _cam.FollowDrive(new Vector3(g.X, sumY / n, g.Y), vel / n, dt);
    }

    Vector2 _compCamT;
    bool _compCamInit;

    /// <summary>The road holds the camera's target (it strays at most half the allowance from the centre line), and the leader is never farther from it than the allowance.</summary>
    Vector2 CompCamRoad(Vector2 t, float allow, Vector2 leader)
    {
        int ci = _track.NearestCenter(t, out _);
        var cp = _track.Center[ci];
        var off = t - cp;
        if (off.Length() > allow * 0.5f) t = cp + off.Normalized() * (allow * 0.5f);
        var toLead = leader - t;
        if (toLead.Length() > allow) t = leader - toLead.Normalized() * allow;
        return t;
    }

    float _compReach = 25f;
    Vector2 _compView;

    /// <summary>The ground distance from the middle of the picture to its nearest edge (smoothed; the last good value while the view is odd).</summary>
    float CompViewReach(float groundY, out Vector2 view)
    {
        view = _compView;
        var size = _hud.GetViewportRect().Size;
        var ground = new Plane(Vector3.Up, groundY);
        Vector2 mid = size / 2f;
        Vector3? centre = ground.IntersectsRay(_cam.ProjectRayOrigin(mid), _cam.ProjectRayNormal(mid));
        if (centre is not Vector3 c0) return _compReach;
        view = _compView = new Vector2(c0.X, c0.Z);
        float best = float.MaxValue;
        foreach (var edge in new[] { new Vector2(mid.X, 0), new Vector2(mid.X, size.Y), new Vector2(0, mid.Y), new Vector2(size.X, mid.Y) })
        {
            Vector3? p = ground.IntersectsRay(_cam.ProjectRayOrigin(edge), _cam.ProjectRayNormal(edge));
            if (p is Vector3 q) best = Math.Min(best, new Vector2(q.X - c0.X, q.Z - c0.Z).Length());
        }
        if (best < float.MaxValue && best > 2f) _compReach = Mathf.Lerp(_compReach, best, 0.1f);
        return _compReach;
    }

    // ------------------------------------------------------------ the HUD

    void CompHud()
    {
        var v = _hud.Comp;
        v.Page = _compPage;
        v.T = _compT;
        v.Slots.Clear();
        for (int i = 0; i < _compSlots.Count; i++)
        {
            var s = _compSlots[i];
            string how = s.Kind switch { CompKeysLeft => "WASD  SPACE", CompKeysRight => "ARROWS  ENTER", CompAutoKind => "AUTOPILOT", _ => "PAD " + (s.Device + 1) };
            v.Slots.Add(new Hud.CompRow(s.Name, LanRace.TagFor(i), how, s.Ready, s == _compFocusSlot && s.Kind != CompPadKind && !s.Ready));
        }
        v.Offered.Clear();
        foreach (int p in _compOffered) v.Offered.Add(Training.FuelName(p));
        v.DrumWinner = _compDrumWinner;
        v.Seed = _compSeed;
        v.PowerName = Training.FuelName(_compPower);
        if (_compPage != CompPage.None) _hud.Mode = HudMode.Comp;
        v.Tags.Clear();
        v.Scores.Clear();
        _hud.CompOn = InComp;
        if (!InComp || _comp == null) return;
        v.Tug = _comp.TugOfWar;
        v.Round = _comp.Round;
        for (int i = 0; i < _comp.Players; i++) v.Scores.Add((_compSlots[i].Name, LanRace.TagFor(i), _comp.Score[i], _comp.Out[i]));
        v.Winner = _comp.MatchWinner >= 0 ? _compSlots[_comp.MatchWinner].Name : null;
        v.WinnerColor = _comp.MatchWinner >= 0 ? LanRace.TagFor(_comp.MatchWinner) : Hud.Gold;
        v.LeaveBack = _compPage == CompPage.Leave;
        if (_compPage is CompPage.None or CompPage.Leave)
            for (int i = 0; i < _comp.Players; i++)
            {
                if (_compGone[i]) continue;
                Vector3 head = CompCar(i).Pos + Vector3.Up * 1.6f;
                if (_cam.IsPositionBehind(head)) continue;
                v.Tags.Add((_cam.UnprojectPosition(head), _compSlots[i].Name, LanRace.TagFor(i)));
            }
    }
}
