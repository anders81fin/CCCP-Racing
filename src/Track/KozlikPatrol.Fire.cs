using System;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The duty officer's submachine gun (2026-12-31): during the Socialist Rally's GAI chase the bear leans forward over the front seats and fires short bursts at the car ahead while it is in
/// range and lined up. The threat lasts for the whole chase. He holds his fire only while the driver shows signs of stopping (braking hard, or crawling), and takes it up again when the car
/// accelerates away. This class only decides WHEN and WHERE a round leaves the muzzle (the <see cref="Shot"/> event); what the round hits is the scene's business (RaceScene.GaiFire.cs).
/// On the world tape (actor version 3): the gun, the muzzle, the flash and its light, the tracer streak and the firing sound are recorded parts, so a replay shows every burst; the holes it made are in the car's own damage state.
/// </summary>
public partial class KozlikPatrol
{
    public const float FireRange = 70f, FireMinRange = 2.5f, FireRate = SmgSound.Interval;

    /// <summary>Set by the scene: the gun may be used (the rally, a live game, no LAN, no school, no replay).</summary>
    public bool GunAllowed;
    /// <summary>One round: muzzle position and direction (world, unit). The last of a burst says so.</summary>
    public event Action<Vector3, Vector3, bool> Shot;

    Node3D _gun, _muzzle, _tracer;
    float _tracerT;
    MeshInstance3D _flash;
    OmniLight3D _flashLight;
    SmgSound _gunSound;
    float _gunPose, _burstCd = 0.3f, _shotCd, _flashT, _peakSpeed, _stoppingT, _resumeT;
    int _burstLeft;
    bool _holdFire;
    readonly Random _gunRng = new(1953);      // (its own: the scene's world traces stay what they were)

    public bool GunUp => _gunPose > 0.5f;
    public bool Firing => _burstLeft > 0;
    public bool HoldingFire => _holdFire;
    public int RoundsFired { get; private set; }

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
    }

    /// <summary>Per tick (after the chase's movement): raise or lower the gun, the fire control, the flash.</summary>
    void GunTick(float dt, CarSim car)
    {
        if (_gun == null) return;
        bool active = GunAllowed && _mode == Mode.Chase && !_chaseOut && car != null;
        float gap = 0f, dist = 0f;
        bool inRange = false;
        if (active)
        {
            Vector3 aim = car.Pos + car.Rot * new Vector3(0, 0.45f, 1.9f);
            Vector3 from = _muzzle.GlobalPosition;
            Vector3 to = aim - from;
            dist = to.Length();
            Vector3 fwd = -_model.GlobalTransform.Basis.Z;
            bool lined = dist > 0.01f && fwd.Dot(to / dist) > 0.8f;      // (within about 37 degrees of where he faces)
            inRange = dist is >= FireMinRange and <= FireRange && lined;
            ArrestSigns(dt, car);
        }
        else { _peakSpeed = 0; _stoppingT = _resumeT = 0; _holdFire = false; _burstLeft = 0; }
        // The gun comes up when he has a target in the neighbourhood, and goes down when he has none.
        bool want = active && dist <= FireRange * 1.4f;
        _gunPose = Mathf.MoveToward(_gunPose, want ? 1f : 0f, dt * 3.5f);
        _gun.Visible = _gunPose > 0.05f;
        _bottle.Visible = _gunPose < 0.5f;      // (the bottle makes way for the gun)
        if (!active || !inRange || _holdFire || _gunPose < 0.95f) { _burstLeft = 0; if (_flashT <= 0) { } }
        else
        {
            _burstCd -= dt;
            if (_burstLeft == 0 && _burstCd <= 0) { _burstLeft = _gunRng.Next(4, 8); _shotCd = 0; }
            if (_burstLeft > 0)
            {
                _shotCd -= dt;
                while (_shotCd <= 0 && _burstLeft > 0)
                {
                    _shotCd += FireRate; _burstLeft--;
                    FireOne(car, dist, _burstLeft == 0);
                    if (_burstLeft == 0) _burstCd = 0.6f + (float)_gunRng.NextDouble() * 0.7f;
                }
            }
        }
        _gunSound.Firing = _burstLeft > 0 && _gun.Visible;
        _tracerT -= dt;
        _tracer.Visible = _tracerT > 0;
        _flashT = Math.Max(0, _flashT - dt);
        _flash.Visible = _flashT > 0; _flashLight.Visible = _flashT > 0;
    }

    /// <summary>The signs that the driver is stopping for the arrest: braking hard (a big drop from the recent top speed) or crawling. He lowers the gun, and raises it again once the car is clearly pulling away.</summary>
    void ArrestSigns(float dt, CarSim car)
    {
        float v = car.Speed;
        _peakSpeed = Math.Max(v, _peakSpeed - 2.5f * dt);      // (the peak is forgotten slowly: 2.5 m/s a second)
        bool stopping = v < 4f || _peakSpeed - v > 7f;
        bool pulling = v > 9f && _peakSpeed - v < 3.5f;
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
        float spread = 0.2f + dist * 0.014f;      // (a few metres wide at long range: most rounds miss the car, the nearer the worse for it)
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

    /// <summary>The arms hold the gun out in front while it is up (over the bear's normal arm play).</summary>
    void GunArms(float jitter)
    {
        if (_gunPose <= 0.01f) return;
        float k = _gunPose;
        _bearArmR.Rotation = _bearArmR.Rotation.Lerp(new Vector3(1.5f + jitter, 0, -0.12f), k);
        _bearArmL.Rotation = _bearArmL.Rotation.Lerp(new Vector3(1.35f - jitter, 0, 0.3f), k);
    }
}
