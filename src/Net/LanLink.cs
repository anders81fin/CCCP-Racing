using System;
using System.Collections.Generic;

namespace CCCPRacing.Net;

/// <summary>How one sender's numbered packets arrive: the share lost in the last seconds, and how many times nothing came for a while. For the race's network meter.</summary>
public sealed class LanLink
{
    public const double Window = 4.0, BreakAfter = 0.5;
    readonly Queue<(double At, long Seq)> _seen = new();
    long _last = -1;      // the newest number
    double _lastAt = -1;
    /// <summary>Pauses longer than BreakAfter since the race began.</summary>
    public int Breaks { get; private set; }

    public void Reset() { _seen.Clear(); _last = -1; _lastAt = -1; Breaks = 0; }

    public void Arrived(ushort seq, double now)
    {
        if (_last < 0) _last = seq;
        else
        {
            short step = (short)(ushort)(seq - (ushort)_last);      // (the counter goes round at 65536)
            if (step == 0) return;
            if (step < 0)      // (overtaken on the way: late, not lost)
            {
                long late = _last + step;
                if (_seen.Count > 0 && late > _seen.Peek().Seq) _seen.Enqueue((now, late));
                return;
            }
            _last += step;
        }
        if (_lastAt >= 0 && now - _lastAt > BreakAfter) Breaks++;
        _lastAt = now;
        _seen.Enqueue((now, _last));
        while (_seen.Count > 2 && now - _seen.Peek().At > Window) _seen.Dequeue();
    }

    /// <summary>The share of the packets that never came, 0..1.</summary>
    public float Loss(double now)
    {
        if (_seen.Count < 10) return 0f;
        long sent = _last - _seen.Peek().Seq + 1;
        return sent <= 0 ? 0f : Math.Clamp(1f - _seen.Count / (float)sent, 0f, 1f);
    }

    /// <summary>Seconds since the last packet (0 before the first).</summary>
    public float Silent(double now) => _lastAt < 0 ? 0f : (float)Math.Max(0, now - _lastAt);
}
