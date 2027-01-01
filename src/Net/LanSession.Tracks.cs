using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CCCPRacing.Track;
using Godot;
namespace CCCPRacing.Net;

public partial class LanSession
{
    static LanSession _shared;
    public static LanSession Current => IsInstanceValid(_shared)?_shared:null;
    public static LanSession For(SceneTree tree)
    {
        if(Current!=null) return _shared;
        _shared=new LanSession {Name="LanSessionService",ProcessMode=ProcessModeEnum.Always};
        tree.Root.CallDeferred(Node.MethodName.AddChild,_shared);
        return _shared;
    }
    public readonly LanLeavePrompt LeavePrompt=new();
    public void LeaveLoading() {Close();LastCloseReason="YOU LEFT THE SESSION";Closed?.Invoke(LastCloseReason);}
    public bool RequestWindowClose()
    {
        if(!Active || !InLobby) return false;
        LeavePrompt.Ask(Engine.GetProcessFrames(),true);return true;
    }
    public List<string> TrackOptions {get;private set;}=new(){"ilyich"};
    public int RoundNumber {get;private set;}
    public string SelectedTrack => Reveal?.Track;
    public string LastLoadError {get;private set;}
    readonly Dictionary<long,(string track,string sig)> _loaded=new();
    double _loadStarted;
    int _loadedWire;
    public int LoadedCount => IsHost?_loaded.Count:_loadedWire;
    public event Action LoadRequested;
    public event Action<string> LoadFailed;

    public void ConfigureTracks(IEnumerable<string> tracks)
    {
        if(!IsHost || State!=Phase.Lobby) return;
        var list=tracks.Where(TrackIds.Known).Distinct().ToList();
        if(list.Count==0) list.Add("ilyich");
        TrackOptions=list;_dirty=true;
    }
    void BeginTrackLoad(LanReveal rv)
    {
        rv.Round=++RoundNumber;rv.StartHost=0;
        _roundRoster.Clear();foreach(var p in Players.Values)_roundRoster[p.Id]=p;
        rv.TrackVotes=Players.Values.OrderBy(p=>p.Slot).Select(p=>p.Voted?p.TrackVote:null).ToList(); // null: NOT VOTED, not the first track
        rv.Track=LanBallot.Track(rv.TrackVotes,TrackOptions,rv.Seed,out var tied);
        rv.TrackTied=tied;
        if(rv.Track=="ilyich") rv.Fuel=false;
        Reveal=rv;State=Phase.Loading;_loaded.Clear();LastLoadError=null;_loadStarted=Now;
        _worldParts.Clear();_worldFrame=_worldApplied=0;_testPackets.Clear();
        Broadcast(Msg.LoadTrack,w=>WriteReveal(w,rv));_dirty=true;
        Log($"track ballot: round {rv.Round}, {rv.Track}, tied [{string.Join(",",tied)}], loading");
        LoadRequested?.Invoke();
    }
    public void WorldLoaded(string track,string signature)
    {
        if(!Active || State!=Phase.Loading || Reveal==null) return;
        if(IsHost) AcceptLoaded(MyId,Reveal.Round,track,signature);
        else Send(1,Msg.Loaded,w=>{w.Write(Reveal.Round);w.Write(track);w.Write(signature);});
    }
    void AcceptLoaded(long id,int round,string track,string signature)
    {
        if(State==Phase.Race && _rejoining.TryGetValue(id,out long oldId)) {AcceptRejoined(id,oldId,round,track,signature);return;}
        if(State!=Phase.Loading || Reveal?.Round!=round || !Players.ContainsKey(id)) return;
        if(track!=SelectedTrack || signature.Length!=16) {AbortTrackLoad("TRACK DATA MISMATCH");return;}
        _loaded[id]=(track,signature);
        Log($"loaded: round {round} {Players[id].Name} {track} {_loaded.Count}/{Players.Count}");
        TryFinishLoading();
    }
    /// <summary>Host: a comrade who came back to the running race has his world ready: he is let into it with the same reveal.</summary>
    void AcceptRejoined(long id,long oldId,int round,string track,string signature)
    {
        if(Reveal?.Round!=round || !Players.TryGetValue(id,out var p)) return;
        if(track!=SelectedTrack || signature.Length!=16 || (_loaded.TryGetValue(1,out var host) && host.sig!=signature))
        {
            Log($"{p.Name}: rejoin refused, track data mismatch");
            Send(id,Msg.Reject,w=>w.Write("TRACK DATA MISMATCH"));_kick.Add((id,Now+.5));_rejoining.Remove(id);return;
        }
        _rejoining.Remove(id);
        if(_roundRoster.Remove(oldId,out var was)) {p.BestLap=was.BestLap;p.Finished=was.Finished;p.FinishTime=was.FinishTime;}
        p.Dnf=false;_roundRoster[id]=p;
        int at=Reveal.Grid.IndexOf(oldId);if(at>=0) Reveal.Grid[at]=id;
        PlayerBack?.Invoke(id,p.Name,p.Slot,oldId);      // the scene re-attaches the car and sends the world's meshes before the reveal
        Send(id,Msg.Reveal,w=>WriteReveal(w,Reveal));
        foreach(long other in Players.Keys) if(other!=1 && other!=id) Send(other,Msg.Back,w=>{w.Write(id);w.Write(oldId);w.Write(p.Name);w.Write((byte)p.Slot);});
        Log($"{p.Name} is back in the race (peer {id}, was peer {oldId})");
        _dirty=true;
    }
    /// <summary>Host: one world mesh definition to a single comrade (a comrade who came back to the race missed them).</summary>
    public void SendMeshTo(long to,byte[] bytes)
    {
        if(!IsHost || Reveal==null || to==1 || !Players.ContainsKey(to)) return;
        Send(to,Msg.WorldMesh,w=>{w.Write(Reveal.Seed);w.Write(bytes.Length);w.Write(bytes);},MultiplayerPeer.TransferModeEnum.Reliable,4);
    }
    void TryFinishLoading()
    {
        if(!IsHost || State!=Phase.Loading || !_loaded.TryGetValue(1,out var host)) return;
        if(_loaded.Values.Any(v=>v.sig!=host.sig)) {AbortTrackLoad("TRACK DATA MISMATCH");return;}
        if(Players.Count<2) {AbortTrackLoad("NOT ENOUGH PLAYERS");return;}
        if(Players.Keys.Any(id=>!_loaded.ContainsKey(id))) return;
        Reveal.StartHost=Now+.25;State=Phase.Race;WinnerId=0;
        Broadcast(Msg.Reveal,w=>WriteReveal(w,Reveal));_dirty=true;
        Log($"all worlds ready: round {RoundNumber}, {SelectedTrack}, peers {string.Join(",",Players.Keys)}");
        RevealIn?.Invoke();
    }
    void AbortTrackLoad(string reason)
    {
        if(!IsHost || State!=Phase.Loading) return;
        Broadcast(Msg.LoadFailed,w=>{w.Write(RoundNumber);w.Write(reason);});
        LastLoadError=reason;State=Phase.Lobby;Reveal=null;_loaded.Clear();_dirty=true;
        Log("track load failed: "+reason);LoadFailed?.Invoke(reason);
    }
    void ReadTrackOptions(BinaryReader r)
    {
        int n=r.ReadByte();if(n<1 || n>4) throw new InvalidDataException("track options");
        var tracks=new List<string>();
        for(int i=0;i<n;i++) {string id=r.ReadString();if(!TrackIds.Known(id)||tracks.Contains(id)) throw new InvalidDataException("track option");tracks.Add(id);}
        TrackOptions=tracks;
        int fuels=r.ReadByte()&LanUnlocks.AllFuels;if(fuels==0) throw new InvalidDataException("fuel options");
        FuelMask=fuels;
    }
    void WriteTrackOptions(BinaryWriter w) {w.Write((byte)TrackOptions.Count);foreach(string id in TrackOptions)w.Write(id);w.Write((byte)FuelMask);}

    /// <summary>What this machine has opened; it goes to the host with the hello (and is the host's own entry).</summary>
    public LanUnlocks MyUnlocks=LanUnlocks.Minimum;
    /// <summary>This player's own stars, set by the scene before hosting or joining (see <see cref="LanPlayer.Stars"/>).</summary>
    public string MyStars = "";
    /// <summary>A stars field off the wire: only B, S, G and '/', at most 4 fuels of 4 stars.</summary>
    public static string CleanStars(string text)
    {
        var sb = new System.Text.StringBuilder(); int fuel = 0, run = 0;
        foreach (char c in text ?? "")
        {
            if (c == '/') { if (++fuel > 3) break; run = 0; sb.Append(c); }
            else if ((c == 'B' || c == 'S' || c == 'G') && run < 4) { run++; sb.Append(c); }
        }
        return sb.ToString();
    }
    /// <summary>The stars one fuel has in a stars field (empty when none).</summary>
    public static string StarsOfFuel(string field, int grade) { var parts = (field ?? "").Split('/'); return grade >= 0 && grade < parts.Length ? parts[grade] : ""; }

    /// <summary>The fuels the ballot offers (a bit per FuelGrade): those of the comrade with the most opened tracks and fuels.</summary>
    public int FuelMask {get;private set;}=LanUnlocks.AllFuels;
    /// <summary>The ballot's powers for the fuels on offer (the drum's candidates when nobody voted).</summary>
    public IReadOnlyList<int> OfferedFuels=>LanBallot.AllFuels.Where(FuelOffered).ToList();
    public bool FuelOffered(int pct) => Race.Training.GradeOf(pct) is Race.FuelGrade g && (FuelMask>>(int)g&1)!=0;
    /// <summary>Host, in the lobby: the ballot offers the tracks and fuels the host himself has opened (a comrade's own set does not count).</summary>
    void RefreshOptions()
    {
        if(!IsHost || State!=Phase.Lobby) return;
        var best=MyUnlocks;      // (the host's own profile decides what is offered, the owner 2026-12-31: a comrade with more opened does not widen it)
        var list=best.Tracks.Where(TrackIds.Known).Distinct().Take(4).ToList();
        if(list.Count==0) list.Add("ilyich");
        TrackOptions=list;
        FuelMask=(best.Fuels&LanUnlocks.AllFuels)==0?1:best.Fuels&LanUnlocks.AllFuels;
        _dirty=true;
    }
    void ResetTrackSession() {RoundNumber=0;_loaded.Clear();_loadedWire=0;LastLoadError=null;LeavePrompt.Cancel();}
}
