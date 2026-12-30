using System;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The liaison officer's welcome on the Kolkhoz (docs/rallin-lahtomaarays.md: the first rally's opening, after the Hind and the comrade's walk): the owner's text of 2026-12-30, one beat to a screen of
/// typed captions (two lines of at most 42 characters), each with its camera. The track is no longer driven ahead as a tour, so the officer's words are the whole presentation of it: the places first
/// (the statue, the lines, the fields, the dacha with its guests, the church that is a grain store), then the lap from the first bend to the barn. A beat ends on Enter (or A); S skips the briefing.
/// The shots are still: the officer over the comrade's shoulder (so that it is clear who speaks), a point of the map circled from outside, or a spot beside the road at a metre of the lap.
/// </summary>
static class LiaisonSpeech
{
    public enum Where { Officer, Point, Road, BusStop, Mechanic, Booth, Car, Pair, Dosimetrist }

    /// <summary>What the player's car does during a card (the engine starts on its own card and keeps going): Off, Start (the starter, then the engine catches), Idle, Revs (blips with a cloud), Lug (a slow heavy push), Blast (flat out and a lift).</summary>
    public enum CarEngine { Off, Start, Idle, Revs, Lug, Blast, Spool, Surge }

    /// <summary>
    /// Officer: over the comrade's shoulder at the liaison officer. Point: (X, Z) circled from the compass angle Az (degrees, from +X towards +Z; Spin a second), Dist and Height from it, looking LookUp above the ground
    /// there; Push is what Dist closes to by the end of 8 s. Road: beside the lap's metre Metre, Back metres behind it (negative: ahead), Side to its right, Height up, looking Lead ahead, the eye drifting Drift metres a second
    /// along the road. BusStop and Mechanic: like Point, about the bus stop and the sleeping mechanic.
    /// </summary>
    public readonly record struct Shot(Where Where, float X = 0, float Z = 0, int Metre = 0, float Az = 0, float Spin = 0, float Dist = 20, float Push = 1f, float Height = 4, float LookUp = 3,
        float Back = 0, float Side = 0, float Lead = 8, float Drift = 0, float Fov = 50, float Fov1 = float.NaN,
        Vector3 Eye0 = default, Vector3 Eye1 = default, Vector3 Look0 = default, Vector3 Look1 = default, float Dur = 6f, float Shake = 0f);
    /// <summary>Table: the norms table shown over the picture (-1 none; 0 the lap time targets; 1, 2, 3 with the bronze, silver and gold rows lit as they are named; 4 the gulag line under it).</summary>
    /// <summary>
    /// How long a card is held before the next comes by itself: the typing (30 characters a second, as the HUD types it) plus the reading (about 17 characters a second, at least 1.6 s), and more for a card
    /// with a table or the technical data on the screen. The arrows browse; the last card waits for Right.
    /// </summary>
    public static float HoldSec(Beat b)
    {
        int chars = 0;
        foreach (var l in b.Lines) chars += l.Length;
        float sec = chars / 30f + Math.Max(1.6f, chars / 17f);
        if (b.Table >= 0 || b.Specs) sec += 2.5f;
        if (b.Engine is CarEngine.Spool or CarEngine.Surge) sec += 3f;      // (the turbo comes in late at high revs: the engine is held on the limiter for a long while)
        return sec;
    }

    public readonly record struct Beat(string[] Lines, Shot Shot, int Table = -1, CarEngine Engine = CarEngine.Off, bool Specs = false, bool Dosimetrist = false);

    static Shot Officer => new(Where.Officer, Fov: 44);
    static Shot Pt(float x, float z, float az, float dist, float height, float lookUp, float fov, float spin = 0, float push = 1f, float fov1 = float.NaN) =>
        new(Where.Point, X: x, Z: z, Az: az, Spin: spin, Dist: dist, Push: push, Height: height, LookUp: lookUp, Fov: fov, Fov1: fov1);
    static Shot Rd(int metre, float back, float side, float height, float fov, float lead = 8, float drift = 0) =>
        new(Where.Road, Metre: metre, Back: back, Side: side, Height: height, Fov: fov, Lead: lead, Drift: drift);
    static Shot Bus(float az, float dist, float height, float lookUp, float fov, float spin = 0) => new(Where.BusStop, Az: az, Dist: dist, Height: height, LookUp: lookUp, Fov: fov, Spin: spin);
    /// <summary>A shot of the player's car, in the car's own frame (x right, y up, z back, the nose at -2: the car tour's): the lens and the point looked at move from the first pair to the second in Dur seconds.</summary>
    static Shot Car(Vector3 eye0, Vector3 eye1, Vector3 look0, Vector3 look1, float fov, float dur = 6f, float shake = 0f) =>
        new(Where.Car, Fov: fov, Eye0: eye0, Eye1: eye1, Look0: look0, Look1: look1, Dur: dur, Shake: shake);
    /// <summary>The closing card's shot where there is no officer to show (a car INFO on another track): the car from the front, wide.</summary>
    public static readonly Shot CarClosing = Car(new(3.8f, 1.2f, -6.2f), new(3.2f, 1.1f, -5.2f), new(0, 0.5f, -0.8f), new(0, 0.5f, -0.8f), 42);
    static Vector3 V(float x, float y, float z) => new(x, y, z);
    /// <summary>The duck hunters' rowing boat and the duck together, from their live places: circled from the compass angle Az (Spin a second), Height up, far enough off to keep both in the frame.</summary>
    static Shot Pair(float az, float height, float fov, float spin = 0) => new(Where.Pair, Az: az, Spin: spin, Height: height, Fov: fov);
    static Shot Booth(float az, float dist, float height, float lookUp, float fov, float spin = 0) => new(Where.Booth, Az: az, Dist: dist, Height: height, LookUp: lookUp, Fov: fov, Spin: spin);
    /// <summary>The zone checkpoint's dosimetrist (Atomgrad-4's figure at the line), circled like a Point.</summary>
    static Shot Dose(float az, float dist, float height, float lookUp, float fov, float spin = 0) => new(Where.Dosimetrist, Az: az, Dist: dist, Height: height, LookUp: lookUp, Fov: fov, Spin: spin);
    static Shot Mech(float az, float dist, float height, float lookUp, float fov, float spin = 0) => new(Where.Mechanic, Az: az, Dist: dist, Height: height, LookUp: lookUp, Fov: fov, Spin: spin);

    static readonly Beat[] DieselBeats =
    {
        // The places
        new(new[] { "COMRADE {NAME}.", "THIS IS KOLKHOZ NO.3: ILYICH´S LAMP." }, Officer),
        new(new[] { "IT IS NAMED IN HONOUR OF COMRADE", "VLADIMIR ILYICH LENIN." }, Pt(61, 163, 100, 17, 1.8f, 5f, 46, push: 0.95f, fov1: 38)),
        new(new[] { "HERE WE HAVE ELECTRICITY IN ABUNDANCE." }, Pt(144, 53, 60, 15, 5f, 4f, 40, spin: 3)),
        new(new[] { "THE NIGHTS ARE LIT, AND THE FIELD WORK", "GOES ON AROUND THE CLOCK." }, Pt(190, 130, 30, 50, 38f, 0f, 60, spin: -8)),
        new(new[] { "THE PARTY DACHA IS OUR REGION´S JEWEL.", "OUR HARVESTS PAID FOR IT." }, Pt(220, 176, 100, 42, 16f, 3f, 50, spin: -9)),
        new(new[] { "FRIENDLY GUESTS FROM NEIGHBOURING", "STATES ARE VISITING IT RIGHT NOW." }, Pt(248.5f, 194, 0, 16, 3.5f, 1.5f, 44, spin: 4)),
        new(new[] { "SO LET YOUR DRIVING SHOW THE", "SUPERIORITY OF OUR SYSTEM." }, Pair(40, 5.5f, 48, 2)),
        new(new[] { "THE CHURCH IN THE VILLAGE", "IS NOT A CHURCH. IT IS A GRAIN STORE." }, Pt(57, 192, 20, 38, 6f, 6f, 46, spin: 7, push: 0.9f)),
        new(new[] { "IT IS BEST TO REMEMBER THAT CORRECTLY." }, Pt(57, 192, 120, 17, 2.5f, 7f, 40, spin: 4)),
        // The lap
        new(new[] { "THE TRACK STARTS WITH A MAIN STRAIGHT", "AND ENDS IN A FAST RIGHT BEND." }, Rd(120, 14, 11, 6f, 58, 24)),
        new(new[] { "BEFORE THE HILL STANDS THE GAI POST.", "THE SPEED LIMIT THERE IS 90 KM/H." }, Booth(200, 13, 2.6f, 1.8f, 48, spin: 2)),
        new(new[] { "SPEED PAST ITS RADAR, AND COMRADE", "KOZLIK THE TRAFFIC BEAR GIVES CHASE." }, Rd(165, 22, -6, 2.6f, 44, 25)),
        new(new[] { "THE BEND LEADS UP TO A HILL. WE EXPECT", "THE CAR TO FLY TO THE RIVER ITSELF." }, Rd(255, 0, 23, 9f, 56, 12)),
        new(new[] { "CROSS THE RIVER ON ITS LEFT SIDE.", "THAT SIDE HAS THE SHALLOWS." }, Rd(385, -14, -14, 7f, 62, 0)),
        new(new[] { "THE RIGHT BEND AFTER THE RIVER IS MUD,", "SO TAKE IT AT SPEED." }, Rd(440, 14, 12, 6f, 58, 6)),
        new(new[] { "THE NEXT BEND, A LEFT, IS A FINE PLACE", "TO PRACTISE THE CLUTCH KICK." }, Rd(525, 17, 12, 10f, 56, 6)),
        new(new[] { "THE RIGHT AFTER IT IS FOR THE", "SCANDINAVIAN FLICK." }, Rd(650, 13, -7, 5f, 65, 8)),
        new(new[] { "THE GRAIN STORE HAIRPIN NEEDS THE", "HANDBRAKE TO FOLD THE CAR INTO IT." }, Rd(790, -16, 24, 17f, 55, 0)),
        new(new[] { "THEN THE VILLAGE STRAIGHT. THE LOCAL", "MECHANIC SLEEPS AT THE BUS STOP." }, Bus(160, 15, 3f, 2f, 46, spin: 3)),
        new(new[] { "HONK THE HORN TO WAKE HIM,", "IF THE CAR NEEDS REPAIRS." }, Mech(120, 8, 1.8f, 2.2f, 38, spin: 2)),
        new(new[] { "ONE MORE BEND, RIGHT, INTO THE BARN.", "DO NOT RUN IT WIDE." }, Rd(960, 16, 16, 18f, 54, 20)),
        // The norms (the telegram's small print, now said aloud)
        new(new[] { "I WILL GIVE YOU LAP TIME TARGETS,", "AND YOU WILL BEAT THEM." }, Officer, 0),
        new(new[] { "EACH TARGET GIVES YOU FIVE LAPS.", "SAVED LAPS ARE KEPT, UP TO TEN." }, Pt(276.4f, 252.5f, 150, 22, 5f, 5f, 46, spin: 5), 0),
        new(new[] { "A LAP THAT MISSES THE TARGET IS LOST." }, Pt(276.4f, 252.5f, 260, 14, 2.5f, 4f, 40, spin: -6, push: 0.9f), 0),
        new(new[] { "A DESTROYED CAR COSTS TWO LAPS,", "A SEIZED ENGINE COSTS ONE." }, Pt(70, 265, 40, 9, 2.5f, 2f, 44, spin: 6), 0),
        new(new[] { "A RESTART, OR A TOW WITH AN EMPTY TANK,", "COSTS ONE LAP EACH." }, Pt(62.7f, 269.7f, 200, 22, 3f, 7f, 52, spin: 4, push: 0.92f), 0),
        new(new[] { "BRONZE FOR AN HONEST TRIER." }, Officer, 1),
        new(new[] { "BEAT THE BRONZE TIME IN ONE LAP,", "AND THE TARGETS BEFORE IT ARE SKIPPED." }, Pt(197, 177, 60, 24, 6f, 1f, 50, spin: 6), 1),
        new(new[] { "IT OPENS THE NEXT TRACK", "FOR STAKHANOV LAPS." }, Pt(197, 177, 140, 14, 3f, 1f, 44, spin: -6), 1),
        new(new[] { "SILVER FOR A GOOD COMRADE." }, Officer, 2),
        new(new[] { "WITH THE BRONZE WON, ONE LAP UNDER", "THE SILVER TIME SKIPS THE TARGETS TOO." }, Pt(73.5f, 125, 0, 16, 3f, 1.5f, 46, spin: 5), 2),
        new(new[] { "IT OPENS THE NEXT TRACK", "FOR THE SOCIALIST RALLY." }, Pt(161, 33, 240, 30, 6f, 8f, 52, spin: 5), 2),
        new(new[] { "GOLD FOR A TRUE HERO OF THE STATE." }, Officer, 3),
        new(new[] { "FROM SILVER ON, NO MORE SHORTCUTS:", "BEAT EVERY TARGET, ONE LAP AT A TIME." }, Pt(153, 38, 60, 22, 2.5f, 9f, 52, spin: -4), 3),
        new(new[] { "GOLD OPENS POLIGON 17." }, Pt(276.4f, 252.5f, 30, 45, 12f, 3f, 56, spin: 4), 3),
        new(new[] { "OUT OF LAPS WITH NOT EVEN A BRONZE?", "THEN THE GULAG IS WAITING." }, Officer, 4),
        // The car (the Diesel: the rally's first start is always on it)
        new(new[] { "THE MINISTRY HAS PROVIDED YOUR FIRST", "RALLY CAR, WITH A DIESEL ENGINE." }, Car(V(-3.4f, 1.5f, -6.8f), V(-2.4f, 1.2f, -5.8f), V(0, 0.3f, -1f), V(0, 0.3f, -1f), 42), -1, CarEngine.Off),
        new(new[] { "A CAR SO FAST THAT THE SMOKE", "WILL ARRIVE FIRST." }, Car(V(2.8f, 0.8f, -5.8f), V(1.8f, 0.6f, -4.6f), V(0, 0.3f, -1.2f), V(0, 0.3f, -1.2f), 40), -1, CarEngine.Off),
        new(new[] { "IN ARMY GREEN PAINT,", "WITH POLISHED BUMPERS." }, Car(V(1.6f, 0.9f, -4.2f), V(-1.2f, 0.7f, -3.2f), V(0, 0.3f, -1.2f), V(0, -0.05f, -2.05f), 48), -1, CarEngine.Start),
        new(new[] { "YOU CANNOT SEE INSIDE THE CAR." }, Car(V(-3f, 0.9f, 0.8f), V(-2.2f, 0.8f, -0.2f), V(-0.4f, 0.7f, -0.1f), V(-0.4f, 0.7f, -0.1f), 34, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "ENGINEERS SAID THAT IT IS CHEAPER AND", "FASTER TO BUILD THAT WAY." }, Car(V(0f, 1.2f, -3.8f), V(0.3f, 1.1f, -2.8f), V(0f, 0.8f, -0.3f), V(0f, 0.8f, -0.3f), 34, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "FOUR CYLINDERS, A FOUR-SPEED MANUAL", "AND REAR-WHEEL DRIVE." }, Car(V(4f, -0.3f, -3f), V(4f, -0.3f, 3f), V(0.9f, 0f, 0f), V(0.9f, 0f, 0f), 36, 8f, 0.012f), -1, CarEngine.Idle),
        new(new[] { "ONE PIPE, BUT A LOT OF BLACK SMOKE.", "ECONOMICAL AND ECOLOGICAL." }, Car(V(1.6f, 0.0f, 4.6f), V(0.9f, -0.1f, 3.6f), V(0.35f, -0.25f, 2.3f), V(0.35f, -0.25f, 2.3f), 34, 8f, 0.01f), -1, CarEngine.Revs),
        new(new[] { "NO WING. AERODYNAMICS NEED SPEED,", "AND THIS CAR DOES NOT HAVE ANY." }, Car(V(3.2f, 0.6f, 5f), V(3f, 0.6f, 3.2f), V(0, 0.4f, 1.7f), V(0, 0.4f, 1.7f), 42, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "200 NM LOW DOWN. IT DOES NOT REV.", "IT PUSHES." }, Car(V(4f, -0.3f, 3f), V(4f, -0.3f, -3f), V(0.9f, 0f, 0f), V(0.9f, 0f, 0f), 36, 8f, 0.012f), -1, CarEngine.Lug),
        new(new[] { "A KNOCK, A GRUNT, A FRESH CLOUD." }, Car(V(3.4f, 1.3f, 6.8f), V(2.6f, 1.2f, 5.8f), V(0.2f, 0.2f, 2.6f), V(0.2f, 0.2f, 2.6f), 42, 8f, 0.02f), -1, CarEngine.Blast, true),
        new(new[] { "NOW, COMRADE, THE LAP IS YOURS." }, Officer, -1, CarEngine.Idle, true),
    };

    // The PETROL's car part (owner's texts, 2026-12-30): the same eleven places as the diesel's, with its own cards; the film itself is always the diesel's (Use below)
    static readonly Beat[] PetrolCarBeats =
    {
        new(new[] { "YOU HAVE PROVEN YOURSELF WORTHY OF", "THE FACTORY CAR FROM TOLYATTI: THE PETROL." }, Car(V(-3.4f, 1.5f, -6.8f), V(-2.4f, 1.2f, -5.8f), V(0, 0.3f, -1f), V(0, 0.3f, -1f), 42), -1, CarEngine.Off),
        new(new[] { "NOT SLOW, BUT DEFINITELY NOT THE FASTEST.", "ABOVE ALL: SENSIBLE." }, Car(V(5.2f, 0.9f, -4.8f), V(5.2f, 0.9f, -1.2f), V(0, 0.5f, 0), V(0, 0.5f, 0), 38, 8f, 0.008f), -1, CarEngine.Off),
        new(new[] { "STEEL WHEELS WITH VENTS, DRILLED BY HAND.", "YOU CAN SEE WHICH HAND." }, Car(V(2.6f, 0.2f, -2.8f), V(2.0f, 0.1f, -2.0f), V(0.9f, 0f, -1.35f), V(0.9f, 0f, -1.35f), 40), -1, CarEngine.Start),
        new(new[] { "IN FRESH YELLOW PAINT,", "THE WAY THE ITALIANS LIKE IT." }, Car(V(6.4f, 1.6f, -6.4f), V(6.8f, 1.8f, 6.0f), V(0, 0.6f, 0), V(0, 0.6f, 0), 46, 8f, 0.004f), -1, CarEngine.Idle),
        new(new[] { "ENGINEERS SAID THAT THE COLOR GIVES", "AT LEAST 20 % MORE POWER." }, Car(V(-2.2f, 0.35f, -5.2f), V(-1.5f, 0.4f, -4.3f), V(0, 0.6f, -1.5f), V(0, 0.6f, -1.5f), 38, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "FOUR CYLINDERS, UPGRADED FIVE-SPEED MANUAL", "AND REAR-WHEEL DRIVE." }, Car(V(4f, -0.3f, -3f), V(4f, -0.3f, 3f), V(0.9f, 0f, 0f), V(0.9f, 0f, 0f), 36, 8f, 0.012f), -1, CarEngine.Idle),
        new(new[] { "200 NM OF THE FACTORY ENGINE.", "A REAL ENGINE. LISTEN TO IT SING." }, Car(V(1.6f, 0.0f, 4.6f), V(0.9f, -0.1f, 3.6f), V(0.35f, -0.25f, 2.3f), V(0.35f, -0.25f, 2.3f), 34, 8f, 0.01f), -1, CarEngine.Revs),
        new(new[] { "A WING MAINLY FOR BIRDS TO SIT ON." }, Car(V(3.2f, 0.6f, 5f), V(3f, 0.6f, 3.2f), V(0, 0.4f, 1.7f), V(0, 0.4f, 1.7f), 42, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "ROOF RACK AND A SPARE WHEEL.", "IN CASE THE ROAD NEVER ARRIVES." }, Car(V(1.4f, 4.4f, -1.2f), V(0.8f, 4.2f, 0.8f), V(0, 1.5f, 0), V(0, 1.5f, 0), 46, 8f, 0.004f), -1, CarEngine.Idle),
        new(new[] { "LIFT, AND IT POPS.", "THE FACTORY SAYS THAT IS NORMAL." }, Car(V(3.4f, 1.3f, 6.8f), V(2.6f, 1.2f, 5.8f), V(0.2f, 0.2f, 2.6f), V(0.2f, 0.2f, 2.6f), 42, 8f, 0.02f), -1, CarEngine.Blast, true),
        new(new[] { "THE REFERENCE. EVERYTHING ELSE", "IS AN OPINION. NOW, THE LAP IS YOURS." }, Officer, -1, CarEngine.Idle, true),
    };

    // The ROCKET's (the JET FUEL's) car part, the owner's texts of 2026-12-30: the same eleven places. The torque figures in card 7 are checked against the technical data by a test.
    static readonly Beat[] RocketCarBeats =
    {
        new(new[] { "FEEL YOU CAN FLY? MEET THE JET FUEL.", "LIGHT AS A FEATHER." }, Car(V(-3.4f, 1.5f, -6.8f), V(-2.4f, 1.2f, -5.8f), V(0, 0.3f, -1f), V(0, 0.3f, -1f), 42), -1, CarEngine.Off),
        new(new[] { "THE AIRBASE IS MISSING A TURBO.", "THIS HAS A TURBO. ENOUGH SAID." }, Car(V(5.2f, 0.9f, -4.8f), V(5.2f, 0.9f, -1.2f), V(0, 0.5f, 0), V(0, 0.5f, 0), 38, 8f, 0.008f), -1, CarEngine.Off),
        new(new[] { "NO BUMPERS. THEY WERE REMOVED FOR WEIGHT,", "BY HAND, ONE EVENING." }, Car(V(1.2f, 0.1f, -4.2f), V(0.6f, 0.1f, -3.2f), V(0, 0.1f, -2f), V(0, 0.1f, -2f), 34), -1, CarEngine.Start),
        new(new[] { "THE SPARE WHEEL HAD A BETTER LAWYER", "THAN THE BUMPERS." }, Car(V(1.4f, 4.4f, -1.2f), V(0.8f, 4.2f, 0.8f), V(0, 1.5f, 0), V(0, 1.5f, 0), 46, 8f, 0.004f), -1, CarEngine.Idle),
        new(new[] { "THE TURBO CAME FROM A JET.", "THIS PRETTY MUCH FLIES NOW." }, Car(V(-2.2f, 0.35f, -5.2f), V(-1.5f, 0.4f, -4.3f), V(0, 0.6f, -1.5f), V(0, 0.6f, -1.5f), 38, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "FOUR CYLINDERS, FIVE-SPEED MANUAL,", "REAR-WHEEL DRIVE AND ONE STOLEN TURBO." }, Car(V(4f, -0.3f, -3f), V(4f, -0.3f, 3f), V(0.9f, 0f, 0f), V(0.9f, 0f, 0f), 36, 8f, 0.012f), -1, CarEngine.Idle),
        new(new[] { "230 NM, 300 NM ON TURBO. HEAR THE WHISTLE?", "THAT IS THE AIRBASE CALLING." }, Car(V(1.6f, 0.0f, 4.6f), V(0.9f, -0.1f, 3.6f), V(0.35f, -0.25f, 2.3f), V(0.35f, -0.25f, 2.3f), 34, 8f, 0.01f), -1, CarEngine.Spool),
        new(new[] { "A WING TO KEEP THIS ON THE GROUND", "INSTEAD OF IN THE AIR." }, Car(V(3.2f, 0.6f, 5f), V(3f, 0.6f, 3.2f), V(0, 0.4f, 1.7f), V(0, 0.4f, 1.7f), 42, 8f, 0.008f), -1, CarEngine.Idle),
        new(new[] { "FOUR PIPES, TWO ON EACH SIDE.", "THE AIRBASE CALLS THEM EXHAUSTS." }, Car(V(-1.8f, 0.1f, 4.8f), V(-1.1f, 0f, 3.8f), V(-0.4f, -0.2f, 2.3f), V(-0.4f, -0.2f, 2.3f), 34, 8f, 0.01f), -1, CarEngine.Idle),
        new(new[] { "LIFT OFF: THE BLOW-OFF, THEN THE BANGS." }, Car(V(3.4f, 1.3f, 6.8f), V(2.6f, 1.2f, 5.8f), V(0.2f, 0.2f, 2.6f), V(0.2f, 0.2f, 2.6f), 42, 8f, 0.02f), -1, CarEngine.Surge, true),
        new(new[] { "FAST IN A STRAIGHT LINE. THE CORNERS", "ARE A MATTER OF FAITH. THE LAP IS YOURS." }, Officer, -1, CarEngine.Idle, true),
    };

    static readonly Beat[] RocketBeats = BuildBeats(RocketCarBeats);

    // The SPUTNIK's car part, the owner's texts of 2026-12-30: the same eleven places (the shots are the Jet fuel's, the car is the same body; the roof has a scoop and no rack).
    static readonly Beat[] SputnikCarBeats =
    {
        new(new[] { "BUILT IN A SHED BY MEN WHO HAD NEVER", "HEARD OF A SPEED LIMIT." }, RocketCarBeats[0].Shot, -1, CarEngine.Off),
        new(new[] { "THIS IS THE SPUTNIK. SO FAST THAT", "NO PAINT OTHER THAN WHITE STICKS." }, RocketCarBeats[1].Shot, -1, CarEngine.Off),
        new(new[] { "FOUR LAMPS, LOUVRES IN THE BONNET,", "NO BUMPERS. WEIGHT IS THE ENEMY." }, RocketCarBeats[2].Shot, -1, CarEngine.Start),
        new(new[] { "BRAKE COOLING SLATS ON EVERY WHEEL.", "THE BRAKES WILL NEED THEM." }, Car(V(3.4f, 0.0f, -2.3f), V(3.0f, -0.1f, -0.5f), V(0.9f, -0.5f, -1.6f), V(0.9f, -0.5f, -1.6f), 40, 8f, 0.006f), -1, CarEngine.Idle),
        new(new[] { "SKIRTS. FOUR-WHEEL DRIVE:", "40% FRONT, 60% REAR, 100% CCCP." }, Car(V(3.8f, 0.0f, 1.8f), V(3.8f, 0.1f, -1.8f), V(0.9f, -0.3f, 0f), V(0.9f, -0.3f, 0f), 42, 8f, 0.006f), -1, CarEngine.Idle),
        new(new[] { "FIVE CYLINDERS: AN ODD NUMBER,", "SO AN ODD EXHAUST. FIVE-SPEED MANUAL." }, RocketCarBeats[5].Shot, -1, CarEngine.Idle),
        new(new[] { "FIVE CYLINDERS AND A TURBO.", "LISTEN TO THAT WARBLE." }, RocketCarBeats[6].Shot, -1, CarEngine.Spool),
        new(new[] { "THE WING IS HIGH AND BLACK.", "THE STAR IS RED. THE SPONSOR IS THE STATE." }, RocketCarBeats[7].Shot, -1, CarEngine.Idle),
        new(new[] { "NO ROOF RACK, NO SPARE. A SCOOP INSTEAD.", "IF YOU PUNCTURE, YOU WALK." }, RocketCarBeats[3].Shot, -1, CarEngine.Idle),
        new(new[] { "LIFT OFF: THE WASTEGATE SIGHS, THEN", "THE PIPE CRACKLES IN FIVES." }, RocketCarBeats[9].Shot, -1, CarEngine.Surge, true),
        new(new[] { "NOT RECOMMENDED. BUY IT IMMEDIATELY.", "THE WILDEST CAR IN THE KOLKHOZ. GO." }, Officer, -1, CarEngine.Idle, true),
    };

    static readonly Beat[] SputnikBeats = BuildBeats(SputnikCarBeats);

    static readonly Beat[] PetrolBeats = BuildBeats(PetrolCarBeats);
    static Beat[] BuildBeats(Beat[] carBeats)
    {
        int first = -1;
        for (int i = 0; i < DieselBeats.Length; i++) if (DieselBeats[i].Shot.Where == Where.Car) { first = i; break; }
        var all = new Beat[first + carBeats.Length];
        Array.Copy(DieselBeats, all, first);      // (the speech before the car: never played in the petrol's INFO, which plays CarRange only)
        Array.Copy(carBeats, 0, all, first, carBeats.Length);
        return all;
    }

    // Atomgrad-4's opening speech, the owner's texts of 2026-12-31 (the track part only: the car and the norms were told at the Kolkhoz). The officer tells the lap, the dosimetrist the dose.
    static readonly Beat[] AtomgradBeats =
    {
        new(new[] { "COMRADE {NAME}. WELCOME TO ATOMGRAD-4.", "EVERYTHING HERE IS UNDER CONTROL." }, Officer),
        new(new[] { "THE ZONE STARTS AT THIS CHECKPOINT.", "THE LAP STARTS AND ENDS HERE." }, Pt(62, 299, 250, 11, 3.5f, 2.5f, 46, spin: 3)),
        new(new[] { "THE LEVEL CROSSING. A GOODS TRAIN USES IT.", "THE TRAIN HAS RIGHT OF WAY. ALWAYS." }, Rd(55, 15, 9, 4.5f, 54, 14, 1)),
        new(new[] { "THE RED FOREST: SAND, MUD, RUSTY PINES.", "RED BECAUSE OF AUTUMN. ONLY AUTUMN." }, Pt(228, 232, 225, 50, 20f, 2f, 56, spin: 5)),
        new(new[] { "THE VEHICLE GRAVEYARD. ALL OF THESE ARE", "OFFICIALLY STILL IN SERVICE." }, Pt(303, 175, 200, 32, 7f, 2.5f, 50, spin: -4)),
        new(new[] { "THE POWER PLANT. THE TURBINE HALL GIVES", "THE ROAD A CHICANE. KEEP YOUR LINE." }, Pt(205, 90, 200, 62, 12f, 7f, 54, spin: 3)),
        new(new[] { "BLOCK 4, UNDER ITS CONCRETE SHELL.", "THE REACTOR IS FINE. THE PLAN IS FINE." }, Pt(233, 118, 300, 70, 22f, 14f, 50, spin: 3)),
        new(new[] { "THE COOLING CHANNEL STRAIGHT: FLAT OUT.", "THE PUDDLES ARE DEEPER THAN THEY LOOK." }, Rd(500, 24, 9, 5f, 56, 14, 1)),
        new(new[] { "THE GAI POST: 90 KM/H, NO MORE.", "KOZLIK THE BEAR GIVES CHASE IN A GAS MASK." }, Booth(120, 14, 3f, 1.8f, 48, spin: 2)),
        new(new[] { "THE TOWN. SQUARE CORNERS, TIGHT AND WET.", "OVERTAKE THE MIXERS ON THE LEFT." }, Rd(690, 16, 11, 9f, 58, 14, 1)),
        new(new[] { "THE FERRIS WHEEL IS READY AND IT TURNS.", "THE OPENING CEREMONY IS ALWAYS NEXT WEEK." }, Pt(86, 150, 90, 34, 14f, 12f, 52, spin: 4)),
        new(new[] { "THE BIRCH AVENUE. A BUS STOP, A BUS,", "A MECHANIC. HONK IF THE CAR IS BROKEN." }, Bus(160, 14, 3f, 2f, 46, spin: 3)),
        new(new[] { "THE DOSE METER IS BESIDE THE SPEEDOMETER.", "AT 20 MSV YOU ARE TOO HOT TO RACE." }, Dose(200, 4.2f, 1.9f, 1.7f, 46, spin: 3), Dosimetrist: true),
        new(new[] { "OFF THE ROAD THE DOSE IS TRIPLE.", "THE RED FOREST AND BLOCK 4 ARE HOTTER." }, Pt(228, 232, 90, 38, 6f, 3f, 50, spin: -5), Dosimetrist: true),
        new(new[] { "DRIVE THROUGH THE WASH BEFORE THE LINE.", "THE DOSE GOES TO ZERO. THE WATER IS COLD." }, Pt(68, 231, 0, 24, 6f, 2.5f, 50, spin: 5), Dosimetrist: true),
        new(new[] { "OVER THE LIMIT, I STOP YOU AT THE LINE.", "TEN SECONDS. I MEASURE, I NOD, YOU GO." }, Dose(300, 6f, 2.2f, 1.6f, 40, spin: -3), Dosimetrist: true),
        new(new[] { "NOW, COMRADE, THE LAP IS YOURS.", "THE REACTOR IS FINE. GO." }, Officer),
    };

    /// <summary>For tests: Atomgrad-4's speech.</summary>
    public static Beat[] AtomgradSpeech => AtomgradBeats;

    /// <summary>The speech in use: the diesel's whole film (the default), or the petrol's car part behind the same first cards. Set by the car INFO; the film uses the diesel's.</summary>
    public static Beat[] Beats { get; private set; } = DieselBeats;
    /// <summary>The speech of a track's opening film (the Kolkhoz: the whole diesel film; Atomgrad-4: its own, with no car).</summary>
    public static void UseTrack(string trackId) => Beats = trackId == "atomgrad" ? AtomgradBeats : DieselBeats;
    public static void Use(FuelGrade fuel) => Beats = fuel == FuelGrade.Petrol ? PetrolBeats : fuel == FuelGrade.Rocket ? RocketBeats : fuel == FuelGrade.Sputnik ? SputnikBeats : DieselBeats;
    /// <summary>The fuels whose INFO is this speech's car part.</summary>
    public static bool HasCarSpeech(FuelGrade fuel) => true;

    /// <summary>A beat's caption as one line of text (the HUD breaks it in two at the middle).</summary>
    /// <summary>The cards that show the car (first and last index): the DIESEL INFO plays this part of the speech by itself, in the title's world.</summary>
    public static (int First, int Last) CarRange()
    {
        if (ReferenceEquals(Beats, AtomgradBeats)) return (Beats.Length, Beats.Length - 1);      // (no car in it: an empty range)
        int first = -1, last = -1;
        for (int i = 0; i < Beats.Length; i++)
            if (Beats[i].Shot.Where == Where.Car) { if (first < 0) first = i; last = i; }
        if (!ReferenceEquals(Beats, DieselBeats)) last = Beats.Length - 1;      // (the petrol's and the rocket's INFO ends on its own officer card, which carries the verdict; the diesel's film closes with its closing card)
        return (first, last);
    }

    public static string Caption(Beat b, string name) => string.Join(" ", b.Lines).Replace("{NAME}", name);
}
