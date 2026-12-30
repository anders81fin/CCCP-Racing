using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using CCCPRacing.Race;

namespace CCCPRacing.UI;

public partial class Hud
{
    public bool TrackPreview, PreviewFullscreen, PreviewFocused, PreviewMovie;
    public string PreviewTitle, PreviewSubtitle, PreviewCaption, PreviewLoading;
    /// <summary>The liaison officer is speaking (the Kolkhoz opening): the hint that Enter goes on.</summary>
    public bool PreviewSpeech;
    /// <summary>The Hind's arrival is on: the briefing's skip key skips only the arrival (to the officer's first words).</summary>
    public bool BriefingSkipArrival, BriefingHeliFilm;
    /// <summary>The norms table over the officer's speech about the norms and medals: -1 none, 0 targets, 1..3 the medal rows named so far, 4 the gulag line. SpeechNorms: the ladder's times.</summary>
    public int SpeechTable = -1;
    /// <summary>The car's technical data (KEY|VALUE rows) over the officer's words about the car; null: none.</summary>
    public string[] SpeechSpecs;
    public float[] SpeechNorms = System.Array.Empty<float>();
    /// <summary>The beat's lines (up to two), shown as subtitles in a frame at the bottom of the picture.</summary>
    public string[] PreviewSpeechLines;
    string _speechKey = ""; float _speechSince;
    public Texture2D PreviewTexture;
    public Vector2? PreviewArrow;
    public string[] PreviewTell;
    /// <summary>The first track's drone tour opens with a black card naming the track and where the name comes from (0 = off, 1 = opaque).</summary>
    public float PreviewCardAlpha;
    /// <summary>The card waits for a key (the game's tour): it says so, and Enter no longer races.</summary>
    public bool PreviewCardWaiting;
    /// <summary>The tour plays before a first run on the track: ESC or B skips it into the run.</summary>
    public bool TourBeforeRun;
    /// <summary>The card's big lines (scale 3) and explanation lines (set by the tour: DroneFilm).</summary>
    public string[] PreviewCardBig = Array.Empty<string>(), PreviewCardSmall = Array.Empty<string>();

    public static Rect2 PreviewRect(Vector2 size)
    {
        // Leave more of the title banner visible and reserve the bottom for track selection.
        float h = Mathf.Floor(size.Y * 0.54f);
        float w = Math.Min(size.X - 20, Mathf.Floor(h * 16 / 9));
        float y = Math.Max(8, Mathf.Floor(size.Y - 57 - 20 - h));
        return new Rect2(Mathf.Floor((size.X - w) / 2), y, w, h);
    }

    void DrawTrackPreview()
    {
        Vector2 s = Screen;
        var r = PreviewFullscreen ? new Rect2(Vector2.Zero, s) : PreviewRect(s);
        if (!PreviewFullscreen)
        {
            DrawRect(new Rect2(Vector2.Zero, s), Colors.Black);
            DrawTitleBanner();
            if (PreviewTexture != null) DrawTextureRect(PreviewTexture, r, false);
            DrawRect(r.Grow(1), PreviewFocused ? Gold : Grey, false, 1);
            float y = Math.Max(r.End.Y + 14, s.Y - 57), cx = s.X / 2;
            PixelFont.DrawCentered(this, CardTitle, cx, y, PreviewFocused ? Grey : Gold);
            // The selected name stays readable even in the narrowest supported windows.
            PixelFont.DrawCentered(this, "< " + CardOptions[CardSelection] + " >", cx, y + 13,
                CardLocked[CardSelection] ? Grey : Paper, 2);
            PixelFont.DrawCentered(this, CardSub, cx, y + 32, Grey);
            PixelFont.DrawCentered(this, PreviewFocused ? "ENTER FULL SCREEN   DOWN TRACKS   ESC BACK"
                : "< > TRACK   ENTER SELECT   UP VIDEO   ESC BACK", cx, s.Y - 12, Grey);
        }
        if (PreviewLoading != null)
        {
            DrawRect(r, new Color(0, 0, 0, 0.8f));
            PixelFont.DrawCentered(this, "LOADING " + PreviewLoading + "...", r.GetCenter().X, r.GetCenter().Y - 4, Gold);
            return;
        }
        if (Clean) return;
        if (PreviewArrow is Vector2 at && new Rect2(Vector2.Zero, r.Size).HasPoint(at))
            DrawWorldArrow(r.Position + at);
        if (PreviewTitle != null) DrawLessonHeading(r, PreviewTitle, PreviewSubtitle);
        else if (PreviewTell is { Length: > 0 })
            DrawLessonTell(r, PreviewTell, Array.Empty<SchoolKey>());
        else if (!string.IsNullOrEmpty(PreviewCaption)) { if (PreviewCaptionTyped) DrawTourCaption(PreviewCaption, r); else DrawLessonCaption(PreviewCaption, r); }
        if (PreviewSpeech && !Clean && SpeechTable >= 0) DrawSpeechTable(r);
        if (PreviewSpeech && !Clean && SpeechSpecs is { Length: > 0 }) DrawSpeechSpecs(r);
        if (PreviewSpeech && !Clean && CarRedline > 0) DrawSpeechGauge(r);
        if (PreviewSpeech && !Clean && PreviewSpeechLines is { Length: > 0 }) DrawSpeechSubtitle(r);
        if (CarTour) DrawCarTourExtras(r);
        if (PreviewCardAlpha > 0) DrawPreviewCard(r);
        if (PreviewFullscreen && !PreviewMovie && BriefingOn)
        {
            // The rally's briefing (RaceScene.Briefing.cs): back to the choice that opened it at the top, SKIP BRIEFING as its own action at the bottom.
            if (BriefingHeliFilm) { PixelFont.DrawCentered(this, BriefingSkipArrival ? P("ESC SKIP ARRIVAL", "B SKIP ARRIVAL") : P("ESC SKIP BRIEFING", "B SKIP BRIEFING"), s.X / 2, 7, Grey); return; }      // (the opening film: one key; in the flight it skips to the speech, in the speech it ends the briefing)
            PixelFont.DrawCentered(this, P("ESC BACK", "B BACK"), s.X / 2, 7, Grey);
            PixelFont.DrawCentered(this, BriefingSkipArrival ? P("S: SKIP ARRIVAL", "X: SKIP ARRIVAL") : P("S: SKIP BRIEFING", "X: SKIP BRIEFING"), s.X / 2, s.Y - 8, (int)(_clock * 2) % 2 == 0 ? Gold : Grey);
        }
        else if (PreviewFullscreen && !PreviewMovie)
            PixelFont.DrawCentered(this, TourBeforeRun ? P("ESC SKIP", "B SKIP") : PreviewCardWaiting ? P("ESC BACK", "B BACK")
                : CarTour ? (CarTourLocked ? P("ESC SKIP   THIS FUEL IS LOCKED", "B SKIP   THIS FUEL IS LOCKED") : P("ESC SKIP", "B SKIP"))
                : P("ESC BACK   ENTER RACE HERE", "B BACK   A RACE HERE"), s.X / 2, 7, Grey);
    }

    /// <summary>
    /// The liaison officer's words as subtitles (the Kolkhoz opening): centred at the bottom in a dark frame (no border), in plain off-white speech letters, so that they stand out from the world behind them; they type themselves out
    /// in the frame's full size (it does not grow), the hint that Enter goes on blinks under it.
    /// </summary>
    /// <summary>The NORMS AND MEDALS table (as in the Party Meeting) at the top right, while the officer tells what the norms and the medals are: a medal's row is named when he names it.</summary>
    void DrawSpeechTable(Rect2 r)
    {
        int n = SpeechNorms.Length;
        if (n == 0) return;
        float w = 168, h = 30 + n * 10 + (SpeechTable >= 4 ? 14 : 0);
        var panel = new Rect2(Mathf.Floor(r.End.X - w - 10), Mathf.Floor(r.Position.Y + 22), w, h);
        DrawRect(panel, new Color(0f, 0f, 0f, 0.72f));
        PixelFont.DrawCentered(this, "NORMS AND MEDALS", panel.GetCenter().X, panel.Position.Y + 6, Paper);
        for (int i = 0; i < n; i++)
        {
            int row1 = i + 1;
            int level = row1 == n ? 3 : row1 == NormPlan.SilverAt ? 2 : row1 == NormPlan.BronzeAt ? 1 : 0;
            string medal = level == 3 ? "GOLD" : level == 2 ? "SILVER" : level == 1 ? "BRONZE" : "";
            bool named = level > 0 && SpeechTable >= level, lit = named && SpeechTable == level;
            float y = panel.Position.Y + 22 + i * 10;
            PixelFont.Draw(this, $"{row1,2}  < {LapTimer.Format(SpeechNorms[i])}", new Vector2(panel.Position.X + 8, y), lit ? Gold : Paper, 1, new Color(0, 0, 0));
            if (named) PixelFont.Draw(this, medal, new Vector2(panel.End.X - 8 - PixelFont.Measure(medal, 1), y), lit ? Gold : Paper, 1, new Color(0, 0, 0));
        }
        if (SpeechTable >= 4) PixelFont.DrawCentered(this, "NO MEDAL: THE GULAG", panel.GetCenter().X, panel.End.Y - 13, new Color(0.95f, 0.35f, 0.3f));
    }

    /// <summary>The car's technical data (the car tour's card) at the top left, clear of the car: the key in grey, its value beside it.</summary>
    void DrawSpeechSpecs(Rect2 r)
    {
        var rows = SpeechSpecs;
        float keyW = 0, valW = 0;
        foreach (var row in rows)
        {
            var kv = row.Split('|');
            keyW = Math.Max(keyW, PixelFont.Measure(kv[0], 1));
            valW = Math.Max(valW, PixelFont.Measure(kv.Length > 1 ? kv[1] : "", 1));
        }
        float w = Math.Min(r.Size.X - 20, 22 + keyW + 8 + valW), h = 26 + rows.Length * 10;
        var panel = new Rect2(Mathf.Floor(r.Position.X + 10), Mathf.Floor(r.Position.Y + 22), w, h);
        _speechSpecsBottom = panel.End.Y;
        DrawRect(panel, new Color(0f, 0f, 0f, 0.72f));
        PixelFont.DrawCentered(this, "TECHNICAL DATA", panel.GetCenter().X, panel.Position.Y + 6, Paper);
        for (int i = 0; i < rows.Length; i++)
        {
            var kv = rows[i].Split('|');
            float y = panel.Position.Y + 20 + i * 10;
            PixelFont.Draw(this, kv[0], new Vector2(panel.Position.X + 8, y), Grey, 1, new Color(0, 0, 0));
            if (kv.Length > 1) PixelFont.Draw(this, kv[1], new Vector2(panel.Position.X + 8 + keyW + 8, y), Paper, 1, new Color(0, 0, 0));
        }
    }

    float _speechSpecsBottom;

    /// <summary>
    /// The revs of the car's presentation as a round dial like the Lada's dashboard (the needle turns as the revs rise, the red zone at the end), on the left under the technical data;
    /// the boost, when there is any, as a small bar under it.
    /// </summary>
    void DrawSpeechGauge(Rect2 r)
    {
        const float R = 30f;
        float top = SpeechSpecs is { Length: > 0 } ? _speechSpecsBottom + 8 : r.Position.Y + 22;
        var c = new Vector2(Mathf.Floor(r.Position.X + 10 + R), Mathf.Floor(top + R));
        DrawCircle(c, R + 2, new Color(0, 0, 0, 0.72f));
        DrawCircle(c, R - 1, new Color(0.06f, 0.06f, 0.05f, 0.9f));
        float sweepStart = Mathf.DegToRad(135f), sweep = Mathf.DegToRad(270f);
        float full = CarRedline * 1.15f;      // (the dial ends a little past the red line)
        Vector2 At(float f, float rad) => c + new Vector2(MathF.Cos(sweepStart + sweep * f), MathF.Sin(sweepStart + sweep * f)) * rad;
        float redF = Math.Clamp(CarRedline * 0.9f / full, 0f, 1f);
        DrawArc(c, R - 4, sweepStart + sweep * redF, sweepStart + sweep, 12, Red, 3f);
        for (int t = 0; t <= 8; t++)
        {
            float f = t / 8f;
            DrawLine(At(f, R - 9), At(f, R - 2), f >= redF ? Red : Paper, 1f);
        }
        float fill = Math.Clamp(CarRpm / full, 0f, 1f);
        DrawLine(c, At(fill, R - 5), fill >= redF ? Red : Gold, 2f);
        DrawCircle(c, 3f, Paper);
        PixelFont.DrawCentered(this, "RPM", c.X, c.Y + 12, Grey, 1, new Color(0, 0, 0));
        PixelFont.DrawCentered(this, ((int)(Mathf.Round(CarRpm / 50f) * 50f)).ToString(), c.X, c.Y + 21, Paper, 1, new Color(0, 0, 0));
        if (CarBoost > 0.02f)
        {
            float by = c.Y + R + 8, bx = c.X - R;
            PixelFont.Draw(this, "BOOST", new Vector2(bx, by), Paper, 1, new Color(0, 0, 0));
            DrawRect(new Rect2(bx, by + 10, 2 * R, 4), new Color(0, 0, 0, 0.7f));
            DrawRect(new Rect2(bx + 1, by + 11, (2 * R - 2) * Math.Clamp(CarBoost, 0f, 1f), 2), Paper);
        }
    }

    void DrawSpeechSubtitle(Rect2 r)
    {
        var lines = PreviewSpeechLines;
        string key = string.Join("|", lines);
        if (key != _speechKey) { _speechKey = key; _speechSince = _clock; }
        // One size for every card: scale 2. A card whose lines are too wide for it is wrapped again to more lines of the same size (words moved down), never shrunk; scale 1 only if a single word does not fit.
        float room = r.Size.X - 28;
        int scale = 2;
        if (lines.Any(l => PixelFont.Measure(l, 2) > room)) lines = WrapSubtitle(lines, room);
        float widest = 0;
        foreach (var l in lines) widest = Math.Max(widest, PixelFont.Measure(l, 2));
        if (widest > room)
        {
            scale = 1; lines = PreviewSpeechLines; widest = 0;
            foreach (var l in lines) widest = Math.Max(widest, PixelFont.Measure(l, 1));
        }
        float cx = r.GetCenter().X, w = Mathf.Ceil(widest) + 22, h = 11 * scale * lines.Length + 8;
        float y = Mathf.Floor(r.End.Y - 36 - h);
        var panel = new Rect2(Mathf.Floor(cx - w / 2), y, w, h);
        DrawRect(panel, new Color(0f, 0f, 0f, 0.72f));
        DrawTypedLines(lines, cx, y + 5, 1f, _clock - _speechSince, 30f, scale, new Color(0.96f, 0.95f, 0.9f), new Color(0, 0, 0));
        PixelFont.DrawCentered(this, P("LEFT / RIGHT: BROWSE", "D-PAD: BROWSE"), cx, panel.End.Y + 5, (int)(_clock * 2) % 2 == 0 ? Paper : Grey);
    }

    /// <summary>The subtitle's words filled into lines no wider than <paramref name="room"/> at scale 2 (greedy).</summary>
    static string[] WrapSubtitle(string[] lines, float room)
    {
        var rows = new List<string>(); string row = "";
        foreach (var word in string.Join(" ", lines).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string tryRow = row.Length == 0 ? word : row + " " + word;
            if (row.Length > 0 && PixelFont.Measure(tryRow, 2) > room) { rows.Add(row); row = word; } else row = tryRow;
        }
        if (row.Length > 0) rows.Add(row);
        return rows.ToArray();
    }

    void DrawPreviewCard(Rect2 r)
    {
        float a = PreviewCardAlpha, f = r.Size.Y / 270f, cx = r.GetCenter().X;
        DrawRect(r, new Color(0, 0, 0, a));
        // A longer story starts higher and sets its lines closer (the film's encoder lays it out the same way).
        bool longText = PreviewCardSmall.Length > 4;
        int big0 = longText ? 36 : 62, small0 = longText ? 112 : 150, step = longText ? 15 : 16;
        float elapsed = _previewCardHeadingClock;
        for (int i = 0; i < PreviewCardBig.Length; i++)
        {
            float y = r.Position.Y + Mathf.Floor((big0 + 30 * i) * f);
            if (PreviewMovie)
                PixelFont.DrawCentered(this, PreviewCardBig[i], cx, y, new Color(Gold, a), 3, new Color(0.3f, 0, 0, a));
            else
                DrawTypewriter(PreviewCardBig[i], cx, y, new Color(Gold, a), elapsed, HeadingRate, 3, new Color(0.3f, 0, 0, a));
            elapsed -= PreviewCardBig[i].Length / HeadingRate;
        }
        for (int i = 0; i < PreviewCardSmall.Length; i++)
            PixelFont.DrawCentered(this, PreviewCardSmall[i], cx, r.Position.Y + Mathf.Floor((small0 + step * i) * f), new Color(Paper, a), 1, new Color(0.3f, 0, 0, a));
        if (PreviewCardWaiting && Time.GetTicksMsec() / 600 % 2 == 0)
            PixelFont.DrawCentered(this, P("PRESS ANY KEY", "PRESS ANY BUTTON"), cx, r.Position.Y + Mathf.Floor(252 * f), new Color(Gold, a), 1, new Color(0.3f, 0, 0, a));
    }
}
