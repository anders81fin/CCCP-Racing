using System;
using System.Collections.Generic;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using CCCPRacing.UI;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// An open Kozlik on guard duty: a driver in a huge furazhka and, on the back seat, a big brown
/// bear, the duty officer of the area, in an even more enormous one. It drives the course in the racing direction on the right half of the road, slows for
/// bends and now and then pulls off to guard the radar station or the hangar for a while
/// (the bear looks around, the driver smokes). It waits for the Balalaikas rather than blocking the
/// runway. A moving obstacle with velocity, like the bus. Everything resets on restart.
/// The GAI post's ambush (the rally): the Kozlik waits a while just past the radar at every pass;
/// a car caught speeding there has it after it (<see cref="StartChase"/>), siren wailing and blue
/// beacon flashing. On the car's tail for a moment, both stop and the bear asks for an autograph
/// for his wife (<see cref="Caught"/>, then <see cref="EndAutograph"/>); left far behind or after
/// half a minute, he gives up and shakes his paw (<see cref="GaveUp"/>).
/// </summary>
public partial class KozlikPatrol : Node3D
{
    const float ModelScale = 1.05f;                   // modest stylisation; comparable with the player rally car
    const float Length = 4.0f * ModelScale, Width = 1.95f * ModelScale;
    const float Cruise = 15.5f, BendSpeed = 8.5f, DetourSpeed = 6.5f;
    const float Lane = 0.45f, LaneAside = 0.72f; // lateral offset (share of half width) normal / giving way to a Balalaika
    const float ObsRadius = Width * .5f;
    /// <summary>Its body for the others: a circle this big at the middle and HalfLength ahead and behind (the rails check of the autograph).</summary>
    public const float BodyRadius = ObsRadius, HalfLength = Length * .5f;
    const float GroundHalfTrack = .78f * ModelScale;

    enum Mode { Road, ToGuard, Guard, Back, Chase, Autograph }

    // The chase: flat out on the straights, quicker than on patrol through the bends, closing in to
    // TailGap metres behind the car; caught after CatchTime there, given up after GiveUpTime or GiveUpGap.
    /// <summary>The duty officer's UAZ in a chase has this much of the car's own performance: 250 % of the top speed and of the pull it has shown in this run (never less than the fixed ChaseMax and 4 m/s²).</summary>
    public const float ChasePerformance = 2.5f;
    float _carTopSeen, _carPullSeen;
    const float ChaseBrake = 9f;
    const float ChaseMax = 40f, ChaseBend = 13f, ChaseOut = 12f, TailGap = 6.5f, KissGap = 4.35f, RamDelta = 9.5f, CatchTime = 1.5f, GiveUpTime = 75f, GiveUpGap = 425f;      // (2.5 times the old 30 s and 170 m, the owner's order of 2026-11-26)

    class GuardSpot
    {
        public string Name;
        public Vector2 Spot, Face;
        public int Leave, Rejoin, Passes, Parity;
    }

    TrackData _t;
    TyreEffects _fx;
    public Node3D Model => _model;
    internal static readonly Vector3 SootPipe = new(0.6f, 0.4f, Length / 2f + 0.05f);
    BalalaikaSorties _jets;
    public HindSorties StrikeAircraft { get; set; }
    SovietBus _bus;
    readonly List<GuardSpot> _spots = new();
    readonly int[] _obs = new int[3];
    readonly RandomNumberGenerator _rng = new() { Seed = 1972 };
    int _rwFrom = -1;

    Mode _mode;
    float _s, _lat, _speed, _guardTimer, _clock, _puff, _soot, _dbg, _drink, _drinkCd, _wave, _waveCd, _hic, _hicCd, _angry, _smoke, _wheelSpin;
    GuardSpot _cur, _trapSpot;
    float _chaseT, _caughtT, _askT, _pause;
    bool _chaseOut, _kissing;
    int _chaseJoin, _carK = -1;
    float _gapToCar = float.MaxValue;     // in the chase: road metres to the car
    Node3D _beacon;
    MeshInstance3D _beaconL, _beaconR;
    OmniLight3D _beaconLight;
    SirenSound _siren;
    Vector2[] _path;
    float[] _pathLen;
    float _ps;
    bool _waiting;

    Node3D _model, _body, _driverHead, _driverArm, _bear, _bearHead, _bearArmR, _bearArmL, _bottle;
    const float BottleRest = 1.2f;       // left arm angle holding the bottle up in front of him
    readonly List<Node3D> _wheels = new();
    DieselSound _sound;

    /// <summary>Road start position in centre-line metres (test hook: set before Reset).</summary>
    public float StartS;
    /// <summary>Test hook: guard at every pass instead of every other one.</summary>
    public bool AlwaysGuard;
    /// <summary>Test hook: drive the centre line (straight through a car parked on it).</summary>
    public bool CentreLine;
    public Vector2 Position2D { get; private set; }
    public Vector2 Forward2D { get; private set; }
    public float Speed => _speed;
    public bool Guarding => _mode == Mode.Guard;
    /// <summary>The Kozlik's body, front at -Z, scaled by ModelScale (the night hangs its lamps on it).</summary>
    public Node3D Body => _body;
    /// <summary>Waiting in the ambush beside the GAI post.</summary>
    public bool AtTrap => _mode == Mode.Guard && _cur != null && _cur == _trapSpot;
    /// <summary>After the car, or stopped behind it for the autograph.</summary>
    public bool Chasing => _mode is Mode.Chase or Mode.Autograph;
    /// <summary>On the car's tail long enough: both stop for the autograph.</summary>
    public event Action Caught;
    /// <summary>Left behind or out of time: the chase is over.</summary>
    public event Action GaveUp;
    /// <summary>The car ran into us last tick (for commentary).</summary>
    public bool HitThisTick { get; private set; }
    // --- Berserk (2027-01-01): a hard hit by the car outside a chase sends the bear wild. He chases at once, never holds his fire, never settles for an autograph and never gives up
    // until both magazines and the launcher are empty; then he calms down and is on patrol again.
    
    /// <summary>Set by the scene: a hard hit may send him berserk now (the gun is allowed, and not yet this lap).</summary>
    public bool BerserkAllowed;
    public bool Berserk => _berserk;
    /// <summary>He has gone wild (a hard hit by the car).</summary>
    public event Action Berserked;
    /// <summary>The magazines and the launcher are spent and he calms down.</summary>
    public event Action BerserkOver;
    bool _berserk, _touched;
    float _berserkEndT, _touchGrace;      // (a few seconds after a chase or a fine the car may still be touching him: no offence taken)

    float _warnCd, _hitCd;
    float _turnFrom = float.NaN;      // how far along the road the turn-offs have been checked
    GuardSpot _turnSeen;              // the last turn-off passed (a metre exactly on it is not counted twice)
    /// <summary>Set by the race: which of the track's obstacles are the heavy vehicles' (MiKs, tanks, BTRs): he stops for them also when they stand in his way.</summary>
    public Func<int, bool> VehicleObstacle;
    /// <summary>His three circles, for those who steer round him (the tanks, the BTRs).</summary>
    public IEnumerable<(Vector2, float)> HullCircles()
    {
        if (!Visible) yield break;
        for (int k = -1; k <= 1; k++) yield return (Position2D + Forward2D * (k * Wheelbase * .5f), ObsRadius);
    }
    /// <summary>How long he has stood still (s).</summary>
    public float StoodFor { get; private set; }
    /// <summary>The road metre he is at or about to come back onto (null: standing guard beside the road), and whether he is after the car: what a MiK at the strip waits for.</summary>
    public (float S, bool Chasing)? OnRoad => _mode switch { Mode.Guard => null, Mode.Back when _cur != null => (_cur.Rejoin, false), _ => (_s, Chasing) };

    // The fine is a rear-end collision: the car's own collision response reports each contact with one of our three circles (CarSim.Contacts, told apart by Source and Part), and only a contact of OUR FRONT with the
    // car's REAR, while we are driving into it, counts. Nothing else does: not the distance, not a side, not a head-on, not a tree the car hit with us beside it.
    static int _nextSource = 1000;
    readonly int _source = ++_nextSource;
    long _lastSerial = -1;
    bool _serialUnknown = true;
    CarSim.ObstacleContact? _ram;
    float _ramDelta = RamDelta;      // how much faster than the car he closes in (the test hook lowers it for a light rear-end)
    /// <summary>The id the obstacles of this vehicle carry (Obstacle.Source), and the part of its front circle (Obstacle.Part).</summary>
    public int Source => _source;
    public const int FrontPart = 2;
    /// <summary>The contact that caught the car (null until it does): the collision response's own figures.</summary>
    public CarSim.ObstacleContact? LastRam { get; private set; }
    /// <summary>The last fine was not a collision: he had been behind the car and drove past it (his centre PassGap metres ahead of the car's along the road).</summary>
    public bool LastWasPass { get; private set; }
    bool _wasBehind;      // this chase: the car has been ahead of him
    /// <summary>How far ahead of the car's centre (road metres) his centre is when he is past it.</summary>
    public const float PassGap = 1.5f;

    // A rear-end collision, as the contact reports it: the car's tail circle, the contact normal pointing along the car's travel (from us to it), our nose pointing at the car, us driving into it
    // and a closing speed that is a collision and not a brush of the paint.
    const float RamNormal = 0.75f, RamAim = 0.7f, RamMinClosing = 0.3f, RamMinSpeed = 0.5f;

    /// <summary>
    /// A contact of our front circle with the car's rear, with us driving forward into it: the one thing that is a fine. `forward` is our heading, `speed` our speed along it (negative reversing).
    /// </summary>
    public static bool IsRearRam(in CarSim.ObstacleContact c, Vector2 forward, float speed)
    {
        if (c.Part != FrontPart || c.CarCircle != CarSim.RearCircle) return false;
        if (-c.LocalNormal.Z < RamNormal) return false;                  // the car's nose is -Z: struck from behind, the normal points forward
        float aim = c.WorldNormal.Dot(forward);
        if (aim < RamAim) return false;
        return c.Closing >= RamMinClosing && speed * aim >= RamMinSpeed;
    }

    /// <summary>Reads the car's new contacts: while chasing, the first rear-end ram is kept for DriveChase.</summary>
    void ConsumeContacts(CarSim car)
    {
        if (_serialUnknown) { _lastSerial = car.ContactSerial; _serialUnknown = false; return; }      // (the history is not ours: only what comes after the chase began)
        bool listening = _mode == Mode.Chase && !_chaseOut && _ram == null;
        foreach (var c in car.Contacts)
        {
            if (c.Serial <= _lastSerial) continue;
            if (c.Source == _source && !Chasing && _touchGrace <= 0f) _touched = true;      // (any touch at all: a scrape, a tap on the paint: the bear is touchy about it)
            if (listening && c.Source == _source && IsRearRam(c, Forward2D, _reverse ? -_speed : _speed)) { _ram = c; listening = false; }
        }
        _lastSerial = Math.Max(_lastSerial, car.ContactSerial);
    }
    readonly CCCPRacing.Race.EncounterGate _gate = new();
    RoadWarnings.PatrolState _patrolStateNow;      // RoadWarnings.cs: once per encounter

    public void Init(TrackData t, TyreEffects fx, BalalaikaSorties jets, SovietBus bus, float startS)
    {
        _t = t;
        _fx = fx;
        _jets = jets;
        _bus = bus;
        StartS = startS;
        int n = t.Center.Length;
        if (t.Runway != null) _rwFrom = ((int)t.Runway.From % n + n) % n;

        foreach (var p in t.Props)
        {
            var at = new Vector2(p.Position.X, p.Position.Z);
            if (p.Type == "radar")
            {
                // Park on the shoulder between the road and the radar fence, facing along the road.
                int ci = t.NearestCenter(at, out float d);
                Vector2 toRoad = (t.Center[ci] - at).Normalized();
                var spot = t.Id == "siberia" ? SiberiaRadar.Guard : at + toRoad * Math.Min(8.5f, d - t.HalfWidth[ci] - 1.5f);
                AddSpot("radar", spot, t.CenterDir(ci), 1);
            }
            else if (p.Type == "hangar")
            {
                // Beside the hangar mouth, off the Balalaikas' taxi line, looking across the apron.
                Vector2 outDir = new(MathF.Sin(p.Rotation), MathF.Cos(p.Rotation)), side = new(outDir.Y, -outDir.X);
                AddSpot("hangar", at + outDir * 19f - side * 14f, side, 0);
            }
        }
        for (int k = 0; k < _obs.Length; k++)
        {
            _obs[k] = t.Obstacles.Count;
            t.Obstacles.Add(new Obstacle(new Vector2(-1e4f, -1e4f), 0.1f));
        }
        BuildModel();
        _sound = new DieselSound { Voice=DieselSound.EngineVoice.Petrol, BaseRate=24, RatePerSpeed=3.3f, Body=.1f, Loudness=1, Reach=180, Position=new(0,.8f,-1.3f) };
        _model.AddChild(_sound);
        MarkTape();
        Reset();
    }

    /// <summary>The world tape parts: the model (it moves, the Kozlik node does not), body, crew, wheels (spinners), beacon lamps.</summary>
    void MarkTape()
    {
        Tape.Version(this, 4); Tape.Part(this, "root"); Tape.Part(_model, "model"); Tape.Part(_body, "body");
        Tape.Part(_driverHead, "driverHead"); Tape.Part(_driverArm, "driverArm");
        Tape.Part(_bear, "bear"); Tape.Part(_bearHead, "bearHead"); Tape.Part(_bearArmR, "bearArmR"); Tape.Part(_bearArmL, "bearArmL"); Tape.Part(_bottle, "bottle");
        Tape.Part(_gun, "gun"); Tape.Part(_muzzle, "muzzle"); Tape.Part(_flash, "flash"); Tape.Part(_flashLight, "flashLight"); Tape.Part(_tracer, "tracer"); Tape.Part(_launcher, "launcher");      // (the gun, version 3, 2026-12-31)
        Tape.Sound(_gun, TapeSoundChannel.GunFiring, () => _gunSound.Firing ? 1f : 0f, v => _gunSound.Firing = v > 0.5f);
        Tape.Part(_beacon, "beacon"); Tape.Part(_beaconL, "beaconL"); Tape.Part(_beaconR, "beaconR"); Tape.Part(_beaconLight, "beaconLight");
        for (int i = 0; i < _wheels.Count; i++) { Tape.Part(_wheels[i], "wheel" + i); Tape.Spin(_wheels[i], Vector3.Right, () => _wheelSpin); }
        Tape.Sound(_model, TapeSoundChannel.DieselSpeed, () => _sound.Speed, v => _sound.Speed = v);
    }

    void AddSpot(string name, Vector2 spot, Vector2 face, int parity)
    {
        int n = _t.Center.Length;
        int ci = _t.NearestCenter(spot, out _);
        var g = new GuardSpot
        {
            Name = name, Spot = spot, Face = face.Normalized(), Parity = parity,
            Leave = ((ci - 25) % n + n) % n,
            // The Siberia radar fence sits inside a tight serpentine: rejoin beside the bay,
            // rather than cutting through the enclosure towards a point 30 m further west.
            Rejoin = (ci + (name == "radar" && _t.Id == "siberia" ? 0 : 30)) % n,
        };
        _spots.Add(g);
        if (OS.HasEnvironment("KOZLIKDBG"))
            GD.Print($"Kozlik guard spot {name} at ({spot.X:F1},{spot.Y:F1}), leave {g.Leave} m, rejoin {g.Rejoin} m, clearance {StaticClearance(Leg(g, true)):F1} / {StaticClearance(Leg(g, false)):F1} m");
    }

    /// <summary>
    /// The GAI post's ambush: a spot beside the road 28 m of road past the radar (at: its road metre,
    /// side: +1 right of the racing direction, -1 left), visited at every pass and kept longer than the others.
    /// </summary>
    public void AddTrapSpot(int at, float side)
    {
        int n = _t.Center.Length, k = (at + 28) % n;
        Vector2 d = _t.CenterDir(k);
        AddSpot("gai", _t.Center[k] + new Vector2(-d.Y, d.X) * side * (_t.HalfWidth[k] + 4.5f), d, 0);
        _trapSpot = _spots[^1];
    }

    public void Reset()
    {
        MoverBlockers.SetGhost(this, null);
        _carTopSeen = _carPullSeen = 0f;
        int n = _t.Center.Length;
        _s = ((StartS % n) + n) % n;
        _mode = Mode.Road; _turnFrom = float.NaN; _turnSeen = null; StoodFor = 0;
        _aimYaw = _sightCd = 0f; _inSight = false;
        _berserk = _touched = false; _touchGrace = 0f; _berserkEndT = 0f;      // (a run restarted in the middle of his rage left him unable to lose his temper again)
        _steer = 0;
        _reverse = false;
        _driveDt = 0;
        _speed = Cruise;
        _lat = CentreLine ? 0 : Lane * _t.HalfWidth[(int)_s % n];
        _cur = null;
        _path = null;
        _waiting = false;
        _angry = _drink = _wave = _hic = _smoke = 0;
        _waveCd = 6f;
        _hicCd = 4f;
        _drinkCd = 11f;
        _warnCd = _hitCd = 0;
        _chaseT = _caughtT = _askT = _pause = 0;
        _chaseOut = false; _ram = null; _serialUnknown = true; _ramDelta = RamDelta; _wasBehind = false; LastWasPass = false;
        ResetArms();
        Siren(false);
        foreach (var g in _spots) g.Passes = 0;
        PlaceOnRoad(n);
        Position2D = _guidePosition;
        Forward2D = _guideForward;
        _velocity = Forward2D * _speed;
        Tick(0, null, 0);
    }

    // ------------------------------------------------------------ model

    void BuildModel()
    {
        _model = new Node3D { Name = "Kozlik" };
        AddChild(_model);
        _body = new Node3D { Scale = Vector3.One * ModelScale };
        _model.AddChild(_body);
        var olive = new Color(0.33f, 0.37f, 0.2f);
        var oliveDark = new Color(0.25f, 0.28f, 0.15f);
        var black = new Color(0.08f, 0.08f, 0.08f);
        var seat = new Color(0.2f, 0.15f, 0.1f);
        var chrome = new Color(0.55f, 0.55f, 0.52f);
        var b = _body;
        // Boxy body, front at -Z: lower tub, raised bonnet, open cabin with low side walls.
        b.AddChild(Props.Part(Props.Box(1.7f, 0.4f, 3.9f), olive, new Vector3(0, 0.75f, 0)));
        b.AddChild(Props.Part(Props.Box(1.7f, 0.32f, 1.4f), olive, new Vector3(0, 1.1f, -1.25f)));      // bonnet
        b.AddChild(Props.Part(Props.Box(1.5f, 0.02f, 2.5f), oliveDark * 0.7f, new Vector3(0, 0.96f, 0.65f)));  // cabin floor
        foreach (float s in new[] { -1f, 1f })
        {
            b.AddChild(Props.Part(Props.Box(0.1f, 0.34f, 2.55f), olive, new Vector3(s * 0.8f, 1.1f, 0.67f)));   // cabin sides
            b.AddChild(Props.Part(Props.Box(0.3f, 0.1f, 1.0f), oliveDark, new Vector3(s * 0.82f, 1.02f, -1.2f)));  // front wings
            b.AddChild(Props.Part(Props.Box(0.3f, 0.1f, 1.0f), oliveDark, new Vector3(s * 0.82f, 1.02f, 1.2f)));   // rear wings
        }
        b.AddChild(Props.Part(Props.Box(1.7f, 0.34f, 0.1f), olive, new Vector3(0, 1.1f, 1.9f)));        // tailgate
        // Front: grille slots, round headlights, bumper. Red star on the bonnet.
        b.AddChild(Props.Part(Props.Box(1.1f, 0.55f, 0.05f), black, new Vector3(0, 0.95f, -1.96f)));
        for (int k = -3; k <= 3; k++)
            b.AddChild(Props.Part(Props.Box(0.06f, 0.5f, 0.05f), oliveDark, new Vector3(k * 0.14f, 0.95f, -1.99f)));
        foreach (float s in new[] { -1f, 1f })
        {
            b.AddChild(Props.Part(Props.Cyl(0.15f, 0.08f, 10), chrome, new Vector3(s * 0.66f, 1.02f, -1.97f), new Vector3(90, 0, 0)));
            b.AddChild(Props.Part(Props.Cyl(0.11f, 0.1f, 10), new Color(1f, 0.95f, 0.7f), new Vector3(s * 0.66f, 1.02f, -1.99f), new Vector3(90, 0, 0)));
            b.AddChild(Props.Part(Props.Box(0.14f, 0.12f, 0.05f), new Color(0.7f, 0.08f, 0.05f), new Vector3(s * 0.65f, 0.85f, 1.97f)));   // tail lights
        }
        b.AddChild(Props.Part(Props.Box(1.95f, 0.14f, 0.14f), black, new Vector3(0, 0.6f, -2.02f)));
        b.AddChild(Props.Part(Props.Box(1.95f, 0.14f, 0.14f), black, new Vector3(0, 0.6f, 2.0f)));
        var red = new Color(0.8f, 0.1f, 0.08f);
        for (int k = 0; k < 5; k++)   // five-pointed star from thin rays
            b.AddChild(Props.Part(Props.Box(0.08f, 0.02f, 0.26f), red, new Vector3(0, 1.265f, -1.2f), new Vector3(0, k * 72f, 0)));
        // Windscreen frame (folded up), dashboard, steering wheel.
        var screen = new Node3D { Position = new Vector3(0, 1.26f, -0.55f), RotationDegrees = new Vector3(-12, 0, 0) };
        b.AddChild(screen);
        foreach (float s in new[] { -1f, 1f })
            screen.AddChild(Props.Part(Props.Box(0.07f, 0.6f, 0.07f), oliveDark, new Vector3(s * 0.8f, 0.3f, 0)));
        screen.AddChild(Props.Part(Props.Box(1.67f, 0.08f, 0.08f), oliveDark, new Vector3(0, 0.6f, 0)));
        screen.AddChild(Props.Part(Props.Box(1.55f, 0.5f, 0.02f), new Color(0.55f, 0.66f, 0.72f), new Vector3(0, 0.32f, 0)));
        b.AddChild(Props.Part(Props.Box(1.5f, 0.2f, 0.15f), black, new Vector3(0, 1.2f, -0.45f)));
        b.AddChild(Props.Part(Props.Cyl(0.18f, 0.04f, 10), black, new Vector3(-0.4f, 1.38f, -0.25f), new Vector3(60, 0, 0)));
        // Seats: two up front, a bench at the back for the bear.
        foreach (float s in new[] { -1f, 1f })
        {
            b.AddChild(Props.Part(Props.Box(0.55f, 0.12f, 0.5f), seat, new Vector3(s * 0.4f, 1.02f, 0.1f)));
            b.AddChild(Props.Part(Props.Box(0.55f, 0.5f, 0.12f), seat, new Vector3(s * 0.4f, 1.3f, 0.38f)));
        }
        b.AddChild(Props.Part(Props.Box(1.5f, 0.12f, 0.55f), seat, new Vector3(0, 1.02f, 1.25f)));
        b.AddChild(Props.Part(Props.Box(1.5f, 0.45f, 0.12f), seat, new Vector3(0, 1.28f, 1.62f)));
        // Folded canvas top behind the bench, whip antenna, spare wheel on the tailgate.
        b.AddChild(Props.Part(Props.Box(1.6f, 0.2f, 0.32f), new Color(0.4f, 0.4f, 0.28f), new Vector3(0, 1.35f, 1.8f)));
        b.AddChild(Props.Part(Props.Cyl(0.015f, 1.8f, 4), black, new Vector3(0.78f, 2.1f, 1.8f)));
        b.AddChild(Props.Part(Props.Cyl(0.42f, 0.26f, 10), black, new Vector3(0.25f, 1.05f, 2.12f), new Vector3(90, 0, 0)));
        b.AddChild(Props.Part(Props.Cyl(0.22f, 0.28f, 8), olive, new Vector3(0.25f, 1.05f, 2.13f), new Vector3(90, 0, 0)));
        // Big off-road tyres (spin with speed).
        foreach (float z in new[] { -1.2f, 1.2f })
        foreach (float s in new[] { -1f, 1f })
        {
            var w = new Node3D { Position = new Vector3(s * 0.78f, 0.44f, z) };
            b.AddChild(w);
            w.AddChild(Props.Part(Props.Cyl(0.44f, 0.34f, 8), black, Vector3.Zero, new Vector3(0, 0, 90)));
            w.AddChild(Props.Part(Props.Cyl(0.2f, 0.36f, 6), olive, Vector3.Zero, new Vector3(0, 0, 90)));
            _wheels.Add(w);
        }

        BuildDriver();
        BuildBear();
        BuildBeacon();
    }

    /// <summary>Two big blue lamps on the ends of the windscreen frame (either side of the crew, so the
    /// chase camera sees them past the bear's cap), flashing in turn in the chase; a blue light around them at night.</summary>
    void BuildBeacon()
    {
        _beacon = new Node3D { Position = new Vector3(0, 1.93f, -0.62f), Visible = false };
        _body.AddChild(_beacon);
        _beacon.AddChild(Props.Part(Props.Box(1.8f, 0.06f, 0.2f), new Color(0.1f, 0.1f, 0.12f), Vector3.Zero));
        MeshInstance3D Lamp(float x) => new()
        {
            Mesh = Props.Box(0.42f, 0.34f, 0.34f),
            Position = new Vector3(x, 0.2f, 0),
            MaterialOverride = NightGlow.Keep(new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.45f, 1f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _beaconL = Lamp(-0.72f);
        _beaconR = Lamp(0.72f);
        _beacon.AddChild(_beaconL);
        _beacon.AddChild(_beaconR);
        _beaconLight = new OmniLight3D { LightColor = new Color(0.3f, 0.5f, 1f), OmniRange = 12f, LightEnergy = 1.6f, ShadowEnabled = false, Visible = false, Position = new Vector3(0, 0.6f, 0) };
        _beacon.AddChild(_beaconLight);
        _siren = new SirenSound { Loudness = -2f };
        _model.AddChild(_siren);
    }

    void Siren(bool on)
    {
        if (_beacon == null) return;
        _beacon.Visible = on;
        _beaconLight.Visible = on;
        _siren.On = on;
    }

    void BuildDriver()
    {
        var tunic = new Color(0.36f, 0.38f, 0.24f);
        var capGreen = new Color(0.44f, 0.52f, 0.3f);
        var skin = new Color(0.86f, 0.66f, 0.56f);
        // Left-hand drive: the driver sits on the -X seat.
        var d = new Node3D { Position = new Vector3(-0.4f, 1.08f, 0.1f) };
        _body.AddChild(d);
        d.AddChild(Props.Part(Props.Box(0.5f, 0.55f, 0.32f), tunic, new Vector3(0, 0.28f, 0)));
        d.AddChild(Props.Part(Props.Box(0.54f, 0.08f, 0.3f), new Color(0.75f, 0.1f, 0.08f), new Vector3(0, 0.52f, 0)));   // shoulder boards
        d.AddChild(Props.Part(Props.Box(0.12f, 0.12f, 0.45f), tunic, new Vector3(0.2f, 0.42f, -0.25f)));   // right arm on the wheel
        _driverArm = new Node3D { Position = new Vector3(-0.28f, 0.5f, -0.05f) };                          // left arm: wheel / cigarette
        d.AddChild(_driverArm);
        _driverArm.AddChild(Props.Part(Props.Box(0.12f, 0.12f, 0.45f), tunic, new Vector3(0, 0, -0.2f)));
        _driverArm.AddChild(Props.Part(Props.Box(0.03f, 0.03f, 0.12f), new Color(0.95f, 0.95f, 0.9f), new Vector3(0, 0.05f, -0.45f)));  // papirosa
        _driverHead = new Node3D { Position = new Vector3(0, 0.72f, 0) };
        d.AddChild(_driverHead);
        _driverHead.AddChild(Props.Part(Props.Ball(0.16f), skin, Vector3.Zero));
        _driverHead.AddChild(Props.Part(Props.Box(0.2f, 0.04f, 0.04f), new Color(0.2f, 0.14f, 0.1f), new Vector3(0, -0.06f, -0.15f)));   // moustache
        // The furazhka: an aerodrome-sized crown, red band, black visor, gold badge.
        _driverHead.AddChild(Props.Part(Props.Cyl(0.2f, 0.12f, 12), new Color(0.85f, 0.1f, 0.08f), new Vector3(0, 0.15f, 0)));
        _driverHead.AddChild(Props.Part(Props.Cyl(0.22f, 0.14f, 12, 0.44f), capGreen, new Vector3(0, 0.28f, 0)));
        _driverHead.AddChild(Props.Part(Props.Box(0.3f, 0.03f, 0.18f), new Color(0.05f, 0.05f, 0.05f), new Vector3(0, 0.1f, -0.24f), new Vector3(-15, 0, 0)));
        _driverHead.AddChild(Props.Part(Props.Box(0.1f, 0.1f, 0.03f), new Color(0.95f, 0.78f, 0.2f), new Vector3(0, 0.16f, -0.22f)));
    }

    void BuildBear()
    {
        var fur = new Color(0.4f, 0.25f, 0.13f);
        var furLight = new Color(0.58f, 0.42f, 0.26f);
        var dark = new Color(0.06f, 0.05f, 0.04f);
        // Sits upright on the back bench, bigger than the driver.
        _bear = new Node3D { Position = new Vector3(0.1f, 1.05f, 1.2f), Scale = Vector3.One * 1.15f };
        _body.AddChild(_bear);
        var torso = Props.Part(Props.Ball(0.55f, 8), fur, new Vector3(0, 0.55f, 0));
        torso.Scale = new Vector3(1f, 1.2f, 0.85f);
        _bear.AddChild(torso);
        _bear.AddChild(Props.Part(Props.Ball(0.36f, 8), furLight, new Vector3(0, 0.45f, -0.25f)));     // belly
        foreach (float s in new[] { -1f, 1f })
        {
            _bear.AddChild(Props.Part(Props.Ball(0.24f), fur, new Vector3(s * 0.28f, 0.1f, -0.45f)));  // thighs forward
            _bear.AddChild(Props.Part(Props.Ball(0.14f), furLight, new Vector3(s * 0.3f, 0.02f, -0.72f)));  // soles
        }
        _bearHead = new Node3D { Position = new Vector3(0, 1.45f, -0.05f) };
        _bear.AddChild(_bearHead);
        _bearHead.AddChild(Props.Part(Props.Ball(0.34f, 8), fur, Vector3.Zero));
        foreach (float s in new[] { -1f, 1f })
        {
            _bearHead.AddChild(Props.Part(Props.Ball(0.12f), fur, new Vector3(s * 0.25f, 0.26f, 0.02f)));      // round ears
            _bearHead.AddChild(Props.Part(Props.Ball(0.06f), furLight, new Vector3(s * 0.25f, 0.27f, -0.06f)));
            _bearHead.AddChild(Props.Part(Props.Ball(0.045f), dark, new Vector3(s * 0.13f, 0.08f, -0.29f)));    // eyes
        }
        _bearHead.AddChild(Props.Part(Props.Ball(0.16f), furLight, new Vector3(0, -0.07f, -0.3f)));   // snout
        if (_t.Zone)
        {
            // In the zone the duty officer wears his gas mask: a grey rubber face over the snout,
            // two round glass eyes, the filter can hanging under the chin.
            var rubber = new Color(0.28f, 0.3f, 0.27f);
            _bearHead.AddChild(Props.Part(Props.Ball(0.3f, 8), rubber, new Vector3(0, -0.04f, -0.2f)));
            foreach (float sx in new[] { -1f, 1f })
            {
                _bearHead.AddChild(Props.Part(Props.Cyl(0.09f, 0.06f, 10), new Color(0.12f, 0.12f, 0.12f), new Vector3(sx * 0.13f, 0.06f, -0.44f), new Vector3(90, 0, 0)));
                _bearHead.AddChild(Props.Part(Props.Cyl(0.065f, 0.07f, 10), new Color(0.55f, 0.68f, 0.74f), new Vector3(sx * 0.13f, 0.06f, -0.46f), new Vector3(90, 0, 0)));
            }
            _bearHead.AddChild(Props.Part(Props.Cyl(0.05f, 0.16f, 6), rubber, new Vector3(0, -0.2f, -0.46f), new Vector3(60, 0, 0)));   // the hose
            _bearHead.AddChild(Props.Part(Props.Cyl(0.1f, 0.2f, 10), new Color(0.36f, 0.4f, 0.3f), new Vector3(0, -0.36f, -0.5f)));        // the filter can
        }
        else
            _bearHead.AddChild(Props.Part(Props.Ball(0.08f), new Color(0.78f, 0.12f, 0.1f), new Vector3(0, -0.02f, -0.45f)));   // red drinker's nose
        // The bear is the duty officer of the area: a tall furazhka that leaves no doubt how important
        // he is, but narrow enough that his ears and face still show. Red band, gold oak-leaf braid on
        // the visor, a big gold badge. It turns with his head.
        var capKhaki = new Color(0.46f, 0.47f, 0.32f);
        var capRed = new Color(0.72f, 0.08f, 0.07f);
        var gold = new Color(0.95f, 0.76f, 0.2f);
        var cap = new Node3D { Position = new Vector3(0, 0.36f, 0.04f), RotationDegrees = new Vector3(-6, 0, 0) };
        _bearHead.AddChild(cap);
        cap.AddChild(Props.Part(Props.Cyl(0.27f, 0.2f, 12), capRed, new Vector3(0, 0.08f, 0)));                  // band, between the ears
        cap.AddChild(Props.Part(Props.Cyl(0.29f, 0.36f, 14, 0.62f), capKhaki, new Vector3(0, 0.34f, 0)));       // tall crown flaring out
        cap.AddChild(Props.Part(Props.Cyl(0.63f, 0.05f, 14), capRed, new Vector3(0, 0.52f, 0)));               // piping
        cap.AddChild(Props.Part(Props.Cyl(0.6f, 0.07f, 14), capKhaki, new Vector3(0, 0.56f, 0)));              // top
        cap.AddChild(Props.Part(Props.Box(0.5f, 0.04f, 0.26f), dark, new Vector3(0, 0f, -0.34f), new Vector3(-24, 0, 0)));   // visor
        cap.AddChild(Props.Part(Props.Box(0.44f, 0.05f, 0.06f), gold, new Vector3(0, 0.03f, -0.3f), new Vector3(-24, 0, 0)));   // oak-leaf braid
        cap.AddChild(Props.Part(Props.Box(0.3f, 0.26f, 0.05f), gold, new Vector3(0, 0.36f, -0.52f), new Vector3(20, 0, 0)));    // badge
        cap.AddChild(Props.Part(Props.Box(0.12f, 0.12f, 0.04f), capRed, new Vector3(0, 0.36f, -0.55f), new Vector3(20, 0, 0))); // star on it
        _bearArmR = new Node3D { Position = new Vector3(0.45f, 0.95f, -0.05f) };
        _bearArmL = new Node3D { Position = new Vector3(-0.45f, 0.95f, -0.05f) };
        _bear.AddChild(_bearArmR);
        _bear.AddChild(_bearArmL);
        foreach (var arm in new[] { _bearArmR, _bearArmL })
        {
            arm.AddChild(Props.Part(Props.Box(0.26f, 0.6f, 0.26f), fur, new Vector3(0, -0.3f, 0)));
            arm.AddChild(Props.Part(Props.Ball(0.16f), fur, new Vector3(0, -0.62f, 0)));
        }
        // A big clear bottle of vodka with a red label, held up in front of him so nobody misses it.
        _bottle = new Node3D { Position = new Vector3(0, -0.64f, -0.08f), Rotation = new Vector3(-BottleRest, 0, 0) };
        _bearArmL.AddChild(_bottle);
        _bottle.AddChild(Props.Part(Props.Cyl(0.12f, 0.46f, 8), new Color(0.86f, 0.92f, 0.96f), new Vector3(0, 0.2f, 0)));
        _bottle.AddChild(Props.Part(Props.Cyl(0.125f, 0.16f, 8), new Color(0.85f, 0.1f, 0.08f), new Vector3(0, 0.2f, 0)));   // label
        _bottle.AddChild(Props.Part(Props.Cyl(0.05f, 0.18f, 6), new Color(0.86f, 0.92f, 0.96f), new Vector3(0, 0.52f, 0)));  // neck
        _bottle.AddChild(Props.Part(Props.Cyl(0.055f, 0.05f, 6), new Color(0.85f, 0.1f, 0.08f), new Vector3(0, 0.63f, 0)));  // cap
        _bearArmR.AddChild(Props.Part(Props.Box(0.3f, 0.16f, 0.3f), capRed, new Vector3(0, -0.2f, 0)));   // duty officer's armband
        BuildGun();      // KozlikPatrol.Fire.cs: out of sight until a chase in the rally
    }

    /// <summary>The bear hiccups now and then (a speech bubble over his head).</summary>
    public IEnumerable<(Vector3 pos, string text)> ActiveShouts()
    {
        if (_bearHead == null || !_model.Visible) yield break;
        if (_mode == Mode.Autograph && _askT > 0.6f)
            yield return (_bearHead.GlobalPosition + Vector3.Up * 1.6f, _askT < 4.2f ? "АВТОГРАФ ДЛЯ ЖЕНЫ?" : "СПАСИБО!");
        else if (_hic > 0 && _mode != Mode.Chase)
            yield return (_bearHead.GlobalPosition + Vector3.Up * 1.6f, "ИК!");
    }

    // ------------------------------------------------------------ driving

    /// <summary>Advance and update pose/obstacles. car may be null; impact is the car's last hit strength.</summary>
    public void Tick(float dt, CarSim car, float impact)
    {
        _clock += dt;
        _touchGrace -= dt;
        _driveDt = dt;
        _previousSpeed = _speed;
        if (car != null)
        {
            _carTopSeen = Math.Max(_carTopSeen, car.Speed);
            _carPullSeen = Math.Max(_carPullSeen - 0.05f * dt, car.DriveAcceleration);      // (the peak pull, forgotten slowly)
            ConsumeContacts(car);
        }
        int n = _t.Center.Length;
        switch (_mode)
        {
            case Mode.Road: DriveRoad(dt, n); break;
            case Mode.ToGuard: DrivePath(dt, true); break;
            case Mode.Guard:
                _speed = 0;
                _guardTimer -= dt;
                if (_guardTimer <= 0)
                {
                    var leg = Leg(_cur, false);
                    _waiting = PathBlocked(leg);
                    if (!_waiting) { SetPath(leg); SetMode(Mode.Back); }
                }
                break;
            case Mode.Back: DrivePath(dt, false); break;
            case Mode.Chase: DriveChase(dt, n, car); break;
            case Mode.Autograph: DriveAutograph(dt, n, car); break;
        }
        // Other traffic on the road: slow down behind it, stop short of it (the bus, tractors, ploughs, a tank, a column).
        float trafficCap = TrafficCap();
        if (_speed > trafficCap) _speed = Mathf.MoveToward(_speed, trafficCap, ChaseBrake * dt);
        AdvanceVehicle(dt);
        StoodFor = _speed < 0.3f ? StoodFor + dt : 0f;
        if (KozlikDbg) CheckOverlap();
        if (_beacon != null && _beacon.Visible)
        {
            // Two flashes a second, left and right lamps in turn.
            float ph = (_clock * 2f) % 1f;
            _beaconL.Visible = ph < 0.4f;
            _beaconR.Visible = ph >= 0.5f && ph < 0.9f;
            _beaconLight.Visible = _beaconL.Visible || _beaconR.Visible;
        }

        // Pose on the ground, pitched and rolled with it.
        Vector2 pos = Position2D, fwd = Forward2D, right = new(-fwd.Y, fwd.X);
        float hF = _t.MeshHeight(pos.X + fwd.X * (Wheelbase*.5f), pos.Y + fwd.Y * (Wheelbase*.5f));
        float hB = _t.MeshHeight(pos.X - fwd.X * (Wheelbase*.5f), pos.Y - fwd.Y * (Wheelbase*.5f));
        float hR = _t.MeshHeight(pos.X + right.X * GroundHalfTrack, pos.Y + right.Y * GroundHalfTrack);
        float hL = _t.MeshHeight(pos.X - right.X * GroundHalfTrack, pos.Y - right.Y * GroundHalfTrack);
        var basis = new Basis(Vector3.Up, TrackData.YawFor(fwd))
                  * new Basis(Vector3.Right, MathF.Atan2(hF - hB, Wheelbase))
                  * new Basis(Vector3.Back, MathF.Atan2(hR - hL, GroundHalfTrack*2) * 0.8f);
        _model.GlobalTransform = new Transform3D(basis, new Vector3(pos.X, (hF + hB) * 0.5f, pos.Y));
        _body.Position = new Vector3(0, MathF.Sin(_clock * 11f) * 0.025f * Math.Min(1f, _speed / 8f), 0);   // bouncing on the leaf springs
        _wheelSpin -= (_reverse ? -_speed : _speed) * dt / (0.44f * ModelScale);
        foreach (var w in _wheels) w.Rotation = new Vector3(_wheelSpin, w.Position.Z < 0 ? -_steer : 0, 0);

        Vector2 vel = _velocity;
        // Solid, as any vehicle, until the fine: the chase ends in a real rear-end collision (the car's own response). Once the car is caught (the autograph) he is not solid to it:
        // the car held and shoved ahead must not be hit again, and again, while he signs.
        bool ghost = _mode == Mode.Autograph;
        for (int k = 0; k < _obs.Length; k++)
            _t.Obstacles[_obs[k]] = ghost ? new Obstacle(new Vector2(-1e4f, -1e4f), 0.1f) : new Obstacle(pos + fwd * (k - 1) * (Wheelbase*.5f), ObsRadius, vel, Material: ImpactMaterial.Metal, Source: _source, Part: k, Height: ObstacleHeights.Kozlik);
        // Not solid to the car, but a vehicle like any other to the traffic: the bus, the tractors, the ploughs, the BTRs and the tanks stop for it (MoverBlockers.Ghosts)
        if (ghost)
        {
            var circles = new MoverBlockers.Circle[_obs.Length];
            for (int k = 0; k < circles.Length; k++) circles[k] = new MoverBlockers.Circle(pos + fwd * (k - 1) * (Wheelbase * .5f), ObsRadius, vel);
            MoverBlockers.SetGhost(this, circles);
        }
        else MoverBlockers.SetGhost(this, null);

        HitThisTick = false;
        bool touched = _touched; _touched = false;
        if (car != null && dt > 0 && !Chasing && (impact > 2f || touched) && pos.DistanceTo(new Vector2(car.Pos.X, car.Pos.Z)) < Length * 0.5f + 3f)
        {
            if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik hit: impact {impact:F1}, berserk allowed {BerserkAllowed}, touched {touched}");
            if (BerserkAllowed) BeginBerserk();
            else if (impact > 2f) HitThisTick = true;
            _angry = 3f;
            if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik hit by the car at {_clock:F1} s, impact {impact:F1}, car {car.Speed * 3.6f:F0} km/h");
        }
        Animate(dt, car);
        if (dt > 0) { GunTick(dt, car); GunArms(Firing ? MathF.Sin(_clock * 55f) * 0.03f : 0f); }

        if (dt > 0)
        {
            _sound.Speed = _speed;
            Vector3 pipe = _model.GlobalTransform * SootPipe;
            Vector3 fwd3 = -_model.GlobalTransform.Basis.Z.Normalized();
            _fx.EngineSoot(pipe, -fwd3, fwd3 * _speed, Mathf.Clamp(_speed / 10f, 0.25f, 1f), 1f, ref _soot, dt);      // the player's diesel smoke
            _dbg -= dt;
            if (_dbg <= 0 && OS.HasEnvironment("KOZLIKDBG"))
            {
                _dbg = 2f;
                GD.Print($"Kozlik {_mode}{(_waiting ? " (waiting)" : "")} s={_s:F0} pos=({pos.X:F0},{pos.Y:F0}) {_speed * 3.6f:F0} km/h lat={_lat:F1}{(_cur != null ? " at " + _cur.Name : "")}{(_beacon is { Visible: true } ? $" BEACON L{(_beaconL.Visible ? 1 : 0)}R{(_beaconR.Visible ? 1 : 0)}" : "")}");
            }
        }
    }

    void SetMode(Mode m)
    {
        if (m == Mode.Road) { _turnFrom = float.NaN; _turnSeen = null; }
        _mode = m;
        if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik -> {m}{(_cur != null ? " (" + _cur.Name + ")" : "")} at {_clock:F1} s");
    }

    /// <summary>
    /// The car is out of the world's hands (the dosimetric check at Atomgrad's line: the car stands or is driven by the service, and nothing it touches is checked): he stands aside
    /// at once, as after the autograph, and does not move until this is false again.
    /// </summary>
    public bool HoldStill { get; set; }

    void DriveRoad(float dt, int n)
    {
        int i = (int)_s % n;
        if (HoldStill) _pause = Math.Max(_pause, 0.1f);
        if (_pause > 0)
        {
            // After the autograph: stand aside a moment and let the car get away first (and, at a level crossing, until its lamps stop blinking: WaitAtCrossing).
            _pause -= dt;
            if (WaitAtCrossing) _pause = Math.Max(_pause, 0.1f);
            _speed = 0;
            _lat = Mathf.MoveToward(_lat, LaneAside * _t.HalfWidth[i], 1.5f * dt);
            PlaceOnRoad(n);
            return;
        }
        // Slow for the bends ahead.
        float turn = 0;
        Vector2 d0 = _t.CenterDir(i);
        for (int k = 5; k < 40; k += 5)
            turn = Math.Max(turn, MathF.Abs(d0.AngleTo(_t.CenterDir((i + k) % n))));
        float target = Mathf.Lerp(Cruise, BendSpeed, Math.Clamp(turn / 0.9f, 0, 1));

        // The next guard spot that is due: slow down for the turn-off.
        GuardSpot due = null;
        float dueDist = float.MaxValue;
        foreach (var g in _spots)
        {
            float d = ((g.Leave - _s) % n + n) % n;
            if (d < dueDist && d < 40f && Due(g)) { due = g; dueDist = d; }
        }
        if (due != null) target = Math.Min(target, MathF.Sqrt(DetourSpeed * DetourSpeed + 2f * 3f * dueDist));

        // Runway: wait at its threshold while a Balalaika is rolling or taxiing across; on it, keep well right.
        bool busy = false;
        _waiting = false;
        if ((_jets != null || StrikeAircraft != null) && _rwFrom >= 0)
        {
            float toRw = ((_rwFrom - _s) % n + n) % n;
            if ((_jets?.RunwayBusyAt(_t.Center[(_rwFrom + 12) % n]) ?? false) || (_jets?.JetOnGroundNear(_t.Center[_rwFrom], 18f) ?? false)
                || (StrikeAircraft?.RunwayBusyAt(_t.Center[(_rwFrom + 12) % n]) ?? false) || (StrikeAircraft?.JetOnGroundNear(_t.Center[_rwFrom], 18f) ?? false))
            {
                busy = true;
                if (toRw < 30f && toRw > 1f)
                {
                    target = Math.Min(target, Math.Max(0f, (toRw - 4f) * 0.6f));
                    _waiting = true;
                }
            }
        }
        float laneTarget = CentreLine ? 0 : (busy ? LaneAside : Lane) * _t.HalfWidth[i];
        float pass = OvertakeLane(i, n, target);
        if (!float.IsNaN(pass)) laneTarget = pass;
        _lat = Mathf.MoveToward(_lat, laneTarget, (float.IsNaN(pass) ? 1.2f : 2.4f) * dt);

        _speed = Mathf.MoveToward(_speed, target, (target < _speed ? 4f : 2.2f) * dt);
        // The stretch checked for turn-offs goes on from where the last check ended: the road metre follows the vehicle itself (AdvanceVehicle), and on the inside of a bend it gets
        // ahead of speed * time, so a turn-off between two ticks was driven past without being seen (the ambush on Poligon 17 never came, 2027-01-01).
        float prev = float.IsNaN(_turnFrom) ? _s : _turnFrom;
        float moved = _speed * dt;
        _s = (_s + moved) % n;
        float span = ((_s - prev) % n + n) % n;
        if (span > n - 5f) span = 0f;                        // (a little back: that stretch has been checked)
        else if (span > 10f) { prev = ((_s - moved) % n + n) % n; span = moved; }      // (put somewhere else)
        if (dt > 0 && span > 0f) _turnFrom = _s;

        PlaceOnRoad(n);

        // Crossing a turn-off point: every other pass (per spot) pull off and stand guard.
        if (dt <= 0) return;
        foreach (var g in _spots)
        {
            float d = ((g.Leave - prev) % n + n) % n;
            if (span <= 0f || d > span || d <= 0f && span > 0f && _turnSeen == g) continue;
            _turnSeen = g;
            bool go = Due(g);
            g.Passes++;
            if (!go) continue;
            _cur = g;
            var leg = Leg(g, true);
            if (PathBlocked(leg))      // traffic in the way: next time
            {
                if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik: the way to {g.Name} is blocked by {_blockedBy} at {_clock:F1} s");
                _cur = null; continue;
            }
            SetPath(leg);
            SetMode(Mode.ToGuard);
            break;
        }
    }

    bool Due(GuardSpot g) => !CentreLine && (AlwaysGuard || g == _trapSpot || (SkipsTrap(g) ? g.Passes % 4 == 2 : (g.Passes + g.Parity) % 2 == 0));

    /// <summary>Standing guard there takes him past the GAI ambush's turn-off (Siberia's hangar bays): done more seldom, or he would hardly ever wait for speeders.</summary>
    bool SkipsTrap(GuardSpot g)
    {
        if (_trapSpot == null || g == _trapSpot) return false;
        int n = _t.Center.Length;
        return ((_trapSpot.Leave - g.Leave) % n + n) % n < ((g.Rejoin - g.Leave) % n + n) % n;
    }

    /// <summary>Position and heading from the road metre and the lateral offset.</summary>
    void PlaceOnRoad(int n, bool back = false)
    {
        float aim = ((_s + (_driveDt > 0 ? (back ? -SteeringLookAhead : SteeringLookAhead) : 0)) % n + n) % n;
        int i = (int)aim % n;
        float f = aim - MathF.Floor(aim);
        Vector2 c = _t.Center[i].Lerp(_t.Center[(i + 1) % n], f);
        Vector2 fwd = _t.CenterDir(i).Lerp(_t.CenterDir((i + 1) % n), f).Normalized();
        _guidePosition = c + new Vector2(-fwd.Y, fwd.X) * _lat;
        _guideForward = fwd;
    }

    // ------------------------------------------------------------ the GAI chase

    /// <summary>Test (--gai-chase): standing in the GAI ambush from the start, for a long while.</summary>
    public void GuardAtTrap()
    {
        if (_trapSpot == null) return;
        _cur = _trapSpot;
        Position2D = _trapSpot.Spot;
        Forward2D = _trapSpot.Face;
        _speed = 0;
        _velocity = Vector2.Zero;
        _reverse = false;
        _steer = 0;
        _guardTimer = 1e4f;
        SetMode(Mode.Guard);
        Tick(0, null, 0);
    }

    /// <summary>The car has hit him hard: after it, at once, from wherever he stands.</summary>
    public void BeginBerserk()
    {
        if (Chasing || _berserk) return;
        int n = _t.Center.Length;
        if (_mode == Mode.Road) { _chaseOut = false; _cur = null; _path = null; }
        else
        {
            _chaseJoin = (_t.NearestCenter(Position2D, out _) + 10) % n;
            Vector2 rd = _t.CenterDir(_chaseJoin);
            SetPath(Hermite(Position2D, Forward2D, _t.Center[_chaseJoin] + new Vector2(-rd.Y, rd.X) * (Lane * _t.HalfWidth[_chaseJoin]), rd));
            _chaseOut = true;
        }
        _carK = -1;
        ResetArms();
        _chaseT = _caughtT = 0; _kissing = false; _ram = null; LastRam = null; _serialUnknown = true; _wasBehind = false; LastWasPass = false;
        _waiting = false; _berserk = true; _berserkEndT = 0;
        Siren(true);
        SetMode(Mode.Chase);
        if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik goes berserk at {_clock:F1} s");
        Berserked?.Invoke();
    }

    /// <summary>A car caught speeding past the ambush: out of the spot and after it.</summary>
    public void StartChase()
    {
        if (_mode != Mode.Guard || _cur == null) return;
        // A short dash onto the road just ahead of the spot, behind the car that has passed it.
        int n = _t.Center.Length;
        _chaseJoin = (_t.NearestCenter(_cur.Spot, out _) + 10) % n;
        Vector2 rd = _t.CenterDir(_chaseJoin);
        SetPath(Hermite(_cur.Spot, _cur.Face, _t.Center[_chaseJoin] + new Vector2(-rd.Y, rd.X) * (Lane * _t.HalfWidth[_chaseJoin]), rd));
        _carK = -1;
        _chaseOut = true;
        ResetArms();
        _chaseT = _caughtT = 0; _kissing = false; _ram = null; LastRam = null; _serialUnknown = true; _wasBehind = false; LastWasPass = false;
        _waiting = false;
        Siren(true);
        SetMode(Mode.Chase);
    }

    /// <summary>The race no longer has the car to chase (wrecked, towed, the run over): back on patrol.</summary>
    public void StopChase()
    {
        if (!Chasing) return;
        EndChase();
    }

    /// <summary>The autograph is signed: stand aside, then back on patrol.</summary>
    public void EndAutograph()
    {
        if (_mode != Mode.Autograph) return;
        _pause = 4f;
        EndChase();
    }

    void EndChase()
    {
        _berserk = false; _touchGrace = 4f; _touched = false;
        _kissing = false;
        _keepGap = 0f; BackOffRails = false;
        _ram = null;
        Siren(false);
        if (_chaseOut)
        {
            _s = _t.NearestCenter(Position2D, out _);
            _lat = Lane * _t.HalfWidth[(int)_s];
        }
        _chaseOut = false;
        _cur = null;
        _path = null;
        _gapToCar = float.MaxValue;
        SetMode(Mode.Road);
    }

    /// <summary>The car's road metre (followed from the last one, so a hairpin's other leg never
    /// steals it) and its offset from the centre line.</summary>
    (int k, float lat) CarOnRoad(CarSim car)
    {
        var p = new Vector2(car.Pos.X, car.Pos.Z);
        int n = _t.Center.Length, k = _carK;
        if (k < 0) k = _t.NearestCenter(p, out _);
        else
        {
            float best = float.MaxValue;
            for (int a = -15; a <= 40; a++)
            {
                int i = ((_carK + a) % n + n) % n;
                float d2 = _t.Center[i].DistanceSquaredTo(p);
                if (d2 < best) { best = d2; k = i; }
            }
            if (best > 30f * 30f) k = _t.NearestCenter(p, out _);   // thrown off the road (or towed): look again
        }
        _carK = k;
        Vector2 d = _t.CenterDir(k);
        return (k, (p - _t.Center[k]).Dot(new Vector2(-d.Y, d.X)));
    }

    void DriveChase(float dt, int n, CarSim car)
    {
        _chaseT += dt;
        if (car == null) { EndChase(); return; }
        if (_chaseOut)
        {
            // Out of the ambush onto the road, in a hurry, once the car is past where we join it.
            float total = _pathLen[^1];
            var (ck0, _) = CarOnRoad(car);
            float past = ((ck0 - _chaseJoin) % n + n) % n;
            bool go = _berserk || (past > 4f && past < n * 0.5f);
            _speed = Mathf.MoveToward(_speed, go || _ps > 0f ? ChaseOut : 0f, 5f * dt);
            _ps = PathProgress(Position2D);
            _guidePosition = PathAt(Math.Min(total, _ps + SteeringLookAhead));
            _guideForward = PathDir(_ps);
            if (_ps < total - 0.05f || Position2D.DistanceTo(_path[^1]) > 1.2f) return;
            _s = _chaseJoin;
            _lat = Lane * _t.HalfWidth[_chaseJoin];
            _chaseOut = false;
            _cur = null;
        }
        var (ck, clat) = CarOnRoad(car);
        float gap = ((ck - _s) % n + n) % n;                  // road metres to the car ahead
        if (gap > n * 0.5f) gap -= n;                        // ...or behind us
        _gapToCar = MathF.Abs(gap);
        _kissing = !_berserk;      // his aim is to ram the car at once: no tailing it for a while first (2026-11-19), and he never settles for a gap
        int i = (int)_s % n;
        float turn = 0;
        Vector2 d0 = _t.CenterDir(i);
        for (int k = 5; k < 40; k += 5)
            turn = Math.Max(turn, MathF.Abs(d0.AngleTo(_t.CenterDir((i + k) % n))));
        float chaseMax = Math.Max(ChaseMax, ChasePerformance * _carTopSeen);
        float chasePull = Math.Max(4f, ChasePerformance * _carPullSeen);
        float target = Mathf.Lerp(chaseMax, ChaseBend, Math.Clamp(turn / 0.9f, 0, 1));
        // Closing in: never faster than could still stop TailGap behind the car if it stopped dead
        // (it brakes, spins, lands from a jump), and no closer than that.
        float carSpeed = car.Speed;
        float room = Math.Max(0f, gap - TailGap);
        if (!_kissing) target = Math.Min(target, carSpeed + MathF.Sqrt(2f * ChaseBrake * room) * 0.8f);
        if (_kissing)
        {
            // The Russian way to stop a car: on its tail he does not touch it, he rams it. No braking at all: he closes at RamDelta m/s over the car's speed and drives into its rear bumper.
            if (gap > KissGap) target = Math.Min(chaseMax, carSpeed + _ramDelta);
            else target = Math.Max(0f, carSpeed);
        }
        else if (gap < TailGap) target = Math.Max(0f, carSpeed - 2f);
        if (_berserk)
        {
            // Not a ram: he stands off and shoots. Close while the magazines last, farther back for the launcher (it needs 16 m or more).
            float want = _ammo > 0 ? 14f : 40f;
            target = Math.Clamp(carSpeed + (gap - want) * 0.7f, 0f, chaseMax);
            if (_ammo <= 0 && _rocketFired) { _berserkEndT += dt; if (_berserkEndT > 3f) { _berserk = false; EndChase(); BerserkOver?.Invoke(); return; } }
        }
        if (gap < 0f) target = 0f;                           // the car is behind us (spun, thrown back): wait for it
        _speed = Mathf.MoveToward(_speed, target, (target < _speed ? ChaseBrake : chasePull) * dt);
        _s = (_s + _speed * dt) % n;
        // Right behind the car, across the road as it is.
        float hw = _t.HalfWidth[i];
        _lat = Mathf.MoveToward(_lat, gap < 40f ? Math.Clamp(clat, -0.8f * hw, 0.8f * hw) : Lane * hw, 3f * dt);
        PlaceOnRoad(n);

        bool passed = _wasBehind && gap < -PassGap;
        if (gap > PassGap) _wasBehind = true;
        if (_berserk) _ram = null;
        if (!_berserk && (_ram is { } ram || passed))
        {
            // The fine begins here: on the tick of the collision (his front has struck the car's rear), or on the tick he has driven past the car without touching it.
            LastWasPass = _ram == null; LastRam = _ram; _ram = null;
            _kissing = false;
            _askT = 0;
            _keepGap = 0f; BackOffRails = false;
            SetMode(Mode.Autograph);
            Caught?.Invoke();
            return;
        }
        if (!_berserk && (_chaseT > GiveUpTime || gap > GiveUpGap))
        {
            if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik gives up after {_chaseT:F1} s, {gap:F0} m behind the car (s={_s:F0}, car at {ck})");
            _angry = 3f;
            EndChase();
            GaveUp?.Invoke();
        }
    }

    /// <summary>Stopped right behind the stopped car while the bear asks for his autograph.</summary>
    void DriveAutograph(float dt, int n, CarSim car)
    {
        _askT += dt;
        float gap = TailGap;
        if (car != null)
        {
            var (ck, _) = CarOnRoad(car);
            gap = ((ck - _s) % n + n) % n;
            if (gap > n * 0.5f) gap -= n;
        }
        _gapToCar = MathF.Abs(gap);
        if (BackOffRails)
        {
            // Stopped on the rails behind a car that has stopped too close past them (RaceScene.SpeedTrap): he backs off the line, slowly, and keeps that gap
            // for the rest of the stop. The train stops for nobody.
            _keepGap = Math.Max(_keepGap, gap + 0.5f);
            _speed = Mathf.MoveToward(_speed, 2.5f, 8f * dt);
            PlaceOnRoad(n, back: true);
            return;
        }
        float target = Math.Max(0f, Math.Min(car?.Speed ?? 0f, (gap - Math.Max(TailGap, _keepGap)) * 0.9f));
        _speed = Mathf.MoveToward(_speed, _reverse ? 0f : target, 8f * dt);
        if (!_reverse) _s = (_s + _speed * dt) % n;
        PlaceOnRoad(n, back: _reverse && _speed > 0.15f);
    }

    /// <summary>Set by the race: he stands right by a level crossing whose lamps blink, so the pause after the autograph lasts until the train has gone.</summary>
    public bool WaitAtCrossing { get; set; }

    /// <summary>Set by the race each tick of the autograph: he is on the rails and the car is not moving away, so he backs off them.</summary>
    public bool BackOffRails { get; set; }
    float _keepGap;

    void DrivePath(float dt, bool toGuard)
    {
        float total = _pathLen[^1];
        _ps = PathProgress(Position2D);
        float remain = total - _ps;
        // Speed: gentle over the grass, slow for sharp curvature, stop on the spot.
        Vector2 dNow = PathDir(_ps), dAhead = PathDir(Math.Min(total, _ps + 8f));
        float target = Mathf.Lerp(DetourSpeed, 3.5f, Math.Clamp(MathF.Abs(dNow.AngleTo(dAhead)) / 1.2f, 0, 1));
        if (toGuard)
        {
            float remaining = Math.Max(remain, Position2D.DistanceTo(_path[^1]));
            target = Math.Min(target, MathF.Sqrt(2f * 2.5f * Math.Max(0f, remaining - 0.3f)));
        }
        else if (remain < 25f) target = Math.Max(target, BendSpeed * (1f - remain / 25f) + target * remain / 25f);
        _speed = Mathf.MoveToward(_speed, target, (target < _speed ? 3.5f : 2f) * dt);
        _guidePosition = PathAt(Math.Min(total, _ps + SteeringLookAhead));
        _guideForward = PathDir(_ps);

        if (toGuard)
        {
            float distance = Position2D.DistanceTo(_path[^1]);
            if (distance > 0.65f || _speed > 0.15f) return;
        }
        else if (_ps < total - 0.05f || Position2D.DistanceTo(_path[^1]) > 1.2f) return;
        if (toGuard)
        {
            _guardTimer = _cur == _trapSpot ? _rng.RandfRange(35f, 55f) : _rng.RandfRange(10f, 18f);
            _speed = 0;
            SetMode(Mode.Guard);
        }
        else
        {
            int n = _t.Center.Length;
            _s = _cur.Rejoin;
            _lat = Lane * _t.HalfWidth[_cur.Rejoin % n];
            _cur = null;
            SetMode(Mode.Road);
        }
    }

    // ------------------------------------------------------------ detour paths

    /// <summary>The leg from the turn-off to the spot (out) or from the spot back onto the road.</summary>
    Vector2[] Leg(GuardSpot g, bool outward)
    {
        int n = _t.Center.Length;
        int ri = outward ? g.Leave : g.Rejoin;
        Vector2 rd = _t.CenterDir(ri);
        Vector2 rp = _t.Center[ri] + new Vector2(-rd.Y, rd.X) * (Lane * _t.HalfWidth[ri % n]);
        return outward ? Hermite(rp, rd, g.Spot, g.Face) : Hermite(g.Spot, g.Face, rp, rd);
    }

    static Vector2[] Hermite(Vector2 p0, Vector2 d0, Vector2 p1, Vector2 d1)
    {
        float k = p0.DistanceTo(p1) * 0.9f;
        Vector2 m0 = d0 * k, m1 = d1 * k;
        var pts = new Vector2[61];
        for (int j = 0; j <= 60; j++)
        {
            float t = j / 60f, t2 = t * t, t3 = t2 * t;
            pts[j] = (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * p1 + (t3 - t2) * m1;
        }
        return pts;
    }

    void SetPath(Vector2[] pts)
    {
        // A parking stop may finish at a different heading, particularly after reversing.
        // Begin the return curve at the actual axle pose rather than an assumed guard heading.
        Vector2 first = (pts[1] - pts[0]).Normalized(), last = (pts[^1] - pts[^2]).Normalized();
        if (Position2D.DistanceTo(pts[0]) > 0.3f || Forward2D.Dot(first) < 0.95f)
            pts = Hermite(Position2D, Forward2D, pts[^1], last);
        if (_speed < 0.15f) _reverse = false;
        _path = pts;
        _pathLen = new float[pts.Length];
        for (int j = 1; j < pts.Length; j++) _pathLen[j] = _pathLen[j - 1] + pts[j].DistanceTo(pts[j - 1]);
        _ps = 0;
    }

    Vector2 PathAt(float d)
    {
        int r = Array.BinarySearch(_pathLen, d);
        int j = Math.Max(1, r < 0 ? ~r : r);
        if (j >= _path.Length) return _path[^1];
        float seg = _pathLen[j] - _pathLen[j - 1];
        return _path[j - 1].Lerp(_path[j], seg > 1e-4f ? (d - _pathLen[j - 1]) / seg : 1f);
    }

    Vector2 PathDir(float d)
    {
        float total = _pathLen[^1];
        Vector2 a = PathAt(Math.Clamp(d - 0.8f, 0, total)), b = PathAt(Math.Clamp(d + 0.8f, 0, total));
        return (b - a).LengthSquared() > 1e-6f ? (b - a).Normalized() : Forward2D;
    }

    static readonly bool KozlikDbg = OS.HasEnvironment("KOZLIKDBG"), NoCap = OS.HasEnvironment("KOZLIKNOCAP");      // (test: the old behaviour, no slowing for traffic)
    float _overlapAt = -9;
    int _overlaps;

    /// <summary>Debug (KOZLIKDBG): the Kozlik drove into another moving vehicle, reported once a second.</summary>
    void CheckOverlap()
    {
        if (_clock - _overlapAt < 1f) return;
        for (int i = 0; i < _t.Obstacles.Count; i++)
        {
            var o = _t.Obstacles[i];
            if (o.Radius < 0.6f || o.Center.X < -9000f || Array.IndexOf(_obs, i) >= 0) continue;
            bool rolls = o.Velocity.LengthSquared() >= Track.TrafficCap.MinSpeed * Track.TrafficCap.MinSpeed, vehicle = VehicleObstacle?.Invoke(i) == true;
            if (_speed < 1f ? !(vehicle && rolls) : !(vehicle || rolls)) continue;      // (standing still he drives through nothing, but a jet or a tank may roll into him)
            float d = o.Center.DistanceTo(Position2D);
            if (d < ObsRadius + o.Radius - 0.3f)
            {
                _overlapAt = _clock;
                _overlaps++;
                GD.Print($"KOZLIK OVERLAP #{_overlaps} at {_clock:F1} s ({_mode}): mover at ({o.Center.X:F0},{o.Center.Y:F0}) r={o.Radius:F1} v={o.Velocity.Length():F1} m/s, gap {d:F1} m, Kozlik {_speed * 3.6f:F0} km/h");
                return;
            }
        }
    }

        /// <summary>
    /// Overtaking: a slower vehicle ahead (a slurry or plough tractor with its trailer, the bus) in his lane is passed on the side with more room, as far from it as the road allows
    /// (its radius, his own and a metre over); NaN when nothing slower is ahead or the road is too narrow beside it, and then TrafficCap makes him follow.
    /// </summary>
    float OvertakeLane(int i, int n, float cruise)
    {
        if (_mode != Mode.Road && !(_mode == Mode.Chase && !_chaseOut)) return float.NaN;
        Vector2 fwd = Forward2D, right = new(-fwd.Y, fwd.X), c = _t.Center[i], roadRight = new(-_t.CenterDir(i).Y, _t.CenterDir(i).X);
        float hw = _t.HalfWidth[i], limit = hw - ObsRadius * 0.5f, best = float.MaxValue, result = float.NaN;
        for (int k = 0; k < _t.Obstacles.Count; k++)
        {
            var o = _t.Obstacles[k];
            if (o.Velocity.LengthSquared() < Track.TrafficCap.MinSpeed * Track.TrafficCap.MinSpeed || o.Radius < 0.6f || o.Center.X < -9000f || Array.IndexOf(_obs, k) >= 0) continue;
            Vector2 to = o.Center - Position2D;
            float along = to.Dot(fwd);
            if (along < -o.Radius - 1f || along > 30f + _speed) continue;
            if (o.Velocity.Dot(fwd) > cruise - 1.5f) continue;                      // not slower than he wants to go: no need to pass
            float lateralNow = MathF.Abs(to.Dot(right));
            if (lateralNow > o.Radius + ObsRadius + 2.5f) continue;                  // clear of his way already
            if (along < best)
            {
                best = along;
                float lo = (o.Center - c).Dot(roadRight), gap = o.Radius + ObsRadius + 1f;
                float left = lo - gap, rightSide = lo + gap;                         // the lane offsets just beside it
                bool leftOk = left >= -limit, rightOk = rightSide <= limit;
                result = leftOk && rightOk ? (Math.Abs(left - _lat) <= Math.Abs(rightSide - _lat) ? left : rightSide) : leftOk ? left : rightOk ? rightSide : float.NaN;
            }
        }
        return result;
    }

    /// <summary>The speed the Kozlik may keep for the vehicles moving ahead of it (TrafficCap).</summary>
    float TrafficCap()
    {
        if (_mode == Mode.Guard || NoCap) return float.MaxValue;
        return Track.TrafficCap.Cap(_t, Position2D, Forward2D, _speed, ObsRadius, i => i >= _obs[0] && i < _obs[0] + _obs.Length, 3f, this, !Chasing, VehicleObstacle);      // (on the car's tail it ignores the car, as ever; the others are none of its own)
    }

    /// <summary>A Balalaika on the ground near the leg or rolling on the runway it joins, or the bus on it.</summary>
    string _blockedBy;
    bool PathBlocked(Vector2[] pts)
    {
        for (int j = 0; j < pts.Length; j += 4)
        {
            if (_jets != null && (_jets.JetOnGroundNear(pts[j], 16f) || _jets.RunwayBusyAt(pts[j]))) { _blockedBy = "a MiK"; return true; }
            if (StrikeAircraft != null && (StrikeAircraft.JetOnGroundNear(pts[j], 16f) || StrikeAircraft.RunwayBusyAt(pts[j]))) { _blockedBy = "a Hind"; return true; }
            if (_bus != null && _bus.Position2D.DistanceTo(pts[j]) < 14f) { _blockedBy = "the bus"; return true; }
        }
        return false;
    }

    /// <summary>Debug: closest approach of a leg to the static obstacles (trees, buildings).</summary>
    float StaticClearance(Vector2[] pts)
    {
        float best = float.MaxValue;
        foreach (var p in pts)
            foreach (var o in _t.Obstacles)
                best = Math.Min(best, p.DistanceTo(o.Center) - o.Radius);
        return best;
    }

    // ------------------------------------------------------------ crew

    void Animate(float dt, CarSim car)
    {
        bool guard = _mode == Mode.Guard;
        _angry -= dt;
        // Bear's head: looks around (more on guard), follows a car that comes close.
        float look = guard ? MathF.Sin(_clock * 0.9f) * 1.3f + MathF.Sin(_clock * 2.3f) * 0.3f : MathF.Sin(_clock * 0.5f) * 0.6f;
        float nod = MathF.Sin(_clock * 1.7f) * 0.08f;
        if (car != null)
        {
            Vector3 lc = _model.GlobalTransform.AffineInverse() * car.Pos;
            Vector3 rel = lc - new Vector3(_bear.Position.X, 0, _bear.Position.Z) * ModelScale;
            if (rel.Length() < 25f) look = Math.Clamp(MathF.Atan2(-rel.X, -rel.Z), -2.2f, 2.2f);
        }
        look = Math.Clamp(Mathf.AngleDifference(_aimYaw, look), -2.2f, 2.2f);      // (the head on a body that has turned to shoot)
        float yaw = Mathf.LerpAngle(_bearHead.Rotation.Y, look, Math.Min(1f, dt * 3f));
        // He is drunk: the whole bear sways on the bench and the head lolls.
        _bear.Rotation = new Vector3(MathF.Sin(_clock * 0.9f) * 0.05f, _aimYaw, MathF.Sin(_clock * 1.3f) * 0.1f + MathF.Sin(_clock * 0.47f) * 0.06f);
        _bearHead.Rotation = new Vector3(_angry > 0 ? 0.25f : nod + 0.1f, yaw, MathF.Sin(_clock * 1.1f) * 0.22f);

        // Arms: a pull from the bottle now and then, a sloppy drunken wave, both paws up when rammed.
        _drinkCd -= dt;
        _waveCd -= dt;
        _hicCd -= dt;
        if (_drinkCd <= 0) { _drink = 1.6f; _drinkCd = _rng.RandfRange(8f, 14f); }
        if (_waveCd <= 0 && _drink <= 0) { _wave = 2.6f; _waveCd = _rng.RandfRange(8f, 14f); }
        if (_hicCd <= 0) { _hic = 1.1f; _hicCd = _rng.RandfRange(5f, 10f); }
        _drink -= dt;
        _wave -= dt;
        _hic -= dt;
        if (_angry > 0)
        {
            float shake = MathF.Sin(_clock * 16f) * 0.3f;
            _bearArmR.Rotation = new Vector3(2.9f + shake, 0, -0.35f);
            _bearArmL.Rotation = new Vector3(2.9f - shake, 0, 0.35f);
        }
        else
        {
            bool ask = _mode == Mode.Autograph;   // waving his notebook at the driver
            _bearArmR.Rotation = _wave > 0 || ask ? new Vector3(2.6f, 0, -0.3f + MathF.Sin(_clock * (ask ? 3f : 5f)) * 0.55f) : new Vector3(0.5f, 0, 0.15f);
            _bearArmL.Rotation = _drink > 0 ? new Vector3(2.3f, 0, -0.55f) : new Vector3(BottleRest, 0, -0.6f);
            if (_drink > 0) _bearHead.Rotation = new Vector3(-0.5f, 0.3f, 0);
        }

        // Driver: eyes on the road; on guard he leans back and smokes.
        _driverHead.Rotation = guard ? new Vector3(0, MathF.Sin(_clock * 0.4f) * 0.6f, 0) : new Vector3(0, MathF.Sin(_clock * 0.3f) * 0.15f, 0);
        bool puff = guard && (_clock % 5f) < 1.4f;
        _driverArm.Rotation = puff ? new Vector3(1.0f, -0.9f, 0) : guard ? new Vector3(-0.6f, 0, 0) : Vector3.Zero;
        if (guard && dt > 0)
        {
            _smoke -= dt;
            if (_smoke <= 0)
            {
                _smoke = puff ? 0.25f : 0.8f;
                Vector3 mouth = _driverHead.GlobalPosition + _model.GlobalBasis * new Vector3(0, -0.05f, -0.25f);
                _fx.Smoke(mouth, Vector3.Up * 0.5f, new Color(0.85f, 0.85f, 0.82f), puff ? 0.5f : 0.25f, 0.12f, 0.6f, 1.6f);
            }
        }
    }

    // ------------------------------------------------------------ commentary

    /// <summary>The political officer on the bear (racing only).</summary>
    public void Commentary(float dt, CarSim car, Hud hud)
    {
        if (Chasing) return;     // the race says what the chase is
        _warnCd -= dt;
        _hitCd -= dt;
        Vector2 cp = new(car.Pos.X, car.Pos.Z);
        float d = Position2D.DistanceTo(cp);
        if (HitThisTick && _hitCd <= 0)
        {
            hud.Show("THE BEAR IS NOT AMUSED.", "KOZLIK ON GUARD DUTY", 2.5f, Hud.Red, Prio.Nice);
            _hitCd = 8f;
            _warnCd = 25f;
        }
        else
        {
            // Kozlik is announced once per encounter, and only when it matters (RoadWarnings.Patrol): in view from the car's nose, ahead on the same stretch of road, on the driving line or on its way onto it.
            // A patrol on guard at the side, hidden, behind or across a bend stays silent; the chase has its own messages (above).
            Vector2 heading = new(-car.Rot.Z.X, -car.Rot.Z.Z);
            heading = heading.LengthSquared() < 1e-4f ? Vector2.Down : heading.Normalized();
            var state = RoadWarnings.Patrol(_t, car.Pos, heading, new Vector2(car.Vel.X, car.Vel.Z), Position2D, Forward2D, _speed, out _);
            _patrolStateNow = state;
            if (_gate.Due(state != RoadWarnings.PatrolState.None, dt) && _warnCd <= 0)
            {
                string title = state == RoadWarnings.PatrolState.Joining ? "BEAR PATROL PULLING OUT!" : "BEAR PATROL AHEAD!";
                if (hud.Show(title, null, 2f, Hud.Gold, Prio.Important, plain: title, stillValid: () => _patrolStateNow != RoadWarnings.PatrolState.None))      // (queued while the screen is busy, asked again when its turn comes)
                {
                    _gate.Spend();
                    if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"Kozlik warning '{title}' at {_clock:F1} s, car {d:F0} m away");
                }
            }
        }
    }
}
