using System;
using Godot;

namespace CCCPRacing.Race;

/// <summary>What the parked car's driver does with the throttle during a shot (the engine revs freely: neutral, clutch down, handbrake on).</summary>
enum TourRev
{
    /// <summary>The engine ticks over.</summary>
    Idle,
    /// <summary>A blip or two.</summary>
    Blip,
    /// <summary>The throttle rises to the floor, holds, and is lifted a second before the shot ends.</summary>
    Sweep,
    /// <summary>Flat out for the first part of the shot, then off at once: the lift-off crackle, the turbo's blow-off.</summary>
    Lift,
}

/// <summary>How a shot's lens travels from its start to its end (k runs 0..1).</summary>
enum TourEase
{
    /// <summary>Slow in, slow out: the old gentle slide.</summary>
    Smooth,
    /// <summary>At a constant speed: a tracking shot.</summary>
    Linear,
    /// <summary>Fast at first, then settling.</summary>
    Out,
    /// <summary>Starts slowly and rushes at the end.</summary>
    In,
    /// <summary>Almost all of the move in the first moments: a whip.</summary>
    Snap,
}

/// <summary>
/// One shot of a car's tour: the lens moves from Eye0 to Eye1 while it looks from Look0 to Look1 (all in the car's own frame: x right, y up, z back, the nose at -2),
/// Dur seconds, the lens (Fov, to Fov1 when that is set), a tilt of the horizon (Roll0 to Roll1 degrees), a shake (metres, grows with the throttle), the way it travels (Ease).
/// A shot without a caption goes on with the caption of the one before it: the shots from one caption to the next are one SCENE, a few quick cuts under one line of text, and the engine's
/// Rev and the sweep of the throttle belong to the scene (its first shot says them), not to a single shot.
/// </summary>
sealed record CarShot(float Dur, Vector3 Eye0, Vector3 Eye1, Vector3 Look0, Vector3 Look1, float Fov, string Caption, TourRev Rev = TourRev.Idle, bool Specs = false,
    TourEase Ease = TourEase.Smooth, float Fov1 = float.NaN, float Roll0 = 0, float Roll1 = 0, float Shake = 0);

/// <summary>
/// The tour of one fuel's car (CAR TOUR, T on the FUEL card): a black card, then fast cut scenes of the car with a caption each, the engine
/// shown, and a card of its data at the end. A script is just this list; the tour itself is RaceScene.CarTour.cs. Captions keep to the pixel font
/// (letters, digits and . , : ! ? - + = / % " ( ) < > # *, no apostrophes). The camera work of 2026-12-10: quick cuts, whips, snap zooms, tilts and low angles instead of long even slides
/// (the owner found the old tours repetitive); each car has its own pace, the Diesel the slowest and the Sputnik the fastest.
/// </summary>
sealed class CarTourScript
{
    public string[] CardBig, CardSmall;
    public CarShot[] Shots;

    public float Duration
    {
        get { float t = 0; foreach (var s in Shots) t += s.Dur; return t; }
    }

    // The car's places, in its own frame.
    static readonly Vector3 Nose = new(0, -0.05f, -2.05f), Bonnet = new(0, 0.30f, -1.2f), Roof = new(0, 0.95f, -0.1f), Wing = new(0, 0.55f, 1.85f),
        FrontWheel = new(0.92f, -0.30f, -1.18f), RearWheel = new(0.92f, -0.30f, 1.13f), Side = new(0.9f, 0.0f, 0f), Exhaust = new(0.35f, -0.35f, 2.1f),
        Lamps = new(0, 0.40f, -1.9f), Middle = new(0, 0.1f, 0);

    static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>A shot: the eye and the point looked at move from the first pair to the second; everything after the lens is optional.</summary>
    static CarShot S(float dur, Vector3 eye0, Vector3 eye1, Vector3 look0, Vector3 look1, float fov, string caption = null, TourRev rev = TourRev.Idle, bool specs = false,
        TourEase ease = TourEase.Smooth, float fov1 = float.NaN, float roll0 = 0, float roll1 = 0, float shake = 0)
        => new(dur, eye0, eye1, look0, look1, fov, caption, rev, specs, ease, fov1, roll0, roll1, shake);

    /// <summary>A shot with the look fixed on one point.</summary>
    static CarShot L(float dur, Vector3 eye0, Vector3 eye1, Vector3 look, float fov, string caption = null, TourRev rev = TourRev.Idle, bool specs = false,
        TourEase ease = TourEase.Smooth, float fov1 = float.NaN, float roll0 = 0, float roll1 = 0, float shake = 0)
        => new(dur, eye0, eye1, look, look, fov, caption, rev, specs, ease, fov1, roll0, roll1, shake);

    /// <summary>A circling shot around the car at a distance and height, from one angle (degrees, 0 = the nose, 90 = the right side) to another.</summary>
    static CarShot Orbit(float dur, float deg0, float deg1, float dist, float height, float fov, string caption = null, TourRev rev = TourRev.Idle, bool specs = false,
        TourEase ease = TourEase.Smooth, float roll = 0)
    {
        Vector3 At(float deg) => new(MathF.Sin(Mathf.DegToRad(deg)) * dist, height, -MathF.Cos(Mathf.DegToRad(deg)) * dist);
        return new(dur, At(deg0), At(deg1), Middle, Middle, fov, caption, rev, specs, ease, float.NaN, roll, roll, 0);
    }

    /// <summary>Straight down on the roof, the picture turning (7 s of a scene's quarter): the overhead spin.</summary>
    static CarShot Overhead(float dur, float roll1, float fov = 50f, string caption = null) =>
        L(dur, V(0, 3.5f, -0.1f), V(0, 3.3f, 0.3f), V(0, 0.8f, 0.2f), fov, caption, roll0: 0, roll1: roll1);

    /// <summary>The engine sweep, 7 s: the idle, the throttle to the floor under a close pipe, the lift (RaceScene.CarTour.cs: Sweep). v selects the geometry.</summary>
    static CarShot[] SweepScene(string caption, int v) => v switch
    {
        0 => new[]
        {
            L(2.6f, V(3.6f, 0.7f, 6.2f), V(3.0f, 0.6f, 5.0f), Exhaust, 36, caption, TourRev.Sweep),
            L(2.6f, V(1.3f, -0.3f, 3.2f), V(0.9f, -0.3f, 2.8f), Exhaust, 26, shake: 0.02f),
            L(1.8f, V(-0.9f, -0.2f, 4.6f), V(-0.5f, -0.25f, 3.4f), Exhaust, 30, ease: TourEase.Out),      // (the pipe from behind, low: not a wheel, the scene is about the engine)
        },
        3 => new[]
        {
            L(2.6f, V(3.4f, 0.2f, 5.8f), V(2.8f, 0.1f, 4.4f), Exhaust, 34, caption, TourRev.Sweep),
            L(2.6f, V(0.3f, -0.4f, 4.2f), V(0.35f, -0.4f, 3.2f), Exhaust, 24, shake: 0.02f),
            L(1.8f, V(0.5f, 1.6f, 4.2f), V(0.4f, 1.4f, 3.4f), Exhaust, 38),
        },
        1 => new[]
        {
            L(2.4f, V(-3.2f, 0.3f, 6.2f), V(-2.8f, 0.3f, 5.0f), Exhaust, 34, caption, TourRev.Sweep),
            L(2.4f, V(0.3f, -0.45f, 4.0f), V(0.35f, -0.4f, 3.0f), Exhaust, 24, shake: 0.015f),
            L(2.2f, V(0.4f, 3.2f, 3.4f), V(0.4f, 3.0f, 2.6f), V(0.35f, -0.3f, 2.0f), 46, roll0: 0, roll1: 20),
        },
        _ => new[]
        {
            S(2.4f, V(-1.9f, 0.5f, 4.4f), V(1.4f, 0.4f, 3.6f), V(0, -0.3f, 2.1f), V(0.2f, -0.3f, 2.1f), 44, caption, TourRev.Sweep),
            L(2.4f, V(0.9f, -0.1f, 3.0f), V(0.5f, -0.2f, 2.7f), V(0, -0.3f, 2.1f), 24, shake: 0.02f),
            L(2.2f, V(-1.2f, 0.6f, 4.8f), V(-0.6f, 0.3f, 3.4f), V(0, -0.3f, 2.1f), 32, ease: TourEase.Out),      // (the pipe from the left behind: the scene is about the engine)
        },
    };

    /// <summary>The lift-off, 5 s (the last cut lasts extra seconds when asked): the crackle under a close pipe. v selects the geometry.</summary>
    static CarShot[] LiftScene(string caption, int v, float extra = 0) => v switch
    {
        0 => new[]
        {
            L(1.4f, V(3.2f, 0.4f, 5.0f), V(2.6f, 0.3f, 4.2f), Exhaust, 38, caption, TourRev.Lift),
            L(2.0f, V(-0.9f, -0.3f, 3.4f), V(-0.6f, -0.3f, 3.0f), Exhaust, 24, shake: 0.03f),
            L(1.6f + extra, V(1.6f, 0.2f, 4.2f), V(3.4f, 0.7f, 7.0f), Exhaust, 38, ease: TourEase.In),
        },
        _ => new[]
        {
            L(1.4f, V(-3.0f, 0.4f, 4.6f), V(-2.6f, 0.4f, 4.0f), Exhaust, 40, caption, TourRev.Lift),
            L(1.4f, V(0.5f, -0.4f, 3.2f), V(0.3f, -0.4f, 2.8f), Exhaust, 22, shake: 0.02f),
            L(2.2f + extra, V(0, -0.5f, 6.0f), V(0, -0.5f, 4.4f), Exhaust, 34),
        },
    };

    public static CarTourScript For(FuelGrade g) => g switch
    {
        FuelGrade.Diesel => Diesel(),
        FuelGrade.Rocket => JetFuel(),
        FuelGrade.Sputnik => Sputnik(),
        _ => Petrol(),
    };

    static CarShot[] Cat(params CarShot[][] scenes)
    {
        var all = new System.Collections.Generic.List<CarShot>();
        foreach (var scene in scenes) all.AddRange(scene);
        return all.ToArray();
    }

    // The Diesel: the heavy one. The fewest cuts and the slowest moves (the others are cut faster), with a long push-in on the nose.
    static CarTourScript Diesel() => new()
    {
        CardBig = new[] { "THE DIESEL" },
        CardSmall = new[] { "A CAR FOR PEOPLE WHO ARE NOT IN A HURRY.", "THEY WILL ARRIVE. EVENTUALLY. THE SMOKE WILL ARRIVE FIRST." },
        Shots = Cat(
            new[]
            {
                Orbit(3, 40, 90, 7.5f, 1.0f, 44, "THIS IS THE DIESEL IN ARMY GREEN."),
                L(3, V(2.6f, 0.3f, -6.5f), V(1.8f, 0.3f, -4.6f), Bonnet, 40),
            },
            new[]
            {
                L(2.5f, V(0.8f, -0.1f, -3.4f), V(0.4f, -0.05f, -3.0f), Nose, 30, "THE BUMPERS ARE POLISHED. THE MANNERS ARE NOT."),
                S(2.5f, V(1.6f, 0.9f, -4.2f), V(-1.2f, 0.7f, -3.2f), Bonnet, Nose, 48),
            },
            new[]
            {
                L(3f, V(0.3f, -0.45f, 5.2f), V(0.3f, -0.45f, 4.0f), Exhaust, 30, "ONE PIPE. BLACK SMOKE ALL THE TIME. THE ENGINEER CALLS IT PROGRESS.", shake: 0.01f),
                L(3f, V(0, 1.8f, 4.8f), V(0, 1.6f, 4.0f), Exhaust, 45),
            },
            new[]
            {
                L(3f, V(3.2f, 0.6f, 5.0f), V(3.0f, 0.6f, 3.2f), V(0, 0.4f, 1.7f), 42, "NO WING. A LITTLE LIP ON THE BOOT FOR AERODYNAMICS."),
                L(3f, V(2.6f, 0.9f, 4.6f), V(-2.0f, 1.0f, 4.2f), V(0, 0.4f, 1.7f), 45, ease: TourEase.Snap),
            },
            SweepScene("200 NM LOW DOWN. IT DOES NOT REV. IT PUSHES.", 3),
            LiftScene("A KNOCK, A GRUNT, A FRESH CLOUD.", 0),
            new[]
            {
                Orbit(3, 130, 170, 6.0f, 1.0f, 40, "VERDICT: THE POLITBURO IS PLEASED.", TourRev.Blip, ease: TourEase.Linear),
                Orbit(6, 170, 240, 7.0f, 1.6f, 52, specs: true),
            }),
    };

    // The Petrol: the reference. A middle pace: quick cuts with calm moves between them.
    static CarTourScript Petrol() => new()
    {
        CardBig = new[] { "THE PETROL" },
        CardSmall = new[] { "THE FACTORY RALLY CAR FROM TOLYATTI.", "NOT FAST. NOT SLOW. ABOVE ALL: AVAILABLE." },
        Shots = Cat(
            new[]
            {
                L(2.5f, V(3.4f, 0.1f, -5.6f), V(2.4f, 0.1f, -4.6f), Nose, 34, "THIS IS THE PETROL. THE ONE EVERYBODY KNOWS. THE ONE THAT STARTS.", ease: TourEase.Out),
                Orbit(3.5f, 60, 130, 6.5f, 0.9f, 42, ease: TourEase.Linear),
            },
            new[]
            {
                S(2.5f, V(3.6f, 0.2f, -2.0f), V(3.0f, 0.1f, -0.6f), FrontWheel, FrontWheel, 40, "STEEL WHEELS WITH VENTS, DRILLED BY HAND. YOU CAN SEE WHICH HAND."),
                L(2.5f, V(4.0f, -0.3f, -3.0f), V(4.0f, -0.3f, 3.0f), Side, 36, ease: TourEase.Linear),
            },
            new[]
            {
                L(2.5f, V(1.4f, 0.2f, 4.6f), V(1.0f, 0.5f, 3.6f), Wing, 32, "A LOW WING. IT DOES NOTHING. IT LOOKS LIKE IT DOES NOTHING FAST.", ease: TourEase.Out),
                L(2.5f, V(2.4f, 1.3f, 3.9f), V(-2.4f, 1.3f, 3.9f), Wing, 45),
            },
            new[]
            {
                Overhead(3f, 90, 50, "ROOF RACK AND A SPARE WHEEL. IN CASE THE ROAD NEVER ARRIVES."),
                L(3f, V(2.6f, 1.0f, -0.8f), V(2.2f, 1.2f, 0.6f), Roof, 34),
            },
            SweepScene("200 NM OF THE FACTORY ENGINE. A REAL ENGINE. LISTEN TO IT SING.", 0),
            LiftScene("LIFT, AND IT POPS. THE FACTORY SAYS THAT IS NORMAL.", 0),
            new[]
            {
                Orbit(3, 120, 165, 6.0f, 0.9f, 40, "VERDICT: THE REFERENCE. EVERYTHING ELSE IS AN OPINION.", TourRev.Blip, ease: TourEase.Linear),
                Orbit(6, 165, 220, 7.0f, 1.6f, 52, specs: true),
            }),
    };

    // The Jet Fuel: sharper than the Petrol (a whip here and there, a tilt) but calm enough to read the captions: two or three cuts a scene.
    static CarTourScript JetFuel() => new()
    {
        CardBig = new[] { "THE JET FUEL" },
        CardSmall = new[] { "TAKE THE FACTORY CAR. TAKE A TURBO FROM THE AIRBASE.", "DO NOT TELL THE AIRBASE." },
        Shots = Cat(
            new[]
            {
                Orbit(3, 20, 80, 6.5f, 0.8f, 38, "THIS IS THE JET FUEL. RED, LIKE A FLAG. LIGHT, LIKE A PROMISE.", ease: TourEase.Out),
                L(3, V(-1.8f, -0.15f, -4.8f), V(-1.2f, -0.1f, -3.4f), Lamps, 32),
            },
            new[]
            {
                L(2.5f, V(0.4f, -0.2f, -3.4f), V(0.2f, -0.2f, -2.9f), Nose, 28, "NO BUMPERS. THEY WERE REMOVED FOR WEIGHT, BY HAND, ONE EVENING.", ease: TourEase.Out),
                S(2.5f, V(1.8f, 0.2f, -4.6f), V(-1.6f, 0.1f, -3.6f), Nose, Nose, 46),
            },
            new[]
            {
                Overhead(2.5f, -60, 50, "THE BUMPERS HAD TO GO. THE SPARE HAS A BETTER LAWYER."),
                L(2.5f, V(-2.4f, 1.4f, 0.8f), V(-2.0f, 1.5f, -0.4f), Roof, 36),
            },
            new[]
            {
                L(2.0f, V(2.5f, 1.1f, 4.0f), V(-2.5f, 1.1f, 4.0f), Wing, 42, "A MIDDLE-SIZED WING FOR A MIDDLE-SIZED DISASTER.", ease: TourEase.Out),
                L(3.0f, V(-1.0f, 0.0f, 4.8f), V(0.6f, 0.2f, 4.2f), Wing, 32),
            },
            SweepScene($"{FuelGrades.JetTorqueText()}. HEAR THE WHISTLE? THAT IS THE AIRBASE CALLING.", 1),
            LiftScene("FOUR PIPES, TWO ON EACH SIDE. LIFT OFF: THE BLOW-OFF, THEN THE BANGS.", 1, 1f),
            new[]
            {
                Orbit(3, 220, 175, 6.0f, 0.9f, 40, "VERDICT: FAST IN A STRAIGHT LINE. THE CORNERS ARE A MATTER OF FAITH.", TourRev.Blip, ease: TourEase.Out),
                Orbit(6, 175, 110, 7.0f, 1.6f, 52, specs: true),
            }),
    };

    // The Sputnik: the liveliest tour, still two or three cuts a scene and no hard whips, so that the captions can be read.
    static CarTourScript Sputnik() => new()
    {
        CardBig = new[] { "THE SPUTNIK" },
        CardSmall = new[] { "BUILT IN A SHED BY MEN WHO HAD NEVER HEARD OF A SPEED LIMIT.", "THE FASTEST, WILDEST CAR IN THE KOLKHOZ." },
        Shots = Cat(
            new[]
            {
                Orbit(3, 320, 25, 6.5f, 0.7f, 38, "THIS IS THE SPUTNIK. WHITE WAS A GOOD IDEA UNTIL WE LOST THE FIRST ONE IN A SNOWDRIFT.", ease: TourEase.Out),
                L(3, V(1.6f, 0.0f, -4.6f), V(1.2f, 0.0f, -3.6f), Lamps, 32),
            },
            new[]
            {
                L(2.5f, V(0.3f, 0.5f, -3.0f), V(0.1f, 0.45f, -2.6f), Lamps, 24, "FOUR LAMPS, LOUVRES IN THE BONNET, NO BUMPERS. WEIGHT IS THE ENEMY.", ease: TourEase.Out),
                S(2.5f, V(1.6f, 0.9f, -4.3f), V(-1.4f, 0.8f, -3.3f), Lamps, Bonnet, 48),
            },
            new[]
            {
                S(2.5f, V(3.4f, 0.0f, -2.3f), V(3.0f, -0.1f, -0.5f), FrontWheel, FrontWheel, 40, "BRAKE COOLING SLATS ON EVERY WHEEL. THE BRAKES WILL NEED THEM."),
                L(2.5f, V(2.6f, -0.5f, -2.0f), V(2.6f, -0.5f, 2.0f), Side, 38, ease: TourEase.Linear),
            },
            new[]
            {
                L(2.5f, V(3.8f, 0.0f, 1.8f), V(3.8f, 0.1f, -1.8f), Side, 42, "SKIRTS. FOUR-WHEEL DRIVE: 40% FRONT, 60% REAR, 100% CCCP.", ease: TourEase.Linear),
                L(2.5f, V(2.0f, -0.45f, 0.8f), V(1.6f, -0.45f, -0.4f), V(0.9f, -0.3f, 0), 30),
            },
            new[]
            {
                L(2.5f, V(1.2f, 0.3f, 4.8f), V(0.6f, 0.6f, 3.8f), Wing, 30, "THE WING IS HIGH AND BLACK. THE STAR IS RED. THE SPONSOR IS THE STATE.", ease: TourEase.Out),
                L(2.5f, V(4.0f, 1.0f, 3.5f), V(4.0f, 1.1f, 2.0f), Wing, 36),
            },
            new[]
            {
                Overhead(2f, 60, 48, "NO ROOF RACK, NO SPARE. A SCOOP INSTEAD. IF YOU PUNCTURE, YOU WALK."),
                S(2f, V(1.8f, 2.6f, -1.4f), V(-1.0f, 2.2f, 0.9f), V(0, 1.1f, -0.1f), V(0, 1.1f, -0.1f), 50),
            },
            new[]
            {
                S(3f, V(-1.9f, 0.5f, 4.4f), V(1.4f, 0.4f, 3.6f), V(0, -0.3f, 2.1f), V(0.2f, -0.3f, 2.1f), 44, "FIVE CYLINDERS: AN ODD NUMBER, SO AN ODD EXHAUST. ONE FAT PIPE, FIVE SLITS, A SMALL 5.", TourRev.Blip),
                L(3f, V(0.3f, -0.2f, 3.0f), V(0.2f, -0.25f, 2.6f), V(0, -0.3f, 2.1f), 24),
            },
            SweepScene("FIVE CYLINDERS, A TURBO, NO PLAN. LISTEN TO THAT WARBLE.", 2),
            LiftScene("LIFT OFF: THE WASTEGATE SIGHS, THEN THE PIPE CRACKLES IN FIVES. ANTI-LAG, OR A SMALL WAR.", 1, 1f),
            new[]
            {
                Orbit(3, 125, 170, 6.0f, 0.9f, 40, "VERDICT: NOT RECOMMENDED. BUY IT IMMEDIATELY.", TourRev.Blip, ease: TourEase.Out),
                Orbit(6, 170, 235, 7.0f, 1.6f, 52, specs: true),
            }),
    };
}
