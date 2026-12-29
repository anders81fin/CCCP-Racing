using System;

namespace CCCPRacing.Race;

/// <summary>
/// SOCIALIST COMPETITION's rules (the Micro Machines style local race), pure and testable: who is in, who has left the picture, who won the round and the match.
/// Two players pull a rope of 8 red stars (4 each; the round's winner takes one from the other, all 8 wins); three or four play for points (+1 a round, first to 5).
/// A car wholly outside the picture for OutAfter seconds is OUT of the round; the last car in wins it. A round nobody leaves after SafetyLaps laps goes to the leader.
/// </summary>
public sealed class CompMatch
{
    public const int MinPlayers = 2, MaxPlayers = 4, TugStars = 8, WinPoints = 5;
    /// <summary>A car out of the picture this long is out of the round.</summary>
    public const float OutAfter = 0.3f;
    /// <summary>The safety rule: this many laps with nobody out and the leader takes the round.</summary>
    public const int SafetyLaps = 3;
    /// <summary>The round's result while it is still on, and the result of a round that every car left in the same instant (no score).</summary>
    public const int Undecided = -1, Drawn = -2;

    public readonly int Players;
    /// <summary>Two players: the stars each one holds (start 4 each, 8 wins); three or four: the points.</summary>
    public readonly int[] Score;
    /// <summary>Per car: left the picture in this round.</summary>
    public readonly bool[] Out;
    /// <summary>Per car: how long it has been wholly out of the picture (reset when it comes back).</summary>
    public readonly float[] OffTime;
    public int Round { get; private set; } = 1;
    /// <summary>The round's winner (Undecided while it runs, Drawn when nobody was left).</summary>
    public int RoundWinner { get; private set; } = Undecided;
    /// <summary>The match's winner, or -1 while it goes on.</summary>
    public int MatchWinner { get; private set; } = -1;
    public bool TugOfWar => Players == 2;
    public bool RoundOver => RoundWinner != Undecided;
    public bool Over => MatchWinner >= 0;
    public int Alive { get { int n = 0; foreach (bool o in Out) if (!o) n++; return n; } }

    public CompMatch(int players)
    {
        Players = Math.Clamp(players, MinPlayers, MaxPlayers);
        Score = new int[Players];
        Out = new bool[Players];
        OffTime = new float[Players];
        if (TugOfWar) Array.Fill(Score, TugStars / 2);
    }

    /// <summary>A new round: everybody is back in. (The next round of a match that is not over; call after the scoring.)</summary>
    public void BeginRound()
    {
        if (RoundOver && !Over) Round++;
        RoundWinner = Undecided;
        Array.Clear(Out);
        Array.Clear(OffTime);
    }

    /// <summary>One tick of the round. inPicture[i]: car i is at least partly in the picture. True when this tick decided the round.</summary>
    public bool Tick(float dt, ReadOnlySpan<bool> inPicture)
    {
        if (RoundOver) return false;
        for (int i = 0; i < Players; i++)
        {
            if (Out[i]) continue;
            if (i < inPicture.Length && !inPicture[i]) OffTime[i] += dt; else OffTime[i] = 0f;
            if (OffTime[i] >= OutAfter) Out[i] = true;
        }
        int alive = Alive;
        if (alive == 0) { RoundWinner = Drawn; return true; }
        if (alive == 1) { Win(Array.IndexOf(Out, false)); return true; }
        return false;
    }

    /// <summary>The safety rule: nobody out after SafetyLaps laps, the leader takes the round.</summary>
    public bool SafetyWin(int leader)
    {
        if (RoundOver || leader < 0 || leader >= Players || Out[leader]) return false;
        Win(leader);
        return true;
    }

    void Win(int w)
    {
        RoundWinner = w;
        if (TugOfWar)
        {
            Score[w]++;
            Score[1 - w]--;
            if (Score[w] >= TugStars) MatchWinner = w;
        }
        else
        {
            Score[w]++;
            if (Score[w] >= WinPoints) MatchWinner = w;
        }
    }

    /// <summary>The progress between two samples along the centre line (metres), the loop wrapped; a jump that no car could drive (a shortcut, a rescue) counts as nothing.</summary>
    public static float ProgressStep(int from, int to, int loop, float maxStep = 12f)
    {
        int d = to - from;
        if (d > loop / 2) d -= loop;
        else if (d < -loop / 2) d += loop;
        return Math.Abs(d) > maxStep ? 0f : d;
    }

    /// <summary>The 2x2 grid's slot k (0..3): row k/2 (RowGap metres back each), column k%2 (left, right) of the centre line. Returns the centre index of the row.</summary>
    public static int GridRow(int centre, int k, int loop, int rowGap = 6)
        => ((centre - k / 2 * rowGap) % loop + loop) % loop;
}
