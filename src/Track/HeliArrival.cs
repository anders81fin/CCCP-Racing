using System;
using System.Collections.Generic;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The Kolkhoz opening: the Hind that brings the new comrade to the farm (docs/rallin-lahtomaarays.md, the first rally's opening). Pure functions of time, so the film can be sought,
/// tested without a window and never drifts: it starts over the river in the south-east corner before the mill, follows the river up past the mill and the ford to the fish pond,
/// passes the dacha, crosses the field behind it, curves in over the road and settles on it in front of the start barn with its nose to the barn; it waits for the comrade to step out
/// and takes off at once, turns on the spot and leaves along the road. A helicopter's flight, not a drone's: it banks in the turns, nods forward when it speeds up and flares when it brakes,
/// and the camera is a second aircraft behind it, hanging back on a lag, until the film cuts to the barn's mouth where the landing is seen from the ground.
/// The Hind is gone before the run starts, so it is not on the world tape (the film ends before the tape begins).
/// </summary>
/// <summary>
/// One track's flight of the arrival Hind: the absolute waypoints (x, z, metres above the ground, speed) over the track's own sights, then the approach points relative to the landing spot
/// (metres ahead along the driving direction, metres across to the right of it, height, speed; the last is the hover over the spot). The landing spot and the nose are the same on every track:
/// 20 m beyond the line's mouth, nose to the line, so the approach comes in from ahead.
/// </summary>
public sealed record HeliPlan((float x, float z, float agl, float v)[] Route, (float ahead, float across, float agl, float v)[] Approach)
{
    /// <summary>Ilyich: the river from the south-east corner past the mill and the ford, the pond, the dacha's west side, over the field.</summary>
    public static readonly HeliPlan Ilyich = new(
        new (float, float, float, float)[]
        {
            (318, 298, 20, 17), (302, 286, 20, 18), (284, 273, 22, 18),
            (266, 257, 22, 18), (250, 240, 25, 17), (236, 228, 27, 16),
            (227, 217, 29, 15), (222, 206, 31, 14),                      // the pond
            (214, 196, 32, 13), (204, 184, 32, 13), (196, 166, 30, 14),  // past the dacha on its west side
            (187, 140, 28, 15), (179, 114, 25, 15),                      // over the field
        },
        new (float, float, float, float)[] { (52, 26, 18, 12), (30, 12, 12, 8), (15, 3.5f, 8, 4.5f), (9, 0, HeliArrivalFlight.HoverAgl, 2.2f) });

    /// <summary>
    /// Atomgrad-4: in from the north-east over the cooling channel's water (60+ m from block 4 and the stack), west along the channel, over the town's streets and the square's ferris wheel at a height that clears the
    /// blocks (the nine-floor ones are 30 m), down the birch avenue past the decontamination station, once over the checkpoint and the line, on east and round in a wide loop over the red forest's edge,
    /// and back in along the road from the east to land nose to the checkpoint (as at the Kolkhoz).
    /// </summary>
    public static readonly HeliPlan Atomgrad = new(
        new (float, float, float, float)[]
        {
            (318, 22, 30, 21), (292, 26, 30, 22), (262, 30, 30, 22), (232, 31, 30, 21), (200, 32, 30, 21),      // the channel's east end
            (168, 33, 30, 21), (136, 34, 30, 21), (104, 36, 32, 19), (74, 42, 34, 16),                         // west along the channel
            (50, 56, 36, 14), (38, 80, 40, 13), (42, 108, 41, 13), (64, 128, 41, 13), (84, 146, 42, 12),       // down the town's west side, over the ferris wheel
            (84, 176, 40, 12), (62, 200, 38, 13), (48, 226, 34, 13), (50, 252, 30, 14), (68, 268, 26, 14),     // the birch avenue to the checkpoint
            (84, 280, 24, 14), (118, 283, 24, 14), (150, 284, 24, 14), (182, 284, 24, 13), (212, 276, 24, 12), (228, 252, 24, 12), (212, 226, 24, 12), (184, 232, 22, 12),      // over the line, east, round in a wide loop
        },
        new (float, float, float, float)[] { (70, -30, 20, 12), (40, -14, 12, 8), (18, -4, 8, 4.5f), (9, 0, HeliArrivalFlight.HoverAgl, 2.2f) });

    /// <summary>
    /// Sibirian camp no.2 (2026-12-31): out of the west over the airbase (the hangars and the apron north of the runway), east along the runway, then south over the frozen valley and the river down to the south valley
    /// and in from the east along the start straight; the approach comes in on the north side of the road (the line is near the map's south edge).
    /// </summary>
    public static readonly HeliPlan Siberia = new(
        new (float, float, float, float)[]
        {
            (52, 66, 28, 19), (82, 54, 28, 20), (112, 44, 28, 20), (150, 38, 28, 20), (190, 36, 28, 20), (222, 38, 30, 19),      // the runway, west to east
            (246, 46, 32, 17), (258, 68, 32, 16), (252, 98, 32, 16), (228, 130, 30, 16), (206, 162, 28, 16),                                       // off the airbase's east end, south over the hills
            (196, 196, 26, 15), (204, 230, 25, 15), (208, 256, 24, 14),                                                          // the river valley's end
        },
        new (float, float, float, float)[] { (52, -26, 18, 12), (30, -12, 12, 8), (15, -3.5f, 8, 4.5f), (9, 0, HeliArrivalFlight.HoverAgl, 2.2f) });

    /// <summary>
    /// Poligon 17 (2026-12-31): in from the south-east over the tank range's edge, north-west over the maintenance hall and the western tank park, and round into the start from the south (the line is on the west side,
    /// the road runs south from it); the approach comes in on the east side of the road. The film's world has no tanks, no Hinds and no BTRs: only the people.
    /// </summary>
    public static readonly HeliPlan Bonus = new(
        new (float, float, float, float)[]
        {
            (232, 282, 36, 19), (198, 258, 36, 19), (164, 232, 36, 18), (146, 214, 38, 17),      // over the maintenance hall
            (120, 202, 36, 17), (94, 196, 34, 16), (72, 198, 32, 15),                            // the western tank park
        },
        new (float, float, float, float)[] { (52, -26, 20, 12), (30, -12, 12, 8), (15, -3.5f, 8, 4.5f), (9, 0, HeliArrivalFlight.HoverAgl, 2.2f) });

    /// <summary>The plan of a track, or null when its opening has no film.</summary>
    public static HeliPlan For(string trackId) => trackId switch { "ilyich" => Ilyich, "atomgrad" => Atomgrad, "siberia" => Siberia, "bonus" => Bonus, _ => null };
}

public sealed class HeliArrivalFlight
{
    public readonly record struct Pose(Vector3 Pos, float Yaw, float Pitch, float Roll, float Gear, float Speed, float Agl);
    /// <summary>The comrade on foot: where, which way, the walk cycle's phase (radians), how much of the walk is in the limbs (0 standing, 1 striding) and whether he is out of the helicopter yet.</summary>
    public readonly record struct WalkPose(Vector3 Pos, float Yaw, float Stride, float Moving, bool Out);
    public const float WalkSpeed = 2.4f, WalkDelay = 0.8f, BossPause = 1.4f, WalkHold = 1.8f, StopShort = 3.4f;      // (the officers are cartoon-big: he halts a good three metres from each, not on their toes)

    public const float SettleSec = 7f, GroundSec = 3f, LiftSec = 3.5f, TurnFrom = 2f, TurnSec = 3.2f, DepartSec = 8f, HoverAgl = 7f;
    /// <summary>The landing spot: this far from the barn's mouth along the road, nose to the barn.</summary>
    public const float LandAhead = 20f;
    const float Step = 0.5f;

    readonly Func<float, float, float> _ground;
    readonly HeliPlan _plan;
    readonly Vector2 _forward, _right, _mouth, _land;
    readonly float _landYaw;
    readonly Vector2 _supervisor, _liaison;
    float[] _x, _z, _agl, _v, _t;
    /// <summary>
    /// The film's first seconds (owner, 2026-12-30): the Hind comes in from the horizon, seen from the ground ahead of it on its path; the same heading and speed as its start, so that at IntroSec the film cuts to the chase camera
    /// with the helicopter where its flight begins (film time 0 of the flight is IntroSec of the film).
    /// </summary>
    public const float IntroSec = 6.5f;
    public float CruiseSec { get; private set; }
    public float LandedAt => CruiseSec + SettleSec;
    public float TakeoffAt => CruiseSec + SettleSec + GroundSec;
    /// <summary>The Hind's own flight, from the river to its leaving the picture.</summary>
    public float Duration => TakeoffAt + TurnFrom + TurnSec + DepartSec;
    /// <summary>The film: the later of the Hind's flight and the comrade's report to the officers.</summary>
    public float FilmSec => Math.Max(Duration, CloseUpAt + CloseUpSec);
    /// <summary>The close-up of the comrade from the front (his medals are pinned on his chest): it starts as the walk ends and holds this long.</summary>
    public const float CloseUpSec = 3.2f;
    public float CloseUpAt => WalkEnd - 0.2f;
    public float WalkStart => _walkT0;
    public float WalkEnd { get; private set; }
    public float FollowAt => _followAt;
    float _walkT0, _followAt;
    Vector2[] _walkPts, _walk2;
    float[] _walkCum;
    float _walk1Len, _walk2Len, _bossArriveAt, _walk2At, _liaisonArriveAt;
    public float GroundAt(float x, float z) => _ground(x, z);
    public Vector2 Land => _land;
    public Vector2 Mouth => _mouth;
    public Vector2 Forward => _forward;
    public float LandYaw => _landYaw;

    /// <param name="ground">The terrain's height at (x, z).</param>
    /// <param name="line">The start line's centre.</param>
    /// <param name="forward">The driving direction along the road at the line (out of the barn).</param>
    public HeliArrivalFlight(Func<float, float, float> ground, Vector2 line, Vector2 forward, Vector2 supervisor, Vector2 liaison, HeliPlan plan = null, System.Collections.Generic.IEnumerable<Obstacle> solids = null, Func<Vector2, Vector2> keepInside = null)
    {
        _keepInside = keepInside ?? (p => p);
        if (solids != null) foreach (var o in solids) if (o.Velocity == default && o.Radius >= 0.15f) { _solidC.Add(o.Center); _solidR.Add(o.Radius); }
        _plan = plan ?? HeliPlan.Ilyich;
        _supervisor = supervisor; _liaison = liaison;
        _ground = ground;
        _forward = forward.Normalized();
        _right = new Vector2(-_forward.Y, _forward.X);
        _mouth = line + _forward * 5.5f;      // (the barn: 22 m long, the line 17 m in)
        _land = _mouth + _forward * LandAhead;
        _landYaw = TrackData.YawFor(-_forward);
        BuildCruise();
        BuildWalk();
        // The follow camera takes over when the comrade comes within a few metres of the barn's mouth camera.
        _followAt = WalkEnd;
        for (float t = _walkT0; t < WalkEnd; t += 0.05f)
            if (new Vector2(Walk(t).Pos.X, Walk(t).Pos.Z).DistanceTo(_mouth - _forward * 3.5f) < 7f) { _followAt = t; break; }
    }

    // The trees, walls and houses of the track (static circles): a low camera is never inside one (2026-12-31: the Siberian taiga's spruces were flown through).
    readonly System.Collections.Generic.List<Vector2> _solidC = new();
    readonly System.Collections.Generic.List<float> _solidR = new();
    public const float CanopyAgl = 18f, EyeClearance = 1.0f;

    /// <summary>The eye pushed out of every solid circle it is in, sliding round it; an eye high above the canopy is left alone.</summary>
    public Vector3 ClearEye(Vector3 eye)
    {
        if (_solidC.Count == 0 || eye.Y - _ground(eye.X, eye.Z) > CanopyAgl) return eye;
        for (int pass = 0; pass < 3; pass++)
            for (int i = 0; i < _solidC.Count; i++)
            {
                float lim = _solidR[i] + EyeClearance;
                var d = new Vector2(eye.X - _solidC[i].X, eye.Z - _solidC[i].Y);
                float len = d.Length();
                if (len >= lim) continue;
                if (len < 0.01f) d = Vector2.Right; else d /= len;
                eye.X = _solidC[i].X + d.X * lim; eye.Z = _solidC[i].Y + d.Y * lim;
            }
        return eye;
    }

    Vector2 A(float ahead, float across) => _land + _forward * ahead + _right * across;

    /// <summary>x, z, metres above the ground, speed m/s: the plan's absolute points over the track's sights, then the approach relative to the landing spot.</summary>
    (float x, float z, float agl, float v)[] Waypoints()
    {
        var list = new List<(float x, float z, float agl, float v)>(_plan.Route);
        foreach (var (ahead, across, agl, v) in _plan.Approach) { var p = A(ahead, across); list.Add((p.X, p.Y, agl, v)); }
        return list.ToArray();
    }

    void BuildCruise()
    {
        var w = Waypoints();
        int n = w.Length;
        // The spline (uniform Catmull-Rom) as a fine polyline with the waypoint parameter g = i + u beside it.
        var fine = new List<(Vector2 p, float g)>();
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p0 = P(Math.Max(i - 1, 0)), p1 = P(i), p2 = P(i + 1), p3 = P(Math.Min(i + 2, n - 1));
            for (int k = 0; k < 48; k++)
            {
                float u = k / 48f, u2 = u * u, u3 = u2 * u;
                Vector2 p = 0.5f * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u2 + (3 * p1 - p0 - 3 * p2 + p3) * u3);
                fine.Add((p, i + u));
            }
        }
        fine.Add((P(n - 1), n - 1));
        Vector2 P(int i) => new(w[i].x, w[i].z);
        // Resampled every Step metres of arc.
        var xs = new List<float>(); var zs = new List<float>(); var gs = new List<float>();
        float carried = 0, next = 0;
        xs.Add(fine[0].p.X); zs.Add(fine[0].p.Y); gs.Add(0);
        for (int i = 1; i < fine.Count; i++)
        {
            float seg = fine[i].p.DistanceTo(fine[i - 1].p);
            while (carried + seg >= next + Step && seg > 1e-5f)
            {
                next += Step;
                float u = (next - carried) / seg;
                Vector2 q = fine[i - 1].p.Lerp(fine[i].p, u);
                xs.Add(q.X); zs.Add(q.Y); gs.Add(Mathf.Lerp(fine[i - 1].g, fine[i].g, u));
            }
            carried += seg;
        }
        int m = xs.Count;
        _x = xs.ToArray(); _z = zs.ToArray();
        // The river's bends are not a helicopter's: the line is rounded off over about 25 m (shrinking to nothing at its two ends), so the heading turns at a rate a banked helicopter can fly.
        float[] sx = new float[m], sz = new float[m];
        for (int k = 0; k < m; k++)
        {
            int r = Math.Min(50, Math.Min(k, m - 1 - k)); float ax = 0, az = 0;
            for (int j = k - r; j <= k + r; j++) { ax += _x[j]; az += _z[j]; }
            sx[k] = ax / (2 * r + 1); sz[k] = az / (2 * r + 1);
        }
        _x = sx; _z = sz;
        _agl = new float[m]; _v = new float[m]; _t = new float[m];
        for (int k = 0; k < m; k++)
        {
            int i = Math.Min((int)gs[k], n - 2); float u = Math.Clamp(gs[k] - i, 0, 1), e = u * u * (3 - 2 * u);
            _agl[k] = Mathf.Lerp(w[i].agl, w[i + 1].agl, e);
            _v[k] = Mathf.Lerp(w[i].v, w[i + 1].v, e);
        }
        _agl = Smooth(_agl, 12); _v = Smooth(_v, 14);
        _v[m - 1] = w[n - 1].v; _agl[m - 1] = w[n - 1].agl;
        for (int k = 1; k < m; k++) _t[k] = _t[k - 1] + MathF.Sqrt((_x[k] - _x[k - 1]) * (_x[k] - _x[k - 1]) + (_z[k] - _z[k - 1]) * (_z[k] - _z[k - 1])) / Math.Max(1.5f, 0.5f * (_v[k] + _v[k - 1]));
        CruiseSec = _t[m - 1];
    }

    static float[] Smooth(float[] a, int radius)
    {
        var o = new float[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            float sum = 0; int c = 0;
            for (int j = Math.Max(0, i - radius); j <= Math.Min(a.Length - 1, i + radius); j++) { sum += a[j]; c++; }
            o[i] = sum / c;
        }
        return o;
    }

    /// <summary>Where on the cruise the time is: the index and the fraction between it and the next.</summary>
    void Locate(float t, out int k, out float f)
    {
        t = Math.Clamp(t, 0f, CruiseSec);
        int lo = 0, hi = _t.Length - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (_t[mid] <= t) lo = mid; else hi = mid; }
        k = lo; f = _t[hi] > _t[lo] ? Math.Clamp((t - _t[lo]) / (_t[hi] - _t[lo]), 0, 1) : 0;
    }

    (Vector2 xz, float agl, float speed) CruiseAt(float t)
    {
        Locate(t, out int k, out float f);
        int k2 = Math.Min(k + 1, _t.Length - 1);
        return (new Vector2(Mathf.Lerp(_x[k], _x[k2], f), Mathf.Lerp(_z[k], _z[k2], f)), Mathf.Lerp(_agl[k], _agl[k2], f), Mathf.Lerp(_v[k], _v[k2], f));
    }

    /// <summary>The heading on the cruise: a few metres of path ahead of the point (a pilot looks into the turn).</summary>
    float CruiseYaw(float t)
    {
        Locate(t, out int k, out _);
        int a = Math.Min(k, _x.Length - 1), b = Math.Min(k + 18, _x.Length - 1);
        if (b == a) { a = Math.Max(0, _x.Length - 19); b = _x.Length - 1; }
        return TrackData.YawFor(new Vector2(_x[b] - _x[a], _z[b] - _z[a]));
    }

    float Y(Vector2 xz, Vector2 dir, float agl)
    {
        // The ground under it and ahead of it: the helicopter does not follow every bump.
        float g = (_ground(xz.X, xz.Y) + _ground(xz.X + dir.X * 12, xz.Y + dir.Y * 12) + _ground(xz.X - dir.X * 6, xz.Y - dir.Y * 6)) / 3f;
        return Math.Max(g + agl, _ground(xz.X, xz.Y) + Math.Min(agl, 1.2f));
    }

    static float Smoothstep(float u) { u = Math.Clamp(u, 0f, 1f); return u * u * (3 - 2 * u); }

    static float BankForTurn(float speed, float yawRate) => Math.Clamp(MathF.Atan2(speed * yawRate, 9.81f), -.70f, .70f);

    /// <summary>The Hind u seconds into the introduction: on its first heading, IntroSec - u of its first speed before where the flight starts.</summary>
    public Pose IntroAt(float u)
    {
        var p0 = At(0f);
        Vector2 dir = new(-MathF.Sin(p0.Yaw), -MathF.Cos(p0.Yaw));
        Vector2 xz = new Vector2(p0.Pos.X, p0.Pos.Z) - dir * (p0.Speed * (IntroSec - Math.Clamp(u, 0f, IntroSec)));
        return p0 with { Pos = new Vector3(xz.X, Y(xz, dir, p0.Agl), xz.Y) };
    }

    /// <summary>The introduction's camera: a person standing on the ground by its path, looking at the helicopter come (the lens narrows as it nears).</summary>
    public void IntroCamera(float u, out Vector3 eye, out Vector3 target, out float fov)
    {
        IntroCameraRaw(u, out eye, out target, out fov);
        eye = ClearEye(eye);
    }

    void IntroCameraRaw(float u, out Vector3 eye, out Vector3 target, out float fov)
    {
        var a = At(3.2f);
        var p0 = At(0f);
        Vector2 dir = new(-MathF.Sin(p0.Yaw), -MathF.Cos(p0.Yaw)), left = new(dir.Y, -dir.X);
        Vector2 xz = new Vector2(a.Pos.X, a.Pos.Z) + left * 16f;
        eye = new Vector3(xz.X, _ground(xz.X, xz.Y) + 1.7f, xz.Y);
        target = IntroAt(u).Pos;
        fov = Mathf.Lerp(34f, 24f, Smoothstep(u / IntroSec));
    }

    Pose CruisePose(float t)
    {
        var (xz, agl, speed) = CruiseAt(t);
        float yaw = CruiseYaw(t);
        float yawRate = Mathf.AngleDifference(CruiseYaw(t - 0.9f), CruiseYaw(t + 0.9f)) / 1.8f;      // (over a longer stretch: the bank follows the turn without twitching)
        float accel = (CruiseAt(t + 0.8f).speed - CruiseAt(t - 0.8f).speed) / 1.6f;
        float pitch = Math.Clamp(-speed * 0.006f - accel * 0.05f, -.20f, .24f);
        float roll = BankForTurn(speed, yawRate);
        Vector2 dir = new(-MathF.Sin(yaw), -MathF.Cos(yaw));
        float gear = Smoothstep((t - (CruiseSec - 7f)) / 3.5f);
        return new Pose(new Vector3(xz.X, Y(xz, dir, agl), xz.Y), yaw, pitch, roll, gear, speed, agl);
    }

    public Pose At(float t)
    {
        t = Math.Max(t, 0f);
        float gearUp = 0;      // (the gear: up in the cruise, down for the landing, up again after the take-off)
        if (t <= CruiseSec) return CruisePose(t);
        if (t <= LandedAt)
        {
            // The last bend of the approach runs into the settling without a jump (2027-01-01): the position leaves the cruise's own speed and heading (a Hermite curve, not a start from standstill),
            // and the pitch, the bank, the height and the speed ease over from the cruise's last pose to the landing's.
            var c = CruisePose(CruiseSec);
            var (xz0, agl0, _) = CruiseAt(CruiseSec);
            float yaw0 = CruiseYaw(CruiseSec);
            float u = (t - CruiseSec) / SettleSec, h = Smoothstep(u);
            Vector2 dir0 = new(-MathF.Sin(yaw0), -MathF.Cos(yaw0));
            float dist = xz0.DistanceTo(_land);
            Vector2 v0 = dir0 * Math.Min(c.Speed * SettleSec, dist * 1.2f);
            float u2 = u * u, u3 = u2 * u;
            Vector2 xz = xz0 * (2 * u3 - 3 * u2 + 1) + v0 * (u3 - 2 * u2 + u) + _land * (-2 * u3 + 3 * u2);
            float agl = agl0 * (1 - u) * (1 - u);
            float yaw = yaw0 + Mathf.AngleDifference(yaw0, _landYaw) * Smoothstep(u / 0.7f);
            float pitch = Mathf.Lerp(c.Pitch, 0.12f * MathF.Pow(1 - u, 1.5f), Smoothstep(u / 0.3f));
            float roll = c.Roll * (1 - Smoothstep(u / 0.45f));
            float ySettle = Math.Max(_ground(xz.X, xz.Y) + agl, _ground(xz.X, xz.Y));
            float y = Mathf.Lerp(Y(xz, dir0, agl), ySettle, Smoothstep(u / 0.35f));
            return new Pose(new Vector3(xz.X, y, xz.Y), yaw, pitch, roll, 1, Mathf.Lerp(c.Speed, 0f, h), agl);
        }
        float tt = t - TakeoffAt;
        if (tt <= 0)
        {
            return new Pose(new Vector3(_land.X, _ground(_land.X, _land.Y), _land.Y), _landYaw, 0, 0, 1, 0, 0);
        }
        float lift = HoverAgl * Smoothstep(tt / LiftSec);
        float yawT = _landYaw + MathF.PI * Smoothstep((tt - TurnFrom) / TurnSec);
        float dd = Math.Max(0, tt - TurnFrom - TurnSec);
        const float accelOut = 3.5f, cruiseOut = 22f;
        float tFull = cruiseOut / accelOut;
        float along = dd < tFull ? 0.5f * accelOut * dd * dd : 0.5f * accelOut * tFull * tFull + cruiseOut * (dd - tFull);
        float speedOut = Math.Min(accelOut * dd, cruiseOut);
        Vector2 pos = _land + _forward * along;
        float aglOut = lift + (30f - HoverAgl) * Smoothstep(dd / DepartSec);
        float pitchOut = Math.Clamp(-0.03f - speedOut * 0.005f, -.16f, 0f) * Smoothstep(dd / 1.5f);      // (eased in: no jump as the climb-out begins)
        float gearT = 1 - Smoothstep((tt - 2.2f) / 2.5f);
        gearUp = gearT;
        return new Pose(new Vector3(pos.X, _ground(pos.X, pos.Y) + aglOut, pos.Y), yawT, pitchOut, 0, gearUp, speedOut, aglOut);
    }

    /// <summary>Where the supervisor and the liaison officer look: from the Hind's arrival at the landing spot on, at it, then at the comrade (null before and after).</summary>
    public Vector2? Gaze(float t)
    {
        if (t < CruiseSec - 0.5f) return null;
        var w = Walk(t);
        return w.Out ? new Vector2(w.Pos.X, w.Pos.Z) : _land;
    }

    // ------------------------------------------------------------ the comrade on foot

    readonly Func<Vector2, Vector2> _keepInside;      // (Siberia: the walk never climbs the snowbanks)
    void BuildWalk()
    {
        // The door: the left side of the cabin, a little aft of the middle (the model's own space, the nose at -Z).
        Vector3 door3 = new Basis(Vector3.Up, _landYaw) * new Vector3(-1.5f, 0, 0.8f);
        Vector2 door = _land + new Vector2(door3.X, door3.Z);
        // Out from under the stub wing, then along the heli's side towards the barn (a safe distance from its pods), then across to the supervisor's front.
        Vector2 sideStep = door + (door - _land).Normalized() * 2.0f + _forward * 1.4f;
        Vector2 along = _land + _right * 4.8f - _forward * 3.0f;
        Vector2 atBoss = _supervisor - _right * StopShort;
        Vector2 atLiaison = _liaison - _right * StopShort;
        sideStep = _keepInside(sideStep); along = _keepInside(along); atBoss = _keepInside(atBoss); atLiaison = _keepInside(atLiaison);
        _walkPts = new[] { door, sideStep, along, atBoss };
        _walk2 = new[] { atBoss, atLiaison };
        _walkCum = new float[_walkPts.Length];
        for (int i = 1; i < _walkPts.Length; i++) _walkCum[i] = _walkCum[i - 1] + _walkPts[i].DistanceTo(_walkPts[i - 1]);
        _walk1Len = _walkCum[^1]; _walk2Len = atBoss.DistanceTo(atLiaison);
        _walkT0 = LandedAt + WalkDelay;
        _bossArriveAt = _walkT0 + _walk1Len / WalkSpeed;
        _walk2At = _bossArriveAt + BossPause;
        _liaisonArriveAt = _walk2At + _walk2Len / WalkSpeed;
        WalkEnd = _liaisonArriveAt + WalkHold;
    }

    Vector2 Walk1At(float s)
    {
        s = Math.Clamp(s, 0f, _walk1Len);
        int i = 1; while (i < _walkPts.Length - 1 && _walkCum[i] < s) i++;
        float seg = _walkCum[i] - _walkCum[i - 1];
        return _walkPts[i - 1].Lerp(_walkPts[i], seg > 1e-4f ? (s - _walkCum[i - 1]) / seg : 1f);
    }

    /// <summary>The way he faces on the first leg: towards a point a metre ahead on the path, so that the corners are rounded.</summary>
    float Walk1Heading(float s)
    {
        Vector2 a = Walk1At(s), b = Walk1At(s + 1.2f);
        if (b.DistanceTo(a) < 0.05f) { a = Walk1At(s - 1.2f); b = Walk1At(s); }
        return TrackData.YawFor(b - a);
    }

    /// <summary>Where the liaison officer stands (the comrade halts StopShort from it).</summary>
    public Vector2 LiaisonAt => _liaison;

    public WalkPose Walk(float t)
    {
        float u = t - _walkT0;
        if (u < 0) { Vector2 d = _walkPts[0]; return new WalkPose(new Vector3(d.X, _ground(d.X, d.Y), d.Y), Walk1Heading(0), 0, 0, false); }
        Vector2 p; float yaw, travelled, moving;
        if (t < _bossArriveAt)
        {
            float s = u * WalkSpeed;
            p = Walk1At(s); yaw = Walk1Heading(s); travelled = s;
            moving = Smoothstep(Math.Min(u, _bossArriveAt - t) / 0.3f);
        }
        else if (t < _walk2At)
        {
            // He halts in front of the supervisor and turns to him.
            p = _walkPts[^1]; travelled = _walk1Len;
            float from = Walk1Heading(_walk1Len), to = TrackData.YawFor(_supervisor - p);
            yaw = from + Mathf.AngleDifference(from, to) * Smoothstep((t - _bossArriveAt) / 0.6f);
            moving = 0;
        }
        else if (t < _liaisonArriveAt)
        {
            float s2 = (t - _walk2At) * WalkSpeed;
            p = _walk2[0].Lerp(_walk2[1], Math.Clamp(s2 / Math.Max(_walk2Len, 0.01f), 0, 1)); travelled = _walk1Len + s2;
            float from = TrackData.YawFor(_supervisor - _walk2[0]), to = TrackData.YawFor(_walk2[1] - _walk2[0]);
            yaw = from + Mathf.AngleDifference(from, to) * Smoothstep((t - _walk2At) / 0.35f);
            moving = Smoothstep(Math.Min(t - _walk2At, _liaisonArriveAt - t) / 0.25f);
        }
        else
        {
            p = _walk2[1]; travelled = _walk1Len + _walk2Len;
            float from = TrackData.YawFor(_walk2[1] - _walk2[0]), to = TrackData.YawFor(_liaison - p);
            yaw = from + Mathf.AngleDifference(from, to) * Smoothstep((t - _liaisonArriveAt) / 0.6f);
            moving = 0;
        }
        return new WalkPose(new Vector3(p.X, _ground(p.X, p.Y), p.Y), yaw, travelled / 0.5f, moving, true);
    }

    // ------------------------------------------------------------ the camera

    /// <summary>The shot's length on the chase: it cuts to the barn's mouth this long before the landing starts (about the moment the helicopter turns onto the road).</summary>
    public float CutAt => LandedAt - 0.2f;
    /// <summary>Where the chase on its keyframes ends and the landing shot from behind the Hind begins.</summary>
    float ChaseEnd => Math.Max(8f, CruiseSec - 4f);

    static readonly (float at, float back, float up, float side, float fov)[] Chase =
    {
        (0.00f, 15, 9, 8, 60),      // behind and above the river's wide bend, a little to the side
        (0.35f, 14, 15, -7, 60),     // up the river, crossing over to the other side
        (0.60f, 8, 30, -12, 64),     // high over the pond and the dacha, looking down
        (0.85f, 18, 20, 11, 60),     // out over the field, falling back
        (1.00f, 17, 10, 11, 58),     // into the road: lower and closer
    };

    /// <summary>The camera's pose at the film time; the helicopter is the subject all the way.</summary>
    public void Camera(float t, out Vector3 eye, out Vector3 target, out float fov)
    {
        CameraRaw(t, out eye, out target, out fov);
        eye = ClearEye(eye);
    }

    void CameraRaw(float t, out Vector3 eye, out Vector3 target, out float fov)
    {
        t = Math.Max(t, 0f);
        float cut = CutAt;
        if (t < cut)
        {
            float chaseEnd = ChaseEnd, f = Math.Min(t / chaseEnd, 1f);
            int i = 0;
            while (i < Chase.Length - 2 && f > Chase[i + 1].at) i++;
            var a = Chase[i]; var b = Chase[i + 1];
            float e = Smoothstep((f - a.at) / (b.at - a.at));
            float back = Mathf.Lerp(a.back, b.back, e), up = Mathf.Lerp(a.up, b.up, e), side = Mathf.Lerp(a.side, b.side, e);
            fov = Mathf.Lerp(a.fov, b.fov, e);
            // The landing shot: the camera ship stays up and behind the Hind on the road's axis with a long lens, looking past it into the barn; as it sinks the barn is revealed,
            // the player's car waiting on the line and the officers inside.
            float land = Smoothstep((t - chaseEnd) / Math.Max(1f, cut - chaseEnd));
            back = Mathf.Lerp(back, 26f, land); up = Mathf.Lerp(up, 10f, land); side = Mathf.Lerp(side, 2.5f, land); fov = Mathf.Lerp(fov, 28f, land);
            // The camera ship hangs on a lag behind the helicopter: its eye is where the helicopter was a moment ago.
            Pose lag = At(t - 1.1f), now = At(t);
            Vector3 dir = new(-MathF.Sin(lag.Yaw), 0, -MathF.Cos(lag.Yaw)), right = new(-dir.Z, 0, dir.X);
            eye = lag.Pos - dir * back + right * side + Vector3.Up * up;
            // A little rocking, as an aircraft in the air has.
            eye += new Vector3(MathF.Sin(t * 0.9f) * 0.22f, MathF.Sin(t * 1.3f + 1f) * 0.18f, MathF.Cos(t * 0.8f) * 0.22f);
            eye.Y = Math.Max(eye.Y, _ground(eye.X, eye.Z) + 3f);
            Vector3 nowDir = new(-MathF.Sin(now.Yaw), 0, -MathF.Cos(now.Yaw));
            target = now.Pos + nowDir * 7f - Vector3.Up * 2f;
            Vector2 insideBarn = _mouth - _forward * 6.5f;      // (the line's car and the officers: just inside the barn)
            Vector3 barnAim = new Vector3(insideBarn.X, _ground(insideBarn.X, insideBarn.Y), insideBarn.Y) + Vector3.Up * 1.8f;
            target = target.Lerp(barnAim, 0.9f * Smoothstep((t - (CruiseSec - 1f)) / 4f));
            return;
        }
        if (t >= CloseUpAt)
        {
            // The close-up: in front of the comrade at the height of his chest, pushing in a little and drifting to his left, so that his medals (the star pins on his jacket) are seen.
            WalkPose cw = Walk(CloseUpAt);
            Vector3 face = new(-MathF.Sin(cw.Yaw), 0, -MathF.Cos(cw.Yaw)), his = new(-face.Z, 0, face.X);      // (his front; his right)
            float k = Smoothstep((t - CloseUpAt) / CloseUpSec);
            eye = cw.Pos + face * Mathf.Lerp(2.5f, 1.75f, k) - his * Mathf.Lerp(0.8f, 0.3f, k) + Vector3.Up * 1.5f;
            eye.Y = Math.Max(eye.Y, _ground(eye.X, eye.Z) + 1.2f);
            target = cw.Pos + Vector3.Up * 1.5f - his * 0.1f;
            fov = 36f;
            return;
        }
        if (t >= _followAt)
        {
            // Third person: behind the comrade and a little above, a step to the side, on a lag so that his turns are not the camera's jerks.
            WalkPose lag = Walk(t - 0.5f), now = Walk(t);
            float sinSum = 0, cosSum = 0;      // (his facing over the last second and a half, so that turning on the spot swings the camera slowly)
            for (int k = 0; k < 8; k++) { float y = Walk(t - 0.2f - k * 0.2f).Yaw; sinSum += MathF.Sin(y); cosSum += MathF.Cos(y); }
            float camYaw = MathF.Atan2(sinSum, cosSum);
            Vector3 dir = new(-MathF.Sin(camYaw), 0, -MathF.Cos(camYaw)), side = new(-dir.Z, 0, dir.X);
            // On the road's side of him (the officers stand on the other), so that he does not hide them; standing before an officer the camera also steps back along the barn
            // (to the side he came from) and looks at the officer past him. The offsets are built from projections, never from a sign flip, so that his turning round cannot jump the camera.
            Vector3 toRoad = new(-_right.X, 0, -_right.Y), barn = new(_forward.X, 0, _forward.Y);
            Vector3 lateral = toRoad - dir * dir.Dot(toRoad), alongBarn = barn - dir * dir.Dot(barn);
            float still = 0; for (int k = 0; k < 9; k++) still += 1f - Walk(t - k * 0.1f).Moving;      // (the share of the last 0.8 s he stood still: the camera's mood changes slowly)
            float standing = t >= _bossArriveAt - 0.3f ? Smoothstep(still / 9f) : 0f;
            eye = lag.Pos - dir * 4.6f + lateral * 2.4f + alongBarn * (2.4f * standing) + Vector3.Up * 3.1f;
            eye.Y = Math.Max(eye.Y, _ground(eye.X, eye.Z) + 1.6f);
            Vector2 officer = _supervisor.Lerp(_liaison, Smoothstep((t - (_walk2At - 0.3f)) / 1.4f));
            Vector3 aimWalk = now.Pos + dir * 2.2f + Vector3.Up * 2.1f;
            Vector3 aimOfficer = new Vector3(officer.X, _ground(officer.X, officer.Y), officer.Y) + Vector3.Up * 2.3f;
            target = aimWalk.Lerp(aimOfficer, standing);
            fov = 54f;
            return;
        }
        // The barn's mouth: three and a half metres inside, at the height of a man's eyes, looking out along the road at the landing, then at the comrade coming in.
        Vector2 at = _mouth - _forward * 3.5f;
        eye = new Vector3(at.X, _ground(at.X, at.Y) + 1.9f, at.Y);
        Pose h = At(t - 0.25f);
        Vector3 heliAim = h.Pos + Vector3.Up * Mathf.Lerp(3.2f, 1.6f, Smoothstep(h.Agl / 8f));
        WalkPose w = Walk(t);
        Vector3 walkerAim = w.Pos + Vector3.Up * 2.4f;
        target = w.Out ? heliAim.Lerp(walkerAim, Smoothstep((t - _walkT0) / 1.6f)) : heliAim;
        fov = Mathf.Lerp(54f, 44f, Smoothstep((t - cut) / 4f));
    }
}

/// <summary>The Hind of <see cref="HeliArrivalFlight"/> in the world: the Polygon's own Mi-24 model, its rotors and rotor sound, the gear, the dust it blows up near the ground.</summary>
public partial class HeliArrival : Node3D
{
    /// <summary>Smaller than the 1.6 of the workers: at that size he stood too big beside the Hind and the officers (owner, 2026-12-30).</summary>
    public const float ComradeScale = ComradeFigure.Scale;
    public HeliArrivalFlight Flight { get; private set; }
    Node3D _model, _rotor, _tail, _gear, _comrade, _legL, _legR, _armL, _armR, _comradeBody;
    Node3D _pins;
    RotorSound _engine;
    TyreEffects _fx;
    readonly RandomNumberGenerator _rng = new() { Seed = 24 };
    /// <summary>The film is over: the helicopter is gone.</summary>
    public bool Done { get; private set; }
    /// <summary>The film's length: the Hind's flight and the comrade's walk to the officers.</summary>
    public float Duration => HeliArrivalFlight.IntroSec + Flight.FilmSec;

    public static HeliArrival Create(Node parent, TrackData track, TyreEffects fx, System.Collections.Generic.IReadOnlyList<CCCPRacing.Race.NormPlan.Medal> medals = null)
    {
        var a = new HeliArrival { Name = "HeliArrival", Flight = FlightFor(track), _fx = fx };
        a.Build();
        a.SetMedals(medals ?? System.Array.Empty<CCCPRacing.Race.NormPlan.Medal>());
        a.ShowDuck(false);      // (a comrade with no medal arrives without the student's duck: the officer pins it on in his speech)
        parent.AddChild(a);
        return a;
    }

    /// <summary>For tests: the flight alone, no nodes.</summary>
    public static HeliArrivalFlight FlightFor(TrackData track)
    {
        var (boss, liaison) = KgbOfficers.StandingPlaces(track);
        return new(track.MeshHeight, track.Center[0], track.CenterDir(0), boss, liaison, HeliPlan.For(track.Id), track.Obstacles, track.Banks == null ? null : p => track.Banks.KeepOff(p, 0.6f));
    }

    void Build()
    {
        _model = HindSorties.BuildModel("03");
        _rotor = _model.GetNode<Node3D>("Rotor"); _tail = _model.GetNode<Node3D>("TailRotor"); _gear = _model.GetNode<Node3D>("Gear");
        _engine = new RotorSound { Level = .8f }; _model.AddChild(_engine);
        _model.Visible = false;
        AddChild(_model);
        BuildComrade();
    }

    /// <summary>The comrade's medals as star pins on the left breast of his jacket (see <see cref="ComradeFigure"/>).</summary>
    public void SetMedals(System.Collections.Generic.IReadOnlyList<CCCPRacing.Race.NormPlan.Medal> medals) => ComradeFigure.SetMedals(_pins, medals);

    /// <summary>The new comrade: a padded jacket, a flat cap and a cardboard suitcase, at the 1.6 world scale of the other people.</summary>
    void BuildComrade()
    {
        var f = ComradeFigure.Build(true);
        _comrade = f.Root; _comrade.Visible = false; _comradeBody = f.Body;
        _legL = f.LegL; _legR = f.LegR; _armL = f.ArmL; _armR = f.ArmR; _pins = f.Pins;
        AddChild(_comrade);
    }

    /// <summary>The helicopter at the film's time (the dust goes with the frame's seconds); past the end it is gone.</summary>
    public void Seek(float t, float dt)
    {
        if (t < HeliArrivalFlight.IntroSec) { SeekPose(Flight.IntroAt(t), t, dt); _comrade.Visible = false; return; }
        t -= HeliArrivalFlight.IntroSec;
        Done = t >= Flight.FilmSec;
        SeekComrade(t);      // (after the walk he stands in front of the liaison officer for the speech)
        if (t >= Flight.Duration) { _engine.StreamPaused = true; _model.Visible = false; return; }
        SeekPose(Flight.At(t), t, dt);
    }

    void SeekPose(HeliArrivalFlight.Pose p, float t, float dt)
    {
        _model.Visible = true;
        _model.Position = p.Pos;
        _model.Rotation = new Vector3(p.Pitch, p.Yaw, p.Roll);
        float rotor = Mathf.PosMod(t * MathF.Tau * 4f, MathF.Tau), tail = Mathf.PosMod(t * MathF.Tau * 4f * 4.5f, MathF.Tau);
        _rotor.Basis = new Basis(Vector3.Right, -p.Pitch * .3f) * new Basis(Vector3.Back, -p.Roll * .22f) * new Basis(Vector3.Up, rotor);
        _tail.Rotation = new Vector3(tail, 0, 0);
        _gear.Visible = p.Gear > .01f;
        foreach (Node child in _gear.GetChildren()) if (child is Node3D leg) leg.Rotation = new Vector3((1 - p.Gear) * 1.35f, 0, 0);
        if (_fx != null && p.Agl < 14f && dt > 0 && _rng.Randf() < dt * 14f * (1f - p.Agl / 14f) + (p.Agl < 1f ? dt * 4f : 0f))
        {
            float angle = _rng.RandfRange(0, MathF.Tau);
            Vector3 outward = new(MathF.Sin(angle), 0, MathF.Cos(angle));
            Vector3 wash = new Vector3(p.Pos.X, 0, p.Pos.Z) + outward * 4f;
            wash.Y = Flight.GroundAt(wash.X, wash.Z) + .3f;
            HindSorties.WashFx(_fx, wash, outward);
        }
    }

    /// <summary>The student's duck on or off his breast (the officer pins it on in the speech).</summary>
    public void ShowDuck(bool on) { foreach (Node child in _pins.GetChildren()) if (child is Node3D n && n.Name == "StudentDuck") n.Visible = on; }
    /// <summary>0..1: the comrade has stepped up from where he halted to the liaison officer's side (the pinning); his place now.</summary>
    public float StepK;
    public Vector3 ComradePos => _comrade.Visible ? _comrade.Position : Flight.Walk(1e6f).Pos;

    void SeekComrade(float t)
    {
        var w = Flight.Walk(t);
        _comrade.Visible = w.Out;
        if (!w.Out) return;
        if (StepK > 0f)
        {
            // up to the officer: a metre and a bit from him, on the line he stood on
            Vector2 lp = Flight.LiaisonAt, p0 = new(w.Pos.X, w.Pos.Z), dir = (p0 - lp).Normalized();
            Vector2 p1 = lp + dir * 1.15f, p = p0.Lerp(p1, StepK);
            w = w with { Pos = new Vector3(p.X, Flight.GroundAt(p.X, p.Y), p.Y), Stride = w.Stride + StepK * 6f, Moving = StepK < 1f ? 1f : 0f };
        }
        float swing = MathF.Sin(w.Stride) * .62f * w.Moving;
        _comrade.Position = w.Pos;
        _comrade.Rotation = new Vector3(0, w.Yaw, 0);
        _comradeBody.Position = new Vector3(0, MathF.Abs(MathF.Cos(w.Stride)) * .045f * w.Moving, 0);
        _legL.Rotation = new Vector3(swing, 0, 0); _legR.Rotation = new Vector3(-swing, 0, 0);
        _armL.Rotation = new Vector3(-swing * .7f, 0, 0); _armR.Rotation = new Vector3(swing * .25f, 0, -.06f);
    }

    public bool Camera(float t, out Vector3 eye, out Vector3 target, out float fov)
    {
        Flight.Camera(t, out eye, out target, out fov);
        return true;
    }
}
