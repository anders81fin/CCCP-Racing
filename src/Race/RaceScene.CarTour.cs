using System;
using CCCPRacing.Audio;
using CCCPRacing.Car;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Race;

/// <summary>
/// CAR TOUR: T (a pad: Y) on the FUEL card plays the highlighted fuel's car as a short show: a black card that waits for a key, then close-ups with a caption each, the engine revved
/// and lifted off so that its voice, whistle, pops and smoke are heard and seen, a gauge, and a card of its data. It is a title presentation only: the car stands at the start line of the
/// loaded track (nothing is raced, recorded or written; the fuel of the rally, the saved one and the lock are untouched, and a locked fuel's tour cannot start a run), the world is not
/// rebuilt, and Esc goes back to the card. The script of each car is CarTourScript.cs.
/// </summary>
public partial class RaceScene
{
    bool _carTourOpen, _ctWait, _ctDamageWas, _ctKozlikWas;
    FuelGrade _carTourFuel;
    Action _ctAfter;      // what follows the tour instead of CHOOSE TRACK (the opening letter, RaceScene.Story.cs)
    bool _ctThenChoose;      // the tour opened by itself (a fuel chosen for the first time on this profile): its end or Esc goes on to CHOOSE TRACK
    CarTourScript _ct;
    float _ctVolumeWas, _ctT, _ctWaitT, _ctPowerWas, _ctTurboWas, _ctFov, _ctNear, _ctFar;
    ulong _ctOpenFrame, _ctReleaseFrame;
    string[] _ctSpecs = Array.Empty<string>();
    string _ctCover;

    /// <summary>The tour is up (the title, the FUEL card, the tour open): the screen is the tour's.</summary>
    public bool CarTourActive => _carTourOpen && _state == State.Title && _card is TitleCard.RallyFuel or TitleCard.LapsFuel;

    /// <summary>Something presents on the whole screen: a track's tour or a car's.</summary>
    public bool PresentationActive => TrackPreviewActive || CarTourActive || CarOnShow;
    public bool PresentationFullscreen => TrackPreviewFullscreen || CarTourActive || CarOnShow;

    void OpenCarTour()
    {
        if (_carTourOpen || _state != State.Title) return;
        _carTourFuel = (FuelGrade)Math.Clamp(_cardSel, 0, FuelGrades.Count - 1);
        _ct = CarTourScript.For(_carTourFuel);
        _carTourOpen = true;
        _ctWait = true; _ctWaitT = 0; _ctT = 0;
        _ctOpenFrame = Engine.GetProcessFrames();
        _ctPowerWas = _car.PowerScale; _ctTurboWas = _car.TurboGain;
        (_ctFov, _ctNear, _ctFar) = BaseLens;      // (not the title shot's lens: put back after the tour it would become the race's: RaceScene.ReplayCamera.cs)
        var damage = _carVis.Damage;
        _ctDamageWas = damage?.Enabled ?? false;
        if (damage != null) { damage.Reset(); damage.Enabled = false; }      // the car stays as it left the factory
        if (_kozlikAll != null) { _ctKozlikWas = _kozlikAll.Visible; _kozlikAll.Visible = false; }      // (the guard's UAZ parked beside the start line would stand in the shots)
        _radio.Stop();
        AudioMix.MuteSfx(false);
        _ctVolumeWas = _snd.Volume;
        _snd.Volume = 0.8f;      // the title's demo car stays at 0.1 under the radio; the car on show is heard like the car in a race
        _fx.Clear(); ClearCarFeedback();
        _car.Reset(_track.StartPos, _track.StartYaw);
        _cam.Snap(_car.Pos);
        // The engine of this fuel needs its power and its turbo too (the title has the factory's).
        _car.PowerScale = FuelGrades.PhysicsPercent(_carTourFuel) / 100f;
        _car.TurboGain = FuelGrades.TurboGainFor(_carTourFuel);
        _ctSpecs = CarSpecRows(_carTourFuel);
        _hud.PreviewCardBig = _ct.CardBig;
        _hud.PreviewCardSmall = _ct.CardSmall;
        if (OS.HasEnvironment("CARTOURDBG")) GD.Print($"car tour: {FuelGrades.Names[(int)_carTourFuel]} opens, {_ct.Duration:F0} s");
        // 2026-12-30: the DIESEL INFO is the car part of the Kolkhoz film's speech (LiaisonSpeech.cs: the cards of the car, with the starter, the idle, the revs and the technical data), no black card.
        if (LiaisonSpeech.HasCarSpeech(_carTourFuel))
        {
            LiaisonSpeech.Use(_carTourFuel);
            (_ctSpeechFirst, _ctSpeechLast) = LiaisonSpeech.CarRange();
            _ctSpeech = true; _ctWait = false; _ctT = 0;
            _speechNoCar = false;
            _speechOn = true; _speechBeat = _ctSpeechFirst; _speechAge = 0; _speechBrowse = 0; _speechPressed = false;
            _speechCarOff = true; _speechModeAge = 0; _speechThr = 0; _speechPrevMode = LiaisonSpeech.CarEngine.Off;
            if (_starter == null) { _starter = new StarterSound(); AddChild(_starter); }
            _hud.PreviewCardBig = _hud.PreviewCardSmall = Array.Empty<string>();
            SpeechBeatStart();
        }
    }

    /// <summary>The DIESEL INFO's speech (a part of the film's): the cards go on by themselves, the arrows browse, the last card ends it after twice its time.</summary>
    bool _ctSpeech; int _ctSpeechFirst, _ctSpeechLast; float _ctDt;

    void CarSpeechFrame(float dt)
    {
        _ctDt = dt;
        _speechAge += dt;
        bool finished = false;
        if (_speechBrowse != 0)
        {
            if (_speechBrowse > 0 && _speechBeat >= _ctSpeechLast) finished = true;
            else { int to = Math.Clamp(_speechBeat + _speechBrowse, _ctSpeechFirst, _ctSpeechLast); if (to != _speechBeat) { _speechBeat = to; _speechAge = 0; SpeechBeatStart(); } }
            _speechBrowse = 0;
        }
        float hold = LiaisonSpeech.HoldSec(LiaisonSpeech.Beats[_speechBeat]);
        if (_speechBeat >= _ctSpeechLast) { if (_speechAge >= hold * 2f) finished = true; }
        else if (_speechAge >= hold) { _speechBeat++; _speechAge = 0; SpeechBeatStart(); }
        if (finished)
        {
            if (_ctBriefing && _briefingChain) { if (!_ctBridge) BriefingCarDone(); return; }      // (a fuel's first INFO in the briefing: it is seen, the letters go on)
            CloseCarTour(); return;
        }
        var beat = LiaisonSpeech.Beats[_speechBeat];
        _hud.TrackPreview = true; _hud.PreviewFullscreen = true; _hud.PreviewFocused = true; _hud.PreviewMovie = false;
        _hud.PreviewTitle = null; _hud.PreviewSubtitle = null; _hud.PreviewCaption = null; _hud.PreviewTell = null; _hud.PreviewArrow = null; _hud.PreviewLoading = null;
        _hud.CarTour = true; _hud.CarTourLocked = false;
        _hud.PreviewCardAlpha = 0; _hud.PreviewCardWaiting = false; _hud.PreviewCardBig = _hud.PreviewCardSmall = Array.Empty<string>();
        _hud.CarTourCaption = null; _hud.CarSpecAlpha = 0;
        _hud.PreviewSpeech = true;
        _hud.SpeechSpecs = beat.Specs ? Array.FindAll(CarSpecRows(_carTourFuel), r => !r.StartsWith("STATUS|")) : null;
        _hud.SpeechTable = -1;
        _hud.PreviewSpeechLines = Array.ConvertAll(beat.Lines, l => l.Replace("{NAME}", StoryName));
    }

    void CloseCarTour()
    {
        if (!_carTourOpen) return;
        bool goOn = _ctThenChoose; _ctThenChoose = false;
        _carTourOpen = false;
        if (_ctSpeech) { LiaisonSpeech.Use(FuelGrade.Diesel); _ctSpeech = false; _speechOn = false; _speechCarOff = false; _hud.PreviewSpeech = false; _hud.PreviewSpeechLines = null; _hud.SpeechSpecs = null; _starter?.QueueFree(); _starter = null; }
        _ctBriefing = _ctBridge = false;
        _ctWait = false;
        _car.PowerScale = _ctPowerWas; _car.TurboGain = _ctTurboWas;
        _car.Neutral = false; _car.Clutch = false; _car.FreeBoost = false;
        _car.SetControls(0f, 0f, 0f, false, false);
        _car.Brake = 0;
        if (_carVis.Damage != null) { _carVis.Damage.Reset(); _carVis.Damage.Enabled = _ctDamageWas; }
        _cam.Fov = _ctFov; _cam.Near = _ctNear; _cam.Far = _ctFar;
        if (_kozlikAll != null) _kozlikAll.Visible = _ctKozlikWas;
        _cam.Settle();      // (nothing of the tour's shaking goes on into the next screen)
        _snd.Volume = _ctVolumeWas;
        _fx.Clear(); ClearCarFeedback();
        _radio.Play();
        TitleSoundApply();      // (back to the title's sound: music only, or the background lap at half volume)
        _hud.CarTour = false; _hud.TrackPreview = false;
        _hud.PreviewCardAlpha = 0; _hud.PreviewCardWaiting = false;
        _hud.PreviewCardBig = _hud.PreviewCardSmall = Array.Empty<string>();
        _hud.CarSpecAlpha = 0; _hud.CarTourCaption = null; _hud.CarRedline = 0;
        _overlayExitFrame = Engine.GetProcessFrames();
        if (OS.HasEnvironment("CARTOURDBG")) GD.Print("car tour: closed");
        var after = _ctAfter; _ctAfter = null;
        if (after != null) { after(); return; }
        if (goOn && _card == TitleCard.RallyFuel && _state == State.Title) ChooseTitleCard();      // (the first INFO of a fuel: on to CHOOSE TRACK, as Enter on the card would)
    }

    /// <summary>The card's keys while the tour is up. Esc closes it; Enter races on this fuel if it is open (a locked fuel stays locked). True: the tour has the key.</summary>
    bool CarTourInput()
    {
        if (!_carTourOpen) return false;
        if (Engine.GetProcessFrames() <= _ctOpenFrame + 1) return true;
        if (Input.IsActionJustPressed("pause")) { CloseCarTour(); return true; }
        if (_ctWait) return true;      // (any other key starts it: CarTourRawInput)
        if (Engine.GetProcessFrames() <= _ctReleaseFrame + 2) return true;
        return true;
    }

    /// <summary>Any key, mouse or pad button releases the black card (Esc still goes back).</summary>
    bool CarTourRawInput(InputEvent e)
    {
        if (_carTourOpen && _ctSpeech && SpeechRawInput(e)) return true;
        if (!_carTourOpen || !_ctWait) return false;
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) return false;
        bool press = e is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (press && _ctWaitT > 0.25f) ReleaseCarTourCard();
        return press;
    }

    void ReleaseCarTourCard()
    {
        if (!_ctWait) return;
        _ctWait = false;
        _ctT = 0;
        _ctReleaseFrame = Engine.GetProcessFrames();      // (the key that released the card may be Enter: it must not also race)
    }

    int CarShotAt(float t, out float u)
    {
        for (int i = 0; i < _ct.Shots.Length; i++)
        {
            if (t < _ct.Shots[i].Dur) { u = t; return i; }
            t -= _ct.Shots[i].Dur;
        }
        u = _ct.Shots[^1].Dur;
        return _ct.Shots.Length - 1;
    }

    /// <summary>
    /// The scene of the shot at index idx (the shots from one caption up to the next): the caption, the time into the scene and its length. The engine's rev follows the scene, not
    /// the cut, so a sweep of the throttle goes on across the quick cuts under one caption.
    /// </summary>
    (string caption, TourRev rev, float t, float dur) CarSceneOf(int idx, float u)
    {
        int first = idx;
        while (first > 0 && _ct.Shots[first].Caption == null) first--;
        float before = 0, dur = 0;
        for (int i = first; i < _ct.Shots.Length && (i == first || _ct.Shots[i].Caption == null); i++)
        {
            if (i < idx) before += _ct.Shots[i].Dur;
            dur += _ct.Shots[i].Dur;
        }
        return (_ct.Shots[first].Caption, _ct.Shots[first].Rev, before + u, dur);
    }

    /// <summary>Per frame (after the track tour's): the film's clock, the HUD's captions, card and gauges.</summary>
    void CarTourFrame(float dt)
    {
        if (_carTourOpen && !CarTourActive) CloseCarTour();      // (the card went away under it)
        if (!_carTourOpen) { _hud.CarTour = false; return; }
        if (_ctWait && _ctWaitT > 0.5f && Array.Exists(CmdArgs(), x => x == "--car-tour-enter-test"))
        {
            // The key that releases the black card is Enter: the card goes, the tour must not also race.
            Input.ActionPress("start");
            CarTourRawInput(new InputEventKey { Pressed = true, Keycode = Key.Enter, PhysicalKeycode = Key.Enter });
            bool open = CarTourInput();
            GD.Print($"CARTOURENTER: waitCleared={!_ctWait} tourOpen={_carTourOpen} card={_card} rallyFuel={_rallyFuel}");
            Input.ActionRelease("start");
            CloseCarTour();
            CCCPRacing.Audio.AudioMix.Quit(this);
            return;
        }
        if (_ctSpeech) { if (_kozlikAll != null) _kozlikAll.Visible = false; CarSpeechFrame(dt); return; }
        if (_kozlikAll != null)
        {
            if (OS.HasEnvironment("CARTOURDBG") && _kozlikAll.Visible) GD.Print($"car tour: Kozlik was shown again at {_ctT:F1} s");
            _kozlikAll.Visible = false;      // (kept hidden every frame: the world's own switching may put the actor back)
        }
        if (_ctWait)
        {
            _ctWaitT += dt;
            if (_ctWaitT >= 60f) ReleaseCarTourCard();
        }
        else if (_ctBridge)
        {
            // The briefing: the film is over and the diesel ticks over, quieter, under the posting letter (RaceScene.Briefing.cs).
            _snd.Volume = Mathf.MoveToward(_snd.Volume, BridgeVolume, 0.6f * dt);
        }
        else if (_ctBriefing && _story != null) _ctStampT += dt;      // (the briefing's car wakes under the ISSUED stamp: its film starts when the letter goes)
        else
        {
            _ctT += dt;
            if (_ctT >= _ct.Duration)
            {
                CarTourSelfCheck();
                if (_ctBriefing) BriefingCarDone(); else CloseCarTour();
                return;
            }
        }
        int idx = CarShotAt(_ctWait ? 0 : _ctT, out float u);
        var shot = _ct.Shots[idx];
        _hud.TrackPreview = true;
        _hud.PreviewFullscreen = true;
        _hud.PreviewFocused = true;
        _hud.PreviewMovie = false;
        _hud.PreviewTitle = null; _hud.PreviewCaption = null; _hud.PreviewTell = null; _hud.PreviewArrow = null; _hud.PreviewLoading = null;
        _hud.CarTour = true;
        _hud.CarTourLocked = FuelLocked(_carTourFuel);
        _hud.PreviewCardWaiting = _ctWait;
        // The black card: held while it waits, a slow fade at the start, a quick dip to black at each cut.
        float alpha = _ctWait ? 1f : _ctBriefing ? 0f : idx == 0 ? Math.Clamp(1f - u / 1.2f, 0f, 1f) : 0f;      // (the cuts are hard: no dip to black between the shots; the briefing cuts straight from the stamp to the car)
        bool dipOnly = !_ctWait;
        _hud.PreviewCardAlpha = alpha;
        _hud.PreviewCardBig = dipOnly ? Array.Empty<string>() : _ct.CardBig;
        _hud.PreviewCardSmall = dipOnly ? Array.Empty<string>() : _ct.CardSmall;
        var scene = CarSceneOf(idx, u);
        _hud.CarTourCaption = _ctWait ? null : scene.caption;
        _hud.CarTourCaptionAge = scene.t;
        _hud.CarSpecRows = _ctSpecs;
        _hud.CarSpecTitle = "TECHNICAL DATA";
        _hud.CarSpecAlpha = !_ctWait && shot.Specs ? Math.Clamp(u / 1.0f, 0f, 1f) * Math.Clamp((shot.Dur - u) / 0.5f, 0f, 1f) : 0f;
        _hud.CarRpm = _car.Rpm; _hud.CarRedline = _params.Redline; _hud.CarBoost = _car.Boost;
        if (_ctBriefing)
        {
            // The briefing: the car's name is in its first shot (no black card to acknowledge); under a letter (the stamp, the posting) the picture is bare.
            bool underLetter = _story != null || _ctBridge;
            if (!underLetter && idx == 0) { _hud.PreviewTitle = _ct.CardBig[0]; _hud.PreviewSubtitle = _ct.CardSmall.Length > 0 ? _ct.CardSmall[0] : null; }
            else _hud.PreviewSubtitle = null;
            _hud.PreviewMovie = underLetter;      // (no hints under the letter: it has its own)
            if (underLetter) { _hud.CarTourCaption = null; _hud.CarSpecAlpha = 0; _hud.CarRedline = 0; }
        }
        else if (_ctCover != null)
        {
            // --car-tour-cover="TITLE|SUBTITLE": a still for a cover picture: the tour's own heading band over the car, nothing else (no captions, gauges, hints or card).
            var parts = _ctCover.Split('|');
            _hud.PreviewTitle = parts[0]; _hud.PreviewSubtitle = parts.Length > 1 ? parts[1] : null;
            _hud.PreviewMovie = true; _hud.CarTourCaption = null; _hud.CarRedline = 0; _hud.CarSpecAlpha = 0; _hud.PreviewCardAlpha = 0;
        }
        else _hud.PreviewSubtitle = null;
    }

    /// <summary>The camera of the shot: the lens and the point it looks at move along their lines in the car's frame (eased); the ears go to the lens.</summary>
    void CarTourCamera(float dt)
    {
        if (_ctSpeech)
        {
            SpeechShot(LiaisonSpeech.Beats[_speechBeat].Shot, _speechAge, out Vector3 se, out Vector3 st, out float sf);
            _cam.Scenic(_car.Pos, se - _car.Pos, dt);
            _cam.Fov = sf; _cam.Near = 0.15f; _cam.Far = 600f;
            _cam.GlobalTransform = new Transform3D(Basis.LookingAt(st - se, Vector3.Up), se);
            _cam.ListenAt(se, (st - se).Normalized());
            return;
        }
        int idx = CarShotAt(_ctWait ? 0 : _ctT, out float u);
        var s = _ct.Shots[idx];
        float lin = Math.Clamp(u / s.Dur, 0f, 1f);
        float k = s.Ease switch
        {
            TourEase.Linear => lin,
            TourEase.Out => 1f - MathF.Pow(1f - lin, 2.5f),
            TourEase.In => MathF.Pow(lin, 2.2f),
            TourEase.Snap => 1f - MathF.Pow(1f - lin, 5f),
            _ => Mathf.SmoothStep(0, 1, lin),
        };
        Vector3 local = s.Eye0.Lerp(s.Eye1, k);
        if (s.Shake > 0 && !_ctWait)
        {
            // a hand-held shake that grows with the throttle (the engine shakes the camera)
            float amp = s.Shake * (0.4f + 0.6f * CarTourThrottle()), t = _ctT * 23f;
            local += new Vector3(MathF.Sin(t * 1.7f) + MathF.Sin(t * 3.1f) * 0.5f, MathF.Sin(t * 2.3f + 1f) + MathF.Sin(t * 4.3f) * 0.5f, MathF.Sin(t * 1.3f + 2f)) * amp;
        }
        Vector3 eye = _car.Pos + _car.Rot * local;
        Vector3 look = _car.Pos + _car.Rot * s.Look0.Lerp(s.Look1, k);
        Vector3 dir = (look - eye).Normalized();
        _cam.Scenic(_car.Pos, eye - _car.Pos, dt);
        _cam.Fov = float.IsNaN(s.Fov1) ? s.Fov : Mathf.Lerp(s.Fov, s.Fov1, k);
        _cam.Near = 0.15f;
        _cam.Far = 600f;
        var basis = Basis.LookingAt(dir, Vector3.Up);
        float roll = Mathf.Lerp(s.Roll0, s.Roll1, k);
        if (roll != 0) basis = basis.Rotated(dir, Mathf.DegToRad(roll));      // (the horizon tilts: the angle of the chase films)
        _cam.GlobalTransform = new Transform3D(basis, eye);
        _cam.ListenAt(eye, dir);
    }

    /// <summary>The throttle of the film's moment: what the shot asks (blips, a sweep to the floor and a lift, flat out and a lift).</summary>
    float CarTourThrottle()
    {
        if (_ctWait || _ctBridge) return 0f;      // (the briefing's car ticks over under the posting letter)
        if (_ctBriefing && _story != null) return BriefingStampThrottle();      // (under the ISSUED stamp: the engine's own wake-up, RaceScene.Briefing.cs)
        int idx = CarShotAt(_ctT, out float shotU);
        var (_, rev, u, dur) = CarSceneOf(idx, shotU);
        switch (rev)
        {
            case TourRev.Blip:
                return u is >= 1.0f and < 1.5f ? 0.6f : u is >= 2.6f and < 3.2f ? 0.85f : 0f;
            case TourRev.Sweep:
                if (u < 0.6f || u > dur - 1.3f) return 0f;
                return Math.Clamp((u - 0.6f) / 1.8f, 0f, 1f);
            case TourRev.Lift:
                return u is >= 0.3f and < 2.2f ? 1f : u is >= 3.4f and < 4.2f ? 1f : 0f;
            default:
                return 0f;
        }
    }

    /// <summary>Physics: the car stands (neutral, clutch down, handbrake on) while the engine is revved as the shot asks.</summary>
    void CarTourDrive()
    {
        if (_ctSpeech) { SpeechCarDrive(_ctDt); return; }
        _car.Neutral = true;
        _car.Clutch = true;
        _car.FreeBoost = true;
        _car.SetControls(CarTourThrottle(), 0f, 0f, true, false);
        _car.Brake = 1;
    }

    /// <summary>Technical data and unlock status for the selected fuel.</summary>
    string[] CarSpecRows(FuelGrade g)
    {
        var sp = FuelGrades.Spec(g);
        string power = g is FuelGrade.Rocket or FuelGrade.Sputnik ? $"{sp.Nm} NM, {sp.TurboNm} NM ON TURBO" : $"{sp.Nm} NM";
        string engine = $"{FuelGrades.Cylinders(g)} CYLINDER, REDLINE {sp.Rpm}";
        string gearbox = $"{sp.Gears}-SPEED MANUAL";
        string drive = g == FuelGrade.Sputnik ? "4WD 40/60 + CENTRE LOCK" : "REAR-WHEEL";
        string voice = g switch
        {
            FuelGrade.Diesel => "KNOCK + SOOT",
            FuelGrade.Petrol => "FOUR-POT + POPS",
            FuelGrade.Rocket => "TURBO WHISTLE + BANGS",
            _ => "FIVE-POT WARBLE + ANTI-LAG",
        };
        return new[]
        {
            "ENGINE|" + engine,
            "POWER|" + power,
            "GEARBOX|" + gearbox,
            "DRIVE|" + drive,
            "WEIGHT|" + sp.Kg + " KG",
            "VOICE|" + voice,
            "FUEL USE|" + (FuelGrades.Burn[(int)g] / FuelGrades.Burn[(int)FuelGrade.Petrol]).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " X PETROL",
            "STATUS|" + (FuelLocked(g) ? "LOCKED" : "OPEN"),
        };
    }

    /// <summary>--car-tour-check: at the film's end print what the tour must not have touched, try Enter on a locked fuel, and quit (the tests read the line).</summary>
    void CarTourSelfCheck()
    {
        if (!Array.Exists(CmdArgs(), a => a == "--car-tour-check")) return;
        FuelGrade savedFuel = FuelGrades.Load(_records.Dir);
        bool locked = FuelLocked(_carTourFuel);
        bool refused = locked && _carTourOpen && _card == TitleCard.RallyFuel;      // (Enter does nothing in the tour: the tour is left with Esc, 2026-11-28)
        int archive = _lapArchiveUsed?.List().Count ?? -1;
        GD.Print($"CARTOURCHECK: fuel={_carTourFuel} locked={locked} enterRefused={refused} rallyFuel={_rallyFuel} savedFuel={savedFuel} card={_card} state={_state} archive={archive} "
            + $"damaged={_carVis.Damage?.IsDamaged} powerScale={_car.PowerScale:F2} turboGain={_car.TurboGain:F2} boost={_car.Boost:F2} volume={_snd.Volume:F2}");
        if (!locked || refused) { CloseCarTour(); GD.Print($"CARTOURCHECK: closed, replaying={Replaying} turboGain={_car.TurboGain:F2} powerScale={_car.PowerScale:F2} damageEnabled={_carVis.Damage?.Enabled} engineFuel={EngineFuel} volume={_snd.Volume:F2}"); }
        CCCPRacing.Audio.AudioMix.Quit(this);
    }

    /// <summary>Test hook: --car-tour=diesel|petrol|rocket|sputnik opens that car's tour at once on the title (a still or a check, no card).</summary>
    void StartCarTourFromArgs()
    {
        string id = null;
        foreach (var a in CmdArgs())
        {
            if (a.StartsWith("--car-tour=")) id = a["--car-tour=".Length..];
            if (a.StartsWith("--car-tour-cover=")) _ctCover = a["--car-tour-cover=".Length..];
        }
        if (id == null) return;
        EnterTitle();
        OpenMenu(MenuItem.Single, MenuItem.Race);
        OpenCard(TitleCard.RallyFuel);
        _cardSel = (int)FuelGrades.Parse(id);
        _cardFrame = 0;
        OpenCarTour();
        _ctOpenFrame = 0;
        if (Array.Exists(CmdArgs(), a => a == "--car-tour-nocard")) ReleaseCarTourCard();
        var skip = Array.Find(CmdArgs(), a => a.StartsWith("--car-tour-at="));
        if (skip != null) { ReleaseCarTourCard(); _ctT = float.Parse(skip["--car-tour-at=".Length..], System.Globalization.CultureInfo.InvariantCulture); }
    }
}
