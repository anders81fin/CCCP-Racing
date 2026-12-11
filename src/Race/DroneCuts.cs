using System;

namespace CCCPRacing.Race;

/// <summary>
/// One cut of a track tour's flight (RaceScene.DroneTour.cs): from film second From to To the camera stands where this says, in place of the baked drone path (which still gives the SUBJECT: the point the
/// flight looks at, as it moves through the world). The eye is Dist metres from the subject at the compass angle Az degrees away from where the baked drone was at the cut's start (Spin degrees a second
/// more as it goes: an orbit) and Height metres above the ground; Push is what Dist grows to by the end (0.7: a push-in). Follow: the eye moves with the subject (a tracking shot). Hold: the eye stands
/// where it was at the cut's start and the subject goes past it (a locked-off shot: the picture pans). Fov, to Fov1 when that is set (a slow zoom). LookUp: metres above the subject's own height that the lens aims.
/// Made 2026-12-10 for the owner's order that the tours are less sleepy and more cinematic (the car tours had the same).
/// </summary>
sealed record DroneCut(float From, float To, bool Hold, float Az, float Dist, float Height, float Fov, float Spin = 0f, float Push = 1f, float Fov1 = float.NaN, float LookUp = 1f, DroneFocus Focus = DroneFocus.Path, float PX = 0f, float PZ = 0f);

/// <summary>What a cut looks at: the baked path's target, or (Kolkhoz) the pond, the rowboat and the duck together, the duck alone, from their live places. Point: a fixed spot of the map (PX, PZ; its Az is then the compass angle itself, 0 = the eye east of it). PathAlong: the baked path's target as Path, the Az counted from the way it is moving (0: the eye stands ahead of it and looks BACK against the travel - avoid; 180: behind, looking the way it goes; +-90: beside); on a road that keeps the eye on the road. Robot: the survey robot of Atomgrad (Az absolute). PathAbs: the baked path's target as Path, but the Az is the compass angle itself (the eye stays on one side of the road whatever way the drone flew: the outside of the loop, looking in). Live-focus and Point cuts are always tracking shots.</summary>
enum DroneFocus { Path, Pond, Pair, Duck, Point, PathAbs, Robot, PathAlong }

static class DroneCuts
{
    public static DroneCut[] For(string track) => track switch { "ilyich" => Kolkhoz, "atomgrad" => Atomgrad, "siberia" => Siberia, "bonus" => Bonus, _ => null };

    static DroneCut Follow(float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float fov1 = float.NaN, float lookUp = 1f)
        => new(from, to, false, az, dist, height, fov, spin, push, fov1, lookUp);
    static DroneCut Spot(float x, float z, float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float fov1 = float.NaN, float lookUp = 3f)
        => new(from, to, false, az, dist, height, fov, spin, push, fov1, lookUp, DroneFocus.Point, x, z);
    static DroneCut Out(float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float fov1 = float.NaN, float lookUp = 1f, bool hold = false)
        => new(from, to, hold, az, dist, height, fov, spin, push, fov1, lookUp, DroneFocus.PathAbs);
    static DroneCut Along(float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float fov1 = float.NaN, float lookUp = 1f, bool hold = false)
        => new(from, to, hold, az, dist, height, fov, spin, push, fov1, lookUp, DroneFocus.PathAlong);
    static DroneCut OnRobot(float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float lookUp = 0.9f)
        => new(from, to, false, az, dist, height, fov, spin, push, float.NaN, lookUp, DroneFocus.Robot);
    static DroneCut On(DroneFocus focus, float from, float to, float az, float dist, float height, float fov, float spin = 0f, float push = 1f, float fov1 = float.NaN, float lookUp = 0f)
        => new(from, to, false, az, dist, height, fov, spin, push, fov1, lookUp, focus);
    static DroneCut Hold(float from, float to, float az, float dist, float height, float fov, float fov1 = float.NaN, float lookUp = 1f)
        => new(from, to, true, az, dist, height, fov, 0f, 1f, fov1, lookUp);

    // The Kolkhoz flight (90 s): the statue, the lamp-lit fields, the barns, the pond and the dacha, the way home. About one cut in five seconds, no two alike in a row: low locked-off shots, tracking from the
    // side, orbits, a high pull-back, long lenses. The captions and the light run on as before (they are on film time).
    // The Poligon flight (89 s): the camp with its kitchen, its three Hinds and the Buk battery, the east ridge, the old fields, the tanks, the crossing, the maintenance hall, the service, home. The camp is full of tents,
    // trucks and helicopters (up to 6 m): the eye stays above 10 m inside its fence.
    static readonly DroneCut[] Bonus =
    {
        Spot(136, 104, 0, 4.5f, 220, 72, 32, 54, spin: 5, lookUp: 0),               // the whole camp from high up
        Along(4.5f, 9.5f, 120, 22, 16, 46),                                        // alongside over the camp's service road: the kitchen
        Spot(136, 104, 9.5f, 15, 100, 56, 20, 52, spin: 6, lookUp: 3),             // the three helipads and their Hinds
        Along(15, 17.15f, 180, 20, 14, 46),                                        // behind, leaving the camp
        Spot(281, 155, 17.15f, 23, 200, 36, 9, 46, push: 0.9f, lookUp: 5),         // the Buk battery against the sky
        Along(23, 28, 100, 26, 16, 46, spin: 6),                                   // the east ridge, circling
        Along(28, 34.7f, 165, 30, 12, 40),                                           // along the gravel, looking the way it runs
        Spot(210, 212, 34.7f, 40.7f, 300, 52, 20, 50, spin: -6, lookUp: 2),        // the retired fields and the ruined barn
        Spot(97, 290, 40.7f, 47, 300, 38, 9, 44, lookUp: 2),                       // the tanks practising across the road
        Along(47, 53.7f, 90, 22, 14, 44),                                          // alongside on the way to the crossing
        Spot(65, 205, 53.7f, 59, 60, 36, 12, 48, spin: 5, lookUp: 2),              // the tank crossing
        Spot(144, 210, 59, 65, 20, 40, 16, 50, spin: 8, lookUp: 5),                // the maintenance hall
        Along(65, 71, 200, 26, 14, 46),                                            // behind, up to the service
        Spot(122, 140, 71, 77, 280, 30, 12, 46, lookUp: 2),                        // the service and the depot
        Along(77, 82.2f, 170, 28, 16, 42),                                           // from behind, home
        Along(82.2f, 89.3f, 120, 24, 18, 46, spin: -6),                            // over the camp's gate, the lap about to start
    };

    // The Siberia flight (79 s): the camp, the column's march to the start, the straight, the sawyers, the radar, the airbase and the MiK's take-off, the west leg, the camp again. The taiga is dense: the eye stays
    // high (14 m and more) except on the road itself (ahead of or behind the flight: Along), which is cleared; the landmarks are fixed spots.
    static readonly DroneCut[] Siberia =
    {
        Spot(110, 214, 0, 4.5f, 30, 48, 22, 52, spin: 6, lookUp: 2),                // the camp and its gate from high up
        Along(4.5f, 9, 180, 18, 14, 46),                                           // behind the volunteers' column as it marches off
        Along(9, 14, 165, 26, 14, 44),                                               // behind the column, looking the way it marches
        Spot(115, 296, 14, 19.9f, 200, 40, 16, 46, spin: -6, lookUp: 4),           // the start gate and the billboard
        Along(19.9f, 26.9f, 110, 22, 14, 44),                                      // alongside on the straight
        Along(26.9f, 29.9f, 180, 34, 16, 34, hold: true),                            // a long lens down the road, the way the road runs
        Along(29.9f, 35.3f, 90, 26, 18, 48, spin: 6),                              // the sawyers' bend, circling
        Along(35.3f, 42.2f, 160, 28, 16, 46),                                        // the climb, from behind and above, looking uphill
        Spot(270, 156, 42.2f, 48, 180, 50, 24, 50, push: 0.9f, lookUp: 10),         // the radar
        Along(48, 54.4f, 150, 34, 22, 50, spin: -5),                               // watched from the air: high over the road
        Spot(160, 18, 54.4f, 60, 90, 56, 22, 56, lookUp: 4),                       // the airbase: the hangars, the windsock, the barracks
        Along(60, 63, 90, 24, 4, 40),                                              // beside the runway as the MiK goes
        Along(63, 67.7f, 180, 40, 9, 36, push: 1.4f),                              // behind it, falling away
        Along(67.7f, 73.1f, 150, 30, 18, 46, spin: 5),                              // the west leg, from behind
        Spot(110, 214, 73.1f, 79.4f, 250, 44, 20, 50, spin: -8, lookUp: 2),        // the camp again from the north: nobody leaves
    };

    // The Atomgrad flight (91 s): the checkpoint, the train, the red forest, the wrecks, the robot, the sarcophagus, the reactors, the billboard, the cooling channel, the ferris wheel, the wash. Mostly fixed landmarks
    // (Spot), standing well clear of the blocks of flats (50 m long, up to 28 m high), the reactors and the hall; the cuts follow the captions' marks.
    static readonly DroneCut[] Atomgrad =
    {
        Spot(62, 299, 0, 4.5f, 200, 26, 2, 44, push: 0.9f, lookUp: 3),             // the checkpoint's barrier from the west, low
        Out(4.5f, 9.4f, 85, 26, 3, 44),                                            // from the south side of the start straight, looking in over the road
        Spot(135, 284, 9.4f, 12.6f, 20, 26, 2, 40, lookUp: 2),                      // the railway crossing: the train
        Out(12.6f, 17.5f, 5, 28, 10, 40),                                            // head-on: the flight comes towards the lens along the road
        Out(17.5f, 23, 120, 10, 32, 56, hold: true),                                // straight down on the road as the flight passes under the lens, the forest round it
        Out(23, 29.5f, 118, 16, 12, 50, push: 1.8f),                                  // from behind, pulling away: the road running on through the red trees
        Out(29.5f, 34, 20, 26, 12, 40, hold: true),                                 // above the trees by the road
        Spot(303, 168, 34, 39.3f, 180, 34, 3, 44, spin: 8, lookUp: 2),              // the retired vehicles
        OnRobot(38.8f, 42.2f, 210, 11, 2.2f, 38, spin: -6),                         // the survey robot, from the west: the road and the open ground behind it, not the plant's wall
        OnRobot(42.2f, 44.6f, 280, 8, 1.6f, 32, push: 0.85f),                       // closer, from the north
        Spot(233, 118, 44.6f, 49.3f, 60, 62, 14, 50, push: 0.85f, lookUp: 14),      // the sarcophagus, high
        Spot(205, 95, 49.3f, 54, 330, 46, 12, 50, spin: -6, lookUp: 8),              // the turbine hall
        Spot(184, 118, 54, 57.3f, 100, 62, 8, 52, push: 0.9f, lookUp: 16),          // the reactors under the lightning
        Spot(150, 70, 57.3f, 62.1f, 140, 26, 4, 46, push: 0.85f, lookUp: 4),        // the billboard
        Spot(100, 38, 62.1f, 69.6f, 100, 14, 2.5f, 40, spin: 5, lookUp: 1.5f),       // the cooling channel from the road: the catfish jumps here at 63.2 s (cue fishA)
        Spot(45, 38, 69.6f, 75.6f, 100, 14, 2.5f, 40, spin: -5, lookUp: 1.5f),        // the warm water: a second jump at 70.2 s (cue fishB)
        Follow(75.6f, 78.2f, 20, 30, 16, 50),                                      // up over the town
        Spot(86, 150, 78.2f, 81.6f, 330, 31, 9, 54, push: 0.9f, lookUp: 11),         // the ferris wheel that opens tomorrow, from the road to its east (the blocks of flats stand round it)
        Spot(86, 150, 81.6f, 85, 30, 31, 9, 54, push: 0.9f, lookUp: 11),              // and from the road's south end
        Spot(68, 231, 85, 91.3f, 80, 26, 5, 44, spin: -6, push: 0.9f, lookUp: 3),   // the wash station
    };

    static readonly DroneCut[] Kolkhoz =
    {
        Hold(0, 4.5f, 25, 21, 1.8f, 46, 38, lookUp: -5.5f),     // the whole statue from low down (plinth and its name plate too), a slow zoom in
        Spot(59, 178, 4.5f, 9, -10, 50, 14, 52, spin: 5, push: 0.9f, lookUp: 4),   // the village as a whole: the statue and the church side by side, drifting round them
        Hold(9, 14, 120, 24, 3, 44),                              // the road south passes the lens
        Follow(14, 19, 90, 20, 4, 42),                            // tracking alongside
        Follow(19, 25.5f, 180, 36, 24, 52, push: 0.75f),          // the lamps come on: high, in front, closing in
        Hold(25.5f, 30, -40, 15, 5, 34),                          // the transformer, a tight look
        Follow(30, 34.5f, 70, 18, 3, 44),                         // the barns, low alongside
        Follow(34.5f, 40, 0, 14, 38, 60, spin: 10),               // the fields from far above, turning
        Hold(40, 44, -100, 30, 2.2f, 30),                         // a long lens down at the ground
        Follow(44, 50, 140, 32, 16, 48, spin: -8),                // towards the pond (high: the log dacha stands between the eye and the shore)
        On(DroneFocus.Pond, 50, 54, -20, 40, 13, 50, spin: 5, lookUp: 1),   // the whole pond with the rowboat, the duck and the dacha behind (the shot at the duck is cued at 51 s)
        On(DroneFocus.Pair, 54, 59.5f, 30, 22, 4, 42, spin: 6),             // nearer: the boat and the duck together while the guests hunt
        On(DroneFocus.Duck, 59.5f, 65, 150, 5.5f, 0.9f, 34, spin: 9, push: 0.8f, lookUp: 0.3f),   // Kalev close up, untouchable
        Spot(220, 176, 65, 70.5f, 100, 42, 16, 50, spin: -9),                 // the log dacha from high above the estate, circling (the eye stays up: the roof and the hedges are below it)
        Spot(220, 176, 70.5f, 76, 0, 46, 5.5f, 40, push: 0.88f, lookUp: 3),    // its porch from outside the gate, slowly closing in
        Spot(276.4f, 252.5f, 76, 79.5f, 200, 32, 6, 46, spin: 8, lookUp: 4),   // the water mill
        Spot(66, 267, 79.5f, 83, 20, 40, 5, 50, spin: -7, lookUp: 6),          // the well and the water tower
        Spot(57, 192, 83, 86.5f, 20, 38, 6, 46, spin: 7, push: 0.9f, lookUp: 6),   // the church
        Follow(86.5f, 90.5f, 60, 18, 4, 42, spin: -6),                         // the way into the barn: the shift starts
    };
}
