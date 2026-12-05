using System;
using CCCPRacing.Car;
using CCCPRacing.Net;
using CCCPRacing.Replay;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The replay viewer's side of a LAN race (RaceScene.LanRaceTape.cs wrote it): the followed car is the viewer's own car (the camera, the engine
/// sound, the damage and the world tape all stay as they are), every other car is a puppet posed by its own ghost. Tab follows the next car.
/// </summary>
public partial class RaceScene
{
    sealed class LanViewCar { public LapCar Info; public Ghost Ghost; public RemoteCar Rc; }

    LanViewCar[] _lanView;
    int _lanViewFollow, _lanViewSet;
    float _lanViewClock;

    public int ViewerCarCount => _lanView?.Length ?? 0;
    public string ViewerCarName => _lanView == null ? "" : _lanView[_lanViewFollow].Info.Name.ToUpperInvariant();
    public int ViewerCarIndex => _lanViewFollow;

    /// <summary>A LAN race opens: the other cars and the race's fuel (a lap of one car does nothing here).</summary>
    void LanViewSetup(LapSource lap, Ghost main)
    {
        _lanView = null;
        if (lap.Cars == null || lap.Cars.Count < 1) return;
        _lanViewSet = lap.Meta.Set;
        if (lap.LanFuel >= 0)
        {
            LanRace.ConfigureCar(_car, lap.LanFuel);
            _viewerFuels = new[] { (0f, (int)LanRace.Grade(lap.LanFuel)) };
        }
        var cars = new LanViewCar[lap.Cars.Count];
        for (int i = 0; i < cars.Length; i++)
        {
            var info = lap.Cars[i];
            var ghost = i == lap.MainCar ? main : Ghost.FromBytes(info.Ghost, _params, _track, out _);
            if (ghost == null) { GD.PushWarning($"LAN race viewer: the ghost of {info.Name} is damaged, the car is left out"); ghost = main; }
            var rc = new RemoteCar(info.Id, info.Name, info.Slot, Math.Min(i, TyreEffects.MaxCars - 1), _params, _track, this, _fx);
            if (lap.LanFuel >= 0) rc.ConfigureFuel(lap.LanFuel);
            rc.Sound.ProcessMode = ProcessModeEnum.Inherit;
            cars[i] = new LanViewCar { Info = info, Ghost = ghost, Rc = rc };
        }
        _lanView = cars; _lanViewFollow = lap.MainCar; _lanViewClock = 0;
        LanViewLook();
        GD.Print($"LAN race viewer: {cars.Length} cars, following {cars[_lanViewFollow].Info.Name}");
    }

    /// <summary>The followed car is the viewer's own; its puppet stays hidden and mute, and the car wears its own colour.</summary>
    void LanViewLook()
    {
        for (int i = 0; i < _lanView.Length; i++) _lanView[i].Rc.Vis.Visible = i != _lanViewFollow;
        _lanView[_lanViewFollow].Rc.Sound.Volume = 0f;
        _carVis.Repaint(LanRace.Paint[_lanView[_lanViewFollow].Info.Slot]);
    }

    /// <summary>The physics tick: each other car at the replay clock.</summary>
    void LanViewTick(float dt, bool wrapped)
    {
        if (_lanView == null) return;
        bool back = _replayClock < _lanViewClock - 1e-3f;
        _lanViewClock = _replayClock;
        for (int i = 0; i < _lanView.Length; i++)
        {
            if (i == _lanViewFollow) continue;
            var v = _lanView[i];
            if (wrapped || back) v.Ghost.Rewind();
            v.Ghost.Apply(_replayClock, v.Rc.Puppet, dt);
            if (v.Ghost.HasDamage) v.Ghost.ApplyDamage(_replayClock, v.Rc.Vis.Damage, _fx);
            _fx.Emit(v.Rc.Puppet, dt, v.Rc.FxSlot);
            if (v.Rc.Fuel == FuelGrade.Diesel) _fx.DieselSoot(v.Rc.Puppet, dt, v.Rc.FxSlot);
            else _fx.PetrolSmoke(v.Rc.Puppet, dt, v.Rc.Fuel is FuelGrade.Rocket or FuelGrade.Sputnik ? 1.5f : 1f, v.Rc.FxSlot, FuelGrades.PipeXs(v.Rc.Fuel));
        }
    }

    /// <summary>The frame: the other cars drawn and heard from the followed car's place.</summary>
    void LanViewFrame(float vdt)
    {
        if (_lanView == null) return;
        for (int i = 0; i < _lanView.Length; i++)
        {
            if (i == _lanViewFollow) continue;
            var rc = _lanView[i].Rc;
            rc.Vis.Sync(rc.Puppet, _track);
            rc.TickEngine(vdt);
            rc.UpdateSound(_car.Pos, 1f, ViewerPaused);
        }
    }

    /// <summary>A seek (paused or not): the other cars jump with the followed one.</summary>
    void LanViewSeek()
    {
        if (_lanView == null) return;
        _lanViewClock = _replayClock;
        for (int i = 0; i < _lanView.Length; i++)
        {
            if (i == _lanViewFollow) continue;
            var v = _lanView[i];
            v.Ghost.Rewind();
            v.Ghost.Apply(_replayClock, v.Rc.Puppet, 0);
            if (v.Ghost.HasDamage) v.Ghost.ApplyDamage(_replayClock, v.Rc.Vis.Damage, _fx);
        }
    }

    /// <summary>Follow the next car: the ghost that poses the viewer's car changes (the world tape's pairing moves with it), the old one becomes a puppet.</summary>
    public void ViewerNextCar()
    {
        if (_lanView == null || _lanView.Length < 2 || !ViewerReady) return;
        int to = (_lanViewFollow + 1) % _lanView.Length;
        var old = _lanView[_lanViewFollow]; var nw = _lanView[to];
        int set = _lanViewSet;
        var oldGhost = _ghosts[set];
        _ghosts[set] = nw.Ghost;
        if (_tapes[set] != null) _tapes[set].Ghost = nw.Ghost;
        if (_tapePlayerGhost == oldGhost) _tapePlayerGhost = nw.Ghost;
        _lanViewFollow = to;
        LanViewLook();
        nw.Ghost.Rewind(); nw.Ghost.Apply(_replayClock, _car, 0);
        old.Ghost.Rewind(); old.Ghost.Apply(_replayClock, old.Rc.Puppet, 0);
        ClearCarFeedback();
        _carVis.Damage?.Reset();
        if (nw.Ghost.HasDamage) nw.Ghost.ApplyDamage(_replayClock, _carVis.Damage, _fx);
        if (old.Ghost.HasDamage) old.Ghost.ApplyDamage(_replayClock, old.Rc.Vis.Damage, _fx);
        _replayCamera.Reset();
        if (!ViewerFreeCameraActive) _cam.Snap(_car.Pos);
        _viewerCamDirty = true;
    }
}
