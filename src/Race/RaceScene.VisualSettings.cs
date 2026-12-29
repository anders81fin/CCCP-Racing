using System;
using System.Collections.Generic;
using CCCPRacing.Camera;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// VISUALS (under SETTINGS): the map, the comments, the camera (where there is one to choose; found cameras only, as before), rendering (PIXEL/NATIVE), edges and softening. Native rendering, edges and softening stand behind the
/// CAPITALIST LUXURIES ENABLED notice (RaceScene.cs sets the flag from them); the map, the comments and the camera never do. It opens over SETTINGS and gives it back at the same row. Rows are found by id (VisualRowId).
/// </summary>
public partial class RaceScene
{
    List<VisualRowId> VisualRowsNow
    {
        get
        {
            if (InComp) return new List<VisualRowId> { VisualRowId.CameraDistance, VisualRowId.Rendering, VisualRowId.Edges, VisualRowId.Softening, VisualRowId.Back };      // (a competition has no map, comments, lap info or instruments to switch)
            var l = new List<VisualRowId> { VisualRowId.Comments, VisualRowId.LapInfo };
            if (_run == RunMode.Rally && _norms.Enabled && !InLanRace) l.Add(VisualRowId.NormsCard);
            l.Add(VisualRowId.Map); l.Add(VisualRowId.CarInstruments);
            if (_hud.GameplayCameraName != null) l.Add(VisualRowId.Camera);
            l.Add(VisualRowId.CameraDistance);
            l.Add(VisualRowId.Rendering); l.Add(VisualRowId.Edges); l.Add(VisualRowId.Softening); l.Add(VisualRowId.Back);
            return l;
        }
    }

    void SyncVisualHud()
    {
        _hud.VisualRowIds = VisualRowsNow.ToArray();
        _hud.CameraDistanceStep = _camDistStep;
        _hud.VisualTitleMode = _state == State.Title;      // (the main menu: the run's HUD rows are passive)
        _hud.VisualCameraName = _hud.GameplayCameraName == null ? null : _hud.GameplayCameraName.Replace(" CAMERA", "");
        if (_hud.VisualOpen) _hud.VisualSelection = Math.Clamp(_hud.VisualSelection, 0, _hud.VisualRowIds.Length - 1);
    }

    bool VisualInput(bool alt)
    {
        if (!_hud.VisualOpen) return false;
        if (_hud.CameraHintOpen)
        {
            if (Input.IsActionJustPressed("pause") || Input.IsActionJustPressed("start") && !alt) CloseCameraHint();
            return true;
        }
        int n = _hud.VisualRowIds.Length;
        if (Input.IsActionJustPressed("pause")) CloseVisual();
        else if (Input.IsActionJustPressed("accelerate")) _hud.VisualSelection = (_hud.VisualSelection + n - 1) % n;
        else if (Input.IsActionJustPressed("brake")) _hud.VisualSelection = (_hud.VisualSelection + 1) % n;
        else if (Input.IsActionJustPressed("steer_left")) ChooseVisual(_hud.VisualSelection, -1, false);
        else if (Input.IsActionJustPressed("steer_right")) ChooseVisual(_hud.VisualSelection, 1, true);
        else if (Input.IsActionJustPressed("start") && !alt) ChooseVisual(_hud.VisualSelection);
        return true;
    }

    void OpenVisual()
    {
        _hud.SetVisualOpen(true);
        SyncVisualHud();
    }

    void CloseVisual()
    {
        _hud.SetVisualOpen(false);      // (SETTINGS is still open underneath, at its VISUALS row)
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    void CloseCameraHint()
    {
        _hud.SetCameraHintOpen(false);
        _overlayExitFrame = Engine.GetProcessFrames();
    }

    void ChooseVisual(int row, int step = 1, bool? toggleValue = null)
    {
        var rows = _hud.VisualRowIds;
        if (row < 0 || row >= rows.Length) return;
        _hud.VisualSelection = row;
        if (_hud.VisualRowPassive(rows[row])) return;      // (the main menu: COMMENTS, LAP INFO, MAP and CAR INSTRUMENTS are shown, not changed)
        switch (rows[row])
        {
            case VisualRowId.Map: ApplyOnOff(_minimapOn, toggleValue, ToggleMinimap); break;
            case VisualRowId.Comments: ApplyOnOff(_hud.Comments, toggleValue, () => _hud.SetComments(!_hud.Comments, confirm: true)); break;
            case VisualRowId.Camera: ChooseCamera(step); break;
            case VisualRowId.CameraDistance: StepCameraDistance(step, wrap: toggleValue == null); break;
            case VisualRowId.Rendering: StepRendering(); break;
            case VisualRowId.Edges: StepAntialiasing(step); _hud.AntialiasingName = AaNames[_aaMode]; break;
            case VisualRowId.Softening: ApplyOnOff(_softLevel > 0, toggleValue, () => StepSoftening(1)); _hud.SofteningName = SoftNames[_softLevel]; break;
            case VisualRowId.CarInstruments: ApplyOnOff(_hud.CarInstrumentsOn, toggleValue, () => SetHudChoice("car", _hud.CarInstrumentsOn = !_hud.CarInstrumentsOn)); break;
            case VisualRowId.LapInfo: ApplyOnOff(_hud.LapInfoOn, toggleValue, () => SetHudChoice("lap", _hud.LapInfoOn = !_hud.LapInfoOn)); break;
            case VisualRowId.NormsCard: ApplyOnOff(_hud.NormsCardOn, toggleValue, () => SetHudChoice("norms", _hud.NormsCardOn = !_hud.NormsCardOn)); break;
            case VisualRowId.Back: CloseVisual(); break;
        }
    }

    // CAMERA DISTANCE: 11 steps, the middle one (5) the standard view; the left half goes down to 0.55 times the distance (small phone screens), the right half up to 1.5 times.
    // Remembered in settings.cfg [video] camera_distance. It applies to the overhead cameras (directed, classic) and the road-aligned one, in a drive and in SOCIALIST COMPETITION.
    int _camDistStep = 5, _camDistTest = -1;      // (--camera-distance=N: a test run's step, over the saved one)
    const int CamDistMid = 5, CamDistMax = 10;
    const float CamDistNear = 0.55f, CamDistFar = 1.5f;

    static float CameraDistanceFactor(int step) => step <= CamDistMid
        ? Mathf.Lerp(CamDistNear, 1f, step / (float)CamDistMid)
        : Mathf.Lerp(1f, CamDistFar, (step - CamDistMid) / (float)(CamDistMax - CamDistMid));

    void StepCameraDistance(int step, bool wrap)
    {
        int next = _camDistStep + (step < 0 ? -1 : 1);
        _camDistStep = wrap ? (next + CamDistMax + 1) % (CamDistMax + 1) : Math.Clamp(next, 0, CamDistMax);
        _hud.CameraDistanceStep = _camDistStep;
        string path = _records.Dir + "settings.cfg";
        var cfg = new ConfigFile();
        cfg.Load(path);      // keep the other sections
        cfg.SetValue("video", "camera_distance", _camDistStep);
        cfg.Save(path);
    }

    /// <summary>The camera row: the next (or previous) camera: directed and classic always, the others once this personnel file has found them on this track (the unlocks stay discoveries); the hidden-cameras hint opens while some are still missing.</summary>
    void ChooseCamera(int step)
    {
        // (directed and classic are always there: the row always has something to choose; the hint only tells of the found-on-the-track cameras still missing)
        if (_cameraDiscoveries != null)
        {
            _gameplayView = _cameraDiscoveries.Step(_track.Id, _gameplayView, step < 0 ? -1 : 1);
            _hud.GameplayCameraName = GameplayCameraName;
        }
        if (_hud.CameraUnlocksMissing) _hud.SetCameraHintOpen(true);
        SyncVisualHud();
    }
}
