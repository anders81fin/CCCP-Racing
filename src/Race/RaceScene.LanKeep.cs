using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CCCPRacing.Net;
using CCCPRacing.Replay;
using CCCPRacing.Audio;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// KEEP after a LAN race (docs/lan-replay-access.md): once per round, when the own race is over (finished, or the
/// results for a DNF), a question offers to keep the round's recording. KEEP asks for a name (empty = the race's own
/// words) and copies the finished journal into the kept folder through LanKeepFile (verified, never touching the
/// automatic original). NOT NOW saves nothing. No viewer opens: the live session has no player-facing watch entry.
/// The question owns keys and pad while open; the LAN session, transport and results run on regardless.
/// </summary>
public partial class RaceScene
{
    // The question and a save in flight outlive a track reload (like the replay lease): a notice still lands.
    static readonly LanKeepPrompt _lanKeep=new();
    static Task<LanKeepFile.Result> _lanKeepSave;
    static string _lanKeepSaveName,_lanKeepSaveSource;
    string _lanReplayRoundToken;
    string _lanReplayRoot;
    double _lanKeepOfferAt=-1;
    bool _lanKeepWasDone;          // the own finish, host (LanLap) or joined (the host's correction): its rising edge asks
    /// <summary>Test seam: every viewer process this game started (KEEP and the results must never add one).</summary>
    internal static int LanReplayViewerLaunches;
    internal static LanKeepPrompt LanKeepForTest=>_lanKeep;
    string _lanKeepProbe;          // --lan-keep-probe=keep|notnow: the in-scene check (LanKeepTest.cs); autodrive runs otherwise skip the question
    bool _lanKeepSkipLogged;

    string LanRecordingsRoot=>string.IsNullOrEmpty(_dataDir)?ProjectSettings.GlobalizePath("user://recordings/lan"):Path.Combine(_dataDir,"lan-recordings");
    /// <summary>Where KEEP puts a LAN recording: the personnel file in use (profiles/N/lan-kept), the file PARTY OFFICE > RECORDINGS lists it under.</summary>
    string LanKeptFolder()=>WorldTapeFile.Real(LanKeptList.DirOf(FileDir)).TrimEnd('/');
    string LanKeptShown=>"PARTY OFFICE > RECORDINGS";

    void LanKeepBeginRound()
    {
        _lanReplayRoundToken=Guid.NewGuid().ToString("N");
        _lanKeepOfferAt=-1;_lanKeepSkipLogged=false;_lanKeepWasDone=false;
        _lanKeep.BeginRound(_lanReplayRoundToken);
    }

    /// <summary>The own race is over: ask a moment later (FINISHED! has the screen first). At the results at once.</summary>
    void LanKeepOfferIn(double seconds)
    {
        double at=LanSession.Now+seconds;
        if(_lanKeepOfferAt<0 || at<_lanKeepOfferAt) _lanKeepOfferAt=at;
    }

    string LanKeepDefaultName()
    {
        string time=_lanDnf?"DNF":LapTimer.Format(_lanRaceTime).Replace(':','-').Replace('.','-');
        return CleanKeepName($"{CCCPRacing.Track.TrackIds.Label(_track.Id)} LAN {time}");
    }

    /// <summary>Per frame (with LanReplayPoll): the question's opening, closing, a save's outcome and the notices.</summary>
    void LanKeepTick(double dt)
    {
        if(_lanDone && !_lanKeepWasDone && InLanRace && _net?.State==LanSession.Phase.Race) LanKeepOfferIn(3.6);      // after FINISHED!; others may still race
        _lanKeepWasDone=_lanDone;
        if(_lanKeepOfferAt>=0 && LanSession.Now>=_lanKeepOfferAt && !_lanLeaveAsk)
        {
            _lanKeepOfferAt=-1;
            if(_lanKeep.Recording==LanKeepPrompt.Source.None && _lanKeep.Round==_lanReplayRoundToken)
            {
                GD.Print($"LAN keep: not offered (round {_lanReplayRound} not recorded on this machine)");
                if(_lanKeepProbe!=null) LanKeepProbeOff();
            }
            else if(_autodrive && _lanKeepProbe==null) {if(!_lanKeepSkipLogged) GD.Print("LAN keep: question skipped in an autodrive run (no --lan-keep-probe)");_lanKeepSkipLogged=true;}
            else if(_net is {Active:true} && _lanKeep.Offer(_lanReplayRoundToken,Engine.GetProcessFrames()))
                GD.Print($"LAN keep: question open (round {_lanReplayRound}, recording {_lanKeep.Recording})");
        }
        // The next ballot is the player's own 60 seconds: the question never stands in front of it.
        if(_lanKeep.OwnsInput && (_net is not {Active:true} || _lanPage is LanPage.Ballot or LanPage.Reveal or LanPage.Loading)) _lanKeep.Close();
        if(_lanKeepSave is {IsCompleted:true} t)
        {
            _lanKeepSave=null;
            var r=t.IsFaulted?new LanKeepFile.Result(false,null,t.Exception?.GetBaseException().Message ?? "UNKNOWN ERROR"):t.Result;
            if(r.Ok) {LanRaceKeptAdd(_lanKeepSaveSource,r.Path);_lanKeep.Saved(_lanKeepSaveName,LanKeptShown);GD.Print($"LAN keep: KEPT '{_lanKeepSaveName}' as {r.Path} (original {_lanKeepSaveSource} untouched)");}
            else {_lanKeep.Failed(("NOT KEPT: "+r.Message).ToUpperInvariant());GD.PushWarning($"LAN keep: FAILED '{_lanKeepSaveName}': {r.Message} (original {_lanKeepSaveSource} untouched)");}
        }
        LanWorldAttachReport();
        _lanKeep.Tick(dt);
        if(_hud!=null)
        {
            _hud.LanKeep=_lanKeep.Visible?_lanKeep:null;
            _hud.LanKeepSaving=_lanKeepSave!=null;
            _hud.LanKeepWhere=LanKeptShown;
            _hud.LanKeepDefault=_lanKeep.OwnsInput && _track!=null?LanKeepDefaultName():"";
        }
        LanKeepProbeTick();
    }

    /// <summary>Raw input while the question is open: all of it (Results' Enter and Esc never fall through). True: taken.</summary>
    bool LanKeepRawInput(InputEvent e)
    {
        if(!_lanKeep.OwnsInput || _lanLeaveAsk) return false;
        ulong frame=Engine.GetProcessFrames();
        var action=LanKeepPrompt.Action.None;
        if(e is InputEventKey {Pressed:true} k)
        {
            if(k.AltPressed || k.CtrlPressed || k.MetaPressed) return true;
            char typed=k.Unicode is > 0 and <= char.MaxValue?(char)k.Unicode:default;
            action=_lanKeep.Key(k.Keycode,k.Echo,frame,typed);
        }
        else if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} && _lanKeep.State==LanKeepPrompt.Phase.Choose)
        {
            int row=_hud.LanKeepRowAt(_hud.GetLocalMousePosition());
            if(row>=0) action=_lanKeep.Choose(row,frame);
        }
        else if(e is InputEventMouseMotion && _lanKeep.State==LanKeepPrompt.Phase.Choose)
        {
            int row=_hud.LanKeepRowAt(_hud.GetLocalMousePosition());
            if(row>=0) _lanKeep.Select(row==0);
        }
        if(action==LanKeepPrompt.Action.Save) LanKeepStartSave();
        if(!_lanKeep.OwnsInput) _overlayExitFrame=frame;
        return true;
    }

    /// <summary>A kept LAN recording chosen in PARTY OFFICE > RECORDINGS: it opens in the independent LAN replay window (the same viewer as --lan-replay=FILE; no live session, so MP4 export works).</summary>
    void LanKeptOpen(int index)
    {
        if(index<0 || index>=_replayLan.Count) return;
        var entry=_replayLan[index];
        if(!File.Exists(entry.Path)) {ReplayNotice("THE RECORDING FILE IS GONE",true);return;}
        if(entry.Path.EndsWith(LanRaceFile.Extension,StringComparison.OrdinalIgnoreCase)) {LanRaceOpen(entry);return;}      // the ghost-and-tape recording: the game's own replay, in this window
        if(LanReplayViewerAlive()) {ReplayNotice("A LAN REPLAY IS OPEN ALREADY",true);return;}
        try {
            var args=new System.Collections.Generic.List<string>();
            if(OS.HasFeature("editor")) {args.Add("--path");args.Add(ProjectSettings.GlobalizePath("res://"));}
            args.Add("--log-file");args.Add(ProjectSettings.GlobalizePath("user://logs/lan-replay-viewer.log"));
            args.Add("--");args.Add("--lan-replay="+entry.Path);
            args.Add("--lan-replay-sounds="+string.Join(",",SoundBalance.Levels));
            args.Add($"--lan-replay-video={_aaMode},{_softLevel},{(PixelFrame.Native ? 1 : 0)}");
            if(AudioServer.IsBusMute(0)) args.Add("--lan-replay-muted");
            _lanReplayViewerPid=OS.CreateInstance(args.ToArray());
            if(_lanReplayViewerPid<=0) throw new IOException("Could not start the replay window");
            _lanReplayOldMute=AudioServer.IsBusMute(0);AudioServer.SetBusMute(0,true);_lanReplayMuted=true;      // (the title's music rests while the window plays; LanReplayViewerAlive gives it back)
            GD.Print("LAN kept: opened "+entry.Path+" in viewer process "+_lanReplayViewerPid);
            ReplayNotice("OPENED IN ITS OWN WINDOW",false);
        } catch(Exception e) {GD.PushWarning("LAN kept: could not open: "+e.Message);ReplayNotice(("CANNOT OPEN: "+e.Message).ToUpperInvariant(),true);}
    }

    /// <summary>A kept .lanrace opens in the game's own replay viewer, in this window (RaceScene.LanRaceView.cs plays the cars).</summary>
    void LanRaceOpen(LanKeptList.Entry entry)
    {
        try {
            var data=LanRaceFile.Read(entry.Path);
            var src=LapSource.FromLanRace(data,Path.GetFileNameWithoutExtension(entry.Path),entry.Name,(entry.Stamp ?? File.GetLastWriteTime(entry.Path)).ToUniversalTime(),PlayerFiles.Read(_records.Dir,_recFileView>0?_recFileView:_file).Name);
            if(src==null) throw new InvalidDataException("the main ghost is damaged");
            ReplayNotice("OPENING...",false);
            string title="LAN "+entry.Name.ToUpperInvariant();
            Callable.From(()=>StartLanRaceViewer(src,title)).CallDeferred();      // (not inside this scene's own frame, as for a lap)
        } catch(Exception e) {GD.PushWarning("LAN kept: could not open: "+e.Message);ReplayNotice(("CANNOT OPEN: "+(e is InvalidDataException?"THE RECORDING IS DAMAGED":e.Message)).ToUpperInvariant(),true);}
    }

    void StartLanRaceViewer(LapSource src,string title)
    {
        if(_state!=State.Title || !_recordingsOpen || !_hud.ReplayListOpen || _replayViewer!=null) {ReplayNotice("THE MEETING HAS MOVED ON",true);return;}
        var session=OpenReplayViewer(src,out string error);
        if(session==null) {ReplayNotice(("CANNOT WATCH: "+error).ToUpperInvariant(),true);return;}
        session.SetTitle(title);
        ReplayNotice("",false);
        session.Restored+=()=>{
            if(!IsInstanceValid(this) || !_hud.ReplayListOpen) return;
            StartReplayListing();
            if(session.EndNotice!="") ReplayNotice(session.EndNotice,session.EndedByError);
        };
    }

    void LanKeepStartSave()
    {
        string name=CleanKeepName(_lanKeep.Name);
        if(name.Length==0) name=LanKeepDefaultName();
        if(_lanKeepSave!=null) {_lanKeep.Failed("STILL SAVING THE LAST RECORDING - WAIT");return;}
        if(LanWorldAttachBusy) {_lanKeep.Failed("THE WORLD IS BEING ADDED - WAIT A MOMENT");return;}
        _lanKeepSaveName=name;_lanKeepSaveSource=_lanKeep.SourcePath;
        _lanKeepSave=LanKeepFile.Retain(_lanKeep.SourcePath,LanKeptFolder(),name,DateTime.Now);
        GD.Print($"LAN keep: saving '{name}' from {_lanKeep.SourcePath}");
    }
}
