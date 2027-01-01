using System;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The duty officer's submachine gun (2026-12-31): during the Socialist Rally's GAI chase the bear leans forward over the front seats and fires short bursts at the car ahead while it is in
/// range and in sight, in bends too: he turns on his bench to face it (2027-01-01). The threat lasts for the whole chase. He holds his fire only while the driver shows signs of stopping (slowed down to a crawl; braking for a bend is not that), and takes it up again when the car
/// accelerates away. This class only decides WHEN and WHERE a round leaves the muzzle (the <see cref="Shot"/> event); what the round hits is the scene's business (RaceScene.GaiFire.cs).
/// On the world tape (actor version 3): the gun, the muzzle, the flash and its light, the tracer streak and the firing sound are recorded parts, so a replay shows every burst; the holes it made are in the car's own damage state.
/// </summary>
public partial class KozlikPatrol
{
    public const float FireRange = 70f, FireMinRange = 2.5f, FireRate = SmgSound.Interval;
    /// <summary>Two magazines of the submachine gun (2026-12-31); when both are empty he shoulders a one-shot rocket launcher: an unguided hollow-charge round that flies straight (a swerve or a brake dodges it).</summary>
    public const int MagRounds = 20, Magazines = 2;
    public const float RocketMin = 16f, RocketMax = 100f, RocketSpeed = 70f, RocketGravity = 1.2f, RocketAim = 1.2f;
    /// <summary>The rocket leaves the launcher: muzzle position and direction (world, unit).</summary>
    public event Action<Vector3, Vector3> RocketShot;
    /// <summary>The world tape's sink for the rocket's flight and burst (set by the scene).</summary>
    public ITapeFxHost TapeFx;

    /// <summary>Set by the scene: the gun may be used (the rally, a live game, no LAN, no school, no replay).</summary>
    public bool GunAllowed;
    /// <summary>One round: muzzle position and direction (world, unit). The last of a burst says so.</summary>
    public event Action<Vector3, Vector3, bool> Shot;

    Node3D _gun, _muzzle, _tracer;
    float _tracerT;
    MeshInstance3D _flash;
    OmniLight3D _flashLight;
    SmgSound _gunSound;
    Node3D _launcher;
    float _launchPose, _aimT;
    int _ammo = MagRounds * Magazines;
    float _dbgT;
    static readonly bool DbgOn = OS.HasEnvironment("KOZLIKDBG");
    bool _rocketFired;
    /// <summary>The launcher is on his shoulder (the HUD warns once).</summary>
    public bool LauncherUp => _launchPose > 0.5f;
    public bool RocketFired => _rocketFired;
    public int AmmoLeft => _ammo;
    /// <summary>A new chase: two full magazines and the launcher again.</summary>
    void ResetArms() { _ammo = int.TryParse(OS.GetEnvironment("KOZLIKAMMO"), out int testAmmo) ? testAmmo : MagRounds * Magazines;      // (KOZLIKAMMO: a test hook, fewer rounds)
        _rocketFired = false; _aimT = 0; _burstLeft = 0; _burstCd = 0.3f; }
    float _gunPose, _burstCd = 0.3f, _shotCd, _flashT, _stoppingT, _resumeT, _aimYaw, _sightCd;
    bool _inSight;
    const float AimTurn = 4f;      // rad/s, on the bench
    int _burstLeft;
    bool _holdFire;
    readonly Random _gunRng = new(1953);      // (its own: the scene's world traces stay what they were)

    public bool GunUp => _gunPose > 0.5f;
    public bool Firing => _burstLeft > 0;
    public bool HoldingFire => _holdFire;
    public int RoundsFired { get; private set; }

    /// <summary>The race stands still (pause, a stop card): a burst stops with it and goes on after it.</summary>
    public void SetAudioPaused(bool paused) { if (_gunSound != null && _gunSound.StreamPaused != paused && (!paused || _gunSound.Playing)) _gunSound.StreamPaused = paused; }

    void BuildGun()
    {
        var steel = new Color(0.09f, 0.09f, 0.1f);
        var wood = new Color(0.4f, 0.24f, 0.11f);
        _gun = new Node3D { Position = new Vector3(0.12f, 0.62f, -0.5f), Visible = false };
        _bear.AddChild(_gun);
        _gun.AddChild(Props.Part(Props.Box(0.12f, 0.15f, 0.5f), steel, new Vector3(0, 0, -0.05f)));                                    // receiver
        _gun.AddChild(Props.Part(Props.Cyl(0.05f, 0.42f, 6), steel, new Vector3(0, 0.02f, -0.5f), new Vector3(90, 0, 0)));            // perforated barrel jacket
        _gun.AddChild(Props.Part(Props.Cyl(0.02f, 0.14f, 5), steel, new Vector3(0, 0.02f, -0.76f), new Vector3(90, 0, 0)));           // muzzle
        _gun.AddChild(Props.Part(Props.Cyl(0.2f, 0.1f, 12), steel, new Vector3(0, -0.2f, -0.02f), new Vector3(0, 0, 90)));            // the drum magazine
        _gun.AddChild(Props.Part(Props.Box(0.1f, 0.14f, 0.34f), wood, new Vector3(0, -0.03f, 0.36f), new Vector3(-8, 0, 0)));         // stock
        _gun.AddChild(Props.Part(Props.Box(0.07f, 0.2f, 0.08f), wood, new Vector3(0, -0.15f, 0.12f), new Vector3(15, 0, 0)));         // grip
        _muzzle = new Node3D { Position = new Vector3(0, 0.02f, -0.85f) };
        _gun.AddChild(_muzzle);
        _flash = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.55f, 0.55f) }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.82f, 0.38f, 0.9f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled },
        };
        _muzzle.AddChild(_flash);
        _flashLight = new OmniLight3D { LightColor = new Color(1f, 0.75f, 0.35f), OmniRange = 9f, LightEnergy = 3f, Visible = false, ShadowEnabled = false };
        _muzzle.AddChild(_flashLight);
        // The tracer streak: one 18 m line from the muzzle along the last round, shown for a moment (part of the tape, so a replay shows every burst).
        float k = 1f / (ModelScale * 1.15f);
        _tracer = new Node3D { Visible = false };
        _muzzle.AddChild(_tracer);
        _tracer.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.05f * k, 0.05f * k, 18f * k) }, Position = new Vector3(0, 0, -9f * k), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.85f, 0.4f) },
        });
        _gunSound = new SmgSound();
        _muzzle.AddChild(_gunSound);
        BuildLauncher();
    }

    /// <summary>The one-shot launcher: an olive tube with flared ends, held over the shoulder like the gun is held out (out of sight until he takes it up).</summary>
    void BuildLauncher()
    {
        var olive = new Color(0.27f, 0.31f, 0.18f);
        var dark = new Color(0.1f, 0.1f, 0.1f);
        _launcher = new Node3D { Position = new Vector3(0.12f, 0.74f, -0.25f), Visible = false };
        _bear.AddChild(_launcher);
        _launcher.AddChild(Props.Part(Props.Cyl(0.075f, 1.15f, 8), olive, new Vector3(0, 0, -0.1f), new Vector3(90, 0, 0)));         // the tube
        _launcher.AddChild(Props.Part(Props.Cyl(0.1f, 0.14f, 8), dark, new Vector3(0, 0, 0.52f), new Vector3(90, 0, 0)));            // rear flare
        _launcher.AddChild(Props.Part(Props.Cyl(0.1f, 0.12f, 8), dark, new Vector3(0, 0, -0.7f), new Vector3(90, 0, 0)));            // front flare
        _launcher.AddChild(Props.Part(Props.Box(0.05f, 0.1f, 0.22f), dark, new Vector3(0, 0.12f, -0.1f)));                           // the sight
        _launcher.AddChild(Props.Part(Props.Box(0.06f, 0.16f, 0.07f), olive, new Vector3(0, -0.14f, -0.15f)));                       // the grip
        _launchMuzzle = new Node3D { Position = new Vector3(0, 0, -0.85f) };
        _launcher.AddChild(_launchMuzzle);
    }
    Node3D _launchMuzzle;

    /// <summary>The rocket in flight (live and on the tape's replay): a warhead, a body and a flame, nose along -Z.</summary>
    public static Node3D RocketNode()
    {
        var n = new Node3D { Name = "BearRocket" };
        n.AddChild(Props.Part(Props.Cyl(0.06f, 0.8f, 6), new Color(0.27f, 0.31f, 0.18f), Vector3.Zero, new Vector3(90, 0, 0)));
        n.AddChild(Props.Part(Props.Cyl(0.1f, 0.2f, 6), new Color(0.3f, 0.3f, 0.3f), new Vector3(0, 0, -0.5f), new Vector3(90, 0, 0)));
        n.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.7f, 0.7f) }, Position = new Vector3(0, 0, 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.7f, 0.25f, 0.9f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled },
        });
        return n;
    }

    /// <summary>Per tick (after the chase's movement): raise or lower the gun, the fire control, the flash.</summary>
    void GunTick(float dt, CarSim car)
    {
        if (_gun == null) return;
        bool active = GunAllowed && _mode == Mode.Chase && car != null;
        float gap = 0f, dist = 0f;
        bool inRange = false, lined = false;
        if (active)
        {
            Vector3 aim = car.Pos + car.Rot * new Vector3(0, 0.45f, 1.9f);
            Vector3 from = _muzzle.GlobalPosition;
            Vector3 to = aim - from;
            dist = to.Length();
            // He turns on his bench after the car, whichever way the Kozlik points, and shoots when he faces it and nothing solid is between them.
            Vector3 lc = _model.GlobalTransform.Basis.Inverse() * (aim - _bear.GlobalPosition);
            float bearing = MathF.Atan2(-lc.X, -lc.Z);
            _aimYaw = Mathf.RotateToward(_aimYaw, dist <= RocketMax * 1.5f ? bearing : 0f, AimTurn * dt);
            lined = dist > 0.01f && MathF.Abs(Mathf.AngleDifference(_aimYaw, bearing)) < 0.3f;
            if ((_sightCd -= dt) <= 0) { _sightCd = 0.1f; _inSight = SightClear(_t, from, car.Pos + Vector3.Up * 0.9f, i => Array.IndexOf(_obs, i) >= 0); }
            lined &= _inSight;
            inRange = dist is >= FireMinRange and <= FireRange && lined;
            ArrestSigns(dt, car);
            if (_berserk) _holdFire = false;      // (no stopping saves him from a bear gone wild)
        }
        else { _aimYaw = Mathf.RotateToward(_aimYaw, 0f, AimTurn * 0.5f * dt); _stoppingT = _resumeT = 0; _holdFire = false; _burstLeft = 0; }
        // The gun comes up when he has a target in the neighbourhood, and goes down when he has none.
        bool want = active && dist <= FireRange * 1.4f && _ammo > 0;
        _gunPose = Mathf.MoveToward(_gunPose, want ? 1f : 0f, dt * 3.5f);
        _gun.Visible = _gunPose > 0.05f;
        // The magazines are empty: the launcher comes up instead, and he waits for a clear shot (not while the driver is stopping for the arrest).
        bool wantLauncher = active && _ammo <= 0 && !_rocketFired && dist <= RocketMax * 1.5f;
        _launchPose = Mathf.MoveToward(_launchPose, wantLauncher ? 1f : 0f, dt * 2f);
        _launcher.Visible = _launchPose > 0.05f;
        _bottle.Visible = _gunPose < 0.5f && _launchPose < 0.5f;      // (the bottle makes way for the gun)
        if (active && DbgOn && (_dbgT -= dt) <= 0) { _dbgT = 1f; GD.Print($"bear arms: ammo {_ammo}, gun {_gunPose:F2}, launcher {_launchPose:F2}, dist {dist:F0}, lined {lined}, sight {_inSight}, turned {Mathf.RadToDeg(_aimYaw):F0}, hold {_holdFire}, aim {_aimT:F1}, fired {_rocketFired}"); }
        if (active && _ammo <= 0 && !_rocketFired && _launchPose >= 0.95f && !_holdFire && lined && dist >= RocketMin && dist <= RocketMax)
        {
            _aimT += dt;
            if (_aimT >= RocketAim) FireRocket(car, dist);
        }
        else _aimT = Math.Max(0f, _aimT - dt);
        if (!active || !inRange || _holdFire || _gunPose < 0.95f || _ammo <= 0) { _burstLeft = 0; if (_flashT <= 0) { } }
        else
        {
            _burstCd -= dt;
            if (_burstLeft == 0 && _burstCd <= 0) { _burstLeft = _gunRng.Next(4, 8); _shotCd = 0; }
            if (_burstLeft > 0)
            {
                _shotCd -= dt;
                while (_shotCd <= 0 && _burstLeft > 0)
                {
                    _shotCd += FireRate; _burstLeft--; _ammo--;
                    bool magEnd = _ammo % MagRounds == 0;      // (a magazine is empty: the burst ends and he changes it)
                    if (magEnd) _burstLeft = 0;
                    FireOne(car, dist, _burstLeft == 0);
                    if (_burstLeft == 0) _burstCd = magEnd ? (_ammo > 0 ? 1.8f : 0.6f) : 0.6f + (float)_gunRng.NextDouble() * 0.7f;
                }
            }
        }
        _gunSound.Firing = _burstLeft > 0 && _gun.Visible;
        _tracerT -= dt;
        _tracer.Visible = _tracerT > 0;
        _flashT = Math.Max(0, _flashT - dt);
        _flash.Visible = _flashT > 0; _flashLight.Visible = _flashT > 0;
    }

    /// <summary>
    /// A clear line from the muzzle to the car: no ground, house, wall or vehicle in it. He shoots past a tree or two (the trunks are thin), not through a wood.
    /// </summary>
    internal static bool SightClear(TrackData t, Vector3 from, Vector3 to, Func<int, bool> own = null)
    {
        Vector2 a = new(from.X, from.Z), ab = new Vector2(to.X, to.Z) - a;
        float len = ab.Length();
        if (len < 2f) return true;
        for (float d = 2f; d < len - 1.5f; d += 2.5f)
        {
            Vector3 p = from.Lerp(to, d / len);
            if (t.MeshHeight(p.X, p.Z) > p.Y) return false;
        }
        int trunks = 0;
        for (int i = 0; i < t.Obstacles.Count; i++)
        {
            var o = t.Obstacles[i];
            if (o.Center.X < -9000f || o.Radius < 0.25f) continue;
            float u = (o.Center - a).Dot(ab) / (len * len);
            if (u <= 0f || u >= 1f || (a + ab * u).DistanceSquaredTo(o.Center) > o.Radius * o.Radius || own?.Invoke(i) == true) continue;
            if (o.Height > 0f)      // (no height: a house or a tree, taller than any shot)
            {
                float foot = float.IsNaN(o.Base) ? t.MeshHeight(o.Center.X, o.Center.Y) : o.Base;
                if (Mathf.Lerp(from.Y, to.Y, u) > foot + o.Height) continue;
            }
            if (o.Radius >= ThinTrunk || ++trunks >= 3) return false;
        }
        return true;
    }
    const float ThinTrunk = 0.9f;

    /// <summary>The signs that the driver is stopping for the arrest: down to a crawl for a moment. Braking for a bend is not one (it used to silence him until the car was nearly back at its top speed). He lowers
    /// the gun, and raises it again once the car is clearly driving on.</summary>
    void ArrestSigns(float dt, CarSim car)
    {
        float v = car.Speed;
        bool stopping = v < 5f, pulling = v > 8f;
        if (!_holdFire)
        {
            _stoppingT = stopping ? _stoppingT + dt : 0f;
            if (_stoppingT > 0.6f) { _holdFire = true; _resumeT = 0; }
        }
        else
        {
            _resumeT = pulling ? _resumeT + dt : 0f;
            if (_resumeT > 0.5f) { _holdFire = false; _stoppingT = 0; }
        }
    }

    void FireOne(CarSim car, float dist, bool last)
    {
        Vector3 from = _muzzle.GlobalPosition;
        Vector3 aim = car.Pos + car.Rot * new Vector3(0, 0.45f, 1.9f) + (car.Vel - new Vector3(_velocity.X, 0, _velocity.Y)) * (dist / 380f);
        // He is drunk (owner, 2027-01-01): the barrel wanders slowly from side to side past the car, and the rounds scatter round it. Sober (0.2 m + 1.4 % of the distance, no sway) nine rounds in ten hit.
        float spread = 0.4f + dist * 0.022f;
        float sway = (0.7f + dist * 0.035f) * MathF.Sin(_clock * 2.3f) + 0.4f * MathF.Sin(_clock * 5.1f + 1f);
        Vector3 across = (aim - from).Cross(Vector3.Up).Normalized();
        aim += across * sway + Vector3.Up * (0.3f * MathF.Sin(_clock * 3.7f));
        aim += new Vector3((float)_gunRng.NextDouble() - 0.5f, (float)_gunRng.NextDouble() - 0.5f, (float)_gunRng.NextDouble() - 0.5f) * 2f * spread;
        Vector3 dir = (aim - from).Normalized();
        _flashT = 0.045f;
        _tracerT = 0.06f;
        Basis mb = _muzzle.GlobalTransform.Basis.Orthonormalized();
        Vector3 local = mb.Transposed() * dir;
        _tracer.Transform = new Transform3D(Basis.LookingAt(local, MathF.Abs(local.Y) > 0.98f ? Vector3.Right : Vector3.Up), Vector3.Zero);
        RoundsFired++;
        Shot?.Invoke(from, dir, last);
    }

    /// <summary>One rocket: aimed at where the car will be when it arrives if the driver holds his course (a swerve or a brake spoils it).</summary>
    void FireRocket(CarSim car, float dist)
    {
        Vector3 from = _launchMuzzle.GlobalPosition;
        Vector3 centre = car.Pos + Vector3.Up * 0.5f;
        Vector3 rel = car.Vel;
        Vector3 aim = centre;
        for (int i = 0; i < 3; i++)
        {
            float t = from.DistanceTo(aim) / RocketSpeed;
            aim = centre + rel * t + Vector3.Up * (0.5f * RocketGravity * t * t);      // (the round sinks a little on the way: aim a little high)
        }
        _rocketFired = true; _aimT = 0;
        RocketShot?.Invoke(from, (aim - from).Normalized());
    }

    /// <summary>The arms hold the gun out in front while it is up (over the bear's normal arm play).</summary>
    void GunArms(float jitter)
    {
        float k = Math.Max(_gunPose, _launchPose);
        if (k <= 0.01f) return;
        _bearArmR.Rotation = _bearArmR.Rotation.Lerp(new Vector3(1.5f + jitter, 0, -0.12f), k);
        _bearArmL.Rotation = _bearArmL.Rotation.Lerp(new Vector3(1.35f - jitter, 0, 0.3f), k);
    }
}
