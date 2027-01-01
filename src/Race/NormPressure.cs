using System;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Race;

/// <summary>How hard the last norm presses (2027-01-01): a pace to compare the lap with, and the heart's rate from the gap to the norm, the laps left and how far the lap is. No scene, no sound: RaceScene.NormPressure.cs uses it.</summary>
public static class NormPressure
{
    public const float SlowBpm = 66f, FastBpm = 156f, QuietMetres = 200f, DubAt = 0.34f;
    /// <summary>A lap this far behind the norm (s) is lost, this far ahead it is safe: the heart calms down.</summary>
    public const float Lost = 2.5f, Safe = 4f;

    /// <summary>The seconds at which a driven lap passed each road metre (NaN-free, never falling); null when the recording is no whole lap.</summary>
    public static float[] Pace(TrackData t, int samples, float rate, Func<int, Vector3> at)
    {
        int n = t.Center.Length, m = 0;
        if (samples < 60) return null;
        var pace = new float[n];
        for (int i = 0; i < samples; i++)
        {
            var p = at(i); var pos = new Vector2(p.X, p.Z);
            int best = m; float bestD = float.MaxValue;
            for (int k = m; k <= Math.Min(n - 1, m + 40); k++)
            {
                float d = t.Center[k].DistanceSquaredTo(pos);
                if (d < bestD) { bestD = d; best = k; }
            }
            for (int k = m + 1; k <= best; k++) pace[k] = i / rate;
            m = best;
        }
        if (m < n - 30) return null;
        for (int k = m + 1; k < n; k++) pace[k] = samples / rate;
        return pace;
    }

    /// <summary>Seconds behind (+) or ahead of (-) the norm at this metre, had the recorded lap been driven exactly in the norm's time.</summary>
    public static float Gap(float[] pace, float paceLap, int metre, float lapTime, float norm) =>
        lapTime - pace[Math.Clamp(metre, 0, pace.Length - 1)] * norm / paceLap;

    /// <summary>0 calm .. 1 bursting. gap: null when there is no lap to compare with; counts: the lap can still beat the norm.</summary>
    public static float Level(float? gap, int lapsLeft, float lapShare, bool counts)
    {
        float laps = lapsLeft <= 1 ? 0.45f : lapsLeft == 2 ? 0.3f : 0.15f;
        if (!counts) return lapsLeft <= 1 ? 0.3f : 0.1f;
        float close = gap is { } g ? Math.Clamp(1f - MathF.Abs(g) / (g > 0 ? Lost : Safe), 0f, 1f) : 0.5f;
        return Math.Clamp(laps + 0.55f * close * (0.3f + 0.7f * Math.Clamp(lapShare, 0f, 1f)), 0f, 1f);
    }

    public static float Bpm(float level) => Mathf.Lerp(SlowBpm, FastBpm, Math.Clamp(level, 0f, 1f));

    /// <summary>The world goes quiet for the lap's last metres: on the last lap, or when the norm is within reach.</summary>
    public static bool Quiet(float metresLeft, bool lastGates, int lapsLeft, float? gap, bool counts) =>
        lastGates && metresLeft <= QuietMetres && (lapsLeft <= 1 || counts && gap is { } g && g < 1.5f);

    /// <summary>The red edge's strength within a beat (phase 0..1, seconds of the beat): a jump at the lub, a smaller one at the dub.</summary>
    public static float Pulse(float phase, float beatSeconds)
    {
        float t = phase * beatSeconds, dub = t - DubAt * beatSeconds;
        return Math.Min(1f, MathF.Exp(-t / 0.13f) + (dub >= 0 ? 0.6f * MathF.Exp(-dub / 0.11f) : 0f));
    }
}
