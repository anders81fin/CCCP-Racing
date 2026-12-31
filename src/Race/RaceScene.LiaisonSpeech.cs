using System;
using CCCPRacing.Audio;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// The Kolkhoz opening film's second half (HeliArrival.cs is the first): the liaison officer's welcome (LiaisonSpeech.cs). The film's clock runs through the Hind's arrival and the comrade's walk; then one beat of the
/// speech a screen, each on its own still camera, until the last beat is answered with Enter (or A): the film is over and the run begins (its tour is marked seen like any first-start tour).
/// </summary>
public partial class RaceScene
{
    /// <summary>This tour is the Hind's film with the officer's speech after it (no drone lap).</summary>
    bool _briefingHeliFilm;
    HeliArrivalFlight _heliFlight;
    bool _speechOn;
    int _speechBeat;
    float _speechAge;
    /// <summary>How long the camera has stood on the officer without a cut away: consecutive officer beats are one unbroken shot (the picture does not restart with each card).</summary>
    float _speechOfficerAge;
    /// <summary>The officer's car stands cold and silent until its card starts it: no engine voice, no idle shudder, no soot (the Physics and the shudder read this).</summary>
    bool _speechCarOff;
    StarterSound _starter;
    /// <summary>The engine's own clock: seconds in the current engine mode (it runs on through cards of the same mode, so a card change does not restart a blip), and the throttle as it is smoothed.</summary>
    float _speechModeAge, _speechThr;
    LiaisonSpeech.CarEngine _speechPrevMode;
    /// <summary>Enter or A was pressed (raw input, BriefingRawInput); read in the frame's processing.</summary>
    bool _speechPressed;
    /// <summary>The T TOUR's speech leaves the car's cards out (the car is shown in the opening and in the DIESEL INFO).</summary>
    bool _speechNoCar;

    /// <summary>The film's comrade has no medal yet: he arrives without the student's duck, and the officer pins it on him in the speech (the owner, 2026-12-31).</summary>
    bool PinWanted => _speechOn && PinFilm;
    /// <summary>Only the game's very first start (the diesel rally on the Kolkhoz, the first-start briefing film) pins the duck: a briefing opened later from CHOOSE TRACK or by T shows a comrade who already wears it.</summary>
    bool PinFilm => _heli != null && BriefingFilm && _trackId == "ilyich" && _rallyFuel == FuelGrade.Diesel && _campaign != null && MedalPins().Count == 0;
    int PinBeat => Array.FindIndex(LiaisonSpeech.Beats, b => b.Pin);

    /// <summary>The pinning's state by the card and its age: the comrade steps up, the officer reaches out, the duck goes on his breast.</summary>
    void PinDrive()
    {
        if (_heli == null) return;
        bool wanted = PinFilm;
        int pin = PinBeat;
        float step = 0, reach = 0; bool duck = !wanted || pin < 0;
        if (wanted && pin >= 0 && _speechOn)
        {
            if (_speechBeat > pin) { step = 0; duck = true; }
            else if (_speechBeat == pin)
            {
                float a = _speechAge;
                step = Mathf.SmoothStep(0, 1, Math.Clamp(a / 1.6f, 0f, 1f)) * (1f - Mathf.SmoothStep(0, 1, Math.Clamp((a - 5.4f) / 1.5f, 0f, 1f)));      // (up to the officer, then back to his place)
                reach = Mathf.SmoothStep(0, 1, Math.Clamp((a - 1.9f) / 0.7f, 0f, 1f)) * (1f - Mathf.SmoothStep(0, 1, Math.Clamp((a - 3.7f) / 0.8f, 0f, 1f)));
                duck = a >= 2.8f;
            }
        }
        _heli.StepK = step; _heli.ShowDuck(duck);
        if (_kgb != null) _kgb.Pin = reach;
    }

    /// <summary>The card a step of <paramref name="dir"/> from <paramref name="beat"/> lands on, the car's cards skipped when they are left out; clamped to the speech.</summary>
    int SpeechStep(int beat, int dir)
    {
        int n = Math.Clamp(beat + dir, 0, LiaisonSpeech.Beats.Length - 1);
        while (!PinWanted && LiaisonSpeech.Beats[n].Pin && n + dir >= 0 && n + dir < LiaisonSpeech.Beats.Length) n += dir;      // (the duck's card only for a comrade without a medal)
        if (!_speechNoCar) return n;
        var (first, last) = LiaisonSpeech.CarRange();
        while (n >= first && n <= last) n = Math.Clamp(n + dir, 0, LiaisonSpeech.Beats.Length - 1);
        return n;
    }
    /// <summary>Left or right arrow (d-pad): back or forward one card, -1, 0 or 1.</summary>
    int _speechBrowse;
    ulong _speechPressFrame;

    /// <summary>The film's frame: the Hind and the walk by their clock, then the speech. True when it is over.</summary>
    bool HeliFilmDrive(float t, float dt)
    {
        ScStop();
        if (_trackId == "atomgrad") _scLightClock = AtomgradFilmClock;
        SpeechCarDrive(dt);
        _sc.Caption = "";
        float filmSec = _heliFlight.FilmSec;
        PinDrive();
        _heli?.Seek(t, dt);
        t -= HeliArrivalFlight.IntroSec;      // (the Hind's own clock: the film begins with its introduction from the ground)
        if (_heli != null && _kgb != null) _kgb.Gaze = t < 0 ? null : _heliFlight.Gaze(t);
        if (_heli != null && _dosimetrist != null)      // (Atomgrad's dosimetrist turns to the Hind and the comrade too, on the spot)
        {
            Vector2? g = t < 0 ? null : _heliFlight.Gaze(t);
            if (g is Vector2 gv && HeliPlan.For(_trackId) != null && _trackId == "atomgrad") _dosimetrist.PoseServiceWalk(_dosimetrist.Home, gv - _dosimetrist.Home, 0f);
        }
        if (t < filmSec) return false;
        if (!_speechOn)
        {
            _speechOn = true; _speechBeat = 0; _speechAge = 0; _speechOfficerAge = 0;
            SpeechBeatStart();
        }
        _speechAge += dt;
        if (LiaisonSpeech.Beats[_speechBeat].Shot.Where == LiaisonSpeech.Where.Officer) _speechOfficerAge += dt; else _speechOfficerAge = 0f;
        if (_speechBrowse != 0)
        {
            if (_speechBrowse > 0 && _speechBeat + 1 >= LiaisonSpeech.Beats.Length) { BriefingLog("speech over"); _speechBrowse = 0; return true; }      // (Right on the last card ends the film)
            int to = SpeechStep(_speechBeat, _speechBrowse);
            _speechBrowse = 0;
            if (to != _speechBeat) { _speechBeat = to; _speechAge = 0; SpeechBeatStart(); }
        }
        float hold = LiaisonSpeech.HoldSec(LiaisonSpeech.Beats[_speechBeat]);
        if (_speechBeat + 1 >= LiaisonSpeech.Beats.Length && _speechAge >= hold * 2f) { BriefingLog("speech over"); return true; }      // (the last card is held twice as long, then the track loads: no key asked)
        bool auto = _speechBeat + 1 < LiaisonSpeech.Beats.Length && _speechAge >= hold;      // (the card has been read: the next comes by itself)
        if (_speechPressed || auto)
        {
            _speechPressed = false;
            if (_speechBeat + 1 >= LiaisonSpeech.Beats.Length) { BriefingLog("speech over"); return true; }
            _speechBeat = SpeechStep(_speechBeat, 1); _speechAge = 0;
            SpeechBeatStart();
        }
        return false;      // (the words are the HUD's framed subtitles: PreviewSpeechLines; no tour caption)
    }

    /// <summary>
    /// The player's car in the barn during the film: cold and silent until its card (CarEngine.Start: the starter turns it over, then it catches with a puff), then it idles, and the cards ask it for blips,
    /// a slow heavy push or a flat-out blast. The car stands as in the car tours (neutral, clutch down, handbrake on: CarTourDrive); the soot and the idle shudder come from the same code as in a race.
    /// </summary>
    void SpeechCarDrive(float dt)
    {
        var mode = _speechOn && !_speechNoCar ? LiaisonSpeech.Beats[_speechBeat].Engine : LiaisonSpeech.CarEngine.Off;
        if (mode != _speechPrevMode) { _speechPrevMode = mode; _speechModeAge = 0f; } else _speechModeAge += dt;
        float a = _speechModeAge, c, thr = 0f;
        bool on = mode != LiaisonSpeech.CarEngine.Off, crank = false;
        switch (mode)
        {
            case LiaisonSpeech.CarEngine.Start:
                if (a < 1.8f) { on = false; crank = true; }
                else thr = a < 2.15f ? 0.7f : 0f;      // (it catches with a puff)
                break;
            case LiaisonSpeech.CarEngine.Revs:
                c = a % 6f;
                thr = c < 0.8f ? 0f : c < 1.6f ? Mathf.SmoothStep(0f, 0.8f, (c - 0.8f) / 0.8f) : c < 3.2f ? 0.8f : c < 3.5f ? 0.8f * (1f - (c - 3.2f) / 0.3f) : 0f;
                break;
            case LiaisonSpeech.CarEngine.Spool:
                // the turbo cars' whistle: the turbo comes in late, at high revs, so the throttle rises quickly to full and the engine is held on the limiter for seven seconds before it lifts
                c = a % 11f;
                thr = c < 0.4f ? 0f : c < 1.5f ? (c - 0.4f) / 1.1f : c < 8.5f ? 1f : 0f;
                break;
            case LiaisonSpeech.CarEngine.Lug:
                thr = 0.03f + 0.1f * (0.5f - 0.5f * MathF.Cos(a * 1.6f));      // (a heavy push, not a rev: the engine free in neutral would race)
                break;
            case LiaisonSpeech.CarEngine.Surge:
                // the turbo comes in late, at high revs: held on the limiter for five seconds so that the boost is full, then the lift (the blow-off and the bangs)
                c = a % 10f;
                thr = c < 0.6f ? 0f : c < 1.4f ? (c - 0.6f) / 0.8f : c < 6f ? 1f : 0f;
                break;
            case LiaisonSpeech.CarEngine.Blast:
                c = a % 6f;
                thr = c < 0.8f ? 0f : c < 1.1f ? (c - 0.8f) / 0.3f : c < 2.4f ? 1f : 0f;
                break;
        }
        _speechCarOff = !on;
        if (_starter != null) _starter.Cranking = crank;
        _hud.CarRpm = _car.Rpm; _hud.CarBoost = _car.Boost; _hud.CarRedline = on ? _params.Redline : 0f;      // (the gauge of the car's presentation, HudTrackPreview.DrawSpeechGauge)
        _car.Neutral = true;
        _car.Clutch = true;
        _car.FreeBoost = true;
        _speechThr = on ? Mathf.MoveToward(_speechThr, thr, (thr > _speechThr ? 6f : 4f) * dt) : 0f;      // (a card change never snaps the pedal: the engine would cut out)
        _car.SetControls(_speechThr, 0f, 0f, true, false);
        _car.Brake = 1;
        _snd.Volume = Mathf.MoveToward(_snd.Volume, on ? DroneEngineVolume : 0f, 8f * dt);
    }

    /// <summary>A beat begins: the officer speaks (his finger wags a couple of seconds).</summary>
    void SpeechBeatStart()
    {
        var beat = LiaisonSpeech.Beats[_speechBeat];
        if (!beat.Dosimetrist) _kgb?.SayLiaison(LiaisonSpeech.Caption(beat, StoryName), 3f);      // (the dosimetrist's cards are his own bubble: DoseShouts)
        BriefingLog($"speech beat {_speechBeat + 1}/{LiaisonSpeech.Beats.Length}: {beat.Shot.Where}");
    }

    /// <summary>The film's camera: the Hind's own shots until its film is over, then the speech's still shots. Always true (the film has the camera).</summary>
    bool HeliFilmCamera(float dt)
    {
        Vector3 eye, target; float fov;
        if (!_speechOn && _droneT < HeliArrivalFlight.IntroSec) _heliFlight.IntroCamera(_droneT, out eye, out target, out fov);
        else if (!_speechOn) _heliFlight.Camera(_droneT - HeliArrivalFlight.IntroSec, out eye, out target, out fov);
        else SpeechShot(LiaisonSpeech.Beats[_speechBeat].Shot, _speechAge, out eye, out target, out fov);
        _droneAnglesReady = false;
        _cam.Scenic(_car.Pos, eye - _car.Pos, dt);
        _cam.Fov = fov; _cam.Near = 0.2f; _cam.Far = 900f;
        _cam.GlobalTransform = new Transform3D(Basis.LookingAt(target - eye, Vector3.Up), eye);
        _cam.ListenAt(eye, (target - eye).Normalized());
        return true;
    }

    float SpeechGround(Vector3 p) => _track.MeshHeight(p.X, p.Z);

    void SpeechShot(LiaisonSpeech.Shot s, float age, out Vector3 eye, out Vector3 target, out float fov)
    {
        float k = Math.Clamp(age / 8f, 0f, 1f);
        fov = float.IsNaN(s.Fov1) ? s.Fov : Mathf.Lerp(s.Fov, s.Fov1, k);
        switch (s.Where)
        {
            case LiaisonSpeech.Where.Officer when _kgb == null || HeliPlan.For(_trackId) == null:
                // (a car INFO in a world without the liaison officer, any track but the Ilyich: his card is shot on the car instead)
                SpeechShot(LiaisonSpeech.CarClosing, age, out eye, out target, out fov);
                break;
            case LiaisonSpeech.Where.Officer:
            {
                // Over the comrade's shoulder: he is in the lower corner with his back to us and the officer faces us beyond him.
                Vector2 lp = _kgb.LiaisonPosition;
                Vector3 officer = new(lp.X, _track.MeshHeight(lp.X, lp.Y), lp.Y);
                Vector3 comrade = _heli != null ? _heli.ComradePos : _heliFlight != null ? _heliFlight.Walk(1e6f).Pos : _car.Pos;      // (a car INFO at the barn: the comrade stands where the car does)
                Vector3 u = officer - comrade; u.Y = 0; u = u.Normalized();
                Vector3 perp = new(-u.Z, 0, u.X);
                eye = comrade - u * (1.7f - 0.05f * Math.Min(_speechOfficerAge, 12f)) + perp * 0.95f + Vector3.Up * 2.8f;
                target = officer + Vector3.Up * 1.7f;      // (below the faces: the people sit in the middle of the picture, the wall and the roof beam do not fill it)
                break;
            }
            case LiaisonSpeech.Where.Pin when _kgb != null && _heli != null:
            {
                // The comrade and the officer in profile, from the comrade's left (the side of his breast), a little above the middle, pushing in slowly.
                Vector2 lp = _kgb.LiaisonPosition;
                Vector3 officer = new(lp.X, _track.MeshHeight(lp.X, lp.Y), lp.Y), comrade = _heli.ComradePos;
                Vector3 mid = (officer + comrade) * 0.5f;
                Vector2 f = new Vector2(officer.X - comrade.X, officer.Z - comrade.Z).Normalized();
                Vector3 left = new(f.Y, 0, -f.X);
                float dist = 3.7f - 0.4f * Math.Clamp(age / 6f, 0f, 1f);
                eye = mid + left * dist + Vector3.Up * 1.75f;
                target = mid + Vector3.Up * 1.4f;
                break;
            }
            case LiaisonSpeech.Where.Chest when _kgb != null && _heli != null:
            {
                // Close on his breast with the duck, from where the officer stands (a little to the comrade's left), pushing in slowly.
                Vector2 lp = _kgb.LiaisonPosition;
                Vector3 officer = new(lp.X, _track.MeshHeight(lp.X, lp.Y), lp.Y), comrade = _heli.ComradePos;
                Vector2 f = new Vector2(officer.X - comrade.X, officer.Z - comrade.Z).Normalized();
                Vector3 front = new(f.X, 0, f.Y), left = new(f.Y, 0, -f.X);
                float dist = 1.55f - 0.2f * Math.Clamp(age / 5f, 0f, 1f);
                eye = comrade + front * dist + left * 0.35f + Vector3.Up * 1.75f;
                target = comrade + left * 0.12f + Vector3.Up * 1.62f;      // (the left breast: 1.37 m of his figure at 1.2 scale)
                break;
            }
            case LiaisonSpeech.Where.Car:
            {
                float u = Mathf.SmoothStep(0f, 1f, Math.Clamp(age / s.Dur, 0f, 1f));
                Vector3 local = s.Eye0.Lerp(s.Eye1, u);
                if (s.Shake > 0f && !_speechCarOff)
                {
                    float amp = s.Shake * (0.4f + 0.6f * Math.Clamp(_car.Throttle, 0f, 1f)), t = age * 23f;
                    local += new Vector3(MathF.Sin(t * 1.7f) + MathF.Sin(t * 3.1f) * 0.5f, MathF.Sin(t * 2.3f + 1f) + MathF.Sin(t * 4.3f) * 0.5f, MathF.Sin(t * 1.3f + 2f)) * amp;
                }
                eye = _car.Pos + _car.Rot * local;
                target = _car.Pos + _car.Rot * s.Look0.Lerp(s.Look1, u);
                break;
            }
            case LiaisonSpeech.Where.Pair when _scBoat != null && !float.IsNaN(_track.WaterLevel):
            {
                // the guests' duck hunt on the pond: the boat and the duck from their live places, the eye far enough to keep both in the frame
                Vector3 boat = _scBoat.BoatPosition, duck = _scBoat.DuckPosition;
                Vector3 mid = (boat + duck) * 0.5f;
                float sep = new Vector2(boat.X - duck.X, boat.Z - duck.Z).Length();
                float ang = Mathf.DegToRad(s.Az + s.Spin * age), dist = Math.Max(11f, sep * 1.5f + 7f);
                eye = new Vector3(mid.X + MathF.Cos(ang) * dist, Math.Max(_track.WaterLevel, SpeechGround(mid)) + s.Height, mid.Z + MathF.Sin(ang) * dist);
                target = mid + Vector3.Up * 0.9f;
                break;
            }
            case LiaisonSpeech.Where.Road:
            {
                int i = SchoolScript.Wrap(_track, s.Metre);
                Vector2 d = _track.CenterDir(i), c = _track.Center[i];
                Vector3 p = new(c.X, _track.MeshHeight(c.X, c.Y), c.Y), dir = new(d.X, 0, d.Y), right = new(-d.Y, 0, d.X);
                eye = p - dir * (s.Back - s.Drift * age) + right * s.Side + Vector3.Up * s.Height;
                target = p + dir * s.Lead + Vector3.Up * 1.0f;
                break;
            }
            default:
            {
                Vector2 at = s.Where switch
                {
                    LiaisonSpeech.Where.BusStop => _track.BusStops.Count > 0 ? _track.BusStops[0].Position : _track.Center[SchoolScript.Wrap(_track, 905)],
                    LiaisonSpeech.Where.Pair => PartyRowboat.PondCentre,      // (no boat in this world: the pond)
                    LiaisonSpeech.Where.Booth when _trap != null => new Vector2(_trap.BoothPosition.X, _trap.BoothPosition.Z),
                    LiaisonSpeech.Where.Depot => _depotDef != null || _depot != null ? FuelDepot.Layout(_track, _depotDef).Tank : _track.Center[0],
                    LiaisonSpeech.Where.Gate => BonusCampLayout.Origin + new Vector2(0, BonusCampLayout.GateZ),
                    LiaisonSpeech.Where.Tank => _tanksAll?.FirstTank ?? new Vector2(68, 204),
                    LiaisonSpeech.Where.Babushka => _babushkasAll?.CanCarrierPosition(golden: false) ?? _track.Center[SchoolScript.Wrap(_track, 300)],
                    LiaisonSpeech.Where.Dosimetrist => _dosimetrist != null ? _dosimetrist.Home : _track.Center[0],
                    LiaisonSpeech.Where.Mechanic => _drunks != null ? _drunks.MechanicPosition : _track.Center[SchoolScript.Wrap(_track, 905)],
                    _ => new Vector2(s.X, s.Z),
                };
                Vector3 p = new(at.X, _track.MeshHeight(at.X, at.Y), at.Y);
                float ang = Mathf.DegToRad(s.Az + s.Spin * age), dist = s.Dist * Mathf.Lerp(1f, s.Push, k);
                eye = p + new Vector3(MathF.Cos(ang), 0, MathF.Sin(ang)) * dist + Vector3.Up * s.Height;
                target = p + Vector3.Up * s.LookUp;
                break;
            }
        }
        // A camera never goes through a house wall: out of any solid circle (a house, a wall, a tree) it is in, along the way out (sliding round it, not jumping).
        if (s.Where is not (LiaisonSpeech.Where.Officer or LiaisonSpeech.Where.Car))
            for (int pass = 0; pass < 3; pass++)
                foreach (var o in _track.Obstacles)
                {
                    if (o.Height != 0f || o.Velocity != default || o.Radius < 0.8f) continue;
                    var d = new Vector2(eye.X - o.Center.X, eye.Z - o.Center.Y); float lim = o.Radius + 1.2f, len = d.Length();
                    if (len >= lim) continue;
                    if (len < 0.01f) d = Vector2.Right; else d /= len;
                    eye.X = o.Center.X + d.X * lim; eye.Z = o.Center.Y + d.Y * lim;
                }
        float floor = SpeechGround(eye) + 1.8f;
        if (!float.IsNaN(_track.WaterLevel)) floor = Math.Max(floor, _track.WaterLevel + 1f);
        if (s.Where is not (LiaisonSpeech.Where.Officer or LiaisonSpeech.Where.Car)) eye.Y = Math.Max(eye.Y, floor);
    }

    /// <summary>Raw input in the speech: Left/Right (d-pad) browse a card back or on; Right on the last card ends the film. Enter and A do nothing.</summary>
    bool SpeechRawInput(InputEvent e)
    {
        if (!_speechOn) return false;
        int browse = e is InputEventKey { Pressed: true, Keycode: Key.Left or Key.Right } k ? (k.Keycode == Key.Left ? -1 : 1)
            : e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft or JoyButton.DpadRight } jb ? (jb.ButtonIndex == JoyButton.DpadLeft ? -1 : 1) : 0;
        if (browse != 0) { _speechBrowse = browse; return true; }      // (arrows may repeat while held: a card a press-repeat)
        return false;      // (no Enter or A: the cards go on by themselves, the arrows browse)
    }
}
