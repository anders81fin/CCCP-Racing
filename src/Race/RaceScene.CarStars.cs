using System;
using CCCPRacing.Car;
using CCCPRacing.Race;

namespace CCCPRacing.Race;

public partial class RaceScene
{
    string _viewerStars = "", _forcedStars;

    /// <summary>The medal stars for the bonnet on this fuel: for each track in order its best medal (letters B, S, G), the unearned left out; four tracks, so four at most.</summary>
    string CarStarsFor(FuelGrade fuel)
    {
        if (_campaign == null) return "";
        string s = "";
        foreach (var t in Tracks)
            s += _campaign.BestOn(t.id, fuel) switch { NormPlan.Medal.Gold => "G", NormPlan.Medal.Silver => "S", NormPlan.Medal.Bronze => "B", _ => "" };
        return s;
    }

    /// <summary>This player's stars for the four fuels, "GS/B//", for the hello of a LAN game (everyone sees them on the bonnet).</summary>
    string LanStarsNow() { var parts = new string[FuelGrades.Count]; for (int i = 0; i < parts.Length; i++) parts[i] = CarStarsFor((FuelGrade)i); return string.Join("/", parts); }

    /// <summary>The stars from replay metadata: only the letters B, S, G, four at most.</summary>
    internal static string CleanStars(string text)
    {
        string s = "";
        foreach (char c in text ?? "") if ((c == 'B' || c == 'S' || c == 'G') && s.Length < 4) s += c;
        return s;
    }

    /// <summary>Per frame: the stars the car in view wears. The player's own car shows what the fuel in use has earned (the track, the car tour, a lap's replay as it was then); the title's own replay shows none; in a LAN game the player's own car wears the profile's stars (the other players' cars do not: that would need a field in the protocol).</summary>
    void ApplyCarStars()
    {
        if (_carVis == null) return;
        string want;
        _forcedStars ??= System.Array.Find(CmdArgs(), a => a.StartsWith("--stars=")) is { } f ? f["--stars=".Length..] : "";      // test: --stars=GSBG
        if (_forcedStars.Length > 0) { _carVis.SetStars(_forcedStars); return; }
        if (ViewerMode) want = _viewerStars;
        else if (Replaying || (_state == State.Title && !CarTourActive && !CarOnShow)) want = "";      // (a LAN game shows the player's own stars, by the profile and the fuel in use)
        else want = CarStarsFor(EngineFuel);
        _carVis.SetStars(want);
    }
}
