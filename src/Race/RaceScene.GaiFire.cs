using System;
using System.Collections.Generic;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using CCCPRacing.Track;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The duty officer's gun, the scene's half (2026-12-31): a round is a ray from his muzzle; where it meets the player's car (CarDamage.Trace) it leaves a hole, breaks what it hits and costs health.
/// Only in the Socialist Rally's GAI chase, never in LAN, school, Stakhanov laps or a replay. The gun, flash, tracer and sound are on the world tape (KozlikPatrol.Fire.cs); the damage is in the car's own state.
/// </summary>
public partial class RaceScene
{
    int _bearHits, _bearShots;
    bool _bearWarned, _bearLauncherWarned;
    sealed class BearRocket { public Vector3 Pos, Vel, Origin, Vel0; public float Life = 3f, Flown; public Node3D Node; }
    readonly List<BearRocket> _bearRockets = new();
    readonly RandomNumberGenerator _rocketRng = new() { Seed = 1953 };
    /// <summary>Health lost to a rocket that hits the car (1 = the whole car): a clean car survives it with 40 %; a near miss costs up to a third of that.</summary>
    internal const float RocketDirectLoss = RocketHitDamage;
    const float RocketHitDamage = 0.6f, RocketBlastReach = 7f, RocketBlastDamage = 0.3f;

    /// <summary>Health lost per round that lands (1 = the whole car): the window pane and the engine's side cost most. Measured 2026-12-31 (before he was drunk, see FireOne: about a quarter to a third of the rounds land since 2027-01-01; the autopilot, 68 km/h, never braking): 52 hits in a 15 s chase, about a third of the car; a long chase kills it.</summary>
    static float BulletDamage(CarDamage.BulletKind k) => k switch
    {
        CarDamage.BulletKind.Glass => 0.013f, CarDamage.BulletKind.Pipe => 0.008f, CarDamage.BulletKind.Lamp => 0.005f, _ => 0.007f,
    };

    bool _berserkTest; float _berserkTestT;
    int _berserkLap = -1;      // the lap a hard hit sent the bear wild: once a lap

    int _bearRevengeLap = -1;      // the lap on which his gun or rocket wrecked the car: he has had his revenge and fires no more on it, nor loses his temper (owner, 2027-01-01); the new car drives the same lap again

    internal static bool BearMayShoot(bool rallyLive, int lap, int revengeLap) => rallyLive && lap != revengeLap;

    /// <summary>After each hit of his: if it was the end of the car, he is satisfied. The chase itself ends with the wreck (GaiChaseTick).</summary>
    void BearRevengeCheck()
    {
        if (!_health.Dead || _bearRevengeLap == _timer.LapsDone) return;
        _bearRevengeLap = _timer.LapsDone;
        _kozlik.GunAllowed = _kozlik.BerserkAllowed = false;
        Log($"revenge at {_clock:F1} s: no more shooting on lap {_timer.LapsDone + 1}");
    }

    void InitBearGun()
    {
        _kozlik.Berserked += () =>
        {
            _berserkLap = _timer.LapsDone;
            _bearWarned = false; _bearLauncherWarned = false; _bearHits = _bearShots = 0; ClearBearRockets();
            _hud.Show("THE BEAR HAS LOST HIS TEMPER!", "HE WILL NOT STOP UNTIL HIS AMMUNITION IS GONE", 3f, Hud.Red, Prio.Critical, urgent: true);
            Log($"berserk at {_clock:F1} s");
        };
        _kozlik.BerserkOver += () => { if (_state == State.Racing) _hud.Show("THE BEAR IS OUT OF AMMUNITION", "HE CALMS DOWN. FOR NOW", 2.8f, Hud.Gold, Prio.Important); Log($"berserk over at {_clock:F1} s"); };
        _kozlik.Shot += OnBearShot;
        _kozlik.RocketShot += OnBearRocket;
    }

    /// <summary>Per physics tick: the gun may be used only in the rally's live chase; </summary>
    void GaiFireTick(float dt)
    {
        _kozlik.GunAllowed = BearMayShoot(_run == RunMode.Rally && !StakhanovRules && !ViewerMode && _state == State.Racing, _timer.LapsDone, _bearRevengeLap);      // (not by _tapePlayer: the title's background replay leaves that set, so after the menu the bear never had his gun nor his temper, 2027-01-01)
        _kozlik.BerserkAllowed = _kozlik.GunAllowed && _timer.LapsDone != _berserkLap;
        if (_kozlik.LauncherUp && !_bearLauncherWarned && _state == State.Racing)
        {
            _bearLauncherWarned = true;
            _hud.Show("THE BEAR SHOULDERS A LAUNCHER!", LauncherAdvice(_kozlik.Berserk), 2.8f, Hud.Red, Prio.Critical, urgent: true);
        }
        if (_berserkTest && _state == State.Racing && (_berserkTestT += dt) > 4f && !_kozlik.Chasing && !_kozlik.Berserk && _berserkLap < 0) _kozlik.BeginBerserk();
        UpdateBearRockets(dt);
    }

    // Stopping saves the driver in an ordinary chase only: a bear gone wild shoots at a standing car too, so he is never advised to stop for that one (owner, 2027-01-01).
    internal static string FireAdvice(bool berserk) => berserk ? "KEEP MOVING - TOVARISH!" : "STOP THE CAR - TOVARISH!";
    internal static string LauncherAdvice(bool berserk) => berserk ? "SWERVE WHEN HE FIRES!" : "SWERVE WHEN HE FIRES - OR STOP!";

    void ClearBearRockets()
    {
        foreach (var r in _bearRockets) { r.Node.GetParent()?.RemoveChild(r.Node); r.Node.QueueFree(); }
        _bearRockets.Clear();
    }

    /// <summary>The launcher's report and the rocket's burst, heard over the engine (the bigger missiles' sounds, which they were, are meant for far away).</summary>
    internal static ExplosionSound BearBang(Vector3 at, bool burst) => new() { Position = at, Cannon = true, Reach = 600f, ReferenceDistance = burst ? 40f : 30f, Loudness = burst ? 8f : 4f };

    void BearBangNow(Vector3 at, bool burst)
    {
        AddChild(BearBang(at, burst));
        _kozlik?.TapeFx?.Fx(new TapeEvent(0f, TapeEventType.Effect, Kind: TapeFxKind.BearBang, Effect: burst ? TapeEffect.Explosion : TapeEffect.Launch, Pos: at, Param: burst ? 1f : 0f, Life: 3f));
        float near = Math.Clamp(1.3f - at.DistanceTo(_car.Pos) / 80f, 0f, 1f);
        if (near > 0) AudioMix.Duck(AudioMix.Diesel, (burst ? 12f : 6f) * near, 1.2f);
    }

    void OnBearRocket(Vector3 from, Vector3 dir)
    {
        if (_state != State.Racing) return;
        if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"GAI rocket: fired at {from.DistanceTo(_car.Pos):F0} m, car {_car.Speed * 3.6f:F0} km/h, health {_health.Health:F2}");
        var r = new BearRocket { Pos = from, Vel = dir * KozlikPatrol.RocketSpeed, Origin = from, Node = KozlikPatrol.RocketNode() };
        r.Vel0 = r.Vel;
        AddChild(r.Node);
        r.Node.GlobalTransform = new Transform3D(Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up), from);
        _bearRockets.Add(r);
        Buk21Battery.LaunchFx(_fx, _track, this, from, dir);
        BearBangNow(from, false);
        _kozlik.TapeFx?.Fx(new TapeEvent(0f, TapeEventType.Effect, Kind: TapeFxKind.BukLaunch, Effect: TapeEffect.Launch, Pos: from, Dir: dir, Life: 2.6f));
        _cam.Shake(0.3f);
    }

    /// <summary>A step of every rocket in flight: it falls a little, trails smoke, and goes off on the car, a tree or a wall, or the ground.</summary>
    void UpdateBearRockets(float dt)
    {
        for (int i = _bearRockets.Count - 1; i >= 0; i--)
        {
            var r = _bearRockets[i];
            if (_state != State.Racing && _state != State.Paused) { EndBearRocket(r, r.Pos, false); _bearRockets.RemoveAt(i); continue; }
            if (_state == State.Paused || dt <= 0) continue;
            Vector3 prev = r.Pos;
            r.Vel += Vector3.Down * KozlikPatrol.RocketGravity * dt;
            r.Pos += r.Vel * dt;
            r.Life -= dt; r.Flown += dt;
            Vector3 dir = r.Vel.Normalized();
            r.Node.GlobalTransform = new Transform3D(Basis.LookingAt(dir, MathF.Abs(dir.Y) > 0.98f ? Vector3.Right : Vector3.Up), r.Pos);
            Buk21Battery.TrailFx(_fx, r.Pos);
            bool hitCar = RocketHitsCar(prev, r.Pos);
            float ground = _track.MeshHeight(r.Pos.X, r.Pos.Z);
            if (hitCar || r.Pos.Y <= ground || r.Life <= 0 || RocketHitsSolid(r))
            {
                Vector3 p = hitCar ? r.Pos : new Vector3(r.Pos.X, Math.Max(r.Pos.Y, ground), r.Pos.Z);
                EndBearRocket(r, p, hitCar);
                _bearRockets.RemoveAt(i);
            }
        }
    }

    /// <summary>The segment passes through the car's body (three circles along it, a little roomier than a shell's).</summary>
    bool RocketHitsCar(Vector3 a, Vector3 b)
    {
        for (int ci = -1; ci <= 1; ci++)
        {
            Vector3 c = _car.Pos + _car.Rot * new Vector3(0, 0.4f, ci * 1.3f);
            Vector3 ab = b - a;
            float u = ab.LengthSquared() > 1e-6f ? Math.Clamp((c - a).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            Vector3 q = a + ab * u;
            if (new Vector2(q.X - c.X, q.Z - c.Z).Length() < 1.3f && MathF.Abs(q.Y - c.Y) < 1.2f) return true;
        }
        return false;
    }

    /// <summary>A tree, a wall or a house in its way (static circles only; not the ones round the bear's own car).</summary>
    bool RocketHitsSolid(BearRocket r)
    {
        var at = new Vector2(r.Pos.X, r.Pos.Z);
        if (at.DistanceTo(new Vector2(r.Origin.X, r.Origin.Z)) < 10f) return false;
        float ground = _track.MeshHeight(r.Pos.X, r.Pos.Z);
        foreach (var o in _track.Obstacles)
        {
            if (o.Velocity != default || o.Radius < 0.3f || o.Center.X < -1e3f) continue;
            if (at.DistanceTo(o.Center) > o.Radius) continue;
            float top = o.Height > 0f ? (float.IsNaN(o.Base) ? ground : o.Base) + o.Height : 1e6f;
            if (r.Pos.Y < top) return true;
        }
        return false;
    }

    /// <summary>The rocket is over (it hit the car, something solid or the ground, or the run ended): the blast, the damage by how near the car is, and the flight and the burst on the world tape.</summary>
    void EndBearRocket(BearRocket r, Vector3 p, bool direct)
    {
        r.Node.GetParent()?.RemoveChild(r.Node); r.Node.QueueFree();
        float flown = Math.Max(0.0001f, r.Flown);
        _kozlik?.TapeFx?.Fx(new TapeEvent(flown, TapeEventType.Projectile, Kind: TapeFxKind.BearRocket, Projectile: TapeProjectile.Shell, Pos: r.Origin, Velocity: r.Vel0, Gravity: KozlikPatrol.RocketGravity, Life: flown));
        if (_state != State.Racing) return;
        Missile.ExplodeFx(_fx, _rocketRng, this, this, p);
        BearBangNow(p, true);
        _kozlik?.TapeFx?.Fx(new TapeEvent(0f, TapeEventType.Effect, Kind: TapeFxKind.MissileBurst, Effect: TapeEffect.Explosion, Pos: p, Life: Missile.BurstLife));
        _scenery.Blast(p, Breakables.ShellReach);
        float d = p.DistanceTo(_car.Pos + Vector3.Up * 0.4f);
        float loss = direct ? RocketHitDamage : d < RocketBlastReach ? RocketBlastDamage * (1f - d / RocketBlastReach) : 0f;
        if (d < 40f) _cam.Shake(Math.Clamp(1.4f - d / 30f, 0.2f, 1.4f));
        if (d < 30f) Rumb(0.5f * (1f - d / 30f), 1f * (1f - d / 30f), 0.3f, $"bear rocket {d:F0} m");
        if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"GAI rocket: {(direct ? "DIRECT HIT" : "burst")} {d:F1} m from the car after {r.Flown:F2} s, damage {loss * 100f:F0} %, health {_health.Health:F2}");
        if (loss <= 0f || _health.Dead) return;
        _car.Blast(p, direct ? 1f : 0.5f);
        _snd.Impact(direct ? 12f : 5f);      // (the engine ducks under the blast)
        _carVis.Damage?.Hit(Math.Max(4f, 16f - 1.6f * d), _car.Rot.Transposed() * (p - _car.Pos), (_car.Pos - p).Normalized(), _car, _fx);
        if (_health.Health <= loss) DestroyCar(p, "THE BEARS ROCKET");
        else HealthChanged(_health.Damage(loss, "the bear's rocket", d));
        BearRevengeCheck();
    }

    void OnBearShot(Vector3 from, Vector3 dir, bool last)
    {
        if (_state != State.Racing || _carVis.Damage == null) return;
        _bearShots++;
        if (!_bearWarned) { _bearWarned = true; _hud.Show("THE BEAR OPENS FIRE!", FireAdvice(_kozlik.Berserk), 2.8f, Hud.Red, Prio.Critical, urgent: true); }
        Vector3 end = from + dir * 80f;
        // Broad phase: a ray that passes the car by more than its size cannot hit it.
        Vector3 toCar = _car.Pos - from;
        float along = toCar.Dot(dir), side = (toCar - dir * along).Length();
        if (along > 0 && side < 3.2f)
        {
            Basis inv = _car.Rot.Transposed();
            var hit = _carVis.Damage.Trace(inv * (from - _car.Pos), inv * dir, 90f);
            if (hit.Hit)
            {
                end = _car.Pos + _car.Rot * hit.Local;
                _bearHits++;
                _carVis.Damage.ApplyBullet(hit, _car, _fx);
                bool glass = hit.Kind is CarDamage.BulletKind.Glass or CarDamage.BulletKind.Lamp;
                AddChild(new BulletHitSound { Position = end, Glass = glass });
                _kozlik.TapeFx?.Fx(new TapeEvent(0f, TapeEventType.Effect, Kind: TapeFxKind.BearHit, Effect: TapeEffect.ShellImpact, Pos: end, Param: glass ? 1f : 0f, Life: 0.3f));
                _cam.Shake(0.22f);
                Rumb(0.25f, 0.5f, 0.1f, "bullet");
                float dist = from.DistanceTo(end);
                if (_state == State.Racing && !_health.Dead)
                {
                    var change = _health.Damage(BulletDamage(hit.Kind), "the bear's gun", dist);
                    HealthChanged(change);
                    BearRevengeCheck();
                }
                if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"GAI gun: hit {hit.Kind} at {dist:F0} m, holes {_carVis.Damage.Holes}, health {_health.Health:F2}");
            }
        }
    }
}
