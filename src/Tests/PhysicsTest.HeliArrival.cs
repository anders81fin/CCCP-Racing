using System;
using System.Linq;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>The Kolkhoz opening's Hind (HeliArrival.cs): it follows the river, pond, dacha and field to the barn, banks and nods like a helicopter, lands nose to the barn and leaves along the road; the camera never goes into the ground.</summary>
    void HeliArrivalTest()
    {
        GD.Print("Heli arrival: the Hind that brings the comrade to the Kolkhoz");
        var track = TrackBuilder.Build(TrackDef.Load("res://tracks/ilyich.json"));
        var f = HeliArrival.FlightFor(track);
        Vector2 fwd = track.CenterDir(0);
        Check(f.Duration is > 35f and < 60f && f.FilmSec is > 40f and < 65f, $"heli: the Hind's flight is {f.Duration:F1} s and the film {f.FilmSec:F1} s");
        var s0 = f.At(0);
        Check(s0.Pos.X > 300 && s0.Pos.Z > 285 && s0.Agl > 15, $"heli: it starts over the river in the south-east corner ({s0.Pos.X:F0}, {s0.Pos.Z:F0}), {s0.Agl:F0} m up");

        float dMill = float.MaxValue, dPond = float.MaxValue, dDacha = float.MaxValue, maxSpeed = 0, maxYawStep = 0, maxStep = 0, maxRoll = 0, minPitch = 0, minClear = float.MaxValue, yawAt = 0, jumpAt = 0, pedal = 0;
        var prev = s0;
        for (float t = 0.05f; t <= f.Duration; t += 0.05f)
        {
            var p = f.At(t);
            var flat = new Vector2(p.Pos.X, p.Pos.Z);
            if (t < f.CruiseSec) { dMill = Math.Min(dMill, flat.DistanceTo(new Vector2(276.4f, 252.5f))); dPond = Math.Min(dPond, flat.DistanceTo(new Vector2(220, 205))); dDacha = Math.Min(dDacha, flat.DistanceTo(new Vector2(220, 176))); }
            maxSpeed = Math.Max(maxSpeed, p.Pos.DistanceTo(prev.Pos) / 0.05f);
            maxStep = Math.Max(maxStep, p.Pos.DistanceTo(prev.Pos));
            { float ys = Math.Abs(Mathf.AngleDifference(prev.Yaw, p.Yaw)); if (t > f.TakeoffAt) pedal = Math.Max(pedal, ys); else if (ys > maxYawStep) { maxYawStep = ys; yawAt = t; } }
            maxRoll = Math.Max(maxRoll, Math.Abs(p.Roll));
            if (t < f.CruiseSec - 8f) minPitch = Math.Min(minPitch, p.Pitch);
            minClear = Math.Min(minClear, p.Pos.Y - track.MeshHeight(p.Pos.X, p.Pos.Z));
            prev = p;
        }
        Check(dMill < 30 && dPond < 12 && dDacha < 40, $"heli: it passes the mill ({dMill:F0} m), over the pond ({dPond:F0} m) and the dacha ({dDacha:F0} m)");
        Check(maxSpeed < 24f && maxYawStep < 0.045f, $"heli: smooth: fastest {maxSpeed:F1} m/s, largest turn in 0.05 s {maxYawStep:F3} rad (at {yawAt:F2} s; cruise {f.CruiseSec:F2}, cut {f.CutAt:F2})");
        Check(pedal > 0.03f && pedal < 0.09f, $"heli: after the take-off it turns on the spot ({pedal / 0.05f:F2} rad/s at most) to leave along the road");
        Check(maxRoll > 0.12f && maxRoll <= 0.70f && minPitch < -0.06f, $"heli: a helicopter's flight: banks up to {maxRoll:F2} rad in the turns and noses down to {minPitch:F2} at speed");
        Check(minClear > -0.05f, $"heli: never under the ground ({minClear:F2} m lowest above it)");

        var down = f.At(f.LandedAt + 0.1f);
        Vector2 land = f.Land;
        Check(new Vector2(down.Pos.X, down.Pos.Z).DistanceTo(land) < 0.2f && Math.Abs(down.Pos.Y - track.MeshHeight(land.X, land.Y)) < 0.05f && down.Gear > 0.99f, "heli: it sits on the road in front of the barn with its gear down");
        Vector3 nose = new(-MathF.Sin(down.Yaw), 0, -MathF.Cos(down.Yaw));
        Check(new Vector2(nose.X, nose.Z).Dot(-fwd) > 0.999f, "heli: its nose is toward the barn");
        Check(land.DistanceTo(f.Mouth) > 15f && land.DistanceTo(f.Mouth) < 25f, $"heli: it stands {land.DistanceTo(f.Mouth):F0} m from the barn's mouth");

        var end = f.At(f.Duration - 0.05f);
        Vector2 endFlat = new(end.Pos.X, end.Pos.Z);
        Check((endFlat - land).Dot(fwd) > 60f && end.Agl > 20f && end.Gear < 0.05f, $"heli: it takes off, turns and leaves along the road ({(endFlat - land).Dot(fwd):F0} m, {end.Agl:F0} m up, gear up)");
        var lifted = f.At(f.TakeoffAt + 3f);
        Check(lifted.Agl > 4f && new Vector2(lifted.Pos.X, lifted.Pos.Z).DistanceTo(land) < 0.5f, "heli: it rises straight up first (no roll over the barn's side)");

        // the camera: above the ground all the way, one cut, the helicopter in front of it
        float cut = f.CutAt, maxJump = 0, minEye = float.MaxValue, maxFov = 0, minFov = 999, maxAngle = 0, minFacing = 1;
        f.Camera(0, out Vector3 pe, out Vector3 pt, out float pf);
        Vector3 pdir = (pt - pe).Normalized();
        for (float t = 0.05f; t <= f.FilmSec; t += 0.05f)
        {
            f.Camera(t, out Vector3 eye, out Vector3 target, out float fov);
            bool cutNow = Math.Abs(t - cut) < 0.1f || Math.Abs(t - f.FollowAt) < 0.1f;
            if (!cutNow && eye.DistanceTo(pe) > maxJump) { maxJump = eye.DistanceTo(pe); jumpAt = t; }
            if (!cutNow) maxAngle = Math.Max(maxAngle, pdir.AngleTo((target - eye).Normalized()));
            minEye = Math.Min(minEye, eye.Y - track.MeshHeight(eye.X, eye.Z));
            maxFov = Math.Max(maxFov, fov); minFov = Math.Min(minFov, fov);
            var h = f.At(t);
            if (t < cut) minFacing = Math.Min(minFacing, (h.Pos - eye).Normalized().Dot((target - eye).Normalized()));
            pe = eye; pdir = (target - eye).Normalized();
        }
        Check(minFacing > 0.9f, $"heli camera: the helicopter stays in front of the lens on the chase (cosine {minFacing:F2} at worst)");
        Check(minEye > 1.5f, $"heli camera: always above the ground ({minEye:F1} m lowest)");
        Check(maxJump < 2.2f && maxAngle < 0.12f, $"heli camera: no jump except the cut (eye {maxJump:F2} m at {jumpAt:F2} s, aim {maxAngle:F3} rad in 0.05 s)");
        Check(minFov >= 26f && maxFov <= 66f, $"heli camera: the lens stays between 26 and 66 degrees ({minFov:F0}-{maxFov:F0})");
        f.Camera(cut + 1f, out Vector3 gEye, out _, out _);
        Check(new Vector2(gEye.X, gEye.Z).DistanceTo(f.Mouth) < 5f && gEye.Y - track.MeshHeight(gEye.X, gEye.Z) < 2.5f, "heli camera: after the cut it stands in the barn's mouth at the height of a man's eyes");

        // the comrade on foot: out of the door on the left side, round the pods, along the verge to the supervisor, then to the liaison officer
        var (boss, liaison) = KgbOfficers.StandingPlaces(track);
        Vector2 right = new(-fwd.Y, fwd.X);
        var w1 = f.Walk(f.WalkStart + 0.01f);
        Vector2 doorXZ = new(w1.Pos.X, w1.Pos.Z);
        Check(f.WalkStart > f.LandedAt && f.WalkStart < f.TakeoffAt && doorXZ.DistanceTo(land) < 2.6f, $"comrade: he steps out of the Hind's door ({doorXZ.DistanceTo(land):F1} m from its middle) after it has landed and before it takes off");
        float maxWalk = 0, minFromHeli = float.MaxValue, minRoadClear = float.MaxValue; var pw = f.Walk(f.WalkStart);
        for (float t = f.WalkStart + 0.05f; t <= f.WalkEnd; t += 0.05f)
        {
            var w = f.Walk(t);
            maxWalk = Math.Max(maxWalk, w.Pos.DistanceTo(pw.Pos) / 0.05f);
            if (t < f.TakeoffAt && t > f.WalkStart + 2f) minFromHeli = Math.Min(minFromHeli, new Vector2(w.Pos.X, w.Pos.Z).DistanceTo(land));
            pw = w;
        }
        Check(maxWalk > 2f && maxWalk < 2.8f, $"comrade: he walks at {maxWalk:F1} m/s at most");
        Check(minFromHeli > 3.5f, $"comrade: after the first steps he keeps {minFromHeli:F1} m from the Hind's middle (the stub wings and pods are clear)");
        var wend = f.Walk(f.WalkEnd - 0.01f);
        Vector2 endXZ = new(wend.Pos.X, wend.Pos.Z);
        Check(endXZ.DistanceTo(liaison - right * HeliArrivalFlight.StopShort) < 0.05f && wend.Moving < 0.01f, $"comrade: he ends in front of the liaison officer, standing ({endXZ.DistanceTo(liaison):F1} m from him)");
        Vector3 faceDir = new(-MathF.Sin(wend.Yaw), 0, -MathF.Cos(wend.Yaw));
        Check(new Vector2(faceDir.X, faceDir.Z).Dot((liaison - endXZ).Normalized()) > 0.99f, "comrade: he faces the liaison officer");
        // somewhere along the way he stands in front of the supervisor, facing him
        bool metBoss = false;
        for (float t = f.WalkStart; t <= f.WalkEnd; t += 0.05f)
        {
            var w = f.Walk(t); Vector2 xz = new(w.Pos.X, w.Pos.Z);
            Vector2 face = new(-MathF.Sin(w.Yaw), -MathF.Cos(w.Yaw));
            if (xz.DistanceTo(boss - right * HeliArrivalFlight.StopShort) < 0.05f && w.Moving < 0.01f && face.Dot((boss - xz).Normalized()) > 0.99f) metBoss = true;
        }
        Check(f.Gaze(f.CruiseSec - 1f) == null && f.Gaze(f.CruiseSec + 0.1f) is { } g0 && g0.DistanceTo(land) < 0.01f && f.Gaze(f.WalkStart + 3f) is { } g1 && g1.DistanceTo(new Vector2(f.Walk(f.WalkStart + 3f).Pos.X, f.Walk(f.WalkStart + 3f).Pos.Z)) < 0.01f, "officers: from the Hind's arrival at the landing spot they look at it, once he is out at him");
        Check(metBoss, "comrade: he halts in front of the supervisor and faces him on the way to the liaison officer");
        // the landing shot from behind the Hind: the eye is up on the road's axis behind it, and the barn's inside is in the frame when it has landed
        f.Camera(f.LandedAt - 0.3f, out Vector3 bEye, out Vector3 bTarget, out float bFov);
        Vector2 bEyeXZ = new(bEye.X, bEye.Z);
        Check((bEyeXZ - land).Dot(fwd) > 15f && bEye.Y - track.MeshHeight(bEye.X, bEye.Z) > 6f && bFov < 32f, $"heli camera: the landing is shot from behind the Hind ({(bEyeXZ - land).Dot(fwd):F0} m behind it, {bEye.Y - track.MeshHeight(bEye.X, bEye.Z):F0} m up, lens {bFov:F0})");
        Vector3 toBarn = (new Vector3(f.Mouth.X, bTarget.Y, f.Mouth.Y) - bEye).Normalized();
        Check(toBarn.Dot((bTarget - bEye).Normalized()) > 0.99f, "heli camera: it looks along the road into the barn as the Hind sits down");
        Check(f.FollowAt > f.CutAt && f.FollowAt < f.WalkEnd, $"comrade: the third-person camera takes over while he walks ({f.FollowAt:F1} s of {f.WalkEnd:F1})");

        // the liaison officer's speech (LiaisonSpeech.cs): every line drawable, at most 42 characters, two lines a screen; the officer first; the road shots inside the lap
        var beats = CCCPRacing.Race.LiaisonSpeech.Beats;
        bool fits = true; string badLine = null;
        foreach (var b in beats)
            foreach (string line in b.Lines)
                if (line.Length > 42 || line.Replace("{NAME}", "WWWWWWWWWWWW").Any(c => !CCCPRacing.UI.PixelFont.CanDraw(c) || c == '\'')) { fits = false; badLine ??= line; }
        Check(beats.Length == 47 && fits && beats.All(b => b.Lines.Length is 1 or 2), "speech: 47 beats, one or two lines each, every line drawable and at most 42 characters" + (badLine != null ? $" ({badLine})" : ""));
        Check(beats[0].Shot.Where == CCCPRacing.Race.LiaisonSpeech.Where.Officer && beats[0].Lines[0].Contains("{NAME}"), "speech: it opens on the officer, speaking to the comrade by name");
        // the point shots' orbits keep clear of every solid circle (a house, a wall) for the card's whole time, so the camera never has to be pushed out of one (it would slide along the wall)
        {
            var solids = track.Obstacles.Where(o => o.Height == 0f && o.Velocity == default && o.Radius >= 0.8f).ToArray();
            string worst = null; float worstGap = 99f; var bad = new System.Collections.Generic.SortedSet<int>();
            for (int bi = 0; bi < beats.Length; bi++)
            {
                var sh = beats[bi].Shot;
                if (sh.Where != CCCPRacing.Race.LiaisonSpeech.Where.Point) continue;
                float hold = CCCPRacing.Race.LiaisonSpeech.HoldSec(beats[bi]);
                for (float age = 0; age <= hold + 0.01f; age += 0.25f)
                {
                    float k = Math.Clamp(age / 8f, 0f, 1f);      // (as SpeechShot: the push runs over the first 8 s)
                    float ang = Mathf.DegToRad(sh.Az + sh.Spin * age), dist = sh.Dist * Mathf.Lerp(1f, sh.Push, k);
                    var eye = new Vector2(sh.X + MathF.Cos(ang) * dist, sh.Z + MathF.Sin(ang) * dist);
                    foreach (var o in solids)
                    {
                        float gap = eye.DistanceTo(o.Center) - o.Radius - 1.2f;
                        if (gap < worstGap) { worstGap = gap; worst = $"card {bi + 1} at {age:F1} s"; }
                        if (gap < 0.3f) bad.Add(bi + 1);
                    }
                }
            }
            if (OS.HasEnvironment("SHOTSEARCH"))
                foreach (int card in bad)
                {
                    var sh = beats[card - 1].Shot; float hold = CCCPRacing.Race.LiaisonSpeech.HoldSec(beats[card - 1]);
                    var outl = new System.Collections.Generic.List<string>();
                    foreach (float dist in new[] { sh.Dist, sh.Dist * 1.3f, sh.Dist * 1.6f, sh.Dist * 0.7f, sh.Dist * 0.5f })
                        for (int az = 0; az < 360; az += 10)
                            foreach (float spin in new[] { sh.Spin, -sh.Spin })
                            {
                                float minGap = 99f;
                                for (float age = 0; age <= hold + 0.01f; age += 0.25f)
                                {
                                    float k = Math.Clamp(age / 8f, 0f, 1f), ang = Mathf.DegToRad(az + spin * age), d = dist * Mathf.Lerp(1f, sh.Push, k);
                                    var eye = new Vector2(sh.X + MathF.Cos(ang) * d, sh.Z + MathF.Sin(ang) * d);
                                    foreach (var o in solids) minGap = Math.Min(minGap, eye.DistanceTo(o.Center) - o.Radius - 1.2f);
                                }
                                if (minGap >= 1.0f) outl.Add($"d{dist:F0} az{az} sp{spin:F0} gap{minGap:F1}");
                            }
                    GD.Print($"SHOTSEARCH card {card} (az {sh.Az} d {sh.Dist} sp {sh.Spin}): {string.Join(" | ", outl.Take(40))}");
                }
            Check(worstGap >= 0.3f, $"speech: no point shot's camera reaches a solid (worst {worst}, gap {worstGap:F1} m; cards {string.Join(",", bad)})");
        }
        Check(beats.Where(b => b.Shot.Where == CCCPRacing.Race.LiaisonSpeech.Where.Road).All(b => b.Shot.Metre > 0 && b.Shot.Metre < track.Center.Length), "speech: every road shot is inside the lap");
    }
}
