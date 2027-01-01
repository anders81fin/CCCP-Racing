using System;
using System.Collections.Generic;
using System.IO;
using CCCPRacing.Car;
using Godot;
namespace CCCPRacing.Net;

// LAN motion authority (protocol 18). A joined driver's car moves by that machine's own physics only: the
// host's ordinary snapshots never move, turn or steer it. The host adopts the driver's reported state for its
// copy (so the host and the other drivers see the real driving) and owns everything else: races, damage and
// services. What the host decides about the car's motion travels as numbered events, each applied exactly once:
// a Nudge (the change a car contact, a babushka, a fence or a blast made to the host's copy) and a Transfer
// (an absolute pose: a road rescue, a replacement car after a wreck).

/// <summary>One host-decided change to a joined driver's car. Serials are per driver and round, from 1.</summary>
public sealed class LanCarEvent
{
    public enum Type : byte { Nudge = 0, Transfer = 1, Penalty = 2 }
    public uint Serial;
    public Type Kind;
    public Vector3 DPos, DVel, DAngVel;       // Nudge: world-frame change made by host-only interactions
    public float Impact;                       // Nudge: contact speed (m/s) for the hit feedback; 0 when none
    public Vector3 HitLocal, HitDir;           // Nudge: body-frame hit point and direction (CarSim.LastImpactLocal/Dir)
    public byte[] State = Array.Empty<byte>(); // Transfer: the complete CarSim network state
    public float Seconds;                      // Penalty: idle seconds counted from the green light (a false start)
    public const float MaxPenalty = 10f;

    public const int MaxState = 4096;
    public int WireSize => Kind == Type.Transfer ? 4 + 1 + 2 + State.Length : Kind == Type.Penalty ? 4 + 1 + 4 : 4 + 1 + 9 * 4 + 4 + 6 * 4;

    public void Write(BinaryWriter w)
    {
        w.Write(Serial); w.Write((byte)Kind);
        if (Kind == Type.Transfer) { w.Write((ushort)State.Length); w.Write(State); return; }
        if (Kind == Type.Penalty) { w.Write(Seconds); return; }
        V(w, DPos); V(w, DVel); V(w, DAngVel); w.Write(Impact); V(w, HitLocal); V(w, HitDir);
    }

    public static LanCarEvent Read(BinaryReader r)
    {
        var e = new LanCarEvent { Serial = r.ReadUInt32(), Kind = (Type)r.ReadByte() };
        if (e.Serial == 0) throw new InvalidDataException("car event serial");
        if (e.Kind == Type.Transfer)
        {
            int n = r.ReadUInt16(); if (n == 0 || n > MaxState) throw new InvalidDataException("transfer state length");
            e.State = r.ReadBytes(n); if (e.State.Length != n) throw new EndOfStreamException();
            return e;
        }
        if (e.Kind == Type.Penalty)
        {
            e.Seconds = r.ReadSingle();
            if (!float.IsFinite(e.Seconds) || e.Seconds <= 0 || e.Seconds > MaxPenalty) throw new InvalidDataException("car penalty");
            return e;
        }
        if (e.Kind != Type.Nudge) throw new InvalidDataException("car event kind");
        e.DPos = V(r); e.DVel = V(r); e.DAngVel = V(r); e.Impact = r.ReadSingle(); e.HitLocal = V(r); e.HitDir = V(r);
        if (!NudgeInBounds(e.DPos, e.DVel, e.DAngVel, e.Impact, e.HitLocal, e.HitDir)) throw new InvalidDataException("car nudge");
        return e;
    }

    /// <summary>A nudge is a contact's push and impulse, never a teleport: the reader rejects anything else, so the host never issues it
    /// (a rejected event would stall the ordered stream); a bigger change goes as several in-bounds pieces (LanEventOutbox.Nudge).</summary>
    public static bool NudgeInBounds(Vector3 dPos, Vector3 dVel, Vector3 dAngVel, float impact, Vector3 hitLocal, Vector3 hitDir)
        => dPos.IsFinite() && dVel.IsFinite() && dAngVel.IsFinite() && hitLocal.IsFinite() && hitDir.IsFinite() && float.IsFinite(impact)
           && dPos.Length() <= 8 && dVel.Length() <= 200 && dAngVel.Length() <= 200 && impact >= 0 && impact <= 500;

    static void V(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
    static Vector3 V(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
}

/// <summary>A joined driver's claim that its own car knocked down obstacle Index (the host checks and breaks it for everyone).</summary>
public struct LanBreakClaim
{
    public int Index;
    public float Impact;
    public Vector3 Vel, Pos;
    public void Write(BinaryWriter w) { w.Write(Index); w.Write(Impact); w.Write(Vel.X); w.Write(Vel.Y); w.Write(Vel.Z); w.Write(Pos.X); w.Write(Pos.Y); w.Write(Pos.Z); }
    public static LanBreakClaim Read(BinaryReader r)
    {
        var c = new LanBreakClaim { Index = r.ReadInt32(), Impact = r.ReadSingle(), Vel = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), Pos = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
        if (c.Index < 0 || !float.IsFinite(c.Impact) || c.Impact < 0 || !c.Vel.IsFinite() || !c.Pos.IsFinite()) throw new InvalidDataException("break claim");
        return c;
    }
}

/// <summary>
/// The joined driver's own car as its machine has it, after command StateSeq, with every host event up to
/// EventAck already applied. Rides in the input packet (after the commands).
/// </summary>
public sealed class LanMotionReport
{
    public uint StateSeq, EventAck;
    /// <summary>The moment of State on the race's shared pose clock as the driver's machine keeps it (protocol 22): the car's snapshots carry this, not the time the report happened to arrive.</summary>
    public float PoseTime;
    public byte[] State = Array.Empty<byte>();
    public readonly List<LanBreakClaim> Claims = new();
    public const int MaxClaims = 4;

    public void Write(BinaryWriter w)
    {
        w.Write(StateSeq); w.Write(EventAck); w.Write(PoseTime);
        w.Write((ushort)State.Length); w.Write(State);
        int n = Math.Min(Claims.Count, MaxClaims); w.Write((byte)n);
        for (int i = 0; i < n; i++) Claims[i].Write(w);
    }

    public static LanMotionReport Read(BinaryReader r)
    {
        var m = new LanMotionReport { StateSeq = r.ReadUInt32(), EventAck = r.ReadUInt32(), PoseTime = r.ReadSingle() };
        if (!float.IsFinite(m.PoseTime)) throw new InvalidDataException("report time");
        int n = r.ReadUInt16(); if (n > LanCarEvent.MaxState) throw new InvalidDataException("report state length");
        m.State = r.ReadBytes(n); if (m.State.Length != n) throw new EndOfStreamException();
        int claims = r.ReadByte(); if (claims > MaxClaims) throw new InvalidDataException("break claims");
        for (int i = 0; i < claims; i++) m.Claims.Add(LanBreakClaim.Read(r));
        return m;
    }
}

/// <summary>
/// Joined driver: puts the host's events in serial order and hands each out once. A nudge waits for every
/// earlier serial (a lost one is re-sent until acknowledged); a transfer is absolute, so it may skip over
/// lost nudges that it replaces.
/// </summary>
public sealed class LanEventInbox
{
    readonly SortedDictionary<uint, LanCarEvent> _waiting = new();
    public uint Applied { get; private set; }
    /// <summary>Copies that arrived again after their first delivery (re-sends under loss): ignored.</summary>
    public int Duplicates { get; private set; }
    public int Transfers { get; private set; }
    public int Nudges { get; private set; }
    /// <summary>The newest serial the host has announced as issued.</summary>
    public uint HostIssued { get; private set; }

    /// <summary>The host's mechanic holds this car (controls off, brake on, neutral) while he works. Set only by the newest packet:
    /// the packets go unsequenced, and a late one from before the repair ended must not hold the car again.</summary>
    public bool Held { get; private set; }
    /// <summary>The newest packet stamp seen; LatePackets counts older ones (their events still count, their hold does not).</summary>
    public uint Stamp { get; private set; }
    public int LatePackets { get; private set; }

    public void Reset() { _waiting.Clear(); Applied = 0; Duplicates = Transfers = Nudges = 0; HostIssued = 0; Held = false; Stamp = 0; LatePackets = 0; }

    public void Receive(uint stamp, uint issued, bool held, IEnumerable<LanCarEvent> events)
    {
        if (stamp > Stamp) { Stamp = stamp; Held = held; }
        else LatePackets++;
        HostIssued = Math.Max(HostIssued, issued);
        foreach (var e in events)
        {
            if (e.Serial <= Applied || !_waiting.TryAdd(e.Serial, e)) Duplicates++;
        }
    }

    /// <summary>The events ready to apply now, in order; each is returned once in a round.</summary>
    public List<LanCarEvent> Take()
    {
        var ready = new List<LanCarEvent>();
        while (_waiting.Count > 0)
        {
            uint first = First();
            if (first <= Applied) { _waiting.Remove(first); continue; }
            if (first != Applied + 1)
            {
                // A gap: only a later transfer may go ahead of it (the lost nudges were made before it and are void).
                uint transfer = 0;
                foreach (var (serial, w) in _waiting) if (w.Kind == LanCarEvent.Type.Transfer) { transfer = serial; break; }
                if (transfer == 0) break;
                foreach (var serial in new List<uint>(_waiting.Keys)) if (serial < transfer) _waiting.Remove(serial);
                first = transfer;
            }
            var e = _waiting[first];
            _waiting.Remove(first);
            Applied = first;
            if (e.Kind == LanCarEvent.Type.Transfer) Transfers++; else if (e.Kind == LanCarEvent.Type.Nudge) Nudges++;
            ready.Add(e);
        }
        return ready;
    }

    uint First() { foreach (var k in _waiting.Keys) return k; return 0; }
}

/// <summary>
/// Host, per joined driver: issues serials, keeps every event until the driver acknowledges it, and decides
/// which reported states the host's copy may take on.
/// </summary>
public sealed class LanEventOutbox
{
    readonly List<LanCarEvent> _pending = new();
    public uint Issued { get; private set; }
    public uint Acked { get; private set; }
    /// <summary>The newest transfer: a report made before the driver applied it describes a car that no longer exists.</summary>
    public uint TransferSerial { get; private set; }
    public IReadOnlyList<LanCarEvent> Pending => _pending;
    public const int MaxPending = 256;

    // A change not yet issued: the pending list is full (a driver who acknowledges nothing) or a piece of a large change waits its turn.
    // It is already in the host's copy; it goes out as ordinary nudges when there is room, never as an absolute state.
    Vector3 _defPos, _defVel, _defAng, _defHitLocal, _defHitDir;
    float _defImpact;
    public bool Deferred => _defPos != Vector3.Zero || _defVel != Vector3.Zero || _defAng != Vector3.Zero || _defImpact > 0;
    /// <summary>Changes never sent: a non-finite part, or more than any real contact or blast makes in one tick (8 m, 200 m/s);
    /// such a change is a fault on the host, not an outcome. The driver's next report replaces the host's copy, so its own physics wins.</summary>
    public int Dropped { get; private set; }
    /// <summary>A waiting backlog (sum of real changes) larger than one nudge, sent as several in-bounds pieces in order.</summary>
    public int Split { get; private set; }

    /// <summary>
    /// A host-made change to the driver's car (a contact, a push), issued as one nudge. When MaxPending are unacknowledged it
    /// waits (merged with later changes) until the driver acknowledges, then goes out as in-bounds pieces that add up to it.
    /// It is never turned into a transfer: an absolute state from the host's copy would move the car to the host's view of it.
    /// Returns how many events were issued now.
    /// </summary>
    public int Nudge(Vector3 dPos, Vector3 dVel, Vector3 dAngVel, float impact, Vector3 hitLocal, Vector3 hitDir)
    {
        impact = float.IsFinite(impact) ? Math.Clamp(impact, 0, 500) : 0;
        if (!LanCarEvent.NudgeInBounds(dPos, dVel, dAngVel, impact, Vector3.Zero, Vector3.Zero)) { Dropped++; return Flush(); }
        _defPos += dPos; _defVel += dVel; _defAng += dAngVel;
        if (impact > 0 && impact >= _defImpact && hitLocal.IsFinite() && hitDir.IsFinite()) { _defImpact = impact; _defHitLocal = hitLocal; _defHitDir = hitDir; }
        return Flush();
    }

    const float PieceTiny = 1e-7f;
    int Flush()
    {
        int issued = 0;
        while (Deferred && _pending.Count < MaxPending)
        {
            Vector3 p = _defPos.LimitLength(MaxNudgePos), v = _defVel.LimitLength(MaxNudgeVel), a = _defAng.LimitLength(MaxNudgeVel);
            var e = new LanCarEvent { Serial = ++Issued, Kind = LanCarEvent.Type.Nudge, DPos = p, DVel = v, DAngVel = a, Impact = _defImpact, HitLocal = _defHitLocal, HitDir = _defHitDir };
            _pending.Add(e); issued++;
            _defPos -= p; _defVel -= v; _defAng -= a; _defImpact = 0; _defHitLocal = _defHitDir = Vector3.Zero;
            if (_defPos.LengthSquared() < PieceTiny * PieceTiny) _defPos = Vector3.Zero;
            if (_defVel.LengthSquared() < PieceTiny * PieceTiny) _defVel = Vector3.Zero;
            if (_defAng.LengthSquared() < PieceTiny * PieceTiny) _defAng = Vector3.Zero;
        }
        if (issued > 1) Split++;
        return issued;
    }
    // A little inside the reader's bounds (NudgeInBounds), so a piece never fails it by rounding.
    public const float MaxNudgePos = 7.9f, MaxNudgeVel = 199f;

    public LanCarEvent Transfer(byte[] state)
    {
        var e = new LanCarEvent { Serial = ++Issued, Kind = LanCarEvent.Type.Transfer, State = state };
        _pending.Clear();      // older nudges are void: the transfer replaces the car they changed
        _defPos = _defVel = _defAng = _defHitLocal = _defHitDir = Vector3.Zero; _defImpact = 0;      // and so is a waiting change: the state includes it
        _pending.Add(e);
        TransferSerial = e.Serial;
        return e;
    }

    /// <summary>A false start's penalty: the driver idles this many seconds from the green light. It keeps its place in the ordered stream, so a lost packet resends it.</summary>
    public LanCarEvent Penalty(float seconds)
    {
        var e = new LanCarEvent { Serial = ++Issued, Kind = LanCarEvent.Type.Penalty, Seconds = Math.Clamp(seconds, 0.1f, LanCarEvent.MaxPenalty) };
        _pending.Add(e);
        return e;
    }

    /// <summary>Returns how many waiting nudges the freed room let out.</summary>
    public int Ack(uint ack)
    {
        if (ack > Issued) return 0;      // from another round or forged: never acknowledge the future
        if (ack <= Acked) return 0;
        Acked = ack;
        _pending.RemoveAll(e => e.Serial <= ack);
        return Flush();
    }

    /// <summary>True when a report that has applied events up to ack may replace the host's copy.</summary>
    public bool Accepts(uint ack) => ack >= TransferSerial && ack <= Issued;

    /// <summary>
    /// After the copy has taken on a report: the nudges the driver had not yet applied when it made the
    /// report go on top, once, so the host's copy and the driver's car end up with the same outcome.
    /// </summary>
    public int Reapply(CarSim car, uint ack)
    {
        int n = 0;
        foreach (var e in _pending)
        {
            if (e.Serial <= ack || e.Kind != LanCarEvent.Type.Nudge) continue;
            car.Pos += e.DPos; car.Vel += e.DVel; car.AngVel += e.DAngVel; n++;
        }
        // A waiting change is part of the host's outcome too; the driver gets it later as nudges.
        if (_defPos != Vector3.Zero || _defVel != Vector3.Zero || _defAng != Vector3.Zero) { car.Pos += _defPos; car.Vel += _defVel; car.AngVel += _defAng; n++; }
        return n;
    }

    /// <summary>The unacknowledged events, oldest first, within a packet budget.</summary>
    public List<LanCarEvent> Sendable(int budget)
    {
        var list = new List<LanCarEvent>();
        int used = 0;
        foreach (var e in _pending)
        {
            if (list.Count > 0 && used + e.WireSize > budget) break;
            if (list.Count >= 255) break;
            list.Add(e); used += e.WireSize;
        }
        return list;
    }
}
