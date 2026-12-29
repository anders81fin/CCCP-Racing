using System;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>SOCIALIST COMPETITION's rules (CompMatch): the rope of stars, the points, going out of the picture, the safety rule, progress and the grid.</summary>
    void CompTest()
    {
        GD.Print("Socialist competition");
        // two players: 4 stars each, the round's winner takes one from the other, 8 wins
        var m = new CompMatch(2);
        Check(m.TugOfWar && m.Score[0] == 4 && m.Score[1] == 4 && m.Round == 1 && !m.Over, "competition: two players start with 4 red stars each");
        Span<bool> both = stackalloc bool[] { true, true }, firstGone = stackalloc bool[] { false, true };
        Check(!m.Tick(0.1f, firstGone) && !m.Out[0], "competition: 0.1 s out of the picture is not out yet");
        Check(!m.Tick(0.1f, both) && m.OffTime[0] == 0f, "competition: coming back into the picture clears the clock");
        bool decided = false;
        for (int i = 0; i < 4 && !decided; i++) decided = m.Tick(0.1f, firstGone);
        Check(decided && m.Out[0] && m.RoundWinner == 1, "competition: 0.3 s wholly out of the picture is out, the other car wins the round");
        Check(m.Score[1] == 5 && m.Score[0] == 3, "competition: the round's winner takes a star from the other (5 : 3)");
        Check(!m.Tick(1f, both), "competition: a decided round takes no more ticks");
        m.BeginRound();
        Check(m.Round == 2 && !m.Out[0] && m.RoundWinner == CompMatch.Undecided && m.Alive == 2, "competition: the next round has everybody in again");
        for (int r = 0; r < 3; r++) { for (int i = 0; i < 5; i++) m.Tick(0.1f, firstGone); m.BeginRound(); }
        Check(m.Score[1] == 8 && m.Score[0] == 0 && m.Over && m.MatchWinner == 1, "competition: holding all 8 stars wins the match");

        // three and four players: a point a round, the first to 5 wins; the last one in takes the round
        var p3 = new CompMatch(3);
        Span<bool> oneGone = stackalloc bool[] { true, false, true }, twoGone = stackalloc bool[] { true, false, false };
        Check(!p3.TugOfWar && p3.Score[0] == 0 && p3.Score[2] == 0, "competition: three players play for points (0 each)");
        for (int i = 0; i < 4; i++) p3.Tick(0.1f, oneGone);
        Check(p3.Alive == 2 && !p3.RoundOver, "competition: with two cars left the round goes on");
        for (int i = 0; i < 4; i++) p3.Tick(0.1f, twoGone);
        Check(p3.RoundWinner == 0 && p3.Score[0] == 1 && p3.Score[1] == 0, "competition: the last car in takes the point");
        for (int r = 0; r < 4; r++) { p3.BeginRound(); for (int i = 0; i < 8; i++) p3.Tick(0.1f, twoGone); }
        Check(p3.Over && p3.MatchWinner == 0 && p3.Score[0] == 5, "competition: five points win the match");

        // nobody left in the same instant: the round is played again, nobody scores
        var d = new CompMatch(2);
        Span<bool> none = stackalloc bool[] { false, false };
        for (int i = 0; i < 4; i++) d.Tick(0.1f, none);
        Check(d.RoundWinner == CompMatch.Drawn && d.Score[0] == 4 && d.Score[1] == 4, "competition: both out at once is a drawn round without a score");
        d.BeginRound();
        Check(d.Round == 2 && d.Alive == 2, "competition: a drawn round begins again");

        // the safety rule
        var s = new CompMatch(4);
        Check(s.SafetyWin(2) && s.RoundWinner == 2 && s.Score[2] == 1, "competition: three laps with nobody out: the leader takes the round");
        var s2 = new CompMatch(2);
        for (int i = 0; i < 4; i++) s2.Tick(0.1f, firstGone);
        Check(!s2.SafetyWin(0), "competition: a round already decided is not decided again by the safety rule");

        // progress along the road, the loop wrapped, a jump no car drives counts as nothing
        Check(CompMatch.ProgressStep(10, 14, 2000) == 4 && CompMatch.ProgressStep(1998, 3, 2000) == 5 && CompMatch.ProgressStep(3, 1998, 2000) == -5, "competition: progress steps wrap round the loop");
        Check(CompMatch.ProgressStep(100, 900, 2000) == 0, "competition: a shortcut or a rescue jump adds no progress");

        // the grid: two across, the next row 6 m back, the loop wrapped
        Check(CompMatch.GridRow(500, 0, 2000) == 500 && CompMatch.GridRow(500, 1, 2000) == 500 && CompMatch.GridRow(500, 2, 2000) == 494 && CompMatch.GridRow(3, 3, 2000) == 1997,
              "competition: the 2x2 grid's rows are 6 m apart on the centre line");

        // names: the first key replaces the colour's own name, letters and digits are added up to 8, BACKSPACE removes one, other keys do nothing
        {
            string n = "OLIVE"; bool set = false;
            bool ka = RaceScene.CompNameKey(ref n, ref set, Key.K) && n == "K" && set;
            RaceScene.CompNameKey(ref n, ref set, Key.O); RaceScene.CompNameKey(ref n, ref set, Key.Key7);
            bool b = n == "KO7";
            RaceScene.CompNameKey(ref n, ref set, Key.Backspace);
            bool c = n == "KO";
            for (int i = 0; i < 12; i++) RaceScene.CompNameKey(ref n, ref set, Key.Z);
            bool kd = n.Length == 8;
            bool e = !RaceScene.CompNameKey(ref n, ref set, Key.F5) && !RaceScene.CompNameKey(ref n, ref set, Key.Space) && n.Length == 8;
            string mm = "RED"; bool mset = false; RaceScene.CompNameKey(ref mm, ref mset, Key.Backspace);
            Check(ka && b && c && kd && e && mm == "RE" && mset, $"competition: name typing ({ka},{b},{c},{kd},{e}, one BACKSPACE on RED gives '{mm}')");
        }

        // no two comrades with one name: the typed name keeps it, the colour's own name that it took (and a second typed one) gets a digit
        {
            var u = RaceScene.CompUnique(new[] { "KOLYA", "RED", "RED", "NATASHA" }, new[] { 0, 2, 0, 0 });
            var u2 = RaceScene.CompUnique(new[] { "KOLYA", "KOLYA", "BLUE", "WHITE" }, new[] { 0, 0, 2, 2 });
            var u3 = RaceScene.CompUnique(new[] { "ABCDEFGH", "ABCDEFGH" }, new[] { 0, 0 });
            var u4 = RaceScene.CompUnique(new[] { "KOLYA", "KOLYA" }, new[] { 1, 0 });      // a pad chose KOLYA, a keyboard comrade typed it: the typed name keeps it
            Check(u[0] == "KOLYA" && u[2] == "RED" && u[1] == "RED2" && u[3] == "NATASHA" && u2[1] == "KOLYA2" && u3[1] == "ABCDEFG2" && u4[1] == "KOLYA" && u4[0] == "KOLYA2",
                  $"competition: names are made unique ({string.Join(",", u)} / {string.Join(",", u2)} / {string.Join(",", u3)})");
        }

        // CAMERA DISTANCE: the middle step is the standard view, the ends 0.55 and 1.5 times, in steps that only grow
        var factor = typeof(RaceScene).GetMethod("CameraDistanceFactor", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        float F(int step) => (float)factor.Invoke(null, new object[] { step });
        bool grows = true;
        for (int i = 1; i <= 10; i++) grows &= F(i) > F(i - 1);
        Check(Math.Abs(F(0) - 0.55f) < 1e-4f && Math.Abs(F(5) - 1f) < 1e-4f && Math.Abs(F(10) - 1.5f) < 1e-4f && grows, $"camera distance: steps 0/5/10 are {F(0):F2}/{F(5):F2}/{F(10):F2} times the standard view, each farther than the last");
        // the road-aligned view: the whole picture (height, setback, look-ahead) follows the distance, the angle stays
        float EyeHeight(float scale, out float back)
        {
            float old = CCCPRacing.Camera.ChaseCamera.DistanceScale; CCCPRacing.Camera.ChaseCamera.DistanceScale = scale;
            var cam = new CCCPRacing.Camera.GameplayRoadCamera();
            var f = cam.Frame(new Vector3(0, 0, 0), Vector3.Zero, new Vector3(0, 0, 1), new Vector3(0, 0, 1), 0.016f, (x, z) => 0f);
            CCCPRacing.Camera.ChaseCamera.DistanceScale = old;
            back = -f.eye.Z; return f.eye.Y;
        }
        float h1 = EyeHeight(1f, out float b1), h2 = EyeHeight(0.5f, out float b2);
        Check(Math.Abs(h2 / h1 - 0.5f) < 0.02f && Math.Abs(b2 / b1 - 0.5f) < 0.05f, $"camera distance: the road-aligned eye at half distance is {h2 / h1:F2} as high and {b2 / b1:F2} as far back");
    }
}
