using System;
using System.IO;
using System.Linq;
using CCCPRacing.Net;
using CCCPRacing.Track;
namespace CCCPRacing.Tests;
public partial class PhysicsTest
{
    void LanTrackBallotTest()
    {
        var options=new[]{"ilyich","siberia","atomgrad","bonus"};
        Check(LanBallot.Track(new[]{"siberia","siberia","bonus"},options,1,out var tied)=="siberia" && tied.SequenceEqual(new[]{"siberia"}),"LAN track ballot: majority wins among host options");
        Check(LanBallot.Track(new[]{"bonus",null},new[]{"ilyich"},1,out _)=="ilyich","LAN track ballot: one available track is automatic and defaults stay inside host options");
        var result=LanBallot.Track(new[]{"ilyich","siberia"},options,72,out tied);
        Check(tied.SequenceEqual(new[]{"ilyich","siberia"}) && LanBallot.Track(new[]{"siberia","ilyich"},options,72,out _)==result,"LAN track ballot: tied draw is reproducible independent of vote arrival order");
        Check(Enumerable.Range(0,1000).Select(seed=>LanBallot.Track(new[]{"ilyich","siberia"},options,seed,out _)).Distinct().Count()==2,"LAN track ballot: a tie can choose either tied track, never an unvoted track");
        var n=LanSession.BallotFixture("ilyich","siberia");n.StartBallot();n.Vote(100,true,true,"bonus");
        Check(!n.Me.Voted,"LAN track ballot: host rejects a vote outside the host's advertised tracks");
        n.Vote(100,true,true,"ilyich");
        void Vote(LanSession net,string track)
        {using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true)){w.Write((byte)7);w.Write((ushort)100);w.Write(true);w.Write(true);w.Write(track);w.Write(true);}net.OnPacket(2,m.ToArray());}
        Vote(n,"ilyich");
        Check(n.State==LanSession.Phase.Loading && n.Reveal.Track=="ilyich" && !n.Reveal.Fuel && n.Reveal.GoHost==0,"LAN track ballot: tally selects the track, enforces Ilyich no-fuel rule and waits for loading");
        var client=new LanSession();client.OnPacket(1,n.RevealFixturePacket(true));
        Check(client.State==LanSession.Phase.Loading && client.SelectedTrack==n.SelectedTrack && client.RoundNumber==n.RoundNumber,"LAN track ballot: client receives selected track and round through the production packet decoder");
        client.Free();n.Free();
        string sig=TrackSignature.Compute(TrackBuilder.Build(TrackDef.Load("res://tracks/ilyich.json")));
        string other=TrackSignature.Compute(TrackBuilder.Build(TrackDef.Load("res://tracks/siberia.json")));
        void Ready(LanSession net,long id,int round,string track,string signature)
        {using var m=new MemoryStream();using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true)){w.Write((byte)23);w.Write(round);w.Write(track);w.Write(signature);}net.OnPacket(id,m.ToArray());}
        n=LanSession.LoadingFixture("ilyich",10);int reveals=0;n.RevealIn+=()=>reveals++;
        Ready(n,99,10,"ilyich",sig);Ready(n,2,9,"ilyich",sig);
        Check(n.LoadedCount==0,"LAN loading: unknown peers and stale ready packets cannot open the gate");
        Ready(n,2,10,"ilyich",sig);n.StartCountdown();
        Check(n.State==LanSession.Phase.Loading && n.LoadedCount==1 && n.Reveal.GoHost==0,"LAN loading: ready client cannot start before the host world is ready");
        Ready(n,1,10,"ilyich",sig);
        Check(n.State==LanSession.Phase.Race && reveals==1 && n.Reveal.GoHost==0,"LAN loading: matching worlds open reveal exactly once and still wait for clutch countdown");
        Ready(n,2,10,"ilyich",sig);
        Check(reveals==1,"LAN loading: duplicate ready packets cannot repeat reveal");n.Free();
        n=LanSession.LoadingFixture("ilyich");Ready(n,1,1,"ilyich",sig);Ready(n,2,1,"ilyich",other);
        Check(n.State==LanSession.Phase.Lobby && n.LastLoadError=="TRACK DATA MISMATCH" && n.Players.Count==2,"LAN loading: different built signatures abort only the round, retaining the lobby");n.Free();
        n=LanSession.LoadingFixture("ilyich");Ready(n,1,1,"ilyich",sig);Ready(n,2,1,"bonus",sig);
        Check(n.State==LanSession.Phase.Lobby && n.Reveal==null,"LAN loading: a ready report for the wrong map cannot start a race");n.Free();
        Check(LanBallot.Track(new[]{"siberia",null,null},options,1,out tied)=="siberia" && tied.Count==1,"LAN track ballot: NOT VOTED rows are skipped (the old first-track default would have won 2-1)");
        LanAbstentionTest();
    }

    /// <summary>
    /// The host decides the track, fuel and rules (no vote from a comrade, no drum): the host's decision on the wire next to NOT VOTED comrades,
    /// the decoder's refusal of forged rows and the footers that explain who decides.
    /// </summary>
    void LanAbstentionTest()
    {
        var all=new[]{"ilyich","siberia","atomgrad","bonus"};
        // One host decision (Diesel, damage NO, Siberia) next to two comrades who never vote: the host's choice is the count, whatever the comrades send.
        bool mixed=true,wire=true,ignored=true;
        for(int seed=0;seed<24;seed++)
        {
            var h=LanSession.AbstentionFixture(3,all);h.TestSeed=seed*977+5;h.StartBallot();
            h.FixtureVote(2,200,true,false,"bonus",true);h.FixtureVote(3,100,true,false,"atomgrad",true);
            ignored&=h.State==LanSession.Phase.Ballot && h.Reveal==null;
            h.Vote(50,false,true,"siberia");
            var rv=h.Reveal;
            mixed&=h.State==LanSession.Phase.Loading && rv.Power==50 && !rv.Drum && !rv.Damage && !rv.Fuel && rv.Track=="siberia" && rv.TrackTied.Count==1 && !rv.NoVotes
                && rv.Ballots.Count==3 && rv.Grid.Count==3 && rv.Ballots.Count(b=>!LanBallot.Voted(b.pct))==2 && rv.Draws.Count==0
                && rv.RuleVotes.Count(v=>v.damage==null && v.fuel==null)==2 && rv.TrackVotes.Count(t=>t==null)==2;
            var c=new LanSession();c.OnPacket(1,h.RevealFixturePacket(true));
            wire&=c.Reveal!=null && c.Reveal.Power==50 && !c.Reveal.Damage && !c.Reveal.Fuel && c.Reveal.Track=="siberia" && !c.Reveal.NoVotes
                && c.Reveal.Ballots.Select(b=>b.pct).SequenceEqual(rv.Ballots.Select(b=>b.pct)) && c.Reveal.RuleVotes.SequenceEqual(rv.RuleVotes) && c.Reveal.Grid.SequenceEqual(rv.Grid);
            c.Free();h.Free();
        }
        Check(ignored,"LAN host decides: a comrade's vote packet changes nothing and does not close the ballot");
        Check(mixed,"LAN host decides: the host's decision is the count (fuel, damage, track; fuel consumption always off), the comrades keep their grid places");
        Check(wire,"LAN host decides: the NOT VOTED comrades (fuel 0, rule byte 2) survive the production reveal codec unchanged");
        // Nothing is ever drawn for the track, fuel or rules, whatever the seed: the host's choice is the track even among many options.
        bool noDraw=true;
        foreach(string tr in all) for(int seed=0;seed<20;seed++)
        {var h=LanSession.AbstentionFixture(3,all);h.TestSeed=seed;h.StartBallot();h.Vote(100,seed%2==0,false,tr,seed%3==0);noDraw&=h.Reveal.Track==tr && h.Reveal.Draws.Count==0 && h.Reveal.Damage==(seed%2==0) && h.Reveal.Obstacles==(seed%3==0);h.Free();}
        Check(noDraw,"LAN host decides: any offered track and either value of each rule is taken as chosen, with no drum, on every seed");
        // Forged counts are rejected, never read as Petrol or as NO.
        var f=LanSession.AbstentionFixture(2,all);f.TestSeed=1;f.StartBallot();f.Vote(100,true,false,"bonus");
        var good=f.Reveal.Ballots[1];
        f.Reveal.RuleVotes[1]=(true,null);var c1=new LanSession();c1.OnPacket(1,f.RevealFixturePacket(true));
        f.Reveal.RuleVotes[1]=(null,null);f.Reveal.Ballots[1]=(good.id,good.name,good.slot,175);var c2=new LanSession();c2.OnPacket(1,f.RevealFixturePacket(true));
        f.Reveal.Ballots[1]=(good.id,good.name,good.slot,100);var c3=new LanSession();c3.OnPacket(1,f.RevealFixturePacket(true));
        f.Reveal.Ballots[1]=good;var c4=new LanSession();c4.OnPacket(1,f.RevealFixturePacket(true));
        Check(c1.Reveal==null && c2.Reveal==null && c3.Reveal==null && c4.Reveal!=null && c4.Reveal.Ballots[1].pct==LanBallot.Abstain,
            "LAN host decides: the decoder rejects half-abstained rows, unknown fuels and a Petrol pct with NOT VOTED rules");
        c1.Free();c2.Free();c3.Free();c4.Free();f.Free();
        bool footer=true;
        foreach(var (compact,panel) in new[]{(true,200),(false,370)})
            foreach(bool host in new[]{true,false})
            {string t2=CCCPRacing.UI.Hud.BallotFooter(60,compact,host);footer&=!t2.Contains("NOT VOTED") && !t2.Contains("DEFAULT") && (host?t2.Contains("STANDS"):t2.Contains("HOST")) && t2.All(CCCPRacing.UI.PixelFont.CanDraw) && CCCPRacing.UI.PixelFont.Measure(t2)<=panel-8;}
        bool header=true;
        foreach(int proto in new[]{12,LanSession.Protocol})
            try{LanReplayFile.Validate(new LanReplayFile.Header("siberia","0123456789abcdef","0.853",proto,5,1,new[]{new LanReplayFile.Player(1,"HOST",0),new LanReplayFile.Player(2,"CLIENT",1)},201));}catch(InvalidDataException){header=false;}
        try{LanReplayFile.Validate(new LanReplayFile.Header("siberia","0123456789abcdef","0.853",LanSession.Protocol,5,1,new[]{new LanReplayFile.Player(1,"HOST",0)},0));header=false;}catch(InvalidDataException){}
        Check(header && LanSession.Protocol==19,"LAN host decides: current and stored 12 replay headers pass; a NOT VOTED marker is never a replay fuel");
        Check(footer,"LAN host decides: the ballot footers say the host decides or that the choice on the card stands, and fit 208 and 480 cards");
    }
}
