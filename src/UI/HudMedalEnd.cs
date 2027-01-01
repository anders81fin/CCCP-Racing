using System;
using System.Linq;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.UI;

/// <summary>
/// The rally's end without the gulag (owner's order, 2026-12-06): a run that ends in death or out of laps with a bronze or better earned in it gets a ministry memo with the medal, not the GULAG screen;
/// the case file, TRY AGAIN? and WATCH LAP are the GULAG screen's (RaceScene.Fate.cs EnterGulag sets GulagMedal).
/// </summary>
public partial class Hud
{
    /// <summary>The best medal this run earned; Bronze or better turns the GULAG screen into the medal memo.</summary>
    public NormPlan.Medal GulagMedal;
    /// <summary>The Ministry's note on this track and medal (StoryScript.MedalNote); null: none.</summary>
    public string GulagNote;

    static Color MedalColor(NormPlan.Medal m) => m switch
    {
        NormPlan.Medal.Bronze => new Color(0.8f, 0.5f, 0.25f),
        NormPlan.Medal.Silver => new Color(0.82f, 0.84f, 0.9f),
        _ => new Color(1f, 0.82f, 0.2f),
    };

    /// <summary>The Ministry's note, wrapped to the screen in small letters, centred on cx from y; the height it took.</summary>
    float DrawMinistryNote(string note, float cx, float y, Color color, int scale = 1)
    {
        int cols = Math.Max(12, (int)((Screen.X - 24) / (PixelFont.Advance * scale)));
        float used = 0;
        foreach (string row in Wrap(note, cols))
        {
            PixelFont.DrawCentered(this, row, cx, y + used, color, scale, new Color(0.3f, 0, 0));
            used += 7 * scale + 3;
        }
        return used;
    }

    /// <summary>WATCH LAST LAP AS REPLAY on the run's end screens: top left, as on the PLAN FULFILLED screen, so that the bottom is free for TRY AGAIN? (owner, 2027-01-01). Wrapped to the width given on a narrow screen.</summary>
    void DrawEndWatchTop(float y, float width)
    {
        if (EndWatchHint == null) return;
        foreach (string row in Wrap(EndWatchHint, Math.Max(10, (int)(width / PixelFont.Advance)))) { PixelFont.Draw(this, row, new Vector2(8, y), Paper); y += 10; }
    }

    void DrawMedalEnd()
    {
        var s = Screen;
        float cx = s.X / 2;
        var color = MedalColor(GulagMedal);
        DrawRect(new Rect2(0, 0, s.X, s.Y), new Color(0.1f, 0.03f, 0.03f, 0.95f));
        DrawRect(new Rect2(0, 4, s.X, 2), Gold);
        DrawRect(new Rect2(0, s.Y - 6, s.X, 2), Gold);

        // The medal: ribbon, disc, red star (the PLAN FULFILLED screen's, in the medal's metal).
        float mr = Math.Max(12, Mathf.Floor(s.Y * 0.06f));
        var medal = new Vector2(cx, 6 + mr + 18);
        float ribbonW = Mathf.Floor(mr * 1.3f);
        DrawRect(new Rect2(medal.X - ribbonW / 2, 6, ribbonW, medal.Y - 6), Red);
        DrawRect(new Rect2(medal.X - ribbonW / 2 + 3, 6, 2, medal.Y - 6), Gold);
        DrawRect(new Rect2(medal.X + ribbonW / 2 - 5, 6, 2, medal.Y - 6), Gold);
        DrawCircle(medal, mr + 2, color * 0.55f);
        DrawCircle(medal, mr, color);
        DrawCircle(medal, mr - 3, color.Lightened(0.12f));
        StarShape(medal, mr * 0.78f, new Color(0.45f, 0.05f, 0.03f));
        StarShape(medal - new Vector2(0, 1), mr * 0.7f, Red);

        DrawEndWatchTop(10, cx - mr - 14);      // (clear of the ribbon and the medal)

        float y = medal.Y + mr + 10;
        string head = Race.Campaign.Name(GulagMedal) + " MEDAL";
        int big = PixelFont.Measure(head, 4) < s.X - 20 ? 4 : PixelFont.Measure(head, 3) < s.X - 20 ? 3 : 2;
        PixelFont.DrawCentered(this, head, cx, y, color, big, new Color(0.3f, 0, 0));
        y += 7 * big + 8;
        // A low screen with a long note or the WRECKS row: the two lines under the title are drawn small, so that the case file and TRY AGAIN? always fit below them.
        int cols = Math.Max(12, (int)((s.X - 24) / PixelFont.Advance)), noteRows = GulagDeath || string.IsNullOrEmpty(GulagNote) ? 0 : Wrap(GulagNote, cols).Count();
        float below = (noteRows > 0 ? noteRows * 10 + 4 : 0) + (string.IsNullOrEmpty(GulagAfter) ? 0 : 11) + 8 + (EndWrecks > 0 ? 50 : 40) + 6 + 7 + 8;
        bool low = y + 14 + 8 + 14 + 4 + below > s.Y;
        string reason = GulagReason ?? "";
        int rs = !low && PixelFont.Measure(reason, 2) < s.X - 40 ? 2 : 1;
        PixelFont.DrawCentered(this, reason, cx, y, Paper, rs, new Color(0.3f, 0, 0));
        y += 7 * rs + 8;
        string note = GulagDeath ? "A HERO DOES NOT GO TO SIBERIA. HE IS BURIED WITH HIS MEDAL."
            : GulagMedal >= NormPlan.Medal.Silver ? "A GOOD COMRADE. THE STATE REMEMBERS THIS." : "A HONEST TRIER. THE STATE IS SATISFIED. FOR NOW.";
        int ns = !low && PixelFont.Measure(note, 2) < s.X - 24 ? 2 : 1;
        PixelFont.DrawCentered(this, note, cx, y, Gold, ns, new Color(0.3f, 0, 0));
        y += 7 * ns + 4;
        if (!GulagDeath && !string.IsNullOrEmpty(GulagNote)) y += DrawMinistryNote(GulagNote, cx, y, Paper) + 4;      // (the Ministry's note on the track)
        if (!string.IsNullOrEmpty(GulagAfter)) { PixelFont.DrawCentered(this, GulagAfter, cx, y, Paper); y += 11; }

        // The case file.
        var r = new Rect2(Mathf.Floor(cx - 105), y + 8, 210, EndWrecks > 0 ? 50 : 40);
        Panel(r, 0.7f);
        void Row(string label, string value, float yy)
        {
            PixelFont.Draw(this, label, new Vector2(r.Position.X + 10, yy), Grey);
            PixelFont.Draw(this, value, new Vector2(r.End.X - 10 - PixelFont.Measure(value), yy), Paper);
        }
        Row("LAPS COMPLETED", GulagLaps.ToString(), r.Position.Y + 6);
        Row("TIME IN THE RACE", FormatLong(GulagRunTime), r.Position.Y + 16);
        Row("LAST LAP", GulagLastLap > 0 ? Race.LapTimer.Format(GulagLastLap) : "-", r.Position.Y + 26);
        if (EndWrecks > 0) Row("WRECKS", EndWrecks.ToString(), r.Position.Y + 36);

        if (GulagAsk)
        {
            float oy = Math.Max(r.End.Y + 4, Math.Min(r.End.Y + 8, s.Y - 17));
            PixelFont.DrawCentered(this, "TRY AGAIN?", cx - 62, oy, Gold);
            PixelFont.DrawCentered(this, GulagYes ? "> YES <" : "YES", cx + 22, oy, GulagYes ? Gold : Grey);
            PixelFont.DrawCentered(this, !GulagYes ? "> NO <" : "NO", cx + 72, oy, !GulagYes ? Gold : Grey);
            return;
        }
        if ((int)(_clock * 2) % 2 == 0) PixelFont.DrawCentered(this, AnyKey, cx, Math.Max(r.End.Y + 4, Math.Min(r.End.Y + 12, s.Y - 17)), Gold);
    }
}
