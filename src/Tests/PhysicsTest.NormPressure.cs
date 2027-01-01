using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using CCCPRacing.Race;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>The last norm's pressure: the pace, the heart's rate, the silence, the mix and the truck that waits at the line (and comes from there, and is on the tape).</summary>
    void NormPressureTest()
    {
        var t = TrackBuilder.Build(TrackDef.Load("res://tracks/ilyich.json"));
        int n = t.Center.Length;
        // A lap driven at an even 20 m/s: the pace passes each metre at its time, and the gap is the difference to it scaled to the norm.
        Vector3 At(int i) { float m = i * 20f / 30f; int k = Math.Min(n - 1, (int)m); return new Vector3(t.Center[k].X, 0, t.Center[k].Y); }
        int samples = (int)(n / 20f * 30f); float lap = n / 20f;
        var pace = NormPressure.Pace(t, samples, 30f, At);
        Check(pace != null && MathF.Abs(pace[n / 2] - lap / 2) < 0.2f && Enumerable.Range(1, n - 1).All(k => pace[k] >= pace[k - 1]), "norm pressure: the pace of a driven lap");
        Check(NormPressure.Pace(t, samples / 2, 30f, At) == null, "norm pressure: half a lap is no pace");
        float gap = NormPressure.Gap(pace, lap, n / 2, lap / 2, lap - 2f);
        Check(MathF.Abs(gap - 1f) < 0.2f, $"norm pressure: the recorded pace is 1 s behind half way when the norm is 2 s faster ({gap:F2})");

        float L(float? g, int left, float share, bool counts = true) => NormPressure.Bpm(NormPressure.Level(g, left, share, counts));
        Check(L(0.1f, 3, 0.9f) > L(1.5f, 3, 0.9f) && L(1.5f, 3, 0.9f) > L(4f, 3, 0.9f), "norm pressure: the heart beats faster the closer the lap is to the norm");
        Check(L(0.1f, 1, 0.9f) > L(0.1f, 4, 0.9f) && L(0.1f, 3, 0.95f) > L(0.1f, 3, 0.1f), "norm pressure: and the fewer laps are left, and towards the line");
        Check(L(0f, 1, 1f) <= NormPressure.FastBpm + 0.1f && L(0f, 1, 1f) / 60f < 3f, "norm pressure: the edge never flashes three times a second");
        Check(L(0f, 3, 0.9f, false) < 80f, "norm pressure: a lap that cannot count lets the heart calm down");
        Check(!NormPressure.Quiet(5, false, 1, 0f, true) && NormPressure.Quiet(150, true, 1, null, false) && !NormPressure.Quiet(250, true, 1, 0f, true), "norm pressure: quiet on the last 200 m only, not at the start line");
        Check(NormPressure.Quiet(150, true, 4, 0.5f, true) && !NormPressure.Quiet(150, true, 4, 5f, true), "norm pressure: before the last lap only when the norm is within reach");

        // Small speakers: a good part of the thump is above 100 Hz.
        var s = HeartSound.Samples(false, 22050); double low = 0, all = 0, lp = 0;
        foreach (float v in s) { lp += (v - lp) * (Math.Tau * 100 / 22050); low += lp * lp; all += v * v; }
        Check(s.All(v => MathF.Abs(v) <= 1f) && low / all < 0.75, $"heart: {100 - 100 * low / all:F0} % of the thump is over 100 Hz");

        string bus = AudioMix.BusFor(AudioMix.Diesel); int b = AudioServer.GetBusIndex(bus); float rest = AudioServer.GetBusVolumeDb(b);
        AudioMix.Hold(bus, -50f); AudioMix.Duck(bus, 6f, 0.1f); AudioMix.Tick(1f);
        Check(MathF.Abs(AudioServer.GetBusVolumeDb(b) - (rest - 50f)) < 0.1f, "mix: a held group stays down through a duck");
        AudioMix.Hold(bus, 0f);
        Check(MathF.Abs(AudioServer.GetBusVolumeDb(b) - rest) < 0.1f, "mix: and comes back when let go");

        foreach (string id in new[] { "ilyich", "siberia", "atomgrad", "bonus" }) WaitingTruck(id);
    }

    void WaitingTruck(string id)
    {
        var track = TrackBuilder.Build(TrackDef.Load($"res://tracks/{id}.json"));
        var fx = new TyreEffects(); fx.Init(track); AddChild(fx);
        GulagTruck Make() { var g = new GulagTruck { Name = "GulagTruck" }; AddChild(g); g.Init(track, fx); return g; }
        const string key = "None:GulagTruck"; const float dt = 1f / 60f;
        var truck = Make(); int n = track.Center.Length;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var place = truck.WaitingPlace;
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        Check(place != null, $"waiting truck {id}: there is a free verge by the line"); if (place is not { } at) { truck.QueueFree(); return; }
        int near = track.NearestCenter(at, out float off);
        Check(n - near is > 10 and < 120 && off > track.HalfWidth[near] + 2f, $"waiting truck {id}: {n - near} m before the line, {off - track.HalfWidth[near]:F1} m off the road's edge, {(new Vector2(-track.CenterDir(near).Y, track.CenterDir(near).X).Dot(at - track.Center[near]) < 0 ? "left" : "right")} (sought in {ms:F0} ms)");

        var rec = new WorldTapeRecorder(); rec.Begin(new WorldTapeIndex(new[] { (key, (Node3D)truck) })); rec.Record(0);
        for (int f = 1; f <= 240; f++) { if (f == 120) truck.Wait(); truck.WaitTick(dt); rec.Record(f * dt); }
        Check(truck.Waiting && !truck.Active && GulagTruck.BlocksAt(at, 1f), $"waiting truck {id}: it stands there, solid, and nobody is being arrested");
        var loaded = WorldTapeCodec.Decode(WorldTapeCodec.Encode(rec.Finish(4, 1UL)));
        var replay = Make(); var player = new WorldTapePlayer(loaded, new WorldTapeIndex(new[] { (key, (Node3D)replay) }), new TapeSink());
        var door = (Node3D)typeof(GulagTruck).GetField("_door", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(replay);
        bool Shown(float time) { player.Seek(time); return replay.Model.Visible; }
        bool seeks = player.Covers(key) && !Shown(1f) && Shown(3f) && replay.Model.GlobalPosition.DistanceTo(truck.Model.GlobalPosition) < 0.1f && door.Rotation.Y > 1f && !Shown(1f) && Shown(3.5f);
        Check(seeks, $"waiting truck {id}: the tape shows it from the moment it came, door open, after seeks back and forth");
        RemoveChild(replay); replay.Free();

        // The lap failed: the car has stopped past the line, and the truck drives to it from its own place without a jump.
        int stop = (near + 90) % n; var car = new CarSim(new CarParams(), track);
        Vector2 cd = track.CenterDir(stop), c = track.Center[stop] + new Vector2(-cd.Y, cd.X) * (track.HalfWidth[stop] + 1f);
        car.Reset(new Vector3(c.X, track.MeshHeight(c.X, c.Y) + 0.6f, c.Y), TrackData.YawFor(cd));
        Vector3 was = truck.Model.GlobalPosition; truck.Call(car); float jump = 0; bool boarded = false;
        for (int f = 0; f < 60 * 60 && !truck.Gone; f++)
        {
            truck.Tick(dt, car); jump = Math.Max(jump, was.DistanceTo(truck.Model.GlobalPosition)); was = truck.Model.GlobalPosition;
            if (truck.Boarding && !boarded) { boarded = true; int ti = track.NearestCenter(new Vector2(was.X, was.Z), out _); int ahead = ((ti - stop) % n + n) % n; Check(ahead is > 8 and < 30, $"waiting truck {id}: it stops {ahead} m ahead of the car"); }
        }
        Check(boarded && truck.Gone && jump < 0.5f, $"waiting truck {id}: it drove from its place, took the driver and left (largest step {jump:F2} m)");
        truck.Reset(); Check(!truck.Waiting && !truck.Gone && !GulagTruck.BlocksAt(at, 1f), $"waiting truck {id}: a new run clears it");
        truck.Wait(); truck.Reset(); truck.Call(car); Check(truck.Active, $"waiting truck {id}: sent away unused, it can still be called later");
        RemoveChild(truck); truck.Free(); RemoveChild(fx); fx.Free();      // (at once: the suite runs in one frame, and a truck left on the road stopped a later test's mixer)
    }

    /// <summary>The KGB ARCHIVE counts a medal for each track and fuel, the old fuel-less ones as petrol's.</summary>
    void MedalCountTest()
    {
        var (truck, medal) = (RaceScene.LastLapAlert(RaceScene.RestartAlert, false).sub, RaceScene.LastLapAlert(RaceScene.RestartAlert, true).sub);
        Check(truck == "ONE LAP LOST. THE TRUCK IS WAITING" && !medal.Contains("TRUCK") && truck.Length <= 34 && medal.Length <= 34 && RaceScene.LastLapAlert(null, false).sub == "THE TRUCK IS WAITING",
            $"last lap at GO: one alert, a restart's price in it, no truck promised to a medal ('{truck}', '{medal}')");
        var tracks = new[] { "ilyich", "siberia", "atomgrad", "bonus" };
        HeroPortraitTest();
        Check(RaceScene.EndMedal(true, NormPlan.Medal.None) == NormPlan.Medal.None && RaceScene.EndMedal(true, NormPlan.Medal.Bronze) == NormPlan.Medal.Bronze && RaceScene.EndMedal(true, NormPlan.Medal.Silver) == NormPlan.Medal.Silver && RaceScene.EndMedal(false, NormPlan.Medal.Gold) == NormPlan.Medal.None,
            "rally end: a bronze or better of the run keeps the gulag truck away, without one it comes");
        string dir = "user://medal_count_test/"; DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(dir));
        var old = new ConfigFile(); old.SetValue("medals", "siberia", 3); old.Save(dir + "campaign.cfg");
        var c = new Campaign(dir);
        Check(c.Count(tracks) == (1, 0, 0), "medal count: a medal from before the fuels is one medal");
        c.Award("ilyich", NormPlan.Medal.Gold, FuelGrade.Diesel); c.Award("ilyich", NormPlan.Medal.Gold, FuelGrade.Petrol); c.Award("ilyich", NormPlan.Medal.Silver, FuelGrade.Rocket);
        c.Award("atomgrad", NormPlan.Medal.Bronze, FuelGrade.Diesel); c.Award("siberia", NormPlan.Medal.Bronze, FuelGrade.Diesel);
        Check(new Campaign(dir).Count(tracks) == (3, 1, 2), $"medal count: gold, silver, bronze over the tracks and fuels {new Campaign(dir).Count(tracks)}");
        c.Award("ilyich", NormPlan.Medal.Gold, FuelGrade.Rocket);
        Check(c.Count(tracks) == (4, 0, 2), "medal count: a better medal takes the lesser one's place");
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(dir + "campaign.cfg")); DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(dir));
    }

    /// <summary>HERO OF THE STATE: with a medal for every track and fuel (16) each star is inside the picture and none is hidden under another; a driver with none wears the duck.</summary>
    void HeroPortraitTest()
    {
        var medals = Enumerable.Range(0, 16).Select(i => (NormPlan.Medal)(1 + i % 3)).ToList();
        var view = RaceScene.PortraitWorld(medals); AddChild(view);
        var cam = view.GetChildren().OfType<Camera3D>().First(); var pins = (Node3D)view.FindChild("MedalPins", true, false);
        var at = pins.GetChildren().OfType<Node3D>().Select(p => cam.UnprojectPosition(p.GlobalPosition)).ToList();
        var size = UI.Hud.PortraitSize; float px = size.Y / cam.Size * 0.034f;
        Check(at.Count == 16 && at.All(p => p.X > px && p.Y > px && p.X < size.X - px && p.Y < size.Y - px), $"hero portrait: all {at.Count} medal stars are inside the picture, {2 * px:F0} pixels wide");
        float apart = at.SelectMany((a, i) => at.Skip(i + 1).Select(b => a.DistanceTo(b))).Min();
        Check(apart > px * 1.5f, $"hero portrait: the stars stand apart ({apart:F1} pixels between centres)");
        float top = cam.UnprojectPosition(new Vector3(0, 2.06f, 0)).Y; Check(top > 2f, $"hero portrait: the cap fits too ({top:F0} pixels from the top)");
        // golds, silvers, bronzes from left to right, row by row, whatever order they were earned in
        bool Golden(Node3D n) => ((StandardMaterial3D)((MeshInstance3D)n).MaterialOverride).AlbedoColor.B < .22f; bool Silver(Node3D n) => ((StandardMaterial3D)((MeshInstance3D)n).MaterialOverride).AlbedoColor.B > .5f;
        var read = pins.GetChildren().OfType<Node3D>().Select((p, i) => (At: at[i], Worth: Golden(p) ? 3 : Silver(p) ? 2 : 1)).OrderBy(p => Math.Round(p.At.Y / 4)).ThenBy(p => p.At.X).Select(p => p.Worth).ToList();
        Check(read.SequenceEqual(medals.Select(m => (int)m).OrderByDescending(m => m)), $"hero portrait: read from left to right the medals stand in the order of their worth ({string.Concat(read)})");
        view.QueueFree();
        var student = RaceScene.PortraitWorld(Array.Empty<NormPlan.Medal>()); AddChild(student);
        Check(student.FindChild("StudentDuck", true, false) != null, "hero portrait: a driver without a medal wears the duck"); student.QueueFree();
    }
}
