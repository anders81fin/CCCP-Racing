using System;
using CCCPRacing.UI;
using Godot;

namespace CCCPRacing.Tests;

public partial class PhysicsTest
{
    /// <summary>The medal fanfares (HudCelebration.cs): length, no clipping, and a loudness shape that rises from bronze to gold; WAVs go to CELEBRATION_DUMP if set.</summary>
    void CelebrationTest()
    {
        string dump = OS.GetEnvironment("CELEBRATION_DUMP");
        var lens = new float[3]; var rms = new float[3]; var peaks = new float[3]; var tailRms = new float[3];
        for (int tier = 0; tier < 3; tier++)
        {
            var wav = Hud.MakeCelebration(tier);
            int n = wav.Data.Length / 2; var x = new float[n];
            for (int i = 0; i < n; i++) x[i] = (short)(wav.Data[2 * i] | wav.Data[2 * i + 1] << 8) / 32768f;
            lens[tier] = (float)n / wav.MixRate;
            double sum = 0, tail = 0; int tailFrom = (int)(n * 0.8f); float pk = 0;
            for (int i = 0; i < n; i++) { sum += x[i] * x[i]; pk = Math.Max(pk, Math.Abs(x[i])); if (i >= tailFrom) tail += x[i] * x[i]; }
            rms[tier] = (float)Math.Sqrt(sum / n); peaks[tier] = pk; tailRms[tier] = (float)Math.Sqrt(tail / (n - tailFrom));
            GD.Print($"celebration tier {tier}: {lens[tier]:F1} s, peak {pk:F2}, rms {rms[tier]:F3}, last fifth rms {tailRms[tier]:F3}");
            if (dump != "") { wav.SaveToWav(dump + $"/celebration-{tier}.wav"); }
        }
        Check(CCCPRacing.Net.LanSession.CleanStars("GSBGB/xx/B/ SG///G") == "GSBG//B/SG" && CCCPRacing.Net.LanSession.StarsOfFuel("GS/B//", 1) == "B" && CCCPRacing.Net.LanSession.StarsOfFuel("GS/B//", 3) == "" && CCCPRacing.Net.LanSession.StarsOfFuel("", 2) == "",
            "LAN stars: a wire field is cleaned (only B S G and /, four stars a fuel, four fuels) and read per fuel");
        { var plain = new CCCPRacing.UI.Hud { Training = true, GhostLap = -1f }; var ghost = new CCCPRacing.UI.Hud { Training = true, GhostLap = 62.35f }; var rally = new CCCPRacing.UI.Hud { PlanLaps = 5, GhostLap = 62.35f };
          Check(ghost.LapPanelHeight == plain.LapPanelHeight + 9 && rally.LapPanelHeight == new CCCPRacing.UI.Hud { PlanLaps = 5 }.LapPanelHeight, "lap panel: the GHOST row adds one row on a Stakhanov lap with a ghost and never in the rally"); }
        { var rs = CCCPRacing.Race.RecordStore.PathsOnly("/tmp/x/", "ilyich"); string d = rs.StakhanovFuelGhostPath(CCCPRacing.Race.FuelGrade.Diesel), p = rs.StakhanovFuelGhostPath(CCCPRacing.Race.FuelGrade.Petrol);
          Check(d == "/tmp/x/ghost_ilyich_stakhanov_diesel.bin" && p != d && d != rs.StakhanovGhostPath && d != rs.DieselGhostPath, "Stakhanov fuel ghosts: one file per starting fuel, apart from the all-fuel record and the rally ghosts"); }
        Check(CCCPRacing.UI.PixelFont.CanDraw('♫') && CCCPRacing.UI.PixelFont.Measure("♫ A") < CCCPRacing.UI.PixelFont.Measure("RADIO 1: A") / 2, "radio line: the note glyph is in the pixel font and the line is less than half the old width");
        Check(lens[0] > 2f && lens[1] > 3f && lens[2] > 7f && lens[0] < lens[1] && lens[1] < lens[2], "celebration: bronze < silver < gold in length (2.4, 3.6, 8 s)");
        Check(peaks[0] <= 0.96f && peaks[1] <= 0.96f && peaks[2] <= 0.96f && peaks[0] > 0.3f && peaks[1] > 0.3f && peaks[2] > 0.3f, "celebration: no clipping, every tier clearly audible");
        Check(rms[2] > rms[0] && rms[1] > rms[0], "celebration: the silver and the gold are louder on average than the bronze");
        Check(tailRms[2] < rms[2] * 1.2f && tailRms[2] > 0.001f, "celebration: gold's tail (the crowd) is present and no louder than the body");
    }
}
