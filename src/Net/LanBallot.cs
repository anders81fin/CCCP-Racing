using System;
using System.Collections.Generic;
using System.Linq;

namespace CCCPRacing.Net;

/// <summary>
/// The secret ballot for the power of a LAN race: every comrade votes a power (1-9 as in STAKHANOV
/// LAPS), the most votes wins, a tie goes to the lottery drum among the tied powers only. The host
/// draws; everything here is deterministic from the seed, so every screen spins the same drum.
/// </summary>
public static class LanBallot
{
    public static string Track(IEnumerable<string> votes,IReadOnlyList<string> options,int seed,out List<string> tied)
    {
        if(options.Count==0) throw new ArgumentException("no host tracks");
        // Only submitted votes for an offered track count; with none, every option ties and the drum picks one.
        var counts=options.ToDictionary(x=>x,_=>0);
        foreach(string vote in votes) if(vote!=null && counts.ContainsKey(vote)) counts[vote]++;
        int max=counts.Values.Max();tied=options.Where(x=>counts[x]==max).ToList();
        return tied[Draw(tied.Count,unchecked((int)Mix((uint)seed^0x54524143u)))];
    }
    /// <summary>
    /// The explicit NOT VOTED marker in a ballot's fuel field (on the wire too): a comrade who did not submit
    /// by the deadline abstains from every choice. Never a valid fuel ID, never counted.
    /// </summary>
    public const int Abstain = 0;
    public static bool Voted(int pct) => pct != Abstain;
    /// <summary>The fuels a ballot offers; when nobody voted the drum draws among all of them.</summary>
    public static IReadOnlyList<int> AllFuels => Enumerable.Range(1, LanRace.FuelCount).Select(Race.Training.PercentForKey).ToList();
    public const float Step = 0.8f;          // s between two ballots shown
    public const float TallyHold = 4.2f;     // s the tally stays up before the drum or the result (x3 on the owner's order of 2026-12-06: it was too short to read)
    public const float DrumSpin = 3f, DrumHold = 3.6f;      // (the hold x3)
    public const float AnnounceHold = 7.8f, GridHold = 7.8f;      // (x3: the winner card and the grid card)
    public const float Countdown = 3f;

    /// <summary>
    /// The powers with the most votes, lowest first (one: the winner; more: the drum). Counts per power.
    /// Abstentions are skipped; with no submitted vote at all every fuel is on the drum (counts stay empty).
    /// </summary>
    public static List<int> Tally(IEnumerable<int> votes, out SortedDictionary<int, int> counts, IReadOnlyList<int> offered = null)
    {
        counts = new SortedDictionary<int, int>();
        foreach (int v in votes) if (Voted(v)) counts[v] = counts.TryGetValue(v, out int c) ? c + 1 : 1;
        if (counts.Count == 0) return (offered ?? AllFuels).ToList();
        int max = counts.Values.Max();
        return counts.Where(kv => kv.Value == max).Select(kv => kv.Key).ToList();
    }

    /// <summary>The drum's pick among n tied options (index), equal chances, from the seed.</summary>
    public static int Draw(int n, int seed) => n <= 1 ? 0 : (int)(Mix((ulong)(uint)seed) % (ulong)n);

    /// <summary>
    /// Each rule is counted independently from the submitted votes only (null: NOT VOTED, skipped);
    /// ties, and no votes at all, use a separate deterministic YES/NO draw.
    /// </summary>
    public static bool Rule(IEnumerable<bool?> votes, int seed, int salt)
    {
        int yes = 0, no = 0;
        foreach (var v in votes) if (v == true) yes++; else if (v == false) no++;
        if (yes != no) return yes > no;
        return Draw(2, unchecked((int)Mix((ulong)(uint)seed ^ (uint)salt))) != 0;
    }
    public static bool Rule(IEnumerable<bool> votes, int seed, int salt) => Rule(votes.Select(v => (bool?)v), seed, salt);

    /// <summary>Grid order drawn by lot: a Fisher-Yates shuffle of the ids from the seed.</summary>
    public static List<long> Shuffle(IEnumerable<long> ids, int seed)
    {
        var l = ids.ToList();
        ulong s = Mix((ulong)(uint)seed ^ 0x6772696400UL);
        for (int i = l.Count - 1; i > 0; i--)
        {
            s = Mix(s);
            int j = (int)(s % (ulong)(i + 1));
            (l[i], l[j]) = (l[j], l[i]);
        }
        return l;
    }

    /// <summary>
    /// The drum's reel position (in options) t seconds into the spin: several full turns, slowing
    /// (cubic ease-out) and stopping exactly on the winner after DrumSpin. Option shown: floor mod n.
    /// </summary>
    public static float DrumPosition(int n, int winner, int seed, float t)
    {
        if (n <= 1) return 0;
        int turns = Math.Max(3, 12 / n) + (int)(Mix((ulong)(uint)seed ^ 0xd2u) % 3);
        float total = turns * n + winner;
        float x = Math.Clamp(t / DrumSpin, 0f, 1f);
        float k = 1f - x;
        return total * (1f - k * k * k);
    }

    /// <summary>The option the drum shows at reel position p.</summary>
    public static int DrumIndex(int n, float p) => n <= 1 ? 0 : ((int)MathF.Floor(p) % n + n) % n;

    /// <summary>One drawn decision of the count: the title, the options on the reel, the winner and the seed of its reel.</summary>
    public sealed record DrumDraw(string Title, IReadOnlyList<string> Options, int Winner, int Seed);

    /// <summary>When each part of the count starts, seconds from the opening of the box.</summary>
    public readonly struct Timeline
    {
        public readonly float Tally, Drum, Announce, Grid, End;
        /// <summary>The first drum starts at <see cref="Drum"/>; every further drum (a tied fuel, track, damage or obstacle vote) follows after this long.</summary>
        public const float DrumSlot = DrumSpin + DrumHold;

        /// <summary>The host's decision: no tally and no drum, the decision card opens at once, then the grid.</summary>
        public Timeline(bool hostDecided)
        {
            Tally = Drum = Announce = 0;
            Grid = AnnounceHold;
            End = Grid + GridHold;
        }

        public Timeline(int ballots, bool drum) : this(ballots, drum ? 1 : 0) { }

        public Timeline(int ballots, int drums)
        {
            Tally = Step * (ballots + 1);
            Drum = Tally + TallyHold;
            Announce = Drum + drums * DrumSlot;
            Grid = Announce + AnnounceHold;
            End = Grid + GridHold;
        }
    }

    /// <summary>SplitMix64: a well-mixed 64-bit hash, the same on every machine.</summary>
    public static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
