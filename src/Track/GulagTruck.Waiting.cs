using System;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The truck waits at the line (2027-01-01): on the last lap for the rally's last norm it stands on the left verge a little before the finish, its engine running, the passenger door and the tailgate open.
/// If the lap fails it is the truck that comes for the driver, from where it stands. On the world tape: the truck's pose, the door, the tailgate and the engine (the arrest itself
/// comes after the lap and its tape have ended).
/// </summary>
public partial class GulagTruck
{
    /// <summary>The exhaust's mouth in the model's frame.</summary>
    public static readonly Vector3 SootPipe = new Vector3(1.05f, 3.05f, -0.4f) * TruckScale;
    /// <summary>Where it waits (the truck's middle), null when the track has no free verge by its line.</summary>
    public Vector2? WaitingPlace { get { if (!_placeSought) { _placeSought = true; FindWaitingPlace(); } return _place; } }      // (sought when first asked: every solid of the world is there by then)
    Vector2? _place;
    bool _placeSought;
    float _waitYaw;
    int _waitIndex;

    void InitWaiting()
    {
        Tape.Version(this, 1); Tape.Part(this, "root"); Tape.Part(_model, "model"); Tape.Part(_door, "door"); Tape.Part(_tailgate, "tailgate");
        Tape.Sound(_model, TapeSoundChannel.DieselSpeed, () => _sound.Speed, v => _sound.Speed = v);
        Tape.Sound(_model, TapeSoundChannel.DieselDozing, () => _sound.Dozing ? 1f : 0f, v => { _sound.Dozing = v > 0.5f; Loud(!_sound.Dozing); });      // (on a tape it is only ever waiting)
    }

    /// <summary>Waiting, its engine carries down the road to the coming car; driving for the driver it sounds as it always has.</summary>
    void Loud(bool on) => _sound.UnitSize = on ? 45f : 14f;

    /// <summary>The nearest free spot on the verge before the line, the left one first (the car that has failed pulls over to the right, after the line).</summary>
    void FindWaitingPlace()
    {
        int n = _t.Center.Length;
        foreach (float side in new[] { -1f, 1f })
            for (int back = 16; back <= 110; back += 2)
                for (float off = 1.0f; off <= 4f; off += 0.5f)
                {
                    int i = (n - back) % n;
                    Vector2 dir = _t.CenterDir(i), right = new(-dir.Y, dir.X);
                    Vector2 at = _t.Center[i] + right * side * (_t.HalfWidth[i] + BodyR + off);
                    if (!FreeVerge(at, dir)) continue;
                    _place = at; _waitYaw = TrackData.YawFor(dir); _waitIndex = i;
                    return;
                }
    }

    bool FreeVerge(Vector2 at, Vector2 dir)
    {
        float low = float.MaxValue, high = float.MinValue;
        for (float a = -4.5f; a <= 4.5f; a += 1.5f)
        {
            Vector2 p = at + dir * a;
            float y = _t.MeshHeight(p.X, p.Y);
            low = Math.Min(low, y); high = Math.Max(high, y);
            for (int i = 0; i < _t.Center.Length; i++)
                if (_t.Center[i].DistanceSquaredTo(p) < MathF.Pow(_t.HalfWidth[i] + BodyR + 0.8f, 2)) return false;      // (no lane of any leg of the road)
            foreach (var o in _t.Obstacles)
                if (o.Center.X > -9000f && o.Center.DistanceSquaredTo(p) < MathF.Pow(o.Radius + BodyR + 0.9f, 2)) return false;
            foreach (var tree in _t.Taiga)
                if (new Vector2(tree.Pos.X, tree.Pos.Z).DistanceSquaredTo(p) < 9f) return false;
        }
        return high - low < 1.2f;
    }

    /// <summary>It stands at the line, door and tailgate open.</summary>
    public void Wait()
    {
        if (WaitingPlace is not { } at) return;
        Reset();
        _phase = Phase.Waiting;
        _pos = at; _yaw = _waitYaw; _speed = 0;
        _t0 = 0;
        _model.Visible = true;
        _door.Rotation = new Vector3(0, 1.25f, 0);
        _tailgate.Rotation = new Vector3(1.55f, 0, 0);
        _sound.Dozing = false;
        Loud(true);
        if (_onRoad != this) _shadowed = _onRoad;
        _onRoad = this;
        Place();
        Collide();
    }

    /// <summary>Per tick while it waits: the engine ticks over and smokes.</summary>
    public void WaitTick(float dt)
    {
        if (!Waiting) return;
        Exhaust(dt);
    }

    /// <summary>The truck that waited starts from where it stands when the car has stopped ahead of it, near enough: the road metres from its place on the road to the car; -1: it comes from behind the car as always.</summary>
    int FromWaiting(int carIndex)
    {
        int n = _t.Center.Length, ahead = ((carIndex - _waitIndex) % n + n) % n;
        if (WaitingPlace is not { } at || ahead < 32 || ahead > 190) return -1;
        _path.Add(at);
        return ahead - 10;
    }
}
