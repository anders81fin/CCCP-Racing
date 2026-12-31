using System;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The duck ceremony (DuckCeremonyScene.cs): after the first medal on Ilyich the liaison officer and the supervisor throw the comrade into the dacha's pond and then, on the pier, the liaison officer takes the
/// student's duck off his chest and pins the medal (the brightest of that run) there. Played over the title on the Ilyich world, once: the profile keeps the pending medal (Campaign.DuckPending) until it has
/// been shown, so a game closed before it plays shows it at the next start on Ilyich. A key jumps to the last picture, the next one closes. DUCKDEMO=1 plays it at the title regardless (a test; nothing is saved).
/// </summary>
public partial class RaceScene
{
    DuckCeremonyScene _duck;
    float _duckT;
    bool _duckDemo;

    /// <summary>A first Ilyich medal waits for its ceremony and the world is Ilyich's.</summary>
    bool DuckPendingNow => _campaign != null && _trackId == "ilyich" && _campaign.DuckPending != NormPlan.Medal.None && !ViewerMode;
    bool DuckCeremonyActive => _duck != null && _state == State.Title;

    void BeginDuckCeremony()
    {
        if (_duck != null || ViewerMode || _previewMovie || InstructionTrack != null || _campaign == null || !CeremonyClear || _trackId != "ilyich") return;
        _duckDemo = OS.HasEnvironment("DUCKDEMO");
        var medal = _duckDemo ? NormPlan.Medal.Gold : _campaign.DuckPending;
        if (medal == NormPlan.Medal.None) return;
        _duck = DuckCeremonyScene.Build(_track, _fx, medal);
        AddChild(_duck);
        _duckT = 0;
        _hud.DuckOn = true; _hud.DuckVeil = 1f; _hud.DuckCaption = ""; _hud.DuckEnd = false;
        _overlayExitFrame = Engine.GetProcessFrames();
        if (_duckDemo) GD.Print($"DUCK ceremony begins, medal {medal}");
    }

    void DuckCeremonyFrame(float dt)
    {
        if (_duck == null) return;
        if (_state != State.Title) { DuckCeremonyClose(false); return; }
        _duckT += Math.Min(dt, 0.1f);
        _duck.Seek(Math.Min(_duckT, DuckCeremonyScene.EndAt), dt);
        _hud.DuckVeil = _duck.Veil; _hud.DuckCaption = _duck.Caption;
        _hud.DuckEnd = _duckT >= DuckCeremonyScene.EndAt + 0.5f;
        if (_duckDemo && OS.HasEnvironment("DUCKDBG") && (int)(_duckT * 2) != (int)((_duckT - dt) * 2)) GD.Print($"DUCK t={_duckT:F1} player={_duck.PlayerPos} veil={_duck.Veil:F2} '{_duck.Caption}'");
    }

    bool DuckCeremonyInput(InputEvent e)
    {
        if (!DuckCeremonyActive) return false;
        bool press = e is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (!press) return true;
        if (_duckT >= DuckCeremonyScene.EndAt + 0.5f) DuckCeremonyClose(true);
        else if (_duckT > 0.6f) _duckT = DuckCeremonyScene.CutIn + 0.001f > _duckT ? DuckCeremonyScene.CutIn + 0.8f : DuckCeremonyScene.EndAt + 0.5f;      // (the first key skips the throw, the next the pier)
        return true;
    }

    void DuckCeremonyClose(bool mark)
    {
        if (mark && !_duckDemo) _campaign.DuckRetire();
        _duck?.QueueFree(); _duck = null;
        _hud.DuckOn = false;
        _overlayExitFrame = Engine.GetProcessFrames();
        if (mark) _ceremonyDue = true;      // (the programme's ceremonies follow, when the title is clear)
    }

    void DuckCeremonyCamera(float dt)
    {
        _duck.Camera(Math.Min(_duckT, DuckCeremonyScene.EndAt), out Vector3 eye, out Vector3 look, out float fov);
        Vector3 dir = (look - eye).Normalized();
        _cam.Scenic(look, eye - look, dt);
        _cam.Fov = fov; _cam.Near = 0.15f; _cam.Far = 600f;
        _cam.GlobalTransform = new Transform3D(Basis.LookingAt(dir, Vector3.Up), eye);
        _cam.ListenAt(eye, dir);
    }
}
