using System;
using System.Linq;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>Survey (env HELISURVEY=track): where the line, the road and the big static things are, to lay a Hind route over them.</summary>
    void HeliSurvey(string id)
    {
        var track = TrackBuilder.Build(TrackDef.Load($"res://tracks/{id}.json"));
        int n = track.Center.Length;
        GD.Print($"survey {id}: {n} road metres, line {track.Center[0]} dir {track.CenterDir(0)}, ground at line {track.MeshHeight(track.Center[0].X, track.Center[0].Y):F1}, water {track.WaterLevel}");
        for (int m = 0; m < n; m += 60) { var c = track.Center[m]; GD.Print($"  metre {m}: ({c.X:F0}, {c.Y:F0}) ground {track.MeshHeight(c.X, c.Y):F1}"); }
        var big = track.Obstacles.Where(o => o.Radius >= 2.5f && o.Velocity == default).OrderBy(o => o.Center.X).ToList();
        GD.Print($"  static circles of radius >= 2.5: {big.Count} (of {track.Obstacles.Count})");
        foreach (var o in big) GD.Print($"    ({o.Center.X:F0}, {o.Center.Y:F0}) r {o.Radius:F1} h {o.Height:F1}");
        float maxG = float.MinValue, minG = float.MaxValue;
        for (int x = 0; x <= 340; x += 20) for (int z = 0; z <= 340; z += 20) { float g = track.MeshHeight(x, z); maxG = Math.Max(maxG, g); minG = Math.Min(minG, g); }
        GD.Print($"  ground 0..340: {minG:F1} .. {maxG:F1}");
    }
}

public partial class PhysicsTest
{
    /// <summary>The Hind's film of Sibirian camp no.2 and Poligon 17: the same checks as the other tracks (smooth, never in the ground, clear of the tall things, sits down on the road nose to the line, the walk, the camera).</summary>
    void HeliArrivalTracksTest()
    {
        HeliTrackChecks("siberia", new (float, float, float, float, string)[] { (100, 17, 11f, 9f, "hangar west"), (124, 17, 11f, 9f, "hangar east"), (224, 16, 12f, 8f, "bunkers"), (270, 156, 6f, 25f, "tower") }, 22f);
        foreach (var (name, beats) in new[] { ("siberia", CCCPRacing.Race.LiaisonSpeech.SiberiaSpeech), ("bonus", CCCPRacing.Race.LiaisonSpeech.BonusSpeech) })
        {
            bool fits = true, font = true; string bad = "";
            foreach (var b in beats) foreach (var l in b.Lines) { if (l.Length > 42) { fits = false; bad = l; } foreach (char c in l) if (!(c == '{' || c == '}') && !CCCPRacing.UI.PixelFont.CanDraw(c)) { font = false; bad = l; } }
            Check(fits && font, $"heli/{name}: the speech's lines are at most 42 characters and all in the pixel font{(bad == "" ? "" : " (see: " + bad + ")")}");
            Check(beats[0].Shot.Where == CCCPRacing.Race.LiaisonSpeech.Where.Officer && beats[^1].Shot.Where == CCCPRacing.Race.LiaisonSpeech.Where.Officer && beats.Length >= 8, $"heli/{name}: the speech opens and closes on the officer ({beats.Length} cards)");
        }
        HeliTrackChecks("bonus", new (float, float, float, float, string)[] { (144, 210, 18f, 12f, "maintenance hall"), (119, 113, 6f, 10f, "post") }, 22f);
    }

    void HeliTrackChecks(string id, (float x, float z, float r, float top, string name)[] tall, float minCruiseAgl)
    {
        GD.Print($"Heli arrival: the Hind that brings the comrade to {id}");
        var track = TrackBuilder.Build(TrackDef.Load($"res://tracks/{id}.json"));
        var f = HeliArrival.FlightFor(track);
        Vector2 fwd = track.CenterDir(0), line = track.Center[0];
        Check(f.Duration is > 35f and < 90f && f.FilmSec is > 40f and < 95f, $"heli/{id}: the Hind's flight is {f.Duration:F1} s and the film {f.FilmSec:F1} s");
        float maxSpeed = 0, maxYawStep = 0, yawAt = 0, maxRoll = 0, minClear = float.MaxValue, minTall = float.MaxValue, minCruise = float.MaxValue; string tallName = "";
        var prev = f.At(0);
        for (float t = 0.05f; t <= f.Duration; t += 0.05f)
        {
            var p = f.At(t);
            var flat = new Vector2(p.Pos.X, p.Pos.Z);
            maxSpeed = Math.Max(maxSpeed, p.Pos.DistanceTo(prev.Pos) / 0.05f);
            if (t < f.TakeoffAt) { float ys = Math.Abs(Mathf.AngleDifference(prev.Yaw, p.Yaw)); if (ys > maxYawStep) { maxYawStep = ys; yawAt = t; } }
            maxRoll = Math.Max(maxRoll, Math.Abs(p.Roll));
            minClear = Math.Min(minClear, p.Pos.Y - track.MeshHeight(p.Pos.X, p.Pos.Z));
            if (t < f.CruiseSec - 8f && flat.DistanceTo(f.Land) > 80f) minCruise = Math.Min(minCruise, p.Agl);
            foreach (var (x, z, r, top, name) in tall)
                if (flat.DistanceTo(new Vector2(x, z)) < r) { float c = p.Pos.Y - track.MeshHeight(x, z) - top; if (c < minTall) { minTall = c; tallName = name; } }
            prev = p;
        }
        Check(maxSpeed < 24f && maxYawStep < 0.045f && maxRoll <= 0.70f, $"heli/{id}: smooth: fastest {maxSpeed:F1} m/s, largest turn in 0.05 s {maxYawStep:F3} rad at {yawAt:F2} s, banks {maxRoll:F2} rad (cruise {f.CruiseSec:F1} s)");
        Check(minClear > -0.05f, $"heli/{id}: never under the ground ({minClear:F2} m lowest above it)");
        Check(minTall > 5f, $"heli/{id}: clears every tall thing it passes by at least 5 m ({(minTall > 1e6f ? "it passes none of the listed" : $"tightest: {tallName} {minTall:F1} m")})");
        Check(minCruise >= minCruiseAgl - 0.5f, $"heli/{id}: the cruise keeps at least {minCruiseAgl:F0} m above the trees and the ground ({minCruise:F1} m lowest)");
        var down = f.At(f.LandedAt + 0.1f);
        Vector2 land = f.Land;
        Vector3 nose = new(-MathF.Sin(down.Yaw), 0, -MathF.Cos(down.Yaw));
        Check(new Vector2(down.Pos.X, down.Pos.Z).DistanceTo(land) < 0.2f && Math.Abs(down.Pos.Y - track.MeshHeight(land.X, land.Y)) < 0.05f && new Vector2(nose.X, nose.Z).Dot(-fwd) > 0.999f,
            $"heli/{id}: it sits on the road at ({land.X:F0}, {land.Y:F0}) with its nose to the line");
        // nothing solid under the skids or the rotor disc at the landing spot (the road is clear there)
        float nearest = float.MaxValue; string nearName = "";
        foreach (var o in track.Obstacles) { if (o.Velocity != default) continue; float d = o.Center.DistanceTo(land) - o.Radius; if (d < nearest) { nearest = d; nearName = $"({o.Center.X:F0}, {o.Center.Y:F0}) r {o.Radius:F1}"; } }
        Check(nearest > 6f, $"heli/{id}: nothing solid within 6 m of the landing spot (nearest {nearName}, {nearest:F1} m)");
        var end = f.At(f.Duration - 0.05f);
        Check((new Vector2(end.Pos.X, end.Pos.Z) - land).Dot(fwd) > 60f && end.Agl > 20f && end.Gear < 0.05f, $"heli/{id}: it takes off and leaves along the road");
        var (boss, liaison) = KgbOfficers.StandingPlaces(track);
        var w = f.Walk(f.WalkEnd - 0.01f);
        float dEnd = new Vector2(w.Pos.X, w.Pos.Z).DistanceTo(liaison);
        Check(w.Out && dEnd is > 2f and < 5f, $"heli/{id}: the comrade ends {dEnd:F1} m from the liaison officer");
        float maxJump = 0, minEye = float.MaxValue, jumpAt = 0;
        f.Camera(0, out Vector3 pe, out _, out _);
        for (float t = 0.05f; t <= f.FilmSec; t += 0.05f)
        {
            f.Camera(t, out Vector3 e, out _, out _);
            if (Math.Abs(t - f.CutAt) > 0.1f && Math.Abs(t - f.FollowAt) > 0.1f && Math.Abs(t - f.CloseUpAt) > 0.1f) { float j = e.DistanceTo(pe); if (j > maxJump) { maxJump = j; jumpAt = t; } }
            minEye = Math.Min(minEye, e.Y - track.MeshHeight(e.X, e.Z));
            pe = e;
        }
        // the speech's point shots keep clear of every solid circle for the card's whole time; its road shots are inside the lap; its camera never goes under the ground
        var beats = id == "siberia" ? CCCPRacing.Race.LiaisonSpeech.SiberiaSpeech : CCCPRacing.Race.LiaisonSpeech.BonusSpeech;
        var solids = track.Obstacles.Where(o => o.Height == 0f && o.Velocity == default && o.Radius >= 0.8f).ToArray();
        float worstGap = 99f; string worst = ""; float lowEye = 99f;
        for (int bi = 0; bi < beats.Length; bi++)
        {
            var sh = beats[bi].Shot;
            if (sh.Where != CCCPRacing.Race.LiaisonSpeech.Where.Point) continue;
            float hold = CCCPRacing.Race.LiaisonSpeech.HoldSec(beats[bi]);
            for (float age = 0; age <= hold + 0.01f; age += 0.25f)
            {
                float k = Math.Clamp(age / 8f, 0f, 1f), ang = Mathf.DegToRad(sh.Az + sh.Spin * age), dist = sh.Dist * Mathf.Lerp(1f, sh.Push, k);
                var eye = new Vector2(sh.X + MathF.Cos(ang) * dist, sh.Z + MathF.Sin(ang) * dist);
                lowEye = Math.Min(lowEye, sh.Height - 0f);
                foreach (var o in solids) { float gap = eye.DistanceTo(o.Center) - o.Radius - 1.2f; if (gap < worstGap) { worstGap = gap; worst = $"card {bi + 1} at {age:F1} s"; } }
            }
        }
        Check(worstGap >= 0.3f, $"heli/{id}: no point shot of the speech reaches a solid (worst {worst}, gap {worstGap:F1} m)");
        Check(beats.Where(b => b.Shot.Where == CCCPRacing.Race.LiaisonSpeech.Where.Road).All(b => b.Shot.Metre > 0 && b.Shot.Metre < track.Center.Length), $"heli/{id}: every road shot of the speech is inside the lap");
        // no low camera inside a tree, a wall or a house (the intro and the film's cameras)
        float worstIn = 99f;
        var solidsC = track.Obstacles.Where(o => o.Velocity == default && o.Radius >= 0.15f).ToArray();
        void EyeCheck(Vector3 e) { if (e.Y - track.MeshHeight(e.X, e.Z) > HeliArrivalFlight.CanopyAgl) return; foreach (var o in solidsC) worstIn = Math.Min(worstIn, new Vector2(e.X, e.Z).DistanceTo(o.Center) - o.Radius); }
        for (float u = 0; u <= HeliArrivalFlight.IntroSec; u += 0.25f) { f.IntroCamera(u, out Vector3 ie, out _, out _); EyeCheck(ie); }
        for (float t = 0; t <= f.FilmSec; t += 0.05f) { f.Camera(t, out Vector3 ce, out _, out _); EyeCheck(ce); }
        Check(worstIn > 0.5f, $"heli/{id}: no low camera is inside a tree, a wall or a house (closest {worstIn:F2} m from a surface)");
        Check(minEye > 1.2f && maxJump < 3f, $"heli/{id}: the camera stays {minEye:F1} m above the ground and moves smoothly (largest step {maxJump:F2} m at {jumpAt:F2} s)");
    }
}
