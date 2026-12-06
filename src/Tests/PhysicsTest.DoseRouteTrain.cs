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
    /// <summary>
    /// Atomgrad's dosimetric check drives the car by itself and its collisions are off (RaceScene.DoseService.cs). The goods train does not yield to anything (rails, ZoneLife.Train.cs).
    /// Where can the car stop (the braking runs on past the line), and does the autopilot's route from there cross the level crossing while the train is on it? The route is the game's
    /// (the same construction as BuildDoseServiceRoute), the car is moved along it at the service's speed, the train runs its own timetable.
    /// </summary>
    void DoseRouteTrainTest()
    {
        GD.Print("Atomgrad dose service: the autopilot's route against the goods train");
        var def = TrackDef.Load("res://tracks/atomgrad.json");
        var t = TrackBuilder.Build(def);
        var zone = new ZoneLife(); AddChild(zone); zone.Init(t, null, def.Zone);
        int trainFirst = t.Obstacles.Count - 24;
        var rad = def.Radiation;
        var road = t.Center;
        int n = road.Length;
        int south = t.NearestCenter(new Vector2(rad.WashX - 22f, rad.WashZ + 17f), out _);
        int north = t.NearestCenter(new Vector2(rad.WashX - 22f, rad.WashZ - 14f), out _);
        int startI = t.NearestCenter(new Vector2(t.StartPos.X, t.StartPos.Z), out _);
        int endI = startI;

        List<Vector2> Route(int from)
        {
            var path = new List<Vector2>();
            void Add(Vector2 p) { if (path.Count == 0 || path[^1].DistanceSquaredTo(p) > .1f) path.Add(p); }
            for (int i = from; i != south; i = (i + n - 1) % n) Add(road[i]);
            Add(road[south]);
            Add(new Vector2(rad.WashX - 4f, rad.WashZ + 17f)); Add(new Vector2(rad.WashX, rad.WashZ + 12f));
            Add(new Vector2(rad.WashX, rad.WashZ - 11f)); Add(new Vector2(rad.WashX - 5f, rad.WashZ - 14f));
            Add(road[north]);
            for (int i = (north + 1) % n; i != (endI + 1) % n; i = (i + 1) % n) Add(road[i]);
            Add(new Vector2(t.StartPos.X, t.StartPos.Z));
            return path;
        }

        // Where the car can stand: the line itself, then every road point up to 250 m on (the braking from the top speed runs on past the line).
        var stops = new List<(int index, float metres)>();
        float acc = 0f;
        for (int k = 0; k < 250 && acc < 250f; k++)
        {
            int i = (startI + k) % n;
            stops.Add((i, acc));
            acc += road[i].DistanceTo(road[(i + 1) % n]);
        }
        var railsStops = stops.Where(s => zone.OnRails(road[s.index], CarSim.CollisionRadius + 1.3f)).ToList();
        string span = railsStops.Count > 0 ? $"{railsStops[0].metres:F0}..{railsStops[^1].metres:F0} m past the line" : "none";
        GD.Print($"  crossing rails on the road: {span}; wash at ({rad.WashX:F0},{rad.WashZ:F0}), train x {def.Zone.Train.X:F0}");

        // The static question: which stopping points give a route that crosses the rails at all.
        var crossing = stops.Where(s => Route(s.index).Any(p => zone.OnRails(p, CarSim.CollisionRadius + 1.3f))).ToList();
        GD.Print($"  routes that cross the rails: {crossing.Count} of {stops.Count} stopping points" + (crossing.Count > 0 ? $" (first {crossing[0].metres:F0} m, last {crossing[^1].metres:F0} m past the line)" : ""));

        // The dynamic question: cars started every 2 s over 6 minutes from a stopping point on the first, a middle and the last crossing route; any overlap with a train circle.
        int hits = 0, probes = 0; float firstHitAt = -1;
        if (crossing.Count > 0)
        {
            var chosen = new[] { crossing[0], crossing[crossing.Count / 2], crossing[^1] };
            var routes = chosen.Select(c => Route(c.index)).ToList();
            var lens = routes.Select(r => { float L = 0; for (int i = 1; i < r.Count; i++) L += r[i - 1].DistanceTo(r[i]); return L; }).ToList();
            const float Dt = 0.05f, Speed = 9f;
            // Each car is the game's own rule in small: it accelerates at 5 m/s2 to 9 m/s and waits where RaceScene.DoseServiceMustWait says so.
            var cars = new List<(int r, float start, float s, float v)>();
            for (int r = 0; r < routes.Count; r++) for (float st = 0; st < 360f; st += 2f) cars.Add((r, st, 0f, 0f));
            int waited = 0;
            for (float clock = 0; clock < 500f; clock += Dt)
            {
                zone.Tick(Dt, null);
                for (int ci = 0; ci < cars.Count; ci++)
                {
                    var (r, st, sPos, v) = cars[ci];
                    if (clock < st || sPos > lens[r]) continue;
                    var (p, dir) = AlongPath(routes[r], sPos);
                    bool wait = RaceScene.DoseServiceMustWait(zone, p, dir);
                    if (wait) waited++;
                    v = Mathf.MoveToward(v, wait ? 0f : Speed, 5f * Dt);
                    sPos += v * Dt;
                    cars[ci] = (r, st, sPos, v);
                    probes++;
                    foreach (float cz in CarSim.CollisionCircleZ)
                    {
                        Vector2 c = p + dir * -cz;      // (the car's front is -z in its own frame)
                        for (int k = 0; k < 24; k++)
                        {
                            var o = t.Obstacles[trainFirst + k];
                            if (o.Center.X < -9000f) continue;
                            if (c.DistanceSquaredTo(o.Center) < (o.Radius + CarSim.CollisionRadius) * (o.Radius + CarSim.CollisionRadius)) { hits++; if (firstHitAt < 0) firstHitAt = clock; goto next; }
                        }
                    }
                next:;
                }
            }
            int unfinished = cars.Count(c => c.s < lens[c.r]);
            GD.Print($"  waited {waited} car-ticks at the crossing; cars that never finished the route: {unfinished}");
            Check(unfinished == 0, "dose service: every car that waits for the train gets through in the end");
        }
        GD.Print($"  overlaps of the service car with the train: {hits} in {probes} probes (first at {firstHitAt:F1} s)");
        Check(hits == 0, $"dose service: the autopilot's car never overlaps the goods train ({hits} overlaps in {probes} probes)");
    }

    static (Vector2 p, Vector2 dir) AlongPath(List<Vector2> path, float d)
    {
        for (int i = 1; i < path.Count; i++)
        {
            float seg = path[i - 1].DistanceTo(path[i]);
            if (d <= seg || i == path.Count - 1) { var dir = (path[i] - path[i - 1]).Normalized(); return (path[i - 1] + dir * Math.Min(d, seg), dir); }
            d -= seg;
        }
        return (path[^1], Vector2.Right);
    }
}
