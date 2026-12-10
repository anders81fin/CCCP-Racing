using System;
using Godot;

namespace CCCPRacing.Race;

/// <summary>Opt-in movie photography of the instructions' unchanged autopilot lap (--cinematic-tour).
/// Road-based cuts keep the jump, slides and landmarks in the shot, independently of render speed.</summary>
public partial class RaceScene
{
    bool _cinematicTour;
    int _cinematicShot = -1;
    Vector3 _cinematicEye, _cinematicTarget;

    readonly record struct LapShot(int From, int To, float Back, float Side, float Height,
        float EndBack, float EndSide, float EndHeight, float Fov = 58f, float Lead = 3f);

    static readonly LapShot[] IlyichLapShots =
    {
        new(0, 40, 18, -13, 16, 13, -8, 8, 55),               // crane down from the barn
        new(40, 100, 12, -5, 3.8f, 9, -4, 3, 67),             // low chase
        new(100, 195, -15, 13, 8, -10, 18, 10, 60),            // first bend, front three-quarter
        new(195, 280, 5, -10, 4, -7, -13, 5, 66),             // the run to the jump
        new(280, 350, 8, 23, 10, -7, 26, 7, 56),              // jump in profile
        new(350, 435, -14, -14, 7, -9, -12, 5, 62),            // ford approach and spray
        new(435, 558, 17, 12, 10, -8, 20, 12, 56),             // orbit the clutch kick
        new(558, 715, 13, -7, 5, 11, -10, 6, 65),             // chase into the second slide
        new(715, 834, -16, 24, 17, 15, 22, 15, 55),            // church hairpin, sweeping overhead
        new(834, 930, 20, -19, 19, 14, -11, 10, 59),           // descend over the climb
        new(930, 1200, 16, 16, 18, 4, 9, 23, 54),             // finish roof and barn reveal
    };

    static readonly LapShot[] SiberiaLapShots =
    {
        new(0, 100, 24, -18, 19, 14, -8, 6, 58),              // descend into the valley
        new(100, 270, 12, -5, 4, 9, -4, 3.5f, 67),            // ice straight, low chase
        new(270, 435, -14, 17, 12, 8, 22, 15, 58),             // switchback orbit
        new(435, 610, 21, -22, 24, 12, -14, 13, 58),           // radar ridge reveal
        new(610, 720, -20, 7, 5, -15, 5, 3.5f, 66),            // facing the car on the runway
        new(720, 820, 10, -12, 5, -8, -15, 7, 64),             // lateral runway dolly
        new(820, 1035, 18, 14, 13, 12, 7, 5, 62),             // downhill pursuit
        new(1035, 1160, -16, -22, 14, 12, -19, 12, 58),        // frozen river and braking bend
        new(1160, 1250, 18, 21, 20, -8, 17, 16, 56),          // above the barracks
        new(1250, 1700, 20, -14, 12, 12, -8, 7, 62),           // home along the snowy road
    };

    static readonly LapShot[] AtomgradLapShots =
    {
        new(0, 60, 20, -12, 15, 12, -7, 6, 56),               // crane down from the checkpoint
        new(60, 150, 12, -6, 4, 9, -5, 3.2f, 66),             // low chase over the rails
        new(150, 260, -15, 14, 8, -10, 17, 9, 60),            // the zone's forest, front three-quarter
        new(260, 350, 8, -22, 8, -6, -24, 6, 56),             // the road along the wrecks in profile
        new(350, 440, 14, -10, 5, 10, -12, 4, 64),            // under the pipe bridge
        new(440, 560, -16, 16, 9, -12, 20, 12, 58),           // the channel straight, from ahead
        new(560, 650, 12, -8, 4, 8, -9, 3.5f, 66),            // behind the mixers
        new(650, 780, 20, 4, 10, 14, 3, 6, 60),               // the town's canyon, chasing high
        new(780, 840, -14, -10, 6, -9, -12, 5, 62),           // the culture house bend
        new(840, 925, 16, 10, 9, 10, 8, 6, 58),               // down to the wash
        new(925, 1300, 14, 10, 12, 4, 9, 16, 54),             // the dosimetrist's line
    };

    static readonly LapShot[] BonusLapShots =
    {
        new(0, 60, 18, -12, 14, 12, -8, 5, 56),               // crane down at the start, beside the field track sign
        new(60, 130, 12, -6, 4, 9, -5, 3.2f, 66),             // low chase along the western start straight
        new(130, 230, -15, 14, 8, -10, 17, 9, 60),            // the climbing hairpin, front three-quarter
        new(230, 330, 8, -18, 7, -6, -20, 6, 56),             // the tanks' crossing in profile
        new(330, 430, 14, -10, 5, 10, -12, 4, 64),            // the inner loop on concrete
        new(430, 540, 16, 6, 12, 10, 5, 8, 60),               // through the hall, chasing high
        new(540, 660, 12, -8, 4, 8, -9, 3.5f, 66),            // the old fields' mud
        new(660, 780, 20, 4, 10, 14, 3, 6, 60),               // gravel on the east ridge
        new(780, 870, -14, -10, 6, -9, -12, 5, 62),           // over the crests
        new(870, 960, 16, 10, 9, 10, 8, 6, 58),               // past the field camp
        new(960, 1300, 14, 10, 12, 4, 9, 16, 54),             // home to the sign
    };

    /// <summary>The road-based lap shots of a track (null: it has none).</summary>
    LapShot[] DroneLapShots() => _trackId == "ilyich" ? IlyichLapShots : _trackId == "siberia" ? SiberiaLapShots : _trackId == "atomgrad" ? AtomgradLapShots : _trackId == "bonus" ? BonusLapShots : null;

    /// <summary>The camera of the lap shot at the car's road metre: hard cut at a shot's start, a quick settle inside it.</summary>
    void LapShotPose(LapShot[] shots, float dt, out Vector3 eyeOut, out Vector3 targetOut, out float fovOut)
    {
        int metre = TourMetre(_scRoad);
        // The Ilyich car starts just before the line, inside the barn.
        if (!_tourHalf && metre > _track.Center.Length * 4 / 5) metre = 0;
        int index = Array.FindIndex(shots, s => metre >= s.From && metre < s.To);
        if (index < 0) index = shots.Length - 1;
        var shot = shots[index];
        float u = Math.Clamp((metre - shot.From) / (float)(shot.To - shot.From), 0, 1);
        u = u * u * (3 - 2 * u);
        Vector2 dir = _track.CenterDir(SchoolScript.Wrap(_track, _scRoad + 5));
        Vector3 forward = new(dir.X, 0, dir.Y), right = new(-dir.Y, 0, dir.X);
        Vector3 target = _car.Pos + Vector3.Up * 0.65f + forward * shot.Lead;
        Vector3 eye = _car.Pos - forward * Mathf.Lerp(shot.Back, shot.EndBack, u)
            + right * Mathf.Lerp(shot.Side, shot.EndSide, u)
            + Vector3.Up * Mathf.Lerp(shot.Height, shot.EndHeight, u);
        // Keep dolly paths above hills; elevated village shots clear building roofs.
        eye.Y = Math.Max(eye.Y, _track.MeshHeight(eye.X, eye.Z) + 2.8f);
        bool cut = index != _cinematicShot;
        float blend = cut ? 1 : 1 - MathF.Exp(-10f * dt);
        _cinematicEye = _cinematicEye.Lerp(eye, blend);
        _cinematicTarget = _cinematicTarget.Lerp(target, blend);
        _cinematicShot = index;
        eyeOut = _cinematicEye; targetOut = _cinematicTarget; fovOut = shot.Fov;
    }

    void CinematicTourCamera(float dt)
    {
        var shots = _trackId == "ilyich" ? IlyichLapShots : SiberiaLapShots;
        LapShotPose(shots, dt, out Vector3 eye, out Vector3 target, out float fov);
        _cam.ShakeEnabled = false;
        // Scenic updates the car's spatial-audio listener before the movie's precise camera pose.
        _cam.Scenic(_car.Pos, eye - _car.Pos, dt);
        _cam.Fov = fov;
        _cam.Near = 0.2f;
        _cam.Far = 600f;
        _cam.GlobalTransform = new Transform3D(Basis.LookingAt(target - eye, Vector3.Up), eye);
        _scLightClock = _trackId == "ilyich" ? 2.7f : 1.2f;
    }
}
