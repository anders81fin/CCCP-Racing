using System;
using CCCPRacing.Car;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>--bullet-tests: the duty officer's gunfire on the car (CarDamage.Bullets.cs): the ray finds the glass, the lamp, the paint and misses the air; the damage, the cap, the repair and the saved text.</summary>
    void BulletHoleTest()
    {
        var parameters = new CarParams();
        var car = new CarSim(parameters, new FlatGround()); car.Reset(new(0, 2, 0), 0);
        var vis = CarVisual.Create(parameters, Colors.Red); AddChild(vis);
        var d = vis.Damage;
        Check(d != null, "bullets: the production car model loaded");
        if (d == null) return;
        var back = new Vector3(0, 0, -1);
        var glass = d.Trace(new(0, 0.6f, 8), back, 20f);
        var lamp = d.Trace(new(-0.78f, 0.02f, 8), back, 20f);
        var paint = d.Trace(new(0.5f, 0.1f, 8), back, 20f);
        var miss = d.Trace(new(5, 0.6f, 8), back, 20f);
        GD.Print($"bullet rays: glass {glass.Kind} at {glass.Local}, lamp {lamp.Kind} at {lamp.Local}, paint {paint.Kind} at {paint.Local}");
        Check(glass.Kind == CarDamage.BulletKind.Glass && glass.Local.Z is > 0.2f and < 1.2f, $"bullets: a shot from behind at window height meets the rear window ({glass.Kind} at z {glass.Local.Z:F2})");
        Check(lamp.Kind == CarDamage.BulletKind.Lamp, $"bullets: a shot at the tail lamp is a lamp hit ({lamp.Kind})");
        Check(paint.Kind is CarDamage.BulletKind.Paint or CarDamage.BulletKind.Bumper && paint.Local.Z > 1.5f, $"bullets: a low shot meets the tail's paint or bumper ({paint.Kind} at z {paint.Local.Z:F2})");
        Check(!miss.Hit, "bullets: a ray beside the car is a miss");
        Check(!d.BulletsDamaged && !d.IsDamaged, "bullets: a fresh car has none");

        d.ApplyBullet(glass, car, null);
        d.ApplyBullet(glass, car, null);
        Check(d.RearGlassStage == 1 && d.Holes == 2 && d.IsDamaged, $"bullets: two hits crack the rear window (stage {d.RearGlassStage}, {d.Holes} holes) and the car needs a repair");
        for (int i = 0; i < 4; i++) d.ApplyBullet(glass, car, null);
        Check(d.RearGlassStage == 2, "bullets: six hits craze it");
        d.ApplyBullet(lamp, car, null);
        Check(!d.TailLampWorks(true) && d.TailLampWorks(false), "bullets: the left tail lamp is out, the right one is not");
        for (int i = 0; i < 40; i++) d.ApplyBullet(paint, car, null);
        Check(d.Holes == CarDamage.MaxHoles, $"bullets: the holes are capped at {CarDamage.MaxHoles} ({d.Holes})");

        // saved with the rally and read back by another car; and a text without bullets still reads
        string text = d.SavedText();
        var vis2 = CarVisual.Create(parameters, Colors.Red); AddChild(vis2);
        Check(vis2.Damage.RestoreSaved(text) && vis2.Damage.Holes == d.Holes && vis2.Damage.RearGlassStage == 2 && !vis2.Damage.TailLampWorks(true), $"bullets: a saved rally carries them ({vis2.Damage.Holes} holes)");
        var clean = CarVisual.Create(parameters, Colors.Red); AddChild(clean);
        string plain = clean.Damage.SavedText();
        Check(vis2.Damage.RestoreSaved(plain) && vis2.Damage.Holes == 0 && vis2.Damage.TailLampWorks(true), "bullets: a text from a car never shot at reads as before and clears the holes");
        Check(!vis2.Damage.RestoreSaved(text.Substring(0, text.Length - 6)), "bullets: a damaged text is still refused");

        d.Straighten(0.5f);
        Check(d.Holes == CarDamage.MaxHoles / 2, $"bullets: the mechanic's first blows take the holes away by the same share ({d.Holes})");
        d.Reset();
        Check(d.Holes == 0 && d.RearGlassStage == 0 && d.TailLampWorks(true) && !d.IsDamaged, "bullets: a repair takes everything away");
        // The bear's rocket (2026-12-31): a clean car survives a direct hit, and an unguided round aimed at a steady course misses a car that has swerved.
        Check(1f - Race.RaceScene.RocketDirectLoss >= 0.35f, $"rocket: a clean car survives a direct hit with at least 35 % ({(1f - Race.RaceScene.RocketDirectLoss) * 100f:F0} %)");
        Vector3 from = new(0, 1.2f, 0), car0 = new(0, 0.5f, 50), vel = new(0, 0, 19f);
        float flight = from.DistanceTo(car0) / Track.KozlikPatrol.RocketSpeed;
        for (int k = 0; k < 3; k++) flight = from.DistanceTo(car0 + vel * flight) / Track.KozlikPatrol.RocketSpeed;
        Vector3 aim = car0 + vel * flight + Vector3.Up * (0.5f * Track.KozlikPatrol.RocketGravity * flight * flight);
        Vector3 dir = (aim - from).Normalized();
        Vector3 hitPoint = from + dir * Track.KozlikPatrol.RocketSpeed * flight + Vector3.Down * (0.5f * Track.KozlikPatrol.RocketGravity * flight * flight);
        Vector3 steady = car0 + vel * flight, swerved = car0 + (vel + new Vector3(5f, 0, -3f)) * flight;
        Check(new Vector2(hitPoint.X - steady.X, hitPoint.Z - steady.Z).Length() < 1.3f, $"rocket: aimed at a steady course it arrives at the car ({new Vector2(hitPoint.X - steady.X, hitPoint.Z - steady.Z).Length():F2} m off, {flight:F2} s)");
        Check(new Vector2(hitPoint.X - swerved.X, hitPoint.Z - swerved.Z).Length() > 2.6f, $"rocket: a car that swerves 5 m/s sideways and brakes is clear of it ({new Vector2(hitPoint.X - swerved.X, hitPoint.Z - swerved.Z).Length():F1} m off)");
    }
}
