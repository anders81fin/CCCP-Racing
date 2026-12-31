using System;
using System.Collections.Generic;
using CCCPRacing.Car;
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
    bool _bearWarned;

    /// <summary>Health lost per round that lands (1 = the whole car): the window pane and the engine's side cost most. Measured 2026-12-31 (the autopilot, 68 km/h, never braking): 52 hits in a 15 s chase, about a third of the car; a long chase kills it.</summary>
    static float BulletDamage(CarDamage.BulletKind k) => k switch
    {
        CarDamage.BulletKind.Glass => 0.013f, CarDamage.BulletKind.Pipe => 0.008f, CarDamage.BulletKind.Lamp => 0.005f, _ => 0.007f,
    };

    void InitBearGun()
    {
        _kozlik.Shot += OnBearShot;
    }

    /// <summary>Per physics tick: the gun may be used only in the rally's live chase; </summary>
    void GaiFireTick(float dt)
    {
        _kozlik.GunAllowed = _run == RunMode.Rally && !StakhanovRules && !ViewerMode && _state == State.Racing && _tapePlayer == null;
    }

    void OnBearShot(Vector3 from, Vector3 dir, bool last)
    {
        if (_state != State.Racing || _carVis.Damage == null) return;
        _bearShots++;
        if (!_bearWarned) { _bearWarned = true; _hud.Show("THE BEAR OPENS FIRE!", "STOP THE CAR - TOVARISH!", 2.8f, Hud.Red, Prio.Critical, urgent: true); }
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
                _cam.Shake(0.22f);
                Rumb(0.25f, 0.5f, 0.1f, "bullet");
                float dist = from.DistanceTo(end);
                if (_state == State.Racing && !_health.Dead)
                {
                    var change = _health.Damage(BulletDamage(hit.Kind), "the bear's gun", dist);
                    HealthChanged(change);
                }
                if (OS.HasEnvironment("KOZLIKDBG")) GD.Print($"GAI gun: hit {hit.Kind} at {dist:F0} m, holes {_carVis.Damage.Holes}, health {_health.Health:F2}");
            }
        }
    }
}
