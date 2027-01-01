using System;
using System.IO;
using System.Linq;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.Track;
using Godot;
namespace CCCPRacing.Tests;
public partial class PhysicsTest
{
    void LanFuelTest()
    {
        var track=TrackBuilder.Build(TrackDef.Load("res://tracks/ilyich.json"));
        var fx=new TyreEffects();AddChild(fx);
        foreach (int key in Enumerable.Range(1, LanRace.FuelCount))
        {
            int fuel=CCCPRacing.Race.Training.PercentForKey(key);
            var grade=(CCCPRacing.Race.FuelGrade)(key-1);
            var host=LanSession.BallotFixture("ilyich");host.StartBallot();
            host.Vote(fuel);
            var client=new LanSession();client.OnPacket(1,host.RevealFixturePacket(true));
            Check(host.Reveal.Power==fuel && client.Reveal.Power==fuel && client.Reveal.Ballots.Where(b=>LanBallot.Voted(b.pct)).All(b=>b.pct==fuel) && client.Reveal.Ballots.Any(b=>b.pct==fuel), $"LAN fuel {grade}: actual ballot and reveal preserve the distinct fuel ID");
            var p=new CarParams();var car=new CarSim(p,track);LanRace.ConfigureCar(car,client.Reveal.Power);
            var solo=new CarParams();CCCPRacing.Race.FuelGrades.ApplyEngine(solo,grade);
            Check(p.Redline==solo.Redline && p.MaxTorque==solo.MaxTorque && p.FinalDrive==solo.FinalDrive && p.DriveFront==solo.DriveFront && p.CenterLock==solo.CenterLock && p.TurboKick==solo.TurboKick && car.PowerScale==CCCPRacing.Race.FuelGrades.PhysicsPercent(grade)/100f && car.TurboGain==CCCPRacing.Race.FuelGrades.TurboGainFor(grade), $"LAN fuel {grade}: authority and prediction use solo engine, turbo and drivetrain");
            var remote=new RemoteCar(2,"FUEL",1,1,p,track,this,fx);remote.ConfigureFuel(fuel);
            var visual=CarVisual.Create(solo,new Color(.7f,.2f,.1f));CCCPRacing.Race.FuelGrades.ApplyVisual(visual,grade);
            Check(remote.Vis.Wing==visual.Wing && remote.Vis.Damage.KitWorn==visual.Damage.KitWorn && remote.Sound.FiveCylinder==(grade==CCCPRacing.Race.FuelGrade.Sputnik) && remote.Sound.Grade==(int)(grade==CCCPRacing.Race.FuelGrade.Sputnik?CCCPRacing.Race.FuelGrade.Rocket:grade), $"LAN fuel {grade}: remote body and engine voice match the fuel");
            car.Reset(track.StartPos,track.StartYaw);
            for(int i=0;i<480;i++) {car.SetControls(1,0,0,false,true);car.Step(Dt);}
            if (car.TurboGain > 0) car.RestoreBoost(.72f); // exercise a loaded turbo, not an idle zero
            var corrected=new CarSim(p,track);LanRace.ConfigureCar(corrected,fuel);corrected.RestoreNetwork(car.NetworkState());
            bool exact=car.Boost==corrected.Boost;
            for(int i=0;i<120;i++) {
                car.SetControls(.7f,0,.1f,false,true);corrected.SetControls(.7f,0,.1f,false,true);
                car.Step(Dt);corrected.Step(Dt);exact &= car.NetworkState().SequenceEqual(corrected.NetworkState());
            }
            Check(exact,$"LAN fuel {grade}: turbo/integrator correction resumes without drift");
            var buffer=new SnapshotBuffer();var snap=Snapshot.Of(car,1,0,0,1,0,false);snap.State=car.NetworkState();buffer.Add(snap);
            float applied=-1;buffer.Apply(1,remote.Puppet,0,ref applied);
            Check(remote.Puppet.Boost==car.Boost,$"LAN fuel {grade}: recorded snapshot restores turbo presentation without live simulation");
            visual.Free();remote.Free();client.Free();host.Free();
        }
        Check(!LanRace.ValidFuel(175) && !LanRace.ValidFuel(0),"LAN fuel: arbitrary power values cannot enter a ballot");
        fx.QueueFree();
    }

    void LanAuthorityTest()
    {
        LanRulesTest();
        LanCanisterTest();
        LanWorldRoundtripTest();
        LanVisualsTest();
        LanPacketRecoveryTest();
        LanWreckVisualTest();
        LanIdleNeutralTest();
        LanHeadlightTest();
        LanContactPredictionTest();
        LanLeavePromptTest();
        LanTrackBallotTest();
        LanObstaclesTest();
        LanSessionScoresTest();
        LanCapacityTest();
        LanReplayAccessTest();
        LanHandbrakeStateTest();
        float own=float.NegativeInfinity;
        Check(CCCPRacing.Race.RaceScene.LanNewer(5f,ref own) && CCCPRacing.Race.RaceScene.LanNewer(5.1f,ref own) && !CCCPRacing.Race.RaceScene.LanNewer(5.05f,ref own) && !CCCPRacing.Race.RaceScene.LanNewer(5.1f,ref own) && CCCPRacing.Race.RaceScene.LanNewer(5.2f,ref own),"LAN: a late or repeated snapshot of the own car is dropped, also after the newer one was applied");
        Check(CCCPRacing.Net.LanSession.LostInRace(3,true,CCCPRacing.Net.LanSession.Phase.Race,false) && CCCPRacing.Net.LanSession.LostInRace(3,true,CCCPRacing.Net.LanSession.Phase.Loading,true) && !CCCPRacing.Net.LanSession.LostInRace(3,true,CCCPRacing.Net.LanSession.Phase.Loading,false) && !CCCPRacing.Net.LanSession.LostInRace(.2,true,CCCPRacing.Net.LanSession.Phase.Loading,true),"LAN: a silent loss while the track loads on the way back is tried again, a closed door is not");
        var p=new CarParams();var ground=new FlatGround();
        CarSim Make(Vector3 pos,Vector3 vel) {var c=new CarSim(p,ground);c.Reset(pos,0);c.Vel=vel;return c;}
        var a=Make(new Vector3(100,.6f,100),new Vector3(10,0,0));
        var b=Make(new Vector3(101.7f,.6f,100),new Vector3(-10,0,0));
        float momentum=(a.Vel+b.Vel).X;float energy=a.Vel.LengthSquared()+b.Vel.LengthSquared();
        float hit=CarContacts.Resolve(a,b);
        Check(hit>15 && (a.Vel-b.Vel).X<0,"LAN: head-on cars exchange impulses and separate");
        Check(Math.Abs((a.Vel+b.Vel).X-momentum)<.001f,"LAN: contacts conserve linear momentum");
        Check(a.Vel.LengthSquared()+b.Vel.LengthSquared()<=energy+.01f,"LAN: contact restitution does not add kinetic energy");
        a=Make(new Vector3(100,.6f,100),new Vector3(10,0,0));b=Make(new Vector3(101.7f,4,100),Vector3.Zero);
        Check(CarContacts.Resolve(a,b)==0 && a.Vel.X==10,"LAN: a jumping car clears a car beneath it");
        a=Make(new Vector3(100,.6f,100),new Vector3(10,0,0));b=Make(new Vector3(101.7f,.6f,102.2f),Vector3.Zero);
        CarContacts.Resolve(a,b);Check(Math.Abs(a.AngVel.Y)+Math.Abs(b.AngVel.Y)>.01f,"LAN: glancing contacts produce yaw");
        a=Make(new Vector3(100,.6f,100),Vector3.Zero);
        for(int i=0;i<240;i++){a.Clutch=i<20;a.SetControls(.9f,.05f,.6f,true,true);a.Step(Dt);}
        byte[] state=a.NetworkState();b=Make(Vector3.Zero,Vector3.Zero);b.RestoreNetwork(state);
        for(int i=0;i<120;i++) {a.SetControls(.7f,0,-.3f,false,true);b.SetControls(.7f,0,-.3f,false,true);a.Step(Dt);b.Step(Dt);}
        Check(a.Pos.DistanceTo(b.Pos)<.00001f && a.Vel.DistanceTo(b.Vel)<.00001f && Math.Abs(a.Rpm-b.Rpm)<.001f,"LAN: restored integrator replays the same controls without drift");
        var cmd=DriverCommand.Of(a,123,true);using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true))cmd.Write(w);m.Position=0;
        var back=DriverCommand.Read(new BinaryReader(m));Check(back.Sequence==123&&back.Horn&&back.Steer==cmd.Steer,"LAN: sequenced driver intent survives the wire");
        var snap=Snapshot.Of(a,2,0,1,4,60,false);snap.State=a.NetworkState();snap.Ack=123;snap.Refuelling=true;snap.FuelLitres=12.3f;snap.Health=.4f;snap.Destroyed=true;snap.WreckLeft=8;snap.FinishTime=72;
        using var sm=new MemoryStream();using(var w=new BinaryWriter(sm,System.Text.Encoding.UTF8,true))snap.Write(w);sm.Position=0;
        var sb=Snapshot.Read(new BinaryReader(sm));Check(sb.Refuelling&&sb.FuelLitres==12.3f&&sb.Ack==123&&sb.Health==.4f&&sb.Destroyed&&sb.WreckLeft==8&&sb.FinishTime==72&&sb.State.SequenceEqual(snap.State),"LAN: authoritative state carries its input acknowledgement and health");
    }
    void LanContactPredictionTest()
    {
        CarSim Make(Vector3 pos,Vector3 vel) {var c=NewCar(new FlatGround());c.Reset(pos,0);c.Vel=vel;return c;}
        float Depth(CarSim a,CarSim b)
        {
            float depth=0;
            foreach(float za in CarSim.CollisionCircleZ) foreach(float zb in CarSim.CollisionCircleZ)
            {
                var d=a.Pos+a.Rot*new Vector3(0,0,za)-b.Pos-b.Rot*new Vector3(0,0,zb);d.Y=0;
                depth=Math.Max(depth,2*CarSim.CollisionRadius-d.Length());
            }
            return depth;
        }
        var a=Make(new(100,.8f,100),new(0,0,10));var b=Make(new(100,.8f,104.4f),new(0,0,-10));
        float hit=CarContacts.Resolve(a,b);
        Check(hit>15 && Depth(a,b)<.001f,"LAN contacts: frontal hulls separate fully in the collision tick");
        a=Make(new(100,.8f,100),new(10,0,0));b=Make(new(101.8f,.8f,100),new(-10,0,0));
        CarContacts.Resolve(a,b);
        Check(Depth(a,b)<.001f,"LAN contacts: side-by-side cars retain no soft penetration gap");
        // (Protocol 18: a joined machine no longer predicts car contacts; the host resolves each once and sends the outcome: LanMotionAuthorityTest.)
        var timing=new SnapshotBuffer();var moving=new Snapshot {Time=2,Pos=new(100,.8f,100)};moving.Frame.Vel=new(20,0,0);timing.Add(moving);
        Check(Math.Abs(timing.PresentationTime(2.04f,new(100,.8f,100))-2.04f)<1e-5,
            "LAN presentation: close contact partner uses the local present, not a fixed 50 ms delay");
        Check(Math.Abs(timing.PresentationTime(2.04f,new(200,.8f,100))-1.99f)<1e-5,
            "LAN presentation: distant cars retain snapshot interpolation");
        Check(Math.Abs(timing.PresentationTime(2.2f,new(100,.8f,100))-2.2f)<1e-5
            && timing.Pose(2.2f,out var late,out _) && timing.Pose(9f,out var held,out _) && late.X<held.X && held.X<=100+20*SnapshotBuffer.MaxExtrapolate+1e-3f,
            "LAN presentation: a late snapshot never throws a close car's time back, and the guess ahead has an end");
        LanSmoothMotionTest();LanWorldDeltaTest(); LanLinkTest();
        Check(CarContacts.Steps(1f/120,100)>2 && CarContacts.Steps(1f/120,10000)==16,
            "LAN contacts: both prediction and host bound high-speed relative travel with extra substeps");
        a=Make(new(100,.8f,100),new(0,0,80));b=Make(new(100,.8f,108),new(0,0,-80));
        hit=0;int steps=CarContacts.Steps(.12f,80);
        for(int i=0;i<steps;i++) {a.Step(.12f/steps);b.Step(.12f/steps);hit=Math.Max(hit,CarContacts.Resolve(a,b));}
        Check(hit>100 && a.Pos.Z<b.Pos.Z && Depth(a,b)<.001f,
            "LAN contacts: fast opposing cars hit before crossing through each other");
        a=Make(new(100,.8f,100),new(0,0,10));b=Make(new(101.86f,.8f,100),Vector3.Zero);var before=a.NetworkState();
        Check(CarContacts.Resolve(a,b)==0 && before.SequenceEqual(a.NetworkState()),
            "LAN contacts: a genuine narrow pass is not turned into a collision");
        LanMotionAuthorityTest();
    }

    /// <summary>
    /// Protocol 18 motion authority (Net/LanMotion.cs): the wire, and every event applied exactly once under loss, duplication,
    /// reordering and delay; a transfer that old reports cannot undo; a host-resolved contact with one shared outcome.
    /// </summary>
    void LanMotionAuthorityTest()
    {
        T Wire<T>(Action<BinaryWriter> write,Func<BinaryReader,T> read)
        {
            using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true))write(w);
            m.Position=0;var r=new BinaryReader(m);var value=read(r);
            if(m.Position!=m.Length) throw new InvalidDataException("trailing bytes");
            return value;
        }
        CarSim Make(Vector3 pos,Vector3 vel) {var c=NewCar(new FlatGround());c.Reset(pos,0);c.Vel=vel;return c;}

        // The snapshot bytes are what LAN replays store: protocol 18 must keep the layout of 11-17.
        var standing=Snapshot.Standing(new Vector3(1,2,3),.5f,4,900);
        int length=Wire(w=>standing.Write(w),r=>{r.BaseStream.Position=r.BaseStream.Length;return (int)r.BaseStream.Length;});
        Check(length==186,$"LAN motion: the snapshot layout (stored in LAN replays) is unchanged, {length} bytes without a car state");
        bool HeaderOk(int protocol)
        {
            try {LanReplayFile.Validate(new LanReplayFile.Header("ilyich","0123456789abcdef","0.929",protocol,5,1,new[]{new LanReplayFile.Player(1,"HOST",0)},100));return true;}
            catch(InvalidDataException) {return false;}
        }
        Check(LanSession.Protocol==22 && HeaderOk(22) && HeaderOk(21) && HeaderOk(20) && HeaderOk(19) && HeaderOk(18) && HeaderOk(17) && HeaderOk(11) && !HeaderOk(23),"LAN motion: live protocol 22; stored LAN replays of 11-22 still open");

        var nudge=new LanCarEvent {Serial=7,Kind=LanCarEvent.Type.Nudge,DPos=new(.1f,0,-.2f),DVel=new(-3,0,1),DAngVel=new(0,.4f,0),Impact=12,HitLocal=new(.5f,.2f,-1.8f),HitDir=new(0,0,1)};
        var n2=Wire(nudge.Write,LanCarEvent.Read);
        Check(n2.Serial==7 && n2.Kind==LanCarEvent.Type.Nudge && n2.DPos==nudge.DPos && n2.DVel==nudge.DVel && n2.DAngVel==nudge.DAngVel && n2.Impact==12 && n2.HitLocal==nudge.HitLocal && n2.HitDir==nudge.HitDir && nudge.WireSize==69,
            "LAN motion: a nudge survives the wire");
        var car=Make(new(10,.8f,20),new(5,0,1));
        var transfer=new LanCarEvent {Serial=8,Kind=LanCarEvent.Type.Transfer,State=car.NetworkState()};
        var t2=Wire(transfer.Write,LanCarEvent.Read);
        Check(t2.Kind==LanCarEvent.Type.Transfer && t2.State.SequenceEqual(car.NetworkState()) && transfer.WireSize==7+transfer.State.Length,"LAN motion: a transfer carries the complete car state");
        bool rejected=false;
        try {Wire(new LanCarEvent {Serial=9,Kind=LanCarEvent.Type.Nudge,DPos=new(40,0,0)}.Write,LanCarEvent.Read);} catch(InvalidDataException) {rejected=true;}
        Check(rejected,"LAN motion: a nudge cannot carry a teleport-sized move");
        rejected=false;
        try {Wire(new LanCarEvent {Serial=0,Kind=LanCarEvent.Type.Nudge}.Write,LanCarEvent.Read);} catch(InvalidDataException) {rejected=true;}
        Check(rejected,"LAN motion: serial 0 is never an event");
        var pen=new LanEventOutbox().Penalty(3f);
        var p2=Wire(pen.Write,LanCarEvent.Read);
        Check(p2.Kind==LanCarEvent.Type.Penalty && p2.Serial==1 && p2.Seconds==3f && pen.WireSize==9,"LAN false start: a penalty event carries its idle seconds and keeps its serial");
        rejected=false;
        try {Wire(new LanCarEvent {Serial=9,Kind=LanCarEvent.Type.Penalty,Seconds=60f}.Write,LanCarEvent.Read);} catch(InvalidDataException) {rejected=true;}
        bool rejected0=false;
        try {Wire(new LanCarEvent {Serial=9,Kind=LanCarEvent.Type.Penalty,Seconds=0f}.Write,LanCarEvent.Read);} catch(InvalidDataException) {rejected0=true;}
        Check(rejected && rejected0,"LAN false start: a penalty of 0 or over 10 seconds is rejected by the reader");
        var penBox=new LanEventInbox();
        penBox.Receive(1,3,false,new[]{new LanCarEvent {Serial=3,Kind=LanCarEvent.Type.Penalty,Seconds=3f},new LanCarEvent {Serial=2,Kind=LanCarEvent.Type.Nudge,DVel=new(1,0,0)},new LanCarEvent {Serial=1,Kind=LanCarEvent.Type.Nudge,DVel=new(1,0,0)}});
        var penGot=penBox.Take();
        Check(penGot.Count==3 && penGot[2].Kind==LanCarEvent.Type.Penalty && penBox.Applied==3,"LAN false start: a penalty arrives in order with the nudges around it, once");
        var report=new LanMotionReport {StateSeq=120,EventAck=7,State=car.NetworkState()};
        report.Claims.Add(new LanBreakClaim {Index=42,Impact=18,Vel=new(10,0,0),Pos=new(1,2,3)});
        var r2=Wire(report.Write,LanMotionReport.Read);
        Check(r2.StateSeq==120 && r2.EventAck==7 && r2.State.SequenceEqual(report.State) && r2.Claims.Count==1 && r2.Claims[0].Index==42 && r2.Claims[0].Impact==18,
            "LAN motion: the driver's own state, acknowledgement and break claim survive the wire");
        var cmd=DriverCommand.Of(car,5,false);cmd.Impact=23.5f;
        Check(Wire(cmd.Write,DriverCommand.Read).Impact==23.5f,"LAN motion: the own physics' hit of a tick reaches the host for the damage");
        int packet=1+4+1+12*Wire(cmd.Write,r=>{DriverCommand.Read(r);return (int)r.BaseStream.Position;})
            +Wire(report.Write,r=>{LanMotionReport.Read(r);return (int)r.BaseStream.Position;});
        Check(packet<1200,$"LAN motion: twelve commands and the car state fit one unfragmented packet ({packet} B)");

        // Joined driver: duplicates, reordering, loss and re-sends; each serial applied once, in order.
        var inbox=new LanEventInbox();
        LanCarEvent N(uint s,float dv) => new() {Serial=s,Kind=LanCarEvent.Type.Nudge,DVel=new(dv,0,0)};
        inbox.Receive(1,3,false,new[]{N(2,2),N(3,3)});                       // 1 lost, 2 and 3 arrive
        Check(inbox.Take().Count==0 && inbox.Applied==0,"LAN motion: a nudge waits for the lost one before it");
        inbox.Receive(2,3,false,new[]{N(1,1),N(2,2),N(3,3)});                // the re-send fills the gap
        var got=inbox.Take();
        Check(got.Select(e=>e.Serial).SequenceEqual(new uint[]{1,2,3}) && inbox.Applied==3 && inbox.Duplicates==2,"LAN motion: a re-send fills the gap; each nudge comes out once, in order");
        inbox.Receive(3,3,false,new[]{N(1,1),N(3,3)});
        Check(inbox.Take().Count==0 && inbox.Duplicates==4,"LAN motion: late and repeated copies are ignored");
        inbox.Receive(4,6,false,new[]{new LanCarEvent {Serial=6,Kind=LanCarEvent.Type.Transfer,State=car.NetworkState()},N(7,1)}); // 4 and 5 lost, then a transfer
        got=inbox.Take();
        Check(got.Count==2 && got[0].Kind==LanCarEvent.Type.Transfer && got[1].Serial==7 && inbox.Applied==7 && inbox.Transfers==1,
            "LAN motion: a transfer goes ahead of lost nudges it replaces, the next nudge follows it");
        inbox.Receive(5,7,false,new[]{N(4,9),N(5,9)});
        Check(inbox.Take().Count==0,"LAN motion: nudges older than an applied transfer never apply afterwards");

        // The mechanic's hold: the packets are unsequenced, so the newest stamp decides. A packet from during the repair that
        // arrives after the release (reordered or delayed) must not hold the car again; its events still count once.
        var hold=new LanEventInbox();
        hold.Receive(10,0,true,System.Array.Empty<LanCarEvent>());
        Check(hold.Held,"LAN motion: the mechanic's hold reaches the driver");
        hold.Receive(12,0,false,System.Array.Empty<LanCarEvent>());
        Check(!hold.Held,"LAN motion: the release reaches the driver");
        hold.Receive(11,1,true,new[]{N(1,1)});
        Check(!hold.Held && hold.LatePackets==1 && hold.Take().Count==1,"LAN motion: a late packet from the repair does not hold the car again (its nudge still applies once)");
        hold.Receive(12,1,true,System.Array.Empty<LanCarEvent>());
        Check(!hold.Held,"LAN motion: a repeated stamp does not change the hold either");
        hold.Receive(13,1,true,System.Array.Empty<LanCarEvent>());
        Check(hold.Held,"LAN motion: a newer hold does hold the car");
        // Host: acknowledgements, stale reports after a transfer, unacknowledged nudges on top of a report.
        var outbox=new LanEventOutbox();
        var copy=Make(new(0,.8f,0),new(20,0,0));
        int firstIssued=outbox.Nudge(Vector3.Zero,new(-8,0,0),Vector3.Zero,15,Vector3.Zero,Vector3.Forward);
        int secondIssued=outbox.Nudge(new(0,0,.1f),new(-1,0,0),Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        var e1=outbox.Pending[0];
        Check(firstIssued==1 && secondIssued==1 && e1.Serial==1 && outbox.Pending[1].Serial==2 && outbox.Pending.Count==2 && outbox.Accepts(0),"LAN motion: the host numbers its nudges; a report before them is still the driver's car");
        var driver=Make(new(0,.8f,0),new(20,0,0));            // the driver has applied nothing yet
        copy.RestoreNetwork(driver.NetworkState());int on=outbox.Reapply(copy,0);
        Check(on==2 && Math.Abs(copy.Vel.X-11)<1e-4f && Math.Abs(copy.Pos.Z-.1f)<1e-5f,"LAN motion: a report made before the nudges gets them on top once (no second hit from the old overlap)");
        outbox.Ack(1);
        driver.Vel+=e1.DVel;copy.RestoreNetwork(driver.NetworkState());on=outbox.Reapply(copy,1);
        Check(on==1 && Math.Abs(copy.Vel.X-11)<1e-4f && outbox.Pending.Count==1,"LAN motion: an acknowledged nudge is in the driver's own state and is not added again");
        outbox.Ack(99);
        Check(outbox.Acked==1,"LAN motion: an acknowledgement of events never issued is ignored");
        var moved=Make(new(50,.8f,50),Vector3.Zero);
        var te=outbox.Transfer(moved.NetworkState());
        Check(te.Serial==3 && outbox.Pending.Count==1 && !outbox.Accepts(2) && outbox.Accepts(3),"LAN motion: after a transfer only reports that applied it may replace the host's copy");
        outbox.Ack(3);
        Check(outbox.Pending.Count==0,"LAN motion: an applied transfer is no longer re-sent");
        // Overflow: a driver who acknowledges nothing. The changes past MaxPending wait, merged, and go out as nudges when the
        // driver acknowledges; nothing ever becomes an absolute state (that would move the car to the host's view of it).
        var spam=new LanEventOutbox();
        for(int i=0;i<LanEventOutbox.MaxPending+20;i++) spam.Nudge(Vector3.Zero,Vector3.One,Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        Check(spam.Pending.Count==LanEventOutbox.MaxPending && spam.Pending.All(e=>e.Kind==LanCarEvent.Type.Nudge) && spam.Deferred && spam.TransferSerial==0 && spam.Accepts(0),
            "LAN motion: a full event list never turns into a transfer; the newer changes wait");
        var waitCopy=Make(new(0,.8f,0),Vector3.Zero);
        spam.Reapply(waitCopy,0);
        Check(Math.Abs(waitCopy.Vel.X-(LanEventOutbox.MaxPending+20))<1e-2f,"LAN motion: a waiting change still goes on top of a report (the host's outcome includes it)");
        int freed=spam.Ack(10);
        float sum=spam.Pending.Sum(e=>e.DVel.X);
        Check(freed==1 && !spam.Deferred && spam.Pending.Count==LanEventOutbox.MaxPending-9 && Math.Abs(sum-(LanEventOutbox.MaxPending+20-10))<1e-2f,
            $"LAN motion: an acknowledgement lets the waiting change out as one nudge; nothing is lost ({freed}, {sum})");
        // A single change beyond any real contact (12 m or 450 m/s in a tick) or non-finite is a host fault: never sent, neither
        // as a nudge nor as a transfer; the driver's own physics stands. The hit speed of a real one is capped.
        var wild=new LanEventOutbox();
        int far=wild.Nudge(new(12,0,0),Vector3.Zero,Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        int fast=wild.Nudge(Vector3.Zero,new(0,0,450),Vector3.Zero,40,Vector3.Zero,Vector3.Forward);
        int bad=wild.Nudge(new(float.NaN,0,0),Vector3.Zero,Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        wild.Nudge(Vector3.Zero,new(1,0,0),Vector3.Zero,900,Vector3.Zero,Vector3.Zero);
        var wf=wild.Pending[^1];
        Check(far==0 && fast==0 && bad==0 && wild.Dropped==3 && wild.Pending.Count==1 && wild.TransferSerial==0 && wf.Impact==500 && Wire(wf.Write,LanCarEvent.Read).Serial==wf.Serial,
            "LAN motion: an impossible or non-finite change is never sent (no nudge, no transfer); the hit speed is capped");
        // A waiting backlog of real changes that adds up past one nudge's bounds: in-bounds pieces in order, their sum the backlog.
        var backlog=new LanEventOutbox();
        for(int i=0;i<LanEventOutbox.MaxPending;i++) backlog.Nudge(Vector3.Zero,new(.1f,0,0),Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        for(int i=0;i<30;i++) backlog.Nudge(new(.5f,0,0),new(10,0,0),Vector3.Zero,i==0?40:0,new(0,0,1),Vector3.Forward);
        int pieces=backlog.Ack(3);
        var parts=backlog.Pending.Skip(LanEventOutbox.MaxPending-3).ToList();
        Vector3 sumPos=Vector3.Zero,sumVel=Vector3.Zero;foreach(var p in parts){sumPos+=p.DPos;sumVel+=p.DVel;}
        Check(pieces==2 && parts.Count==2 && parts.All(p=>p.Kind==LanCarEvent.Type.Nudge && LanCarEvent.NudgeInBounds(p.DPos,p.DVel,p.DAngVel,p.Impact,p.HitLocal,p.HitDir))
              && sumPos.DistanceTo(new(15,0,0))<1e-3f && sumVel.DistanceTo(new(300,0,0))<1e-2f && parts[0].Impact==40 && parts[1].Impact==0
              && parts.All(p=>Wire(p.Write,LanCarEvent.Read).Serial==p.Serial) && backlog.TransferSerial==0 && backlog.Split==1 && !backlog.Deferred,
            $"LAN motion: a waiting backlog past one nudge's bounds goes as in-bounds nudges that add up to it, never as a transfer ({pieces} pieces)");
        var many=new LanEventOutbox();
        for(int i=0;i<40;i++) many.Nudge(Vector3.Zero,Vector3.One,Vector3.Zero,0,Vector3.Zero,Vector3.Zero);
        var first=many.Sendable(1100);
        Check(first.Count==15 && first[0].Serial==1 && first.Sum(e=>e.WireSize)<=1100,"LAN motion: a long event list is sent oldest first within one packet");

        // End to end, both machines: the driver's own car drives on its physics; ordinary state never moves it; the host's copy
        // follows the driver's reports; one host-resolved contact is applied once by the driver despite 30 % loss and 60 ms delay.
        var ground=new FlatGround();
        var own=NewCar(ground);own.Reset(new(0,.6f,0),0);own.Vel=own.Forward*15;
        var hostCopy=NewCar(ground);hostCopy.RestoreNetwork(own.NetworkState());
        var hostCar=NewCar(ground);hostCar.Reset(own.Pos+own.Forward*30,0);hostCar.SetControls(false,true,0,false);
        var rng=new Random(18);
        var hostBox=new LanEventOutbox();var driverBox=new LanEventInbox();
        var toHost=new System.Collections.Generic.List<(int at,byte[] bytes)>();var toDriver=new System.Collections.Generic.List<(int at,byte[] bytes)>();
        const int delay=7;      // ticks of 1/120 s each way
        uint seq=0,adoptedSeq=0;int hits=0,applied=0;float maxPull=0;
        for(int tick=0;tick<600;tick++)
        {
            // driver
            foreach(var (at,bytes) in toDriver.Where(p=>p.at<=tick).ToList())
            {
                toDriver.Remove((at,bytes));
                var list=Wire(w=>w.Write(bytes),r=>{int n=r.ReadByte();var l=new System.Collections.Generic.List<LanCarEvent>();for(int i=0;i<n;i++)l.Add(LanCarEvent.Read(r));return l;});
                var keep=own.Pos;
                driverBox.Receive((uint)at,hostBox.Issued,false,list);
                maxPull=Math.Max(maxPull,own.Pos.DistanceTo(keep));      // receiving never moves the car
            }
            foreach(var e in driverBox.Take()) {own.Pos+=e.DPos;own.Vel+=e.DVel;own.AngVel+=e.DAngVel;applied++;}
            bool gas=tick<420;      // drive into the standing car, then brake and let the events drain
            own.SetControls(gas,!gas,0,false);own.Step(Dt);seq++;
            if(tick%4==0 && rng.NextDouble()>.3) {
                var rep=new LanMotionReport {StateSeq=seq,EventAck=driverBox.Applied,State=own.NetworkState()};
                toHost.Add((tick+delay,Wire(w=>rep.Write(w),r=>{r.BaseStream.Position=0;return r.ReadBytes((int)r.BaseStream.Length);})));
            }
            // host
            LanMotionReport newest=null;
            foreach(var (at,bytes) in toHost.Where(p=>p.at<=tick).ToList()) {toHost.Remove((at,bytes));var m=Wire(w=>w.Write(bytes),LanMotionReport.Read);hostBox.Ack(m.EventAck);if(m.StateSeq>adoptedSeq && (newest==null||m.StateSeq>newest.StateSeq)) newest=m;}
            if(newest!=null && hostBox.Accepts(newest.EventAck)) {hostCopy.RestoreNetwork(newest.State);hostBox.Reapply(hostCopy,newest.EventAck);adoptedSeq=newest.StateSeq;}
            hostCopy.SetControls(gas,!gas,0,false);hostCopy.Step(Dt);hostCar.Step(Dt);
            Vector3 p0=hostCopy.Pos,v0=hostCopy.Vel,w0=hostCopy.AngVel;
            float hit=CarContacts.Resolve(hostCopy,hostCar);
            if(hit>3) hits++;
            if(hostCopy.Pos!=p0 || hostCopy.Vel!=v0 || hostCopy.AngVel!=w0)
                hostBox.Nudge(hostCopy.Pos-p0,hostCopy.Vel-v0,hostCopy.AngVel-w0,hit,hostCopy.LastImpactLocal,hostCopy.LastImpactDir);
            if(hostBox.Pending.Count>0 && rng.NextDouble()>.3)
            {
                var send=hostBox.Sendable(1100);
                toDriver.Add((tick+delay,Wire(w=>{w.Write((byte)send.Count);foreach(var e in send)e.Write(w);},r=>{r.BaseStream.Position=0;return r.ReadBytes((int)r.BaseStream.Length);})));
            }
        }
        GD.Print($"  LAN motion end-to-end: hard hits {hits}, issued {hostBox.Issued}, applied {driverBox.Applied} ({applied} events), re-sent copies {driverBox.Duplicates}, host copy {hostCopy.Pos.DistanceTo(own.Pos):F2} m behind the driver");
        Check(hits==1,$"LAN motion: one hard host contact, no repeat from the driver's delayed pre-hit reports ({hits})");
        Check(driverBox.Applied==hostBox.Issued && applied==hostBox.Issued && driverBox.Duplicates>0,"LAN motion: every host event applied exactly once under 30 % loss, 60 ms delay and re-sends");
        Check(maxPull==0,"LAN motion: receiving the host's packets never moves the driver's car; only applying an event does");
        Check(hostCopy.Pos.DistanceTo(own.Pos)<3,"LAN motion: the host's copy follows the driver's real driving");
    }

    void LanHeadlightTest()
    {
        var track=TrackBuilder.Build(TrackDef.Load("res://tracks/ilyich.json"));
        var fx=new TyreEffects();AddChild(fx);fx.Init(track);
        var owner=CarVisual.Create(new CarParams(),new Color(.7f,.13f,.1f));AddChild(owner);owner.Damage.Enabled=true;
        var car=new CarSim(new CarParams(),track);car.Reset(track.StartPos,track.StartYaw);
        owner.Damage.ShootHeadlamp(car,fx);
        byte broken=(byte)((owner.Damage.HeadlightWorks(true)?0:1)|(owner.Damage.HeadlightWorks(false)?0:2));
        Check(broken==1,"LAN headlights: actual headlamp damage supplies the left-only owner report");
        var command=DriverCommand.Of(car,1,false);command.BrokenHeadlights=broken;command.RepairSerial=2;
        using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true))command.Write(w);m.Position=0;
        var report=DriverCommand.Read(new BinaryReader(m));
        Check(report.BrokenHeadlights==1 && report.RepairSerial==2,"LAN headlights: owner report and repair generation survive input wire");
        Check(report.HeadlightsAfter(0,3,true)==0 && report.HeadlightsAfter(2,3,true)==2,
            "LAN headlights: old repair-generation reports cannot break repaired lamps or overwrite current state");
        Check(report.HeadlightsAfter(3,2,false)==0,"LAN headlights: damage OFF suppresses reported lamp failures");
        var remote=new RemoteCar(2,"LAMPS",1,1,new CarParams(),track,this,fx);
        Snapshot Wire(Snapshot s)
        {
            using var stream=new MemoryStream();using(var w=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))s.Write(w);
            stream.Position=0;return Snapshot.Read(new BinaryReader(stream));
        }
        int bulbs() => remote.Lights.GetChildren().OfType<MeshInstance3D>().Count(n=>n.Position.Z<0 && n.Visible);
        var beam=remote.Lights.GetChildren().OfType<SpotLight3D>().Single();
        var first=Wire(new Snapshot {Time=1,BrokenHeadlights=report.HeadlightsAfter(0,2,true),RepairSerial=2,Refuelling=true});
        Check(first.BrokenHeadlights==1 && first.Refuelling,"LAN headlights: snapshot preserves lamp bits beside existing flags");
        remote.Buffer.Add(first);remote.UpdateLights(1,1);
        Check(bulbs()==1 && beam.Visible && beam.Position.X>0,"LAN headlights: observer shows only the right bulb and moves the combined beam right");
        remote.Buffer.Add(Wire(new Snapshot {Time=3,BrokenHeadlights=3,RepairSerial=2})); // time 2 was lost
        remote.UpdateLights(1,1);
        Check(bulbs()==0 && !beam.Visible,"LAN headlights: next full snapshot recovers a missed failure and extinguishes both lamps and beam");
        remote.Buffer.Add(Wire(new Snapshot {Time=2,BrokenHeadlights=0,RepairSerial=2}));remote.UpdateLights(1,1);
        Check(bulbs()==0 && !beam.Visible,"LAN headlights: out-of-order old healthy snapshot cannot relight broken lamps");
        remote.Buffer.Add(Wire(new Snapshot {Time=4,BrokenHeadlights=0,RepairSerial=3}));remote.TickEngine(0);remote.UpdateLights(1,1);
        Check(bulbs()==2 && beam.Visible && Math.Abs(beam.Position.X)<.001f,"LAN headlights: repaired/replacement car restores both observer lamps and centered beam");
        remote.Buffer.Add(Wire(new Snapshot {Time=5,BrokenHeadlights=2,RepairSerial=3}));remote.UpdateLights(1,1);
        Check(bulbs()==1 && beam.Visible && beam.Position.X<0,"LAN headlights: right-only failure leaves the left bulb and beam working");
        remote.UpdateLights(1,0);
        Check(bulbs()==0 && !beam.Visible,"LAN headlights: daylight still switches off remote lamps");
        remote.Free();owner.QueueFree();fx.QueueFree();
    }

    void LanIdleNeutralTest()
    {
        CarSim Idle()
        {
            var c=NewCar(new FlatGround());
            for(int i=0;i<240;i++) {c.SetControls(false,false,0,false);c.Step(Dt);}
            return c;
        }
        var idle=Idle();
        Check(idle.Neutral,"LAN neutral fixture: stopped automatic gearbox rests in N");
        var restored=Idle();restored.RestoreNetwork(idle.NetworkState());
        restored.SetControls(true,false,0,false);
        for(int i=0;i<240;i++) restored.Step(Dt);
        GD.Print($"  LAN idle restore: neutral {restored.Neutral}, explicit {restored.ExplicitNeutral}, speed {restored.Speed:F2}, gear {restored.Gear}");
        Check(!restored.Neutral && restored.Speed>1,"LAN: authoritative idle correction can accelerate out of N");
        var joined=Idle();
        var host=Idle();
        DriverCommand Wire(DriverCommand c)
        {
            using var m=new MemoryStream();
            using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true))c.Write(w);
            m.Position=0;return DriverCommand.Read(new BinaryReader(m));
        }
        for(uint i=0;i<240;i++)
        {
            joined.SetControls(false,false,0,false);
            Wire(DriverCommand.Of(joined,i,false)).Apply(host);host.Step(Dt);
            joined.RestoreNetwork(host.NetworkState());
        }
        for(uint i=240;i<720;i++)
        {
            joined.SetControls(true,false,0,false);
            var command=Wire(DriverCommand.Of(joined,i,false));
            command.Apply(host);host.Step(Dt);
            joined.RestoreNetwork(host.NetworkState());
        }
        GD.Print($"  LAN joined idle: neutral {host.Neutral}, explicit {host.ExplicitNeutral}, speed {host.Speed:F2}, gear {host.Gear}");
        Check(!host.Neutral && host.Speed>5 && host.Gear>1,"LAN: joined driver launches and shifts after repeated idle input/correction round trips");
        for(int i=0;i<1440;i++) {host.SetControls(false,false,0,true);host.Brake=1;host.Step(Dt);}
        joined.RestoreNetwork(host.NetworkState());
        Check(joined.Neutral && !joined.ExplicitNeutral,"LAN: correction preserves automatic N after stopping");
        for(uint i=722;i<1202;i++)
        {
            joined.SetControls(1f,0f,0,false,true);
            Wire(DriverCommand.Of(joined,i,false)).Apply(host);host.Step(Dt);
            joined.RestoreNetwork(host.NetworkState());
        }
        Check(!host.Neutral && host.Speed>5,"LAN: controller throttle restarts a stopped joined car after corrections");
        var reverse=Idle();reverse.RestoreNetwork(Idle().NetworkState());
        reverse.SetControls(0f,1f,0,false,true);
        var reversing=Idle();Wire(DriverCommand.Of(reverse,1203,false)).Apply(reversing);
        for(int i=0;i<240;i++) reversing.Step(Dt);
        Check(!reversing.Neutral && reversing.Gear<0 && reversing.ForwardSpeed< -1,"LAN: controller reverse from idle N reaches the authoritative car");
        host.Neutral=true;joined.RestoreNetwork(host.NetworkState());
        joined.SetControls(true,false,0,false);
        Wire(DriverCommand.Of(joined,721,false)).Apply(host);
        Check(host.Neutral && joined.Neutral,"LAN: explicit service/start neutral survives correction and throttle intent");
        host.Neutral=false;host.Clutch=true;host.SetControls(true,false,0,false);
        joined.RestoreNetwork(host.NetworkState());
        Check(joined.Clutch && joined.Disengaged,"LAN: authoritative correction preserves held clutch independently of neutral");
    }
    void LanRulesTest()
    {
        float[] light={0,2,4,6,10,12};
        bool stages=true;
        for(int lap=0;lap<light.Length;lap++) stages &= Math.Abs(CCCPRacing.Race.RaceScene.LanLightClock(lap,0)-light[lap])<1e-5f;
        Check(stages && Math.Abs(CCCPRacing.Race.RaceScene.LanLightClock(3.5f,0)-8)<1e-5f,
            "LAN lighting: the leader advances through day, sunset, dusk, night and dawn in five laps");
        var p = new CarParams();
        var car = new CarSim(p, new FlatGround());
        car.Reset(new Vector3(0, .6f, 0), 0);
        car.Throttle = 1; car.Rpm = p.Redline;
        foreach (bool damage in new[] { false, true })
        foreach (bool fuel in new[] { false, true })
        {
            var health = new EngineHealth(); health.Reset(damage);
            var tank = new FuelTank(p) { Enabled = fuel };
            float before = tank.Litres, wait = 0;
            health.Impact(30, 1f/120);
            LanRace.TickFuel(tank, car, false, false, 1, ref wait);
            Check((health.Health < 1) == damage && (tank.Litres < before) == fuel,
                $"LAN rules: damage {damage}, consumption {fuel} operate independently");
        }
        var supply = new FuelTank(p) { Enabled = true };
        supply.Refill(.2f); float dryWait = 0, start = supply.Litres;
        LanRace.TickFuel(supply, car, false, true, 1, ref dryWait);
        Check(supply.Litres > start, "LAN fuel: depot supplies fuel while the race continues");
        supply.Refill(0);
        LanRace.TickFuel(supply, car, false, false, 9, ref dryWait);
        Check(supply.Empty, "LAN fuel: emergency supply cannot refill before ten stopped seconds");
        LanRace.TickFuel(supply, car, false, false, 1, ref dryWait);
        Check(supply.Fraction == 1 && dryWait == 0, "LAN fuel: ten stopped seconds revive an empty tank");
        supply.Refill(0); dryWait = 9; car.Vel = Vector3.Forward * 5;
        LanRace.TickFuel(supply, car, false, false, 1, ref dryWait);
        Check(supply.Empty && dryWait == 0, "LAN fuel: moving resets the emergency supply wait");
    }

    void LanCanisterTest()
    {
        var track=TrackBuilder.Build(TrackDef.Load("res://tracks/bonus.json"));
        var people=new Troopers();AddChild(people);people.Init(track,4);people.Canisters=true;
        var p=new CarParams();
        var first=new CarSim(p,track);first.Reset(new Vector3(-500,.6f,-500),0);
        var second=new CarSim(p,track);
        people.AimPass(second,1,60,50f/3.6f,10f,2f);
        CarSim receiver=null;
        people.CanCaughtForCar+=(car,_)=>receiver=car;
        for(int i=0;i<360 && receiver==null;i++)
        {
            second.SetControls(true,false,0f,false);
            second.Step(Dt);
            people.Tick(Dt,first,0,null,false,new[] {first,second});
        }
        if(receiver==null) GD.Print($"  LAN canister fixture: car {second.Pos}, trooper {people.WalkerPosition(1)}, speed {second.Speed:F1}");
        Check(receiver==second,"LAN fuel: a thrown can follows and credits its intended car, not the host car");
        people.QueueFree();
    }

    void LanWorldRoundtripTest()
    {
        var host=new Node3D();var client=new Node3D();AddChild(host);AddChild(client);
        var actor=new Node3D();host.AddChild(actor);
        var mesh=new MeshInstance3D {Mesh=new BoxMesh {Size=new Vector3(2,1,3)},Position=new Vector3(12,2,18)};
        actor.AddChild(mesh);
        var sender=new LanWorld(host);var receiver=new LanWorld(client);
        var hostObstacles=new System.Collections.Generic.List<CCCPRacing.Track.Obstacle> {new(new Vector2(12,18),2,new Vector2(3,4))};
        var clientObstacles=new System.Collections.Generic.List<CCCPRacing.Track.Obstacle> {new(Vector2.Zero,.1f)};
        void Deliver(byte[] bytes,bool prototype) {if(prototype) receiver.MeshIn(bytes);else receiver.StateIn(bytes,clientObstacles);}
        sender.Capture(new[]{actor},hostObstacles,new[]{0},Deliver);
        var root=(Node3D)client.GetChild(0);var replica=(MeshInstance3D)root.GetChild(0);
        Check(receiver.ReplicaCount==1 && replica.GlobalPosition.DistanceTo(mesh.GlobalPosition)<.001f && replica.Mesh.GetSurfaceCount()==1,"LAN: procedural actor geometry and pose survive world replication");
        Check(clientObstacles[0]==hostObstacles[0],"LAN: moving obstacle position, size and velocity are shared");
        // Drop a complete world update. A later full state must recover without a delta dependency.
        mesh.Position+=Vector3.Right*5;
        sender.Capture(new[]{actor},hostObstacles,new[]{0},(_,_)=>{});
        mesh.Position+=Vector3.Right*3;mesh.Visible=false;
        sender.Capture(new[]{actor},hostObstacles,new[]{0},Deliver);receiver.Frame(1);
        Check(!replica.Visible && replica.GlobalPosition.DistanceTo(mesh.GlobalPosition)<.001f,"LAN: next world state recovers a lost update and shares visibility");
        // The smoking pipes travel with the state: the same pipes come out, a state without them leaves none.
        var pipes=new System.Collections.Generic.List<CCCPRacing.Car.TyreEffects.SootSource> {new(new Vector3(1,2,3),new Vector3(0,0,1),new Vector3(0,0,-5),.5f,1.8f,false),new(new Vector3(4,5,6),new Vector3(1,0,0),Vector3.Zero,0f,2.5f,true)};
        sender.Capture(new[]{actor},hostObstacles,new[]{0},Deliver,pipes);
        Check(receiver.Soot.Count==2 && receiver.Soot[0]==pipes[0] && receiver.Soot[1]==pipes[1],"LAN: the smoking pipes of the world's vehicles reach the other machines");
        sender.Capture(new[]{actor},hostObstacles,new[]{0},Deliver);
        Check(receiver.Soot.Count==0,"LAN: a world state without smoke leaves none");
        sender.Free();receiver.Free();

        // A mesh freed between the tree walk and a capture that reuses the walk (a blast, a smashed thing late in a race:
        // QA, Poligon 17, 2026-12-04). The node count once included it, so every later field shifted: the drivers read garbage
        // moving obstacles (the own car went to NaN and infinity) and then "world obstacles"/end of stream on every state.
        var doomed=new MeshInstance3D {Mesh=new BoxMesh(),Position=new Vector3(3,1,4)};actor.AddChild(doomed);
        var sender2=new LanWorld(host);var client2=new Node3D();AddChild(client2);var receiver2=new LanWorld(client2);
        var clientObstacles2=new System.Collections.Generic.List<CCCPRacing.Track.Obstacle> {new(Vector2.Zero,.1f)};
        string failure=null;
        void Deliver2(byte[] bytes,bool prototype) {
            try {if(prototype) receiver2.MeshIn(bytes);else receiver2.StateIn(bytes,clientObstacles2);}
            catch(Exception e) when (e is InvalidDataException or EndOfStreamException) {failure=e.Message;}
        }
        sender2.Capture(new[]{actor},hostObstacles,new[]{0},Deliver2);      // walks the tree (the walk is reused for the next captures)
        doomed.Free();
        hostObstacles[0]=hostObstacles[0] with {Center=new Vector2(40,50)};
        sender2.Capture(new[]{actor},hostObstacles,new[]{0},Deliver2,pipes);
        Check(failure==null && clientObstacles2[0]==hostObstacles[0] && receiver2.Soot.Count==2,
            $"LAN: a mesh freed since the world walk leaves the state readable to the end (obstacles and smoke intact: {failure ?? "read"})");
        // A moving obstacle with an absurd size or speed (a broken or hostile state) is not taken into the car physics.
        var sane=clientObstacles2[0];
        hostObstacles[0]=hostObstacles[0] with {Radius=1e30f};
        sender2.Capture(new[]{actor},hostObstacles,new[]{0},Deliver2);
        hostObstacles[0]=hostObstacles[0] with {Radius=2,Velocity=new Vector2(1e20f,0)};
        sender2.Capture(new[]{actor},hostObstacles,new[]{0},Deliver2);
        Check(failure==null && clientObstacles2[0]==sane,"LAN: an obstacle with an absurd radius or speed is never taken from a world state");
        // A state that breaks part-way changes no obstacle (they were once written before the read failed).
        byte[] broken;
        using(var raw=new MemoryStream()) {
            using(var w=new BinaryWriter(raw,System.Text.Encoding.UTF8,true)) {w.Write(0);w.Write(1);w.Write(0);w.Write(7f);w.Write(8f);w.Write(2f);w.Write(0f);w.Write(0f);w.Write(99999);}      // no nodes, one obstacle, then an impossible sound count
            using var packed=new MemoryStream();
            using(var z=new System.IO.Compression.BrotliStream(packed,System.IO.Compression.CompressionLevel.Fastest,true)) z.Write(raw.ToArray());
            broken=packed.ToArray();
        }
        Deliver2(broken,false);
        Check(failure=="world sounds" && clientObstacles2[0]==sane,$"LAN: a world state that fails part-way moves no obstacle ({failure})");
        sender2.Free();receiver2.Free();host.QueueFree();client.QueueFree();client2.QueueFree();
    }

    void LanPacketRecoveryTest()
    {
        var net=new LanSession();byte[] received=null;int delivered=0;
        net.WorldIn+=bytes=>{received=bytes;delivered++;};
        // A real world packet of three fragments: no parts, and a tail that does not compress.
        var whole=new byte[4+2200];new Random(37).NextBytes(whole.AsSpan(4));
        byte[] source=new LanWorldDelta.Encoder().Encode(whole);
        Check(source.Length>2000 && source.Length<=3000,$"LAN: the recovery packet has three fragments ({source.Length} bytes)");
        var parity=new byte[1000];for(int i=0;i<source.Length;i++)parity[i%1000]^=source[i];
        void Part(uint frame,int part) {
            using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true)) {
                w.Write(frame);w.Write((ushort)part);w.Write((ushort)3);w.Write(source.Length);
                byte[] payload=part==3?parity:source.Skip(part*1000).Take(1000).ToArray();
                w.Write((ushort)payload.Length);w.Write(payload);
            }
            m.Position=0;net.ReadWorldPart(new BinaryReader(m));
        }
        Part(10,3);Part(10,2);Part(10,0); // parity arrives first, middle fragment is lost
        Check(delivered==1 && LanWorldDelta.RawBody(received).SequenceEqual(whole),"LAN: parity recovers a missing fragment despite packet reordering");
        Part(10,1);Part(9,0);Part(9,1);Part(9,2);
        Check(delivered==1,"LAN: duplicate and older world frames cannot rewind the world");
        Part(11,0);Part(11,3); // two data fragments lost: wait for the next frame
        Part(12,0);Part(12,1);Part(12,2);
        Check(delivered==2 && LanWorldDelta.RawBody(received).SequenceEqual(whole),"LAN: unrecoverable loss is replaced by the next complete world frame");
        // A relayed client's reject message must have no effect on this client session.
        bool closed=false;net.Closed+=_=>closed=true;
        using var rejected=new MemoryStream();using(var w=new BinaryWriter(rejected,System.Text.Encoding.UTF8,true)){w.Write((byte)2);w.Write("spoof");}
        net.OnPacket(99,rejected.ToArray());
        Check(!closed,"LAN: client lifecycle packets are accepted only from the host");
        string required=null;net.TrackRequired+=track=>required=track;
        using var redirect=new MemoryStream();
        using(var w=new BinaryWriter(redirect,System.Text.Encoding.UTF8,true)){w.Write((byte)21);w.Write("siberia");}
        net.OnPacket(99,redirect.ToArray());
        Check(required==null,"LAN: another client cannot redirect our track");
        net.OnPacket(1,redirect.ToArray());
        Check(required=="siberia","LAN: the host supplies the track before lobby admission");
        net.Free();
    }

    void LanWreckVisualTest()
    {
        var track=CCCPRacing.Track.TrackBuilder.Build(CCCPRacing.Track.TrackDef.Load("res://tracks/bonus.json"));
        var timer=new CCCPRacing.Race.LapTimer(track);timer.Start();
        for(int i=0;i<track.Center.Length-1;i++) timer.Update(1f/120,track.Center[i]);
        timer.ResetMovementHistory();timer.Update(1f/120,track.Center[track.Center.Length-37]);
        Check(timer.LapsDone==0,"LAN: rescue teleport near the finish cannot award a lap");
        var fx=new TyreEffects();AddChild(fx);fx.Init(track);
        var remote=new RemoteCar(2,"TEST",1,1,new CarParams(),track,this,fx);
        remote.Puppet.Reset(track.StartPos,track.StartYaw);
        remote.Buffer.Add(new Snapshot {Time=0,Health=0,Destroyed=true,WreckLeft=10});
        remote.TickEngine(1f/120);remote.UpdateSound(track.StartPos,1,false);
        Check(remote.Health.Destroyed && remote.Sound.EngineLevel==0,"LAN: a replicated wreck starts its visual effects and silences its engine");
        remote.Buffer.Add(new Snapshot {Time=1,Health=1});
        remote.TickEngine(1f/120);remote.UpdateSound(track.StartPos,1,false);
        Check(!remote.Health.Dead && !remote.Health.Destroyed && remote.Sound.EngineLevel==1,"LAN: replicated replacement clears the wreck and restores its engine");
        remote.Free();fx.QueueFree();
    }

}
