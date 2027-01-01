using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Car;
using CCCPRacing.Audio;
using CCCPRacing.Net;
using CCCPRacing.Track;
using CCCPRacing.UI;
using Godot;
namespace CCCPRacing.Race;

public partial class RaceScene
{
    sealed class LanDriver
    {
        public CarSim Car;
        public FuelTank Tank;
        public float DryWait;
        public LapTimer Timer;
        public readonly EngineHealth Health=new();
        public readonly SortedDictionary<uint,DriverCommand> Pending=new();
        public DriverCommand Last;
        public uint Ack;
        public double LastInput;
        public float Total, Best=-1, LastLap=-1, Impact, Wreck, RescueAt=-10;
        public int Rescues;      // R used this race (RescueLimit)
        public bool Out;         // wrecked: no replacement, DNF
        public ImpactMaterial Material;
        public bool ImpactBroke;
        public float RepairFrom=-1, DentsKept=1, DriveOff;
        public int RepairSerial;
        public int FuelPickupSerial;
        public byte BrokenHeadlights;
        public bool Dented, WasHeld;
        public bool Finished;
        // Protocol 18 motion authority (LanMotion.cs). Only for joined drivers' cars, never the host's own.
        public long Id;
        public LanEventOutbox Events=new();
        public LanMotionReport Report;          // the newest report not yet taken on
        public float PoseAt=float.NaN, SnapAt=float.NegativeInfinity;      // the pose clock of the copy's state, and of its last snapshot
        public uint StateSeq;                   // the command sequence of the report the copy last took on
        public float ReportImpact;              // the hardest own-physics hit among the commands consumed this tick
        public readonly List<LanBreakClaim> Claims=new();
        public readonly Dictionary<int,double> ClaimedAt=new();      // a claim repeats in every report for a second: handled once
        public bool Held;                       // the mechanic holds this car (sent to its driver)
        public bool FalseStart, PenaltyHeldWas;   // RaceScene.LanFalseStart.cs: crossed the line before the green; the idle hold is on
        public float PenaltyLeft, PrevNose = -1;
        public uint EventStamp;                 // CarEvents packets sent to this driver (the newest decides the hold)
        public bool NewEvent;
        public Vector3 MarkPos, MarkVel, MarkAng, DPos, DVel, DAng;
        public float ContactHit;
        public Vector3 HitLocal, HitDir;
        public int Adopted, StaleReports, Transfers;
    }
    readonly Dictionary<long,LanDriver> _lanDrivers=new();
    /// <summary>Host: the cars of comrades who dropped out of the race, waiting for them to come back (LanSession.PlayerBack).</summary>
    readonly Dictionary<long,LanDriver> _lanParked=new();
    readonly List<byte[]> _lanMeshLog=new();      // every world mesh definition sent, for a comrade who comes back
    readonly List<DriverCommand> _lanInputs=new();
    readonly List<Vector3> _lanCarSpots=new();      // where the cars are, for the world capture
    uint _lanSequence;
    float _lanSimClock=float.NaN;
    /// <summary>The pose clock in physics ticks: two ticks of one frame are a tick apart here, not at the same instant, so a car's steps along the road are even.
    /// It follows the shared clock slowly, and jumps only after a real stall.</summary>
    void LanSimClockTick(float dt)
    {
        float real=LanPoseClock;
        _lanSimClock+=dt;
        float error=real-_lanSimClock;
        if(!float.IsFinite(error) || Math.Abs(error)>.1f) _lanSimClock=real;
        else _lanSimClock+=error*.02f;
    }
    /// <summary>The time a car's snapshot carries: this machine's own car is now, a joined one is as old as its driver's report. Always rising.</summary>
    float LanSnapTime(LanDriver d)
    {
        float t=d.Id==_net.MyId || !float.IsFinite(d.PoseAt) ? _lanSimClock : Math.Min(d.PoseAt,_lanSimClock+.05f);
        return d.SnapAt=Math.Max(t,d.SnapAt+.001f);
    }
    Snapshot _lanCorrection;
    float _lanOwnSnapAt=float.NegativeInfinity;      // the host's time of the newest own-car snapshot taken in this race
    /// <summary>Snapshots travel unordered: one that is not newer than the last one taken is dropped, also after that one was applied (an old lap count would count the lap twice).</summary>
    internal static bool LanNewer(float time,ref float last) {if(!(time>last)) return false;last=time;return true;}
    int _lanContactCount, _lanInputCount;
    // Joined driver: the host's events for the own car, the scenery breaks claimed for the host, and what the log measures.
    readonly LanEventInbox _lanInbox=new();
    readonly List<(LanBreakClaim claim,double until)> _lanClaims=new();
    bool _lanHeldWas;
    int _lanContactEvents;
    float _lanOwnPull, _lanHostGap, _lanTransferJump;
    int _lanNonFinite;      // own physics steps undone because they ended non-finite (must stay 0; lan_smoke fails a client that logs one)
    LanWorld _lanWorld;
    float _lanWorldClock, _lanWreckLeft;
    float _lanSharedLightProgress;
    bool _lanWasDead, _lanWasDestroyed;
    LanDriver _lanMechanicTarget;
    int _lanRepairSerial;
    int _lanFuelPickupSerial;
    bool _lanMechanicRepairing;
    bool LanMechanicIsLocal => _lanMechanicTarget?.Car==_car;
    readonly List<(byte[] bytes,bool mesh)> _lanWorldPending=new();
    double _capSum,_capMax;int _capN;float _capLogAt;
    /// <summary>Diagnostic: how long the host's 20 Hz world capture takes on the main thread (one log line every 5 s).</summary>
    void LanCaptureProbe(long t0)
    {
        double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-t0)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        _capSum+=ms;_capN++;if(ms>_capMax) _capMax=ms;
        if((_capLogAt+=.05f)>=5f) {GD.Print($"lan-capture: {_capN} captures in 5 s, {_net.WorldWire}, mean {_capSum/_capN:F1} ms, max {_capMax:F1} ms, actors {_actors.Count}; per call ms: walk {LanWorld.PhaseMs[0]/_capN:F1}, leaf loop {LanWorld.PhaseMs[1]/_capN:F1}, sounds {(LanWorld.PhaseMs[2]+LanWorld.PhaseMs[3])/_capN:F1}, lights {LanWorld.PhaseMs[4]/_capN:F1}, beacons+soot {LanWorld.PhaseMs[5]/_capN:F1}, pack+send {LanWorld.PhaseMs[6]/_capN:F1}");System.Array.Clear(LanWorld.PhaseMs);_capSum=_capMax=0;_capN=0;_capLogAt=0;}
    }
    readonly List<(ServiceMarker marker, Node parent)> _lanServiceMarkers=new();
    readonly List<CarSim> _lanCars=new();
    ServiceMarker _lanFuelMarker;
    bool _lanFuelMarkerVisible;
    readonly List<Node3D> _lanExtraRoots=new();
    readonly List<int> _lanExtraSlots=new();
    readonly List<(Node node, ProcessModeEnum process, bool visible)> _lanExtraRestore=new();

    void LanExtraWorld()
    {
        _lanExtraRoots.Clear();_lanExtraSlots.Clear();
        foreach(Node child in FindChildren("*","",true,false))
        {
            if(child is KolkhozWorkers or VillageLife or PartyRowboat or PartyPondDuck or ZoneDosimetrist || child==_guards)
                _lanExtraRoots.Add((Node3D)child);
            else if(child is not DachaPatrol) continue;
            if(!_net.IsHost)
            {
                _lanExtraRestore.Add((child,child.ProcessMode,child is Node3D n && n.Visible));
                child.ProcessMode=ProcessModeEnum.Disabled;
                if(child is Node3D root) root.Hide();
            }
        }
        foreach(var entry in _workers?.Knocks() ?? Array.Empty<(int,Func<Vector3,bool>)>()) _lanExtraSlots.Add(entry.Item1);
        foreach(var entry in _guards?.Knocks() ?? Array.Empty<(int,Func<Vector3,bool>)>()) _lanExtraSlots.Add(entry.Item1);
        foreach(var entry in _dosimetrist?.Knocks() ?? Array.Empty<(int,Func<Vector3,bool>)>()) _lanExtraSlots.Add(entry.Item1);
    }

    /// <summary>A pipe within 170 m of some driver: the others have no use for the smoke far from every car.</summary>
    bool LanNearDriver(Vector3 pipe)
    {
        foreach (var d in _lanDrivers.Values) if (pipe.DistanceSquaredTo(d.Car.Pos) <= 170f * 170f) return true;
        return pipe.DistanceSquaredTo(_car.Pos) <= 170f * 170f;
    }

    void LanRestoreExtraWorld()
    {
        foreach(var (node,process,visible) in _lanExtraRestore)
            if(GodotObject.IsInstanceValid(node)) { node.ProcessMode=process; if(node is Node3D root) root.Visible=visible; }
        _lanExtraRestore.Clear();_lanExtraRoots.Clear();_lanExtraSlots.Clear();
    }

    void LanServiceMarkers(bool fuel)
    {
        _lanFuelMarker=null;
        foreach(Node child in _depot.FindChildren("*","",true,false))
            if(child is ServiceMarker marker) { _lanFuelMarker=marker; break; }
        if(_lanFuelMarker!=null) { _lanFuelMarkerVisible=_lanFuelMarker.Visible; _lanFuelMarker.Visible=fuel && _fuelOnTrack; }
        if(_net.IsHost) return;
        foreach(Node3D actor in new Node3D[] { _drunksAll, _depot })
        {
            if(actor==null) continue;
            foreach(Node child in actor.FindChildren("*","",true,false))
            {
                if(child is not ServiceMarker marker || !marker.Visible) continue;
                if ((actor==_drunksAll && !InWorld(Actors.Drunks)) || (actor==_depot && !InWorld(Actors.Depot))) continue;
                _lanServiceMarkers.Add((marker,marker.GetParent()));
                marker.Reparent(this,true); // fixed service signs stay visible when client actor roots are hidden
            }
        }
    }

    void LanRestoreServiceMarkers()
    {
        foreach(var (marker,parent) in _lanServiceMarkers)
            if(GodotObject.IsInstanceValid(marker) && GodotObject.IsInstanceValid(parent)) marker.Reparent(parent,true);
        _lanServiceMarkers.Clear();
        if(_lanFuelMarker!=null && GodotObject.IsInstanceValid(_lanFuelMarker)) _lanFuelMarker.Visible=_lanFuelMarkerVisible;
        _lanFuelMarker=null;
    }
    void LanWorldPacket(byte[] bytes,bool mesh)
    {
        if(_net.IsHost) return;
        if(!InLanRace || _lanWorld==null) {
            // Every state is whole: only the newest is worth keeping while the track loads; the meshes all are.
            if(!mesh) _lanWorldPending.RemoveAll(p=>!p.mesh);
            if(_lanWorldPending.Count<20000) _lanWorldPending.Add((bytes,mesh));return;}
        if(mesh) _lanWorld.MeshIn(bytes);else _lanWorld.StateIn(bytes,_track.Obstacles);
    }
    void LanEffectIn(Vector3 p,int kind)
    {
        if(!InLanRace) return;
        if(kind==4) {ShowHindWarning(p);return;}
        if(kind==5)
        {
            AddChild(new ExplosionSound {Position=p,Loudness=8,Reach=900,ReferenceDistance=160,Cannon=true});
            TankBlastFeel(p);return;
        }
        if(kind==3) {AddChild(new CannonStrikeSound {Position=p});HindStrikeFeel(p);}
        float d=p.DistanceTo(_car.Pos);
        if(kind!=3 && d<80) _cam.Shake(Math.Max(.05f,1-d/80));
        if(kind!=3) AddChild(new ExplosionSound {Position=p,Reach=kind==1?1200:650,Loudness=2});
        if(kind is 0 or 1 or 2) {AddChild(GroundImpactEffects.Create(_track,p,kind==1));return;}
        _fx.Smoke(p,Vector3.Up*3, new Color(.38f,.32f,.24f),.8f,.8f,3,2);
        if(kind!=3) for(int k=0;k<8;k++) _fx.Burst(p+Vector3.Up,new Vector3((k%3-1)*3,3+k%4,(k/3-1)*3),new Color(1,.6f,.15f),.7f,.3f,.3f,.5f,1,1,false);
    }

    void LanAuthorityInit()
    {
        _net?.ResetLinks();
        _lanSequence=0;_lanInputs.Clear();_lanCorrection=null;_lanOwnSnapAt=float.NegativeInfinity;_lanDrivers.Clear();_lanParked.Clear();_lanMeshLog.Clear();_lanSimClock=float.NaN;_lanCars.Clear();_lanMechanicTarget=null;_lanRepairSerial=_lanFuelPickupSerial=0;_lanMechanicRepairing=false;_lanWorldClock=_lanSharedLightProgress=0;_lanWasDead=_lanWasDestroyed=false;_lanWreckLeft=0;
        _lanInbox.Reset();_lanClaims.Clear();_lanHeldWas=false;_lanPenaltyLeft=0;_lanPenaltyHeldWas=false;_lanContactEvents=0;_lanOwnPull=_lanHostGap=_lanTransferJump=0;_lanNonFinite=0;
        _lanWorld?.Free();_lanWorld=new LanWorld(this);
        _lanReadyCount=0;
        LanServiceMarkers(_lanReveal.Fuel && InWorld(Actors.Depot));
        LanExtraWorld();
        if(_net.IsHost)
        {
            _net.ResetWorldEncoder();
            foreach(long id in _lanReveal.Grid.Where(_net.Players.ContainsKey))
            {
                // A joined car's copy breaks nothing by itself: it follows the driver's reports, and the driver claims what its own car broke (LanBreakClaims).
                var car=id==_net.MyId?_car:new CarSim(_params,_track) {Obstacles=_track.Obstacles,Banks=_track.Banks,WorldMax=_car.WorldMax,BreakObstacle=null};
                if(id!=_net.MyId) { LanRace.GridPose(_track,_lanReveal.Grid.IndexOf(id),out var p,out float yaw); car.Reset(p,yaw); }
                LanRace.ConfigureCar(car, _power);
                var driver=new LanDriver {Id=id,Car=car,Timer=new LapTimer(_track),LastInput=LanSession.Now};
                driver.Health.Reset(_lanReveal.Damage);
                driver.Tank = id == _net.MyId ? _tank : new FuelTank(_params);
                driver.Tank.Enabled = _lanReveal.Fuel;
                driver.Tank.Rate = _fuelRate * FuelGrades.Burn[(int)LanRace.Grade(_power)];
                driver.Tank.Refill(_fuelStart);
                driver.Timer.LapCompleted+=(time,_)=>LanAuthorityLap(driver.Id,driver,time);
                _lanDrivers[id]=driver;
                _lanCars.Add(car);
            }
        }
        else
        {
            _car.BreakObstacle=LanClientBreak;
            foreach(var packet in _lanWorldPending) {if(packet.mesh) _lanWorld.MeshIn(packet.bytes); else _lanWorld.StateIn(packet.bytes,_track.Obstacles);}
            _lanWorldPending.Clear();
            // Replicas carry visible actor poses. Original AI and audio remain dormant.
            foreach(var a in _actors) if(a.Node!=null) {
                a.Node.Visible=false;
                foreach(var child in a.Node.FindChildren("*","",true,false)) {
                    if(child is AudioStreamPlayer3D p3) p3.StreamPaused=true;
                    else if(child is AudioStreamPlayer p) p.StreamPaused=true;
                }
            }
        }
    }
    void LanAuthorityLap(long id,LanDriver d,float time)
    {
        // Race timing follows the host clock even when a rendering frame stalls.
        time=Math.Max(0,LanRaceClock-d.Total);d.Total=LanRaceClock;d.LastLap=time;
        d.Best=d.Best<0?time:Math.Min(time,d.Best);
        if(id==_net.MyId) {_timer.CopyNetwork(d.Timer.LapsDone,d.Timer.NextGate,d.Timer.Progress,d.Timer.LapTime,time,d.Best);LanLap(time);}
        if(d.Timer.LapsDone>=_lanReveal.Laps) {d.Finished=true;d.Timer.Stop();_net.FinishFor(id,d.Total,d.Best,id==_net.MyId&&_lanPad);}
    }

    void LanCanisterIn(CarSim car,bool golden)
    {
        if(!InLanRace || !_net.IsHost || _state!=State.Racing || !_lanReveal.Fuel) return;
        foreach(var d in _lanDrivers.Values)
        {
            if(d.Car!=car || d.Finished || d.Health.Dead) continue;
            float got=d.Tank.Fill(Babushkas.CanisterLitres);
            d.FuelPickupSerial++;
            if(_lanDrivers.GetValueOrDefault(_net.MyId)?.Car==car) _hud.Alert(_trackId=="bonus"?"SPASIBO, TOVARISH! +FUEL":"SPASIBO, BABUSHKA! +FUEL",
                $"+{got:0} LITRES IN THE TANK",3f,Hud.Gold);
            break;
        }
    }
    void LanInputIn(long id,DriverCommand c)
    {
        if(!InLanRace || !_net.IsHost || !_lanDrivers.TryGetValue(id,out var d) || c.Sequence<=d.Ack || c.Sequence>_lanSequence+4096) return;
        if(d.Pending.Count<64) d.Pending.TryAdd(c.Sequence,c);
        d.LastInput=LanSession.Now;_lanInputCount++;
    }

    // ------------------------------------------------------------ motion authority (protocol 18, LanMotion.cs)

    /// <summary>Host: a joined driver's own car state. Acknowledgements count at once; the state waits for the next physics tick.</summary>
    void LanMotionIn(long id,LanMotionReport m)
    {
        if(!InLanRace || !_net.IsHost || id==_net.MyId || !_lanDrivers.TryGetValue(id,out var d) || m.StateSeq>_lanSequence+4096) return;
        if(d.Events.Ack(m.EventAck)>0) d.NewEvent=true;      // room freed: waiting nudges went out
        if(m.StateSeq>d.StateSeq && (d.Report==null || m.StateSeq>d.Report.StateSeq)) d.Report=m;
        foreach(var c in m.Claims) if(d.Claims.Count<16 && !d.Claims.Exists(k=>k.Index==c.Index)) d.Claims.Add(c);
    }

    /// <summary>
    /// Host: the copy takes on the driver's newest report: the place, heading, speed and integrator its own physics
    /// produced. A report made before the driver applied the newest transfer is dropped (that car was replaced);
    /// the nudges it had not yet applied go on top once, so the next contact test sees the outcome, not the old overlap.
    /// </summary>
    void LanAdoptReport(LanDriver d)
    {
        var m=d.Report;d.Report=null;
        if(m==null || m.StateSeq<=d.StateSeq) return;
        if(!d.Events.Accepts(m.EventAck)) {d.StaleReports++;return;}
        var keep=d.Car.NetworkState();
        try {d.Car.RestoreNetwork(m.State);}
        catch(Exception e) when (e is System.IO.InvalidDataException or System.IO.EndOfStreamException or ArgumentException) {d.Car.RestoreNetwork(keep);return;}
        if(!d.Car.Pos.IsFinite() || !d.Car.Vel.IsFinite() || !d.Car.AngVel.IsFinite() || !d.Car.Rot.IsFinite()) {d.Car.RestoreNetwork(keep);return;}
        d.StateSeq=m.StateSeq;d.Adopted++;
        // A report's own time, unless it is no credible one (a clock still settling).
        d.PoseAt=m.PoseTime<=_lanSimClock+.05f && m.PoseTime>=_lanSimClock-.5f ? m.PoseTime : _lanSimClock;
        int reapplied=d.Events.Reapply(d.Car,m.EventAck);
        LanMotionProbeAdopted(d,m,reapplied);
    }

    void LanMark(LanDriver d) {d.MarkPos=d.Car.Pos;d.MarkVel=d.Car.Vel;d.MarkAng=d.Car.AngVel;}
    /// <summary>Host: what happened to a joined car since its mark other than its own physics step (contacts, babushkas, fences, blasts).</summary>
    void LanAccumulate(LanDriver d) {d.DPos+=d.Car.Pos-d.MarkPos;d.DVel+=d.Car.Vel-d.MarkVel;d.DAng+=d.Car.AngVel-d.MarkAng;LanMark(d);}

    /// <summary>Host: this tick's host-only changes to a joined car become one numbered nudge for its driver.</summary>
    void LanIssueNudge(LanDriver d)
    {
        if(d.Id==_net.MyId) return;
        bool moved=d.DPos.LengthSquared()>1e-10f || d.DVel.LengthSquared()>1e-8f || d.DAng.LengthSquared()>1e-8f;
        if(moved || d.ContactHit>0)
        {
            if(d.Events.Nudge(d.DPos,d.DVel,d.DAng,d.ContactHit,d.HitLocal,d.HitDir)>0) d.NewEvent=true;
        }
        d.DPos=d.DVel=d.DAng=Vector3.Zero;d.ContactHit=0;
    }

    /// <summary>Host: a push given to a joined car outside the physics step (a blast, the mechanic's whack) is its own nudge at once;
    /// the mark moves with it so the tick's accumulation does not count it again (this may run outside the mark window).</summary>
    void LanHostNudge(LanDriver d,Vector3 dVel,Vector3 dAngVel)
    {
        if(d.Id==_net.MyId || !InLanRace || !_net.IsHost) return;
        if(d.Events.Nudge(Vector3.Zero,dVel,dAngVel,0,Vector3.Zero,Vector3.Zero)>0) d.NewEvent=true;
        d.MarkVel+=dVel;d.MarkAng+=dAngVel;
    }

    /// <summary>Host: an explicit absolute move of a joined car (road rescue, replacement car, test placement), applied once by its driver.</summary>
    void LanTransfer(LanDriver d,string why)
    {
        if(d.Id==_net.MyId) return;
        var e=d.Events.Transfer(d.Car.NetworkState());
        d.Report=null;d.DPos=d.DVel=d.DAng=Vector3.Zero;d.ContactHit=0;LanMark(d);
        d.Transfers++;d.NewEvent=true;
        LanLog($"transfer {e.Serial} to driver {d.Id} ({why}) at {d.Car.Pos.X:F1},{d.Car.Pos.Z:F1}");
        LanMotionProbeTransfer(d,e,why);
        LanSendCarEvents(d);
    }

    void LanSendCarEvents(LanDriver d)
    {
        if(d.Id==_net.MyId) return;
        _net.SendCarEvents(d.Id,++d.EventStamp,d.Events.Issued,d.Held,d.Events.Sendable(1100));
        d.NewEvent=false;
    }

    /// <summary>Joined driver: the host's events and the mechanic's hold; applied in the next physics tick.</summary>
    void LanCarEventsIn(uint stamp,uint issued,bool held,List<LanCarEvent> events)
    {
        if(!InLanRace || _net.IsHost) return;
        _lanInbox.Receive(stamp,issued,held,events);
    }

    /// <summary>Joined driver: each host event exactly once, in serial order. A nudge adds the host's contact outcome to the own car;
    /// a transfer replaces the car (rescue, replacement). Nothing else from the host ever moves the own car.</summary>
    void LanApplyCarEvents()
    {
        foreach(var e in _lanInbox.Take())
        {
            var before=_car.Pos;
            if(e.Kind==LanCarEvent.Type.Transfer)
            {
                var keep=_car.NetworkState();
                try {_car.RestoreNetwork(e.State);}
                catch(Exception x) when (x is System.IO.InvalidDataException or System.IO.EndOfStreamException or ArgumentException) {_car.RestoreNetwork(keep);GD.PushWarning("lan: bad transfer state: "+x.Message);continue;}
                if(!_car.Pos.IsFinite() || !_car.Vel.IsFinite() || !_car.AngVel.IsFinite() || !_car.Rot.IsFinite()) {_car.RestoreNetwork(keep);GD.PushWarning("lan: non-finite transfer state");continue;}
                _lanClaims.Clear();
                _lanTransferJump=Math.Max(_lanTransferJump,before.DistanceTo(_car.Pos));
                LanLog($"transfer {e.Serial} applied: {before.DistanceTo(_car.Pos):F2} m");
            }
            else if(e.Kind==LanCarEvent.Type.Penalty) LanPenaltyIn(e.Seconds);
            else
            {
                _car.Pos+=e.DPos;_car.Vel+=e.DVel;_car.AngVel+=e.DAngVel;
                if(e.Impact>0)
                {
                    if(e.Impact>1) _lanContactEvents++;
                    if(e.Impact>_maxImpact) {_maxImpact=e.Impact;_impactMaterial=ImpactMaterial.Metal;_impactBroke=false;}
                    _car.LastImpactLocal=e.HitLocal;_car.LastImpactDir=e.HitDir;
                }
            }
            LanMotionProbeApplied(e,before);
        }
    }

    /// <summary>
    /// Joined driver's BreakObstacle: the own car's physics decides at once (it ploughs through a wall as in a single
    /// race) and the claim goes to the host, who checks it against where the car is and breaks it for everyone.
    /// People are the host's actors: they are claimed, never knocked down here.
    /// </summary>
    bool LanClientBreak(int i,float impact,Vector3 vel,Vector3 pos)
    {
        if(_breakSolo==null || i<0 || i>=_track.Obstacles.Count) return false;
        bool broke=_scenery.IsKnock(i) || _breakSolo(i,impact,vel,pos);
        if(broke && !_lanClaims.Exists(c=>c.claim.Index==i))
            _lanClaims.Add((new LanBreakClaim {Index=i,Impact=impact,Vel=vel,Pos=pos},LanSession.Now+1.0));
        return broke;
    }

    /// <summary>Host: breaks what a joined car claims, when its copy is really there and the hit was hard enough.</summary>
    void LanBreakClaims(LanDriver d)
    {
        double now=LanSession.Now;
        foreach(var c in d.Claims)
        {
            if(c.Index>=_track.Obstacles.Count) continue;
            if(d.ClaimedAt.TryGetValue(c.Index,out double at) && now-at<2) continue;
            var o=_track.Obstacles[c.Index];
            if(new Vector2(d.Car.Pos.X,d.Car.Pos.Z).DistanceTo(o.Center)>o.Radius+CarSim.CollisionRadius+6f) continue;      // (the copy may still be on its way: the repeat tries again)
            if(o.BreakAt>0 && c.Impact<o.BreakAt*.9f && !_scenery.IsKnock(c.Index)) continue;
            d.ClaimedAt[c.Index]=now;
            LanBreak(c.Index,c.Impact,c.Vel,c.Pos);
        }
        d.Claims.Clear();
    }
    void LanSnapshotIn(long id,Snapshot s)
    {
        if(!InLanRace) return;
        if(id==_net.MyId) { if(LanNewer(s.Time,ref _lanOwnSnapAt)) _lanCorrection=s; }
        else if(_remote.TryGetValue(id,out var remote)) remote.Buffer.Arrived(float.IsFinite(_lanSimClock)?_lanSimClock:LanPoseClock,s);
    }
    /// <summary>A comrade who dropped out of the race is back (LanSession.PlayerBack): the host gives him his car again, on the road and at rest; the others get his car again.</summary>
    void OnLanBack(long id,string name,int slot,long oldId)
    {
        if(!InLanRace) return;
        if(_remote.Remove(oldId,out var old)) old.Free();
        if(_net.IsHost && _lanParked.Remove(oldId,out var d))
        {
            d.Id=id;d.Events=new LanEventOutbox();d.EventStamp=0;d.Pending.Clear();d.Report=null;d.StateSeq=0;d.Ack=0;d.PoseAt=float.NaN;d.LastInput=LanSession.Now;
            d.Claims.Clear();d.ClaimedAt.Clear();d.Held=false;d.NewEvent=false;d.DPos=d.DVel=d.DAng=Vector3.Zero;d.ContactHit=0;
            d.Last=new DriverCommand {Brake=1,Handbrake=1};
            _lanDrivers[id]=d;
            foreach(var mesh in _lanMeshLog) _net.SendMeshTo(id,mesh);
            _net.RefreshWorld();
            if(!d.Finished && !d.Health.Dead) LanPutOnRoad(d,false);
            LanLog($"{name} is back: driver {oldId} -> {id}, lap {d.Timer.LapsDone}");
        }
        if(id!=_net.MyId && !_remote.ContainsKey(id))
        {
            var rc=new RemoteCar(id,name,slot,slot+1,_params,_track,this,_fx);
            rc.ConfigureFuel(_lanReveal.Power);
            if(_net.Players.TryGetValue(id,out var p)) rc.ShowStars(p.Stars);
            if(rc.Vis.Damage!=null) rc.Vis.Damage.Enabled=_lanReveal.Damage;
            var at=_lanDrivers.TryGetValue(id,out var drv)?drv.Car.Pos:_car.Pos;
            rc.Buffer.Add(Snapshot.Standing(at,0,LanPoseClock,_params.IdleRpm));
            _remote[id]=rc;
        }
        if(_state==State.Countdown) _lanGoAlert=$"{name} IS BACK"; else _hud.Alert($"{name} IS BACK","JOINED THE RACE AGAIN",3.5f,Hud.Red,Prio.Important);
        LanLog($"{name} is back in the race");
    }
    void LanRescueIn(long id)
    {
        if(!InLanRace || !_net.IsHost || !_lanDrivers.TryGetValue(id,out var d) || _state!=State.Racing || d.Health.Dead || d.Finished || LanRaceClock-d.RescueAt<3 || d.Rescues>=RescueLimit) return;
        d.Rescues++;d.RescueAt=LanRaceClock;LanPutOnRoad(d,false);
    }
    void LanPutOnRoad(LanDriver d,bool repair)
    {
        int i=d.Timer.RescueMetre(new Vector2(d.Car.Pos.X,d.Car.Pos.Z));
        int start=i;
        for(int attempt=0;attempt<8;attempt++) {
            i=(start-attempt*5+_track.Center.Length)%_track.Center.Length;
            var candidate=_track.CenterPos(i)+Vector3.Up*.6f;
            bool blocked=_lanDrivers.Values.Any(other=>other!=d && other.Car.Pos.DistanceSquaredTo(candidate)<25);
            if(!blocked && !_track.Obstacles.Any(o=>o.Center.DistanceTo(new Vector2(candidate.X,candidate.Z))<o.Radius+1.2f)) break;
        }
        var p=_track.Center[i];var dir=_track.CenterDir(i);
        d.Car.Reset(new Vector3(p.X,_track.MeshHeight(p.X,p.Y)+.6f,p.Y),TrackData.YawFor(dir));
        d.Timer.ResetMovementHistory();
        // A rescue keeps gate progress; it cannot advance a lap or skip checkpoints.
        if(repair) {d.Health.Reset(_lanReveal.Damage);d.Tank.Refill();d.DryWait=0;d.Wreck=0;d.Dented=false;d.RepairSerial++;d.BrokenHeadlights=0;}
        LanTransfer(d,repair?"replacement car":"road rescue");      // a joined driver's car moves here only by this explicit transfer
    }

    /// <summary>The host assigns the single field mechanic to the driver who honks nearest the post.</summary>
    void LanMechanicTick(float dt)
    {
        foreach(var d in _lanDrivers.Values) d.Held=false;
        if(!_net.IsHost || _drunks==null || _state!=State.Racing || _net.State!=LanSession.Phase.Race) return;
        if(_lanMechanicTarget!=null && !_lanDrivers.Values.Contains(_lanMechanicTarget))
        {
            _drunksAll.ResetMechanic();
            _lanMechanicTarget=null;
        }
        if(_lanMechanicTarget==null)
        {
            if(_drunksAll.MechanicUp) return;
            Vector2 post=_drunksAll.MechanicPosition;
            _lanMechanicTarget=_lanDrivers.Values
                .Where(d=>!d.Finished && !d.Health.Dead && d.Last.Horn && new Vector2(d.Car.Pos.X,d.Car.Pos.Z).DistanceTo(post)<DrunkMen.HearRange)
                .OrderBy(d=>new Vector2(d.Car.Pos.X,d.Car.Pos.Z).DistanceSquaredTo(post)).FirstOrDefault();
            if(_lanMechanicTarget==null) return;
        }

        var target=_lanMechanicTarget;
        target.DriveOff=_drunksAll.HoldsCar && target.Last.Throttle>.3f ? target.DriveOff+dt : 0;
        if(target.DriveOff>.25f) {target.DriveOff=0;_drunksAll.Interrupt();}
        _drunksAll.MechanicTick(dt,target.Car,true,target.Last.Horn,!target.Health.Dead && (target.Health.Health<.995f || target.Dented),target.Health.Health);
        if(_drunksAll.HoldsCar)
        {
            target.Car.SetControls(false,false,0f,true);
            target.Car.Brake=1;
            target.Car.Neutral=true;
            target.WasHeld=true;
            target.Held=true;      // a joined driver's own machine holds its car (LanCarEvents)
        }
        else if(target.WasHeld && target.Car==_car) {target.Car.Neutral=false;target.WasHeld=false;}
        if(_drunksAll.Repairing)
        {
            if(target.RepairFrom<0) {target.RepairFrom=target.Health.Health;target.DentsKept=1;}
            target.Health.RepairTo(target.RepairFrom+(1-target.RepairFrom)*_drunksAll.RepairProgress);
            if(target.Car==_car) ApplyTrainingPower();
        }
        else target.RepairFrom=-1;
        if(!_drunksAll.MechanicUp) _lanMechanicTarget=null;
    }
    // The exhaust smoke in a LAN race: every machine smokes the cars (own and the others', each by its fuel) from their states; the world's vehicles smoke on the host as in a single
    // game, and the host sends the smoking pipes to the others (LanWorld's smoke trailer), which make the same puffs from them (LanSootTick).
    float[] _lanSootAcc = new float[64];
    void LanCarSmoke(CarSim car, FuelGrade fuel, int slot, float dt)
    {
        if (fuel == FuelGrade.Diesel) _fx.DieselSoot(car, dt, slot);
        else _fx.PetrolSmoke(car, dt, fuel is FuelGrade.Rocket or FuelGrade.Sputnik ? 1.5f : 1f, slot, FuelGrades.PipeXs(fuel));
    }
    void LanSootTick(float dt)
    {
        if (_lanWorld == null || dt <= 0 || _state == State.Paused) return;
        var list = _lanWorld.Soot;
        float age = (Time.GetTicksMsec() - _lanWorld.SootStamp) / 1000f;
        if (age > 0.4f || list.Count == 0) return;      // the host has gone quiet: nothing is still smoking
        if (_lanSootAcc.Length < list.Count) Array.Resize(ref _lanSootAcc, list.Count * 2);
        for (int i = 0; i < list.Count; i++) _fx.SootFrom(list[i], list[i].Pipe + list[i].Vel * age, ref _lanSootAcc[i], dt);
    }

    void LanAuthorityPhysics(float dt)
    {
        _fx.CollectSources = _net.IsHost;
        LanSimClockTick(dt);
        LanContactProbeTick();
        bool racing=_state==State.Racing && _net.State==LanSession.Phase.Race;
        var command=DriverCommand.Of(_car,++_lanSequence,_horn.Pressed);
        command.BrokenHeadlights=(byte)((_carVis.Damage?.HeadlightWorks(true)==false?1:0) | (_carVis.Damage?.HeadlightWorks(false)==false?2:0));
        command.RepairSerial=_net.IsHost && _lanDrivers.TryGetValue(_net.MyId,out var localDriver) ? localDriver.RepairSerial : _lanRepairSerial;
        command.WaitingForGrid=LanGridWaiting;
        command.PoseTime=LanPoseClock;command.Countdown=_state==State.Countdown;
        _maxImpact=0;
        _impactMaterial=ImpactMaterial.Unknown;_impactBroke=false;
        if(_net.IsHost)
        {
            foreach(long id in _lanDrivers.Keys.Where(id=>!_net.Players.ContainsKey(id)).ToArray())
            { _lanCars.Remove(_lanDrivers[id].Car); _lanParked[id]=_lanDrivers[id]; _lanDrivers.Remove(id); }
            if(!_lanDrivers.TryGetValue(_net.MyId,out var own)) return;
            own.Last=command;own.Ack=command.Sequence;
            foreach(var (id,d) in _lanDrivers)
            {
                d.ReportImpact=0;
                if(id!=_net.MyId) {
                    // Every command that came since the last tick is consumed once: its own-physics hit is charged, the newest
                    // drives the copy until the next report. The copy then takes on the driver's newest reported state.
                    foreach(var (seq,c) in d.Pending) {d.ReportImpact=Math.Max(d.ReportImpact,c.Impact);d.Last=c;d.Ack=seq;}
                    d.Pending.Clear();
                    if(LanSession.Now-d.LastInput>.35) d.Last=new DriverCommand {Sequence=d.Ack,Brake=1,Handbrake=1};
                    LanAdoptReport(d);
                    LanBreakClaims(d);
                    d.Last.Apply(d.Car);
                }
                if(d.Health.Dead || d.Finished || _net.State is LanSession.Phase.Results or LanSession.Phase.SessionFinished) {d.Car.ThrottleTarget=0;d.Car.Brake=.6f;}
                // Ignore queued reports from the car replaced before this command was sent.
                d.BrokenHeadlights=d.Last.HeadlightsAfter(d.BrokenHeadlights,d.RepairSerial,_lanReveal.Damage);
                d.Car.PowerScale=d.Tank.Empty ? 0 : FuelGrades.PhysicsPercent(LanRace.Grade(_power))/100f*d.Health.PowerFactor;
                if (d.Tank.Empty) d.Car.ThrottleTarget = d.Car.Throttle = 0;
                if(racing && !d.Timer.Running && !d.Finished) d.Timer.Start();
                d.Impact=d.ReportImpact;d.Material=ImpactMaterial.Unknown;d.ImpactBroke=false;
            }
            _lanReadyCount=_lanDrivers.Values.Count(d=>d.Last.Clutch);
            if(LanGridWaiting && _lanReadyCount==_lanDrivers.Count && _lanReadyCount>0) _net.StartCountdown();
            if(LanGridWaiting) foreach(var d in _lanDrivers.Values)
                if(!d.Last.Clutch) {d.Car.Neutral=true;d.Car.ThrottleTarget=0;}
            LanFalseStartTick(dt,racing);
            _lanCars.Clear();
            if(racing) foreach(var d in _lanDrivers.Values) if(!d.Finished && !d.Health.Dead) _lanCars.Add(d.Car);
            // From here on, whatever moves a joined car other than its own physics step is the host's event for it (LanAccumulate).
            foreach(var d in _lanDrivers.Values) {LanMark(d);d.DPos=d.DVel=d.DAng=Vector3.Zero;d.ContactHit=0;}
            _wood.Tick(dt);_scenery.Tick(dt,_car,true);
            LanMechanicTick(dt);
            TickActors(dt,false,false);TankCrush();
            // Shorter substeps at extreme voted powers prevent tunnelling between hulls.
            var drivers=_lanDrivers.Values.ToArray();
            int steps=CarContacts.Steps(dt,drivers.Max(d=>d.Car.Speed),Substeps);
            for(int s=0;s<steps;s++) {
                foreach(var d in drivers) {
                    bool joined=d.Id!=_net.MyId;
                    if(joined) LanAccumulate(d);
                    d.Car.Step(dt/steps, _state==State.Countdown, LanGridWaiting);
                    if(joined) LanMark(d);      // its own physics: the driver's machine runs that itself
                    // A joined car's own hits (walls, trees) come in its commands; its copy's step only fills the gap between reports.
                    else if(d.Car.LastImpact>d.Impact) {d.Impact=d.Car.LastImpact;d.Material=d.Car.LastImpactMaterial;d.ImpactBroke=d.Car.LastImpactBroke;} }
                if(_babushkas!=null)
                {
                    var ownCar=_car;
                    try { foreach(var d in drivers) {_car=d.Car;_babushkas.CollideCar(d.Car);} }
                    finally {_car=ownCar;}
                }
                for(int a=0;a<drivers.Length;a++) for(int b=a+1;b<drivers.Length;b++) {
                    float hit=CarContacts.Resolve(drivers[a].Car,drivers[b].Car);
                    if(hit>1) {_lanContactCount++;LanContactProbeHit(hit);}
                    NoteContact(drivers[a],hit);NoteContact(drivers[b],hit);
                }
                static void NoteContact(LanDriver d,float hit)
                {
                    if(hit>d.Impact) {d.Impact=hit;d.Material=ImpactMaterial.Metal;d.ImpactBroke=false;}
                    if(hit>d.ContactHit) {d.ContactHit=hit;d.HitLocal=d.Car.LastImpactLocal;d.HitDir=d.Car.LastImpactDir;}
                }
            }
            _maxImpact=own.Impact;_impactMaterial=own.Material;_impactBroke=own.ImpactBroke;TickActors(dt,false,true);
            foreach(var d in drivers) {
                d.PoseAt+=dt;      // the copy drove on for this tick
                _wood.Smash(d.Car);
                if(d.Id!=_net.MyId) {LanAccumulate(d);LanIssueNudge(d);}      // one numbered event for this tick's contacts, babushkas, fences, blasts
                if(racing) {
                    d.Health.Impact(d.Impact,dt);
                    if(_lanReveal.Damage && d.Impact>4f) d.Dented=true;
                    if (!d.Finished && !d.Health.Dead) LanFuelTick(d, dt);
                    if(d.Health.Dead && !d.Finished) {d.Wreck+=dt;if(!d.Out) {d.Out=true;_net.DnfFor(d.Id);LanLog($"driver {d.Id} wrecked: no new car, DNF");}}      // (no replacement: a wreck is DNF, 2026-12-06)
                    if(!d.Finished) d.Timer.Update(dt,new Vector2(d.Car.Pos.X,d.Car.Pos.Z));
                }
            }
            _health.NetworkStatus(own.Health.Health,own.Health.Destroyed);
            _lanWreckLeft=0;
            _timer.CopyNetwork(own.Timer.LapsDone,own.Timer.NextGate,own.Timer.Progress,Math.Max(0,LanRaceClock-own.Total),own.LastLap,own.Best);
            if(racing)
            {
                int gates=Math.Max(1,_track.Center.Length/LapTimer.GateStep);
                foreach(var d in drivers)
                    _lanSharedLightProgress=Math.Max(_lanSharedLightProgress,
                        Math.Clamp(LanRace.Score(d.Timer.LapsDone,d.Timer.NextGate,d.Timer.Progress,
                            _track.Center.Length,LapTimer.GateStep)/gates,0,_lanReveal.Laps));
            }
            // A joined driver gets a new event at once; the unacknowledged ones and the mechanic's hold repeat with every snapshot until acknowledged.
            bool snapTick=++_lanTick%4==0;
            foreach(var (id,d) in _lanDrivers) if(id!=_net.MyId && (d.NewEvent || snapTick)) LanSendCarEvents(d);
            LanMotionProbeHost();
            if(snapTick) foreach(var (id,d) in _lanDrivers) {
                var snap=Snapshot.Of(d.Car,LanSnapTime(d),d.Impact,d.Timer.LapsDone,d.Timer.NextGate,d.Timer.Progress,d.Finished);
                snap.GridReadyCount=_lanReadyCount;
                snap.BrokenHeadlights=d.BrokenHeadlights;
                snap.WorldLightProgress=_lanSharedLightProgress;
                snap.FinishTime=d.Finished?d.Total:-1;snap.Ack=d.Ack;snap.RepairSerial=d.RepairSerial;snap.FuelPickupSerial=d.FuelPickupSerial;snap.MechanicRepairing=d==_lanMechanicTarget && _drunksAll is { Repairing:true };snap.State=d.Car.NetworkState();snap.Refuelling=LanRefuelling(d);snap.FuelLitres=d.Tank.Litres;snap.Health=d.Health.Health;snap.Destroyed=d.Health.Destroyed;snap.WreckLeft=0;
                snap.LapTime=Math.Max(0,LanRaceClock-d.Total);snap.LastLap=d.LastLap;snap.BestLap=d.Best;
                LanMotionProbeSnapshot(d,snap);
                _net.SendSnapshot(id,snap);
                if(id!=_net.MyId && _remote.TryGetValue(id,out var rc)) rc.Buffer.Arrived(_lanSimClock,snap);
            }
            if((_lanWorldClock+=dt)>=.05f) {_lanWorldClock=0;long capT0=System.Diagnostics.Stopwatch.GetTimestamp();_lanCarSpots.Clear();foreach(var d in _lanDrivers.Values) _lanCarSpots.Add(d.Car.Pos);_lanWorld.Cars=_lanCarSpots;_lanWorld.RawOut??=raw=>_net.SendWorldState(raw);_lanWorld.Capture(_actors.Select(a=>a.Node).Concat(_lanExtraRoots),_track.Obstacles,_worldObstacles.Select(o=>o.index).Concat(_lanExtraSlots),(bytes,mesh)=>{if(mesh) _lanMeshLog.Add(bytes);_net.SendWorld(bytes,mesh);},_fx.TakeSootSources(LanNearDriver));LanCaptureProbe(capT0);}
        }
        else
        {
            _wood.Tick(dt);_scenery.Tick(dt,_car,false);
            // The own car moves by this machine's physics only. The host's explicit events (contact outcomes, rescue and
            // replacement transfers) are applied once each, in order; the ordinary snapshot below never touches the car.
            LanApplyCarEvents();
            if(_lanCorrection is {} correction) {
                _lanCorrection=null;
                Vector3 pos=_car.Pos,vel=_car.Vel;var rot=_car.Rot;
                _lanHostGap=Math.Max(_lanHostGap,correction.Pos.DistanceTo(pos));      // how far the host's (delayed) view of the own car is: information only
                if(_net.State is LanSession.Phase.Results or LanSession.Phase.SessionFinished) _lanInputs.Clear();
                else _lanInputs.RemoveAll(c=>c.Sequence<=correction.Ack);
                _health.NetworkStatus(correction.Health,correction.Destroyed);_lanWreckLeft=correction.WreckLeft;
                if (correction.FuelLitres >= 0) _tank.Litres = correction.FuelLitres;
                _lanSharedLightProgress=Math.Max(_lanSharedLightProgress,correction.WorldLightProgress);
                _lanReadyCount=correction.GridReadyCount;
                if(correction.FuelPickupSerial>_lanFuelPickupSerial)
                {
                    _lanFuelPickupSerial=correction.FuelPickupSerial;
                    _hud.Alert(_trackId=="bonus"?"SPASIBO, TOVARISH! +FUEL":"SPASIBO, BABUSHKA! +FUEL",
                        "JERRYCAN RECEIVED - FUEL ADDED",3f,Hud.Gold);
                }
                _refuelling = correction.Refuelling;
                bool repaired=correction.RepairSerial>_lanRepairSerial;
                if(repaired) {_carVis.Damage?.Reset();_lanRepairSerial=correction.RepairSerial;}
                if(!_net.IsHost)
                {
                    if(correction.MechanicRepairing && !_lanMechanicRepairing) _hud.Show("THE MECHANIC IS ON THE JOB","THE ENGINE MENDS BY THE SECOND. THROTTLE BREAKS IT OFF",3f,Hud.Paper);
                    if(!correction.MechanicRepairing && _lanMechanicRepairing && (repaired || Math.Round(correction.Health*100) < 100)) _hud.Show(repaired?"AS GOOD AS NEW!":"REPAIR BROKEN OFF",repaired?"THE MECHANIC'S FEE: A BOTTLE":$"ENGINE AT {Math.Round(correction.Health*100)} %",3f,repaired?Hud.Gold:Hud.Paper,plain:repaired?"REPAIRED":"REPAIR STOPPED");
                }
                _lanMechanicRepairing=correction.MechanicRepairing;
                bool lap=correction.Laps>_timer.LapsDone;
                _timer.CopyNetwork(correction.Laps,correction.NextGate,correction.Progress,correction.LapTime,correction.LastLap,correction.BestLap);
                if(lap && _net.State==LanSession.Phase.Race) LanLap(correction.LastLap);
                if(_net.State==LanSession.Phase.Race) _lanDone=correction.Finished;
                float pull=Math.Max(_car.Pos.DistanceTo(pos),_car.Vel.DistanceTo(vel));
                _lanOwnPull=Math.Max(_lanOwnPull,Math.Max(pull,_car.Rot.IsEqualApprox(rot)?0:1));
                LanMotionProbeClient(correction,pos);
            }
            command.Apply(_car);
            if(LanGridWaiting && !command.Clutch) {_car.Neutral=true;_car.ThrottleTarget=0;}
            LanPenaltyHold(dt);
            // What the host's corrections used to impose on the own car, now applied here from the host's rulings:
            // the engine's power (fuel grade, damage, empty tank), a wreck or the results rolling to a stop, the mechanic's hold.
            _car.PowerScale=_tank.Empty?0:FuelGrades.PhysicsPercent(LanRace.Grade(_power))/100f*_health.PowerFactor;
            if (_tank.Empty) { _car.ThrottleTarget = _car.Throttle = 0; _car.PowerScale = 0; }
            if(_health.Dead || _net.State is LanSession.Phase.Results or LanSession.Phase.SessionFinished) {_car.ThrottleTarget=0;_car.Brake=.6f;}
            if(_lanInbox.Held) {_car.SetControls(false,false,0f,true);_car.Brake=1;_car.Neutral=true;_lanHeldWas=true;}
            else if(_lanHeldWas) {_car.Neutral=false;_lanHeldWas=false;}
            // A stalled connection must not grow the resend list without bound.
            if(_lanInputs.Count>240) _lanInputs.RemoveRange(0,_lanInputs.Count-240);
            command.Impact=LanPredictDrive(command,dt,true);
            if(_net.State==LanSession.Phase.Race) _lanInputs.Add(command);
            if(++_lanTick%4==0)
            {
                double now=LanSession.Now;
                _lanClaims.RemoveAll(c=>c.until<now);
                var motion=new LanMotionReport {StateSeq=command.Sequence,EventAck=_lanInbox.Applied,PoseTime=_lanSimClock,State=_car.NetworkState()};
                foreach(var (claim,_) in _lanClaims) if(motion.Claims.Count<LanMotionReport.MaxClaims) motion.Claims.Add(claim);
                _net.SendInputs(_lanInputs,motion);
            }
        }
        HitFeedback(dt,0,0);
        _carVis.Damage?.Hit(_maxImpact,_car.LastImpactLocal,_car.LastImpactDir,_car,_fx);
        if(_health.Dead && (!_lanWasDead || _health.Destroyed&&!_lanWasDestroyed)) {
            if(_health.Destroyed) _engineFx.Explode(_car,_carVis,_car.Pos);else _engineFx.Seize(_car);
            _hud.Alert("CAR WRECKED - DNF", "THE STATE WILL NOT SEND ANOTHER PYATYORKA. WATCH THE OTHERS",4f,CCCPRacing.UI.Hud.Red);
        }
        if(!_health.Dead && _lanWasDead) {_engineFx.Reset();_carVis.Damage?.Reset();}
        _lanWasDead=_health.Dead;_lanWasDestroyed=_health.Destroyed;
        _snd.EngineLevel=_health.Dead || _tank.Empty?0:1;_snd.Misfire=_health.Smoking?.5f:0;
        _engineFx.Tick(dt,_car,_health);_fx.Emit(_car,dt);
        LanCarSmoke(_car,LanRace.Grade(_power),-1,dt);
        if (_tank.Empty && !_dry) _hud.Alert("OUT OF FUEL", "STOP FOR EMERGENCY FUEL - TEN SECONDS", 4f, Hud.Red);
        _dry = _tank.Empty;
        if (_net.IsHost)
        {
            _refuelling = _lanDrivers.TryGetValue(_net.MyId, out var local) && LanRefuelling(local);
            _depot.Pouring = _lanDrivers.Values.Any(LanRefuelling);
        }
        _lapClock=_timer.LapTime;
        foreach(var rc in _remote.Values)
        {
            bool copy=_net.IsHost && _lanDrivers.ContainsKey(rc.Id);
            rc.Buffer.AdvanceLag(dt);
            float time=rc.Buffer.PresentationTime(_lanSimClock,_car.Pos);
            rc.Buffer.Apply(time,rc.Puppet,dt,ref rc.AppliedTime,copy?null:rc.Smooth);
            if(copy)
            {
                // The host draws its physical copy; what a late report corrects in it melts away on screen only.
                var actual=_lanDrivers[rc.Id].Car;
                var pos=actual.Pos;var rot=actual.Rot.GetRotationQuaternion();
                rc.Smooth.Step(ref pos,ref rot,actual.Vel,dt);
                rc.Puppet.Pos=pos;rc.Puppet.Rot=new Basis(rot);rc.Puppet.Vel=actual.Vel;
            }
            rc.TickEngine(dt);_fx.Emit(rc.Puppet,dt,rc.FxSlot);
            LanCarSmoke(rc.Puppet,rc.Fuel,rc.FxSlot,dt);
        }
        LanReplaySample();
    }

    /// <summary>
    /// The joined driver's own physics tick: the car against the track, its scenery and the shared moving obstacles. Contacts with
    /// the other drivers' cars are not resolved here: the host resolves each once and sends the outcome as a nudge (LanApplyCarEvents),
    /// so the same hit is never applied twice. Returns the hardest own-physics hit, reported to the host for the damage.
    /// </summary>
    float LanPredictDrive(DriverCommand command,float dt,bool feedback)
    {
        int steps=CarContacts.Steps(dt,_car.Speed,Substeps);
        float h=dt/steps,own=0;
        // The last sound state of the own car: a step that ends non-finite (a broken input from outside the car) is undone, the car
        // stays where it was this tick instead of every later step throwing and the car (and its reports) going to infinity.
        byte[] safe=_car.NetworkState();
        for(int s=0;s<steps;s++)
        {
            bool threw=false;
            try {_car.Step(h,command.Countdown,command.WaitingForGrid);}
            catch(ArithmeticException) {threw=true;}      // Math.Sign(NaN) inside the step (QA 2026-12-04)
            if(threw || !_car.Pos.IsFinite() || !_car.Vel.IsFinite() || !_car.AngVel.IsFinite() || !_car.Rot.IsFinite())
            {
                if(_lanNonFinite++==0) GD.PushWarning($"LAN own car physics went non-finite at {_car.Pos}; the step is undone");
                _car.RestoreNetwork(safe);_car.Vel=Vector3.Zero;_car.AngVel=Vector3.Zero;own=0;break;
            }
            own=Math.Max(own,_car.LastImpact);
            if(feedback && _car.LastImpact>_maxImpact)
            {_maxImpact=_car.LastImpact;_impactMaterial=_car.LastImpactMaterial;_impactBroke=_car.LastImpactBroke;}
        }
        return Math.Min(own,500);
    }

    bool LanRefuelling(LanDriver d) => _state == State.Racing && !d.Finished && !d.Health.Dead && d.Tank.Enabled && d.Tank.Fraction < .999f
        && InWorld(Actors.Depot) && _depot.FillsCar(new Vector2(d.Car.Pos.X,d.Car.Pos.Z),d.Car.Speed);

    // Host owns every tank. Depot refuelling keeps the race clock running; a dry,
    // stationary car receives emergency fuel after ten seconds to avoid a permanent DNF.
    void LanFuelTick(LanDriver d, float dt)
    {
        LanRace.TickFuel(d.Tank, d.Car, d.Last.Pad,
            InWorld(Actors.Depot) && _depot.FillsCar(new Vector2(d.Car.Pos.X,d.Car.Pos.Z),d.Car.Speed), dt, ref d.DryWait);
    }

    IEnumerable<CarSim> HindCannonTargets()
    {
        if(_state!=State.Racing) yield break;
        if(InLanRace)
        {
            if(_net.IsHost) foreach(var driver in _lanDrivers.Values) yield return driver.Car;
        }
        else yield return _car;
    }

    // Explosions and cannon rounds affect every authoritative driver, even if an NPC targeted another player.
    bool LanWorldHit(Vector3 p,int kind)
    {
        if(!InLanRace) return false;
        if(!_net.IsHost || _state!=State.Racing) return true;
        _net.SendEffect(p,kind);
        _scenery.Blast(p,kind==3?1.2f:kind==0?Breakables.ShellReach:Breakables.BlastReach);
        foreach(var d in _lanDrivers.Values) {
            float distance=kind==3?ProjectileHits.Distance(d.Car,p):p.DistanceTo(d.Car.Pos);
            float damage=kind switch {0=>EngineHealth.ShellDamage(distance),1=>EngineHealth.JetDamage(distance),2=>EngineHealth.MissileDamage(distance),_=>EngineHealth.CannonDamage(distance)};
            if(damage>=1) d.Health.Destroy("LAN world hit");else d.Health.Damage(damage,"LAN world hit");
            if(_lanReveal.Damage && kind==3 && damage>0) d.Dented=true;
            if(distance<12 && kind!=3)
            {
                Vector3 v=d.Car.Vel,w=d.Car.AngVel;
                d.Car.Blast(p,kind==2?1.5f:1f);
                LanHostNudge(d,d.Car.Vel-v,d.Car.AngVel-w);
            }
        }
        return true;
    }
}
