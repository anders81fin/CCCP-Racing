using System;
using System.Collections.Generic;
using System.Linq;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>A car on a 40 m bend at 25 m/s seen through a jittery network (30 snapshots a second, late and lost ones): the drawn car
    /// must move evenly from tick to tick and turn with the bend. The same stream without the smoother is the comparison.</summary>
    void LanSmoothMotionTest()
    {
        const float R=40,V=25,Dt=1f/120;const double W=V/R;
        (float worst,float turn,float off,float lag) Run(bool near,bool smooth,Func<Random,double> late,double loss)
        {
            var rng=new Random(5);var buffer=new SnapshotBuffer();var soft=smooth?new PoseSmoother():null;
            var flight=new List<(double at,Snapshot s)>();double newest=0;
            for(int i=0;i<30*40;i++)
            {
                double t=i/30.0;if(rng.NextDouble()<loss) continue;
                double at=t+.003+late(rng);if(at<newest) continue;newest=at;
                var s=new Snapshot {Time=(float)t,Pos=new((float)(R*Math.Cos(W*t)),1,(float)(R*Math.Sin(W*t))),Rot=new Quaternion(Vector3.Up,(float)(-W*t))};
                s.Frame.Vel=new((float)(-V*Math.Sin(W*t)),0,(float)(V*Math.Cos(W*t)));flight.Add((at,s));
            }
            int k=0;Vector3 last=Vector3.Zero;Quaternion was=Quaternion.Identity;float worst=0,turn=0,off=0;
            for(int f=0;f<120*38;f++)
            {
                float now=f*Dt;
                while(k<flight.Count && flight[k].at<=now) buffer.Arrived(now,flight[k++].s);
                buffer.AdvanceLag(Dt);
                float time=near?now:now-buffer.Lag;
                if(!buffer.Sample(time,out _,out var b,out _,out float extra) || !buffer.Pose(time,out var p,out var q)) continue;
                soft?.Step(ref p,ref q,b.Frame.Vel,Dt);
                if(f>600)
                {
                    worst=Math.Max(worst,Math.Abs(p.DistanceTo(last)-V*Dt));
                    turn=Math.Max(turn,Math.Abs(q.AngleTo(was)-(float)W*Dt));
                    var real=new Vector3((float)(R*Math.Cos(W*time)),1,(float)(R*Math.Sin(W*time)));off=Math.Max(off,p.DistanceTo(real));
                }
                last=p;was=q;
            }
            return (worst,turn,off,buffer.Lag);
        }
        double Busy(Random r)=>-Math.Log(1-r.NextDouble())*.010+(r.NextDouble()<.05?.03+.12*r.NextDouble():0);
        var nearRaw=Run(true,false,Busy,.02);var nearSoft=Run(true,true,Busy,.02);var farSoft=Run(false,true,Busy,.02);var cable=Run(false,true,_=>0,0);
        GD.Print($"  smooth: near raw {nearRaw}, near soft {nearSoft}, far soft {farSoft}, cable {cable}");
        Check(nearSoft.worst<.08f && nearSoft.turn<.02f && nearSoft.off<1f,$"LAN smooth: a close car through a busy Wi-Fi moves evenly (worst step error {nearSoft.worst:F3} m a tick, without the smoother {nearRaw.worst:F3} m; at most {nearSoft.off:F2} m from the truth)");
        Check(farSoft.worst<.05f && farSoft.lag>SnapshotBuffer.Delay && farSoft.lag<=SnapshotBuffer.MaxLag,$"LAN smooth: the delay grows with the network's unevenness ({farSoft.lag*1000:F0} ms) and the far car stays even ({farSoft.worst:F3} m)");
        Check(cable.worst<.01f && cable.off<.08f && Math.Abs(cable.lag-SnapshotBuffer.Delay)<.001f,$"LAN smooth: on a cable nothing changes ({cable.lag*1000:F0} ms, {cable.worst:F4} m)");
        var jump=new PoseSmoother();Vector3 a=Vector3.Zero;var rot=Quaternion.Identity;jump.Step(ref a,ref rot,Vector3.Zero,Dt);a=new(50,0,0);jump.Step(ref a,ref rot,Vector3.Zero,Dt);
        Check(a.X==50 && jump.Offset==0,"LAN smooth: a rescue to the road is shown at once, not as a slide");
    }

    /// <summary>LanWorldDelta: what the comrades put together from the changes equals the host's whole state, also after lost packets, removed parts and a late joiner.</summary>
    void LanLinkTest()
    {
        var link = new LanLink();
        for (int k = 0; k < 300; k++) link.Arrived((ushort)(65500 + k), k / 30.0);
        Check(link.Loss(10) == 0f && link.Breaks == 0, "LAN meter: a clean line shows no loss, also over the counter's turn");
        link.Reset();
        for (int k = 0; k < 300; k += 2) { link.Arrived((ushort)(k + 1), k / 30.0); link.Arrived((ushort)k, k / 30.0); }
        Check(link.Loss(10) < 0.02f, "LAN meter: packets that overtake each other are not lost");
        link.Reset();
        for (int k = 0; k < 300; k++) if (k % 10 != 3) link.Arrived((ushort)k, k / 30.0);
        Check(MathF.Abs(link.Loss(10) - 0.1f) < 0.015f && link.Breaks == 0, $"LAN meter: one packet in ten lost shows as {link.Loss(10) * 100:F0} %");
        for (int k = 360; k < 420; k++) link.Arrived((ushort)k, k / 30.0);
        Check(link.Breaks == 1 && MathF.Abs(link.Silent(15) - (15 - 419 / 30f)) < 0.01f, "LAN meter: a two second pause is one break, and the silence is counted");
    }

    void LanWorldDeltaTest()
    {
        var rng=new Random(7);var parts=new SortedDictionary<int,(int mesh,bool visible,Vector3 pos,float yaw)>();
        for(int i=1;i<=600;i++) parts[i]=(i%40+1,i%5!=0,new(rng.NextSingle()*900,rng.NextSingle()*20,rng.NextSingle()*900),rng.NextSingle()*6);
        byte[] Raw()
        {
            using var m=new System.IO.MemoryStream();using var w=new System.IO.BinaryWriter(m);w.Write(parts.Count);
            foreach(var (id,p) in parts) {w.Write(id);w.Write(p.mesh);w.Write(p.visible);var b=new Basis(Vector3.Up,p.yaw).Scaled(new(1.6f,1.6f,1.6f));foreach(var v in new[]{b.X,b.Y,b.Z,p.pos}) {w.Write(v.X);w.Write(v.Y);w.Write(v.Z);}}
            w.Write(12345);w.Flush();return m.ToArray();      // (the tail: here one number)
        }
        string Compare(byte[] got)
        {
            using var r=new System.IO.BinaryReader(new System.IO.MemoryStream(LanWorldDelta.RawBody(got)));int n=r.ReadInt32();if(n!=parts.Count) return $"{n} parts of {parts.Count}";
            for(int i=0;i<n;i++)
            {
                int id=r.ReadInt32(),mesh=r.ReadInt32();bool vis=r.ReadBoolean();var v=new float[12];for(int k=0;k<12;k++) v[k]=r.ReadSingle();
                if(!parts.TryGetValue(id,out var p) || p.mesh!=mesh || p.visible!=vis) return $"part {id}";
                var b=new Basis(Vector3.Up,p.yaw).Scaled(new(1.6f,1.6f,1.6f));
                if(vis && (new Vector3(v[9],v[10],v[11]).DistanceTo(p.pos)>.003f || new Vector3(v[0],v[1],v[2]).DistanceTo(b.X)>.002f || new Vector3(v[6],v[7],v[8]).DistanceTo(b.Z)>.002f)) return $"pose of {id}";
            }
            return r.ReadInt32()==12345?"":"tail";
        }
        var encoder=new LanWorldDelta.Encoder();var steady=new LanWorldDelta.Decoder();var lossy=new LanWorldDelta.Decoder();var late=new LanWorldDelta.Decoder();
        string wrong="";byte[] lossyLast=null,lateLast=null;int movingBytes=0,whole=0;
        for(int f=0;f<200;f++)
        {
            for(int i=1;i<=40;i++) if(parts.TryGetValue(i,out var p)) parts[i]=(p.mesh,p.visible,f<120?p.pos+new Vector3(.5f,0,.2f):p.pos,f<120?p.yaw+.05f:p.yaw);
            if(f==50) for(int i=300;i<320;i++) parts.Remove(i);
            if(f==60) parts[900]=(3,true,new(5,5,5),1);
            byte[] raw=Raw(),wire=encoder.Encode(raw);if(f==30) {movingBytes=wire.Length;whole=LanWorldDelta.ForStorage(steady.Decode(wire)).Length;}
            else {string e=Compare(steady.Decode(wire));if(e!="" && wrong=="") wrong=$"frame {f}: {e}";}
            if(rng.NextDouble()>.3) lossyLast=lossy.Decode(wire);
            if(f>=150) lateLast=late.Decode(wire);
        }
        Check(wrong=="","LAN world changes: every frame puts the host's whole state together again "+wrong);
        Check(Compare(lossyLast)=="",$"LAN world changes: with 30 % of the packets lost the world is right again when it stands still {Compare(lossyLast)}");
        Check(Compare(lateLast)=="",$"LAN world changes: one who comes late has the whole world within {LanWorldDelta.RefreshFrames} frames {Compare(lateLast)}");
        Check(movingBytes*4<whole,$"LAN world changes: 40 of 600 parts moving take {movingBytes} bytes instead of {whole}");
        bool refused=false;try {steady.Decode(LanWorldDelta.ForStorage(new byte[] {0xFF,(byte)'L',(byte)'W',(byte)'R',(byte)'A',(byte)'W',0xFF,0xFF,1,2,3,4,5}));} catch(System.IO.InvalidDataException) {refused=true;} catch(System.IO.EndOfStreamException) {refused=true;}
        Check(refused,"LAN world changes: a packet of another kind is refused");
    }
}
