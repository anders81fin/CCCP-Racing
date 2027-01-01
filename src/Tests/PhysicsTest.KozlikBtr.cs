using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Car;
using CCCPRacing.Race;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    // --kozlik-btr-test: the duty officer and the BTRs of Poligon 17 meet at every place where a loop crosses the race road, at many timings: nobody drives through the other and nobody is held up for good.
    // (--kozlik-btr-old: the wiring before BtrPatrols.GiveWay, which shows what the test catches.)
    void KozlikBtrTest()
    {
        bool old = Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--kozlik-btr-old");
        var track = TrackBuilder.Build(TrackDef.Load("res://tracks/bonus.json"));
        var fx = new TyreEffects(); AddChild(fx); fx.Init(track);
        int n = track.Center.Length, btrFrom = track.Obstacles.Count;
        var btr = new BtrPatrols(); AddChild(btr); btr.Init(track, fx);
        int btrTo = track.Obstacles.Count;
        var kozlik = new KozlikPatrol(); AddChild(kozlik); kozlik.Init(track, fx, null, null, 0);
        kozlik.VehicleObstacle = i => i >= btrFrom && i < btrTo;
        void Hull(List<(Vector2 p, float r)> into) { foreach (var c in kozlik.HullCircles()) into.Add(c); }
        if (old) btr.Tanks = Hull; else btr.Kozlik = Hull;
        float worstStand = 0f, deepest = -99f; int meetings = 0, waited = 0, stuck = 0; string where = "", deep = "";
        for (int patrol = 0; patrol < btr.Count; patrol++)
        {
            // the crossings: where the loop passes the centre line
            var path = btr.PathSamples(patrol, 1f).ToList(); var cross = new List<int>();
            for (int k = 0; k < path.Count; k++)
            {
                track.NearestCenter(path[k].at, out float d);
                if (d < 1.2f && (cross.Count == 0 || k - cross[^1] > 12)) cross.Add(k);
            }
            // (rolling up to the road at many timings, and setting off from a stand at many places by it; --kozlik-btr-dense: every metre)
            int step = Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--kozlik-btr-dense") ? 1 : 4;
            foreach (int k in cross) foreach (bool rolling in new[] { true, false }) for (int off = -16; off <= 16; off += step)
            {
                meetings++;
                int road = track.NearestCenter(path[k].at, out _);
                kozlik.StartS = ((road - 34 + (rolling ? off : 0)) % n + n) % n; kozlik.Reset();
                btr.Reset(); btr.TestPlace(patrol, rolling ? k - 11f : k + off * .75f, rolling ? 2.1f : 0f);
                float stood = 0f, longest = 0f; bool past = false;
                for (int i = 0; i < 60 * 70 && !past; i++)
                {
                    kozlik.Tick(1f / 60f, null, 0); btr.Tick(1f / 60f);
                    stood = kozlik.StoodFor; longest = Math.Max(longest, stood);
                    var hull = kozlik.HullCircles().ToList();
                    for (int o = btrFrom; o < btrTo; o++) foreach (var (c, r) in hull)
                    {
                        float pen = r + track.Obstacles[o].Radius - c.DistanceTo(track.Obstacles[o].Center);
                        if (pen > deepest) { deepest = pen; deep = $"patrol {patrol + 1} road {road} {(rolling ? "rolling" : "standing")} {off} t {i / 60f:F1}"; }
                    }
                    past = kozlik.OnRoad is { } at && ((int)at.S - road + n) % n is > 25 and < 120;
                }
                if (longest > 1f) waited++;
                if (!past) { stuck++; where += $" [{patrol + 1}/{road}/{(rolling ? "r" : "s")}{off}]"; }
                worstStand = Math.Max(worstStand, longest);
            }
        }
        GD.Print($"KOZLIK/BTR: {meetings} meetings, he waited in {waited}, longest stand {worstStand:F1} s, stuck {stuck}{where}, deepest {deepest:F2} m ({deep})");
        Check(meetings >= 18 && waited > 0, $"Kozlik/BTR: they met at the crossings ({meetings} meetings, he waited in {waited})");
        Check(stuck == 0, $"Kozlik/BTR: nobody stays on the road for good ({stuck} of {meetings} stuck, longest stand {worstStand:F1} s)");
        Check(deepest < 0.3f, $"Kozlik/BTR: they never drive through each other (deepest overlap {deepest:F2} m)");
        RemoveChild(kozlik); kozlik.Free(); RemoveChild(btr); btr.Free(); RemoveChild(fx); fx.Free();
    }
}
