using System;
using System.Collections.Generic;
using CCCPRacing.Car;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The duck ceremony (the owner's order, 2026-12-31): the first medal on the first track is the student's first solo. The liaison officer and the supervisor throw the comrade head first off the dacha's pier into
/// the pond (his second solo: arms at his sides, the body straight like a missile), then on the pier the liaison officer takes the red rubber-duck patch off his chest and pins the brightest medal of the run there.
/// A pure function of the film's time (<see cref="Seek"/>), played over the title on Ilyich; no world tape (like the Hind film). The pier is PartyDacha's landing: x 217.5..222.5, z 195.75..198.25, its deck
/// 0.45 m above the water.
/// </summary>
public partial class DuckCeremonyScene : Node3D
{
    // The film's times, seconds.
    public const float Grab = 2.4f, Lifted = 3.6f, Release = 4.4f, Splash = 5.8f, CutOut = 6.5f, CutIn = 7.3f, DuckOff = 9.3f, MedalOn = 11.6f, EndAt = 14.2f;
    /// <summary>The captions and when each begins (the last one stays).</summary>
    public static readonly (float at, string text)[] Captions =
    {
        (0.8f, "YOUR FIRST SOLO IS FLOWN, COMRADE."),
        (Grab, "NOW THE SECOND SOLO. HANDS ON THE SEAMS."),
        (Splash + 0.1f, "SPLASH. LANDING GRADE: ENTHUSIASTIC."),
        (CutIn + 0.8f, "THE DUCK HAS DONE ITS DUTY. IT IS RETIRED."),
        (MedalOn - 1.2f, "THE STATE PINS YOUR MEDAL ON YOU."),
        (MedalOn + 1.0f, "NOW YOU ARE A DRIVER."),
    };

    public const float PierX = 220f, PierZ = 196.6f;
    /// <summary>The black the film cuts through (0 none .. 1 black): in at the start, out and in at the cut to the pier.</summary>
    public float Veil { get; private set; } = 1f;
    public string Caption { get; private set; } = "";
    public Vector3 PlayerPos { get; private set; }

    TrackData _track;
    TyreEffects _fx;
    NormPlan.Medal _medal;
    float _deck, _water;
    Node3D _fly, _pins, _duck, _star;
    ComradeFigure.Figure _comrade;
    (Node3D Root, Node3D Body, Node3D Head, Node3D ArmL, Node3D ArmR) _liaison, _boss;
    bool _splashed;
    readonly RandomNumberGenerator _rng = new() { Seed = 31 };

    public static DuckCeremonyScene Build(TrackData track, TyreEffects fx, NormPlan.Medal medal)
    {
        var s = new DuckCeremonyScene { Name = "DuckCeremony", _track = track, _fx = fx, _medal = medal };
        s._water = float.IsNaN(track.WaterLevel) ? track.MeshHeight(PierX, PierZ + 3f) : track.WaterLevel;
        s._deck = s._water + 0.45f + 0.075f;      // (PartyDacha's planks: centre 0.45 over the water, 0.15 thick)
        s.BuildFigures();
        s.Seek(0, 0);
        return s;
    }

    void BuildFigures()
    {
        _comrade = ComradeFigure.Build(false);
        ComradeFigure.SetMedals(_comrade.Pins, Array.Empty<NormPlan.Medal>());      // (the duck)
        _duck = _comrade.Pins.GetChild<Node3D>(0);
        _pins = _comrade.Pins;
        _fly = new Node3D { Name = "Flyer" };
        _comrade.Root.Position = new Vector3(0, -1.0f * ComradeFigure.Scale, 0);      // (the flyer's pivot is his middle)
        _fly.AddChild(_comrade.Root);
        AddChild(_fly);
        _liaison = KgbOfficers.BuildStandalone(true);
        _boss = KgbOfficers.BuildStandalone(false);
        AddChild(_liaison.Root);
        AddChild(_boss.Root);
        var star = ComradeFigure.StarMesh(0.034f);
        Color c = _medal == NormPlan.Medal.Gold ? new Color(1f, .82f, .2f) : _medal == NormPlan.Medal.Silver ? new Color(.84f, .86f, .92f) : new Color(.8f, .5f, .25f);
        _star = Props.Part(star, c, Vector3.Zero);
        _star.Visible = false;
        AddChild(_star);
    }

    static float Ease(float x) => Mathf.SmoothStep(0, 1, Math.Clamp(x, 0f, 1f));
    static float Span(float t, float a, float b) => Math.Clamp((t - a) / (b - a), 0f, 1f);

    /// <summary>The scene at film time t.</summary>
    public void Seek(float t, float dt)
    {
        string cap = "";
        foreach (var (at, text) in Captions) if (t >= at) cap = text;
        Caption = cap;
        Veil = t < CutOut - 0.5f ? 1f - Ease(Span(t, 0f, 1.0f)) : t < CutIn ? Ease(Span(t, CutOut - 0.5f, CutOut)) : 1f - Ease(Span(t, CutIn, CutIn + 0.7f));
        if (t < CutIn) SeekPond(t, dt); else SeekPier(t);
    }

    // ------------------------------------------------------------ the throw

    void Place(Node3D n, float x, float z, float yaw, float y = float.NaN)
    {
        n.Position = new Vector3(x, float.IsNaN(y) ? _deck : y, z);
        n.Rotation = new Vector3(0, yaw, 0);
    }

    static readonly float South = TrackData.YawFor(new Vector2(0, 1)), West = TrackData.YawFor(new Vector2(-1, 0)), East = TrackData.YawFor(new Vector2(1, 0));
    float _mid => 1.0f * ComradeFigure.Scale;      // (the comrade's middle over his feet)

    /// <summary>The player's swing along the pier before the throw: back, then forward past where he started (metres, z).</summary>
    static float Back(float t) => t < Lifted ? 0f : Mathf.Lerp(0f, -0.6f, Ease(Span(t, Lifted, Release - 0.25f))) + (t > Release - 0.25f ? Ease(Span(t, Release - 0.25f, Release)) * 0.9f : 0f);
    /// <summary>The comrade's middle along z while he is carried: the officers hold his flank at the hip and the knee, half a metre behind it.</summary>
    const float CarryZ = PierZ + 0.9f;

    /// <summary>
    /// One officer's part in the throw at film time t (delay: how much later this one is, so that the two are not a mirror); side +1 east, -1 west; faceYaw: towards the comrade. He walks in (a bob, a sway, swinging arms) and
    /// turns to the comrade's side, bends his knees and leans in to take him by the flank with both hands (hip and knee: a plank carried by two), rises with the lift, swings with him along the pier, then throws: up on
    /// his toes, the body twisting towards the pond, the hands let go and go on up; he follows the flyer with his head. He stands where his hands meet the body: the shoulders move with the lean, so does he.
    /// </summary>
    void Throw((Node3D Root, Node3D Body, Node3D Head, Node3D ArmL, Node3D ArmR) o, float t, float delay, float side, float faceYaw)
    {
        float swingZ = Back(t);
        t -= delay;
        float come = Ease(Span(t, 1.2f, Grab - 0.2f));
        float walking = t >= 1.2f && t < Grab ? 1f - Ease(Span(t, Grab - 0.5f, Grab - 0.2f)) : 0f;
        float stride = t * 9f;
        float bob = MathF.Abs(MathF.Sin(stride)) * 0.07f * walking, sway = MathF.Sin(stride) * 0.07f * walking;
        float swing = MathF.Sin(stride) * 0.55f * walking;
        float crouch = Ease(Span(t, Grab - 0.3f, Grab + 0.3f)) * (1f - Ease(Span(t, Grab + 0.5f, Lifted)));      // bends the knees to grip, then straightens with the lift
        float fore = Ease(Span(t, Release - 0.25f, Release)), after = Ease(Span(t, Release, Release + 0.5f)), settle = Ease(Span(t, Release + 0.9f, Splash + 0.8f));
        float lean = crouch * 0.25f + 0.35f * fore * (1f - after) + 0.08f * after * (1f - settle);      // forward (towards the comrade) positive
        float hop = fore * (1f - after) * 0.1f;
        // his place: beside the comrade, where the hands meet the flank, with the shoulders' shift of the lean taken off
        float hold = 0.95f + 1.38f * MathF.Sin(lean);
        float d = Mathf.Lerp(1.9f, hold, come);
        o.Root.Position = new Vector3(PierX + side * d, _deck, CarryZ - 0.5f + swingZ);
        float yaw = Mathf.LerpAngle(South, faceYaw, Ease(Span(t, 1.3f, Grab - 0.3f)));
        yaw += side * 0.6f * fore * (1f - after) * (1f - settle);
        o.Root.Rotation = new Vector3(0, yaw, 0);
        float roll = swingZ == 0f ? 0f : Mathf.Clamp(swingZ * -0.1f, -0.08f, 0.08f);
        o.Body.Position = new Vector3(0, hop - crouch * 0.13f + bob, 0);
        o.Body.Rotation = new Vector3(-lean, 0, sway + roll);
        // the arms: swinging with the steps; forward to the flank (75 deg) for the grip; on the throw they let go and go on up past the head (135), then slowly down
        float reach = Ease(Span(t, Grab - 0.4f, Grab + 0.1f));
        float grip = Mathf.DegToRad(75f);
        float arm = swing * (1f - reach) + grip * reach;
        if (t >= Release - 0.05f) arm = Mathf.Lerp(grip, Mathf.DegToRad(135f), Ease(Span(t, Release - 0.05f, Release + 0.3f))) * (1f - settle) + Mathf.DegToRad(10f) * settle;
        o.ArmL.Rotation = o.ArmR.Rotation = new Vector3(arm, 0, 0);
        // the head: down at the comrade while carrying, then up and after the flyer
        float watch = Ease(Span(t, Release - 0.1f, Release + 0.3f)) * (1f - Ease(Span(t, Splash + 0.2f, Splash + 0.9f)));
        float follow = Mathf.Clamp((PlayerPos.Z - PierZ) / 6f, 0f, 1f);
        o.Head.Rotation = new Vector3(0.15f * reach * (1f - watch) + watch * (-0.25f + follow * 0.7f), 0, 0);
    }

    void SeekPond(float t, float dt)
    {
        // The officers step in to his sides (walking: a bob, a sway, swinging arms), crouch and take him by the seams, lift him level, swing him back, throw and watch him fly.
        _comrade.Root.Visible = true;
        Throw(_liaison, t, 0f, +1f, West);
        Throw(_boss, t, 0.09f, -1f, East);
        // The flyer: upright, then level (head south, face down), carried, then thrown.
        _comrade.ArmL.Rotation = _comrade.ArmR.Rotation = Vector3.Zero;      // arms at his sides, not stretched
        _comrade.LegL.Rotation = _comrade.LegR.Rotation = Vector3.Zero;
        float up = Ease(Span(t, Grab, Lifted));
        float alpha = Mathf.DegToRad(90f) * up;
        Vector3 pos;
        if (t < Release) pos = new Vector3(PierX, _deck + _mid + 0.05f * up, CarryZ + Back(t));
        else
        {
            // In flight: slowed (a gravity of 6), thrown forward and a little up from the swing's end.
            float f = t - Release;
            const float vz = 3.0f, vy = 3.0f, g = 6f;
            pos = new Vector3(PierX, _deck + _mid + 0.05f + vy * f - 0.5f * g * f * f, CarryZ + 0.3f + vz * f);
            float dive = Ease(Span(t, Release, Splash));
            alpha = Mathf.DegToRad(90f + 72f * dive);      // head first and down, straight
            if (pos.Y <= _water + 0.15f || t >= Splash)
            {
                pos.Y = Math.Min(pos.Y, _water + 0.15f);
                if (t >= Splash) pos.Y = _water + 0.15f - (t - Splash) * 3.5f;
                if (!_splashed && t >= Splash)
                {
                    _splashed = true;
                    if (t < Splash + 0.5f && _fx != null) ZoneLife.SplashFx(_fx, _rng, new Vector3(pos.X, _water, pos.Z + 0.4f));
                }
            }
        }
        _fly.Position = pos;
        _fly.Rotation = new Vector3(-alpha, South, 0);
        _comrade.Root.Visible = t < Splash + 0.45f;
        PlayerPos = pos;
        _star.Visible = false;
        if (t < Splash) _splashed = false;
    }

    // ------------------------------------------------------------ the pier

    void SeekPier(float t)
    {
        _comrade.Root.Visible = true;
        _fly.Position = new Vector3(PierX, _deck + _mid, PierZ + 0.6f);
        _fly.Rotation = new Vector3(0, South, 0);
        _comrade.ArmL.Rotation = _comrade.ArmR.Rotation = Vector3.Zero;
        _comrade.LegL.Rotation = _comrade.LegR.Rotation = Vector3.Zero;
        PlayerPos = _fly.Position;
        // The liaison officer on his left side (the east), facing west; the supervisor on the west side watching.
        Place(_liaison.Root, PierX + 1.15f, PierZ + 1.0f, West);
        Place(_boss.Root, PierX - 1.2f, PierZ + 0.7f, East);
        _liaison.Head.Rotation = Vector3.Zero; _liaison.Body.Position = Vector3.Zero; _liaison.Body.Rotation = Vector3.Zero; _boss.Body.Position = Vector3.Zero; _boss.Body.Rotation = Vector3.Zero; _boss.Head.Rotation = Vector3.Zero;
        _boss.ArmL.Rotation = _boss.ArmR.Rotation = Vector3.Zero;
        _liaison.ArmL.Rotation = Vector3.Zero;
        // His right arm: to the chest for the duck, back with it, to the chest again with the medal, back.
        float reachDuck = Ease(Span(t, DuckOff - 1.0f, DuckOff)) * (1f - Ease(Span(t, DuckOff + 0.2f, DuckOff + 1.0f)) * 0.6f);
        float reachMedal = Ease(Span(t, MedalOn - 1.0f, MedalOn)) * (1f - Ease(Span(t, MedalOn + 0.4f, MedalOn + 1.2f)));
        float reach = t < MedalOn - 1.2f ? reachDuck : reachMedal;
        _liaison.ArmR.Rotation = new Vector3(Mathf.DegToRad(78f) * reach, Mathf.DegToRad(-8f) * reach, 0);
        // The duck leaves the chest into his hand; the medal comes into his hand and onto the chest.
        bool duckOnChest = t < DuckOff;
        _duck.Visible = duckOnChest;
        Vector3 hand = HandPos();
        bool medalHand = t >= MedalOn - 1.6f && t < MedalOn;
        _star.Visible = t >= MedalOn - 1.6f;
        if (medalHand) _star.GlobalPosition = hand + new Vector3(0, 0.02f, 0);
        else if (t >= MedalOn) _star.GlobalPosition = ChestPos();
        _star.Scale = Vector3.One * (t >= MedalOn ? 1f : 1.4f);
        _star.Rotation = new Vector3(0, South, 0);
        // The student's duck in the officer's hand between the two reaches.
        if (t >= DuckOff && t < MedalOn - 1.6f) { _star.Visible = false; }
    }

    /// <summary>The tip of the liaison officer's right hand (the arm is 0.7 m long at his scale), world.</summary>
    Vector3 HandPos() => _liaison.ArmR.GlobalTransform * new Vector3(0, -0.56f, 0);

    /// <summary>Where the medal goes: the left breast of the comrade, a little in front of the jacket (he faces south, his left is the east).</summary>
    Vector3 ChestPos()
    {
        var local = ComradeFigure.PinPlace(0);      // (the first place: the later medals go beside it)
        return _comrade.Root.GlobalTransform * local;
    }

    // ------------------------------------------------------------ the camera

    /// <summary>The lens at film time t: wide from the south-east over the pond, a side view that follows the flight, then the pier close.</summary>
    public void Camera(float t, out Vector3 eye, out Vector3 look, out float fov)
    {
        float y = _deck;
        if (t < Release - 0.2f)
        {
            float k = Span(t, 0f, Release);
            eye = new Vector3(Mathf.Lerp(223.2f, 222.0f, k), y + Mathf.Lerp(1.8f, 1.5f, k), Mathf.Lerp(202.0f, 201.0f, k));
            look = new Vector3(PierX, y + 1.2f, PierZ + 0.3f);
            fov = Mathf.Lerp(52f, 46f, k);
        }
        else if (t < CutIn)
        {
            // from the east side, the lens follows the thrown comrade down into the water
            eye = new Vector3(PierX + 5.8f, y + 1.1f, PierZ + 3.4f);
            look = new Vector3(PierX, Math.Max(PlayerPos.Y, _water + 0.2f) + 0.2f, PlayerPos.Z);
            fov = 42f;
        }
        else
        {
            float k = Span(t, CutIn, EndAt);
            eye = new Vector3(Mathf.Lerp(220.9f, 220.7f, k), y + 1.75f, Mathf.Lerp(200.7f, 199.9f, k));
            look = new Vector3(PierX + Mathf.Lerp(0.5f, 0.25f, k), y + 1.35f, PierZ + 0.6f);
            fov = Mathf.Lerp(46f, 36f, k);
        }
    }

    /// <summary>For the pier's last picture: the medal pinned (the star is on the chest).</summary>
    public void Finish() => Seek(EndAt, 0);
}
