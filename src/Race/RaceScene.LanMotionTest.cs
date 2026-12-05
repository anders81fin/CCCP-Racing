using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Net;
using Godot;
namespace CCCPRacing.Race;

// LAN motion authority probes on the real production path (development only, excluded from ExportRelease).
// --lan-motion-probe (lan_smoke.py LAN_RUN_MOTION_PROBE=1), race clock:
//   4, 6, 8 s  the ordinary snapshot of every joined car carries a view shifted 0.5, 8 and 15 m, turned 25 degrees and
//              4 m/s sideways (pose, velocity and the full car state; the host's physical copy is untouched). Each driver
//              must keep its own car exactly (own pull 0.000 m) while it sees the large gaps; the host's copy must equal the
//              driver's next report.
//   10 s       every driver presses R (the real rescue request): one transfer, the host takes no report of the old car.
//   12 s       the host wrecks every joined car; ten seconds later the replacement comes as one transfer.
//   26 s       both sides print LANMOTIONTEST: PASS or FAIL.
// --lan-contact-probe (two players): the host places the joined car 10 m behind its own at 20 m/s (by a transfer). One hard
// contact must follow, applied once by the driver as a numbered nudge; no second hard hit from stale reports. LANCONTACTTEST.
public partial class RaceScene
{
    static readonly float[] MotionShifts = { .5f, 8f, 15f };
    sealed class MotionCheck { public float Shift; public Vector3 Shifted; public bool Taken, Exact; }
    readonly Dictionary<long, List<MotionCheck>> _mpShifts = new();
    readonly Dictionary<long, List<(uint serial, Vector3 pos, bool fresh, bool checkedOk, string why)>> _mpTransfers = new();
    int _mpStage;
    bool _mpWrecked, _mpHostDone, _mpRescued, _mpClientDone, _cpClientDone, _cpHostDone;
    float _mpMaxGap; int _mpFarViews;
    readonly HashSet<uint> _mpApplied = new();
    int _mpTwice;
    float _cpStart = -1;
    readonly List<(int tick, float at, float hit)> _cpHits = new();
    uint _mpTarget;

    partial void LanMotionProbeHost()
    {
        LanContactProbeHostCheck();
        _mpShiftNow = 0;
        if (!_lanMotionProbe || !_net.IsHost || _state != State.Racing || _mpHostDone) return;
        float t = LanRaceClock;
        var joined = _lanDrivers.Values.Where(d => d.Id != _net.MyId).ToList();
        if (_mpStage < MotionShifts.Length && t >= 4 + 2 * _mpStage && _lanTick % 4 == 0) _mpShiftNow = MotionShifts[_mpStage++];      // this tick's snapshots (LanMotionProbeSnapshot)
        if (!_mpWrecked && t >= 12)
        {
            _mpWrecked = true;
            foreach (var d in joined) { d.Health.Destroy("motion probe"); LanLog($"motion probe: driver {d.Id} wrecked, replacement in 10 s"); }
        }
        if (t < 26) return;
        _mpHostDone = true;
        var problems = new List<string>();
        foreach (var d in joined)
        {
            var shifts = _mpShifts.GetValueOrDefault(d.Id) ?? new();
            if (shifts.Count != MotionShifts.Length) problems.Add($"driver {d.Id}: {shifts.Count} shifts");
            foreach (var s in shifts)
                if (!s.Taken || !s.Exact) problems.Add($"driver {d.Id}: after the {s.Shift:F1} m view the copy {(s.Taken ? "differs from" : "never took")} the driver's report");
            var transfers = _mpTransfers.GetValueOrDefault(d.Id) ?? new();
            var probe = transfers.Where(x => x.why is "road rescue" or "replacement car").ToList();
            if (!probe.Any(x => x.why == "road rescue") || !probe.Any(x => x.why == "replacement car")) problems.Add($"driver {d.Id}: transfers {string.Join(",", transfers.Select(x => x.why))}");
            foreach (var x in probe) if (!x.fresh || !x.checkedOk) problems.Add($"driver {d.Id}: transfer {x.serial} ({x.why}) {(x.fresh ? "pulled back by an old report" : "never reported back")}");
            LanLog($"motion probe: driver {d.Id} reports taken {d.Adopted}, stale reports dropped {d.StaleReports}, events issued {d.Events.Issued}, unacknowledged {d.Events.Pending.Count}");
        }
        if (joined.Count == 0) problems.Add("no joined driver");
        if (problems.Count == 0) GD.Print($"LANMOTIONTEST: PASS host: {joined.Count} joined cars followed by their drivers' reports through 0.5/8/15 m snapshot views; rescue and replacement each one transfer, no stale report taken");
        else GD.PushError("LANMOTIONTEST: FAIL host: " + string.Join("; ", problems));
    }

    float _mpShiftNow;
    CCCPRacing.Car.CarSim _mpScratch;

    /// <summary>The wrong view travels in the real ordinary snapshot: pose, heading, velocity and the full car state shifted. The host's
    /// physical copy is untouched (no contacts, damage or lap timing come of it); only what the drivers receive is wrong.</summary>
    partial void LanMotionProbeSnapshot(LanDriver d, Snapshot snap)
    {
        if (!_lanMotionProbe || d.Id == _net.MyId || _mpShiftNow <= 0) return;
        float shift = _mpShiftNow;
        var side = d.Car.Rot * Vector3.Right; side.Y = 0; side = side.Normalized();
        var turn = new Basis(Vector3.Up, Mathf.DegToRad(25));
        if (_mpScratch == null) { _mpScratch = new CCCPRacing.Car.CarSim(_params, _track); LanRace.ConfigureCar(_mpScratch, _power); }
        _mpScratch.RestoreNetwork(snap.State);
        _mpScratch.Pos += side * shift; _mpScratch.Rot = turn * _mpScratch.Rot; _mpScratch.Vel += side * 4;
        snap.State = _mpScratch.NetworkState();
        snap.Pos = _mpScratch.Pos; snap.Rot = _mpScratch.Rot.GetRotationQuaternion();
        var frame = snap.Frame; frame.Vel = _mpScratch.Vel; snap.Frame = frame;
        if (!_mpShifts.TryGetValue(d.Id, out var list)) _mpShifts[d.Id] = list = new();
        list.Add(new MotionCheck { Shift = shift, Shifted = snap.Pos });
        LanLog($"motion probe: ordinary snapshot of driver {d.Id} carries a view shifted {shift:F1} m, 25 deg, 4 m/s sideways");
    }

    partial void LanMotionProbeAdopted(LanDriver d, LanMotionReport report, int reapplied)
    {
        if (!_lanMotionProbe) return;
        foreach (var s in _mpShifts.GetValueOrDefault(d.Id) ?? new())
        {
            if (s.Taken) continue;
            s.Taken = true;
            // The copy now is the driver's own state (plus nudges it had not applied yet): the host follows the real driving.
            // (That the driver did not follow the wrong view is the driver's own check: own pull 0 with the large gap seen.)
            s.Exact = reapplied > 0 || d.Car.NetworkState().SequenceEqual(report.State);
            LanLog($"motion probe: driver {d.Id} first report after the {s.Shift:F1} m view: {d.Car.Pos.DistanceTo(s.Shifted):F2} m from the sent view, copy equals the report {s.Exact}");
        }
        if (_mpTransfers.TryGetValue(d.Id, out var list))
            for (int i = 0; i < list.Count; i++)
            {
                var x = list[i];
                if (x.fresh) continue;
                // The first report the host takes after a transfer must describe the transferred car: on the spot, from rest.
                bool ok = report.EventAck >= x.serial && d.Car.Pos.DistanceTo(x.pos) < 4 && d.Car.Speed < 6;
                list[i] = (x.serial, x.pos, true, ok, x.why);
                LanLog($"motion probe: first report after transfer {x.serial} ({x.why}): ack {report.EventAck}, {d.Car.Pos.DistanceTo(x.pos):F2} m from it at {d.Car.Speed:F1} m/s, {(ok ? "OK" : "PULLED BACK")}");
            }
    }

    partial void LanMotionProbeTransfer(LanDriver d, LanCarEvent e, string why)
    {
        if (!_lanMotionProbe && !_lanContactProbe) return;
        if (!_mpTransfers.TryGetValue(d.Id, out var list)) _mpTransfers[d.Id] = list = new();
        list.Add((e.Serial, d.Car.Pos, false, false, why));
    }

    partial void LanMotionProbeApplied(LanCarEvent e, Vector3 before)
    {
        if (!_mpApplied.Add(e.Serial)) _mpTwice++;
    }

    partial void LanMotionProbeClient(Snapshot correction, Vector3 ownBefore)
    {
        if (_net.IsHost || _state != State.Racing) return;
        float gap = correction.Pos.DistanceTo(ownBefore);
        _mpMaxGap = Math.Max(_mpMaxGap, gap);
        if (gap > 6) _mpFarViews++;
        float t = LanRaceClock;
        if (_lanContactProbe && !_cpClientDone && t >= 9)
        {
            _cpClientDone = true;
            bool ok = _lanContactEvents >= 1 && _mpTwice == 0 && _lanOwnPull == 0;
            string line = $"client: contact events {_lanContactEvents}, events applied {_lanInbox.Applied}/{_lanInbox.HostIssued}, applied twice {_mpTwice}, re-sent copies ignored {_lanInbox.Duplicates}, own pull {_lanOwnPull:F3} m";
            if (ok) GD.Print("LANCONTACTTEST: PASS " + line); else GD.PushError("LANCONTACTTEST: FAIL " + line);
        }
        if (!_lanMotionProbe || _mpClientDone) return;
        if (!_mpRescued && t >= 10) { _mpRescued = true; LanLog("motion probe: R pressed (rescue request)"); CallMechanic(); }
        if (t < 26) return;
        // Every event the host had issued by 26 s must get applied (re-sends under loss fill any gap); wait up to 4 s for it.
        if (_mpTarget == 0) _mpTarget = Math.Max(1, _lanInbox.HostIssued);
        if (_lanInbox.Applied < _mpTarget && t < 30) return;
        _mpClientDone = true;
        var problems = new List<string>();
        if (_lanOwnPull != 0) problems.Add($"own pull {_lanOwnPull:F3} m");
        if (_mpMaxGap < 6.5f || _mpFarViews == 0) problems.Add($"the shifted host views never arrived (largest gap {_mpMaxGap:F2} m)");
        if (_lanInbox.Transfers < 2) problems.Add($"transfers {_lanInbox.Transfers}");
        if (_mpTwice > 0) problems.Add($"{_mpTwice} events applied twice");
        if (_lanInbox.Applied < _mpTarget) problems.Add($"events applied {_lanInbox.Applied}, the host had issued {_mpTarget} by 26 s");
        string summary = $"own pull {_lanOwnPull:F3} m with host views up to {_mpMaxGap:F2} m away ({_mpFarViews} snapshots over 6 m), transfers {_lanInbox.Transfers}, events applied {_lanInbox.Applied}/{_lanInbox.HostIssued}, re-sent copies ignored {_lanInbox.Duplicates}";
        if (problems.Count == 0) GD.Print("LANMOTIONTEST: PASS client: " + summary);
        else GD.PushError("LANMOTIONTEST: FAIL client: " + string.Join("; ", problems) + " | " + summary);
    }

    partial void LanContactProbeStarted() { _cpStart = LanRaceClock; _cpHits.Clear(); _cpHostDone = false; }

    partial void LanContactProbeHit(float hit) { if (_cpStart >= 0 && LanRaceClock - _cpStart <= 1.5f) _cpHits.Add((_lanTick, LanRaceClock, hit)); }

    void LanContactProbeHostCheck()
    {
        if (!_lanContactProbe || !_net.IsHost || _cpStart < 0 || _cpHostDone || LanRaceClock - _cpStart < 1.5f) return;
        _cpHostDone = true;
        // One contact can register over a few substeps of one physics tick; a repeat is a hard hit in a later tick.
        int distinct = _cpHits.Where(h => h.hit > 3).Select(h => h.tick).Distinct().Count();
        var d = _lanDrivers.Values.FirstOrDefault(x => x.Id != _net.MyId);
        string line = $"host: hard hits {distinct} ({string.Join(", ", _cpHits.Select(h => $"{h.hit:F1} m/s at +{h.at - _cpStart:F2} s"))}), events issued {d?.Events.Issued ?? 0}, stale reports dropped {d?.StaleReports ?? 0}";
        if (distinct == 1) GD.Print("LANCONTACTTEST: PASS " + line); else GD.PushError("LANCONTACTTEST: FAIL " + line);
    }
}
