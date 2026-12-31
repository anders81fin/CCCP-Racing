using System;
using Godot;

namespace CCCPRacing.UI;

public partial class Hud
{
    /// <summary>A car's tour is up (T on the FUEL card): the track tour's full screen frame with the car's own captions, gauges and data card.</summary>
    public bool CarTour, CarTourLocked;
    public string CarTourCaption;
    /// <summary>Seconds since the caption's scene began: the caption types itself out (CarCaptionRate letters a second), the box has its whole size from the start.</summary>
    public float CarTourCaptionAge;
    const float CarCaptionRate = 26f;
    /// <summary>The data card's rows, "LABEL|VALUE", and how much of it shows (0..1).</summary>
    public string[] CarSpecRows = Array.Empty<string>();
    public string CarSpecTitle = "";
    public float CarSpecAlpha;
    public float CarRpm, CarRedline, CarBoost;

    /// <summary>A caption of one or two lines: it breaks at the space nearest the middle when it does not fit a line.</summary>
    static string[] CaptionLines(string text, float width)
    {
        if (PixelFont.Measure(text, 1) <= width) return new[] { text };
        int mid = text.Length / 2, best = -1;
        for (int i = 0; i < text.Length; i++)
            if (text[i] == ' ' && (best < 0 || Math.Abs(i - mid) < Math.Abs(best - mid))) best = i;
        return best < 0 ? new[] { text } : new[] { text[..best], text[(best + 1)..] };
    }

    /// <summary>The caption's lines typing out letter by letter, as the menus' headings do: every line is anchored by its whole width so the letters already there stay where they are; the key sound follows the letters.</summary>
    void DrawCaptionTyped(string[] lines, float cx, float y, float alpha) => DrawTypedLines(lines, cx, y, alpha, CarTourCaptionAge, CarCaptionRate, 1);

    void DrawTypedLines(string[] lines, float cx, float y, float alpha, float age, float rate, int scale, Color? ink = null, Color? outline = null)
    {
        int left = Math.Max(0, (int)(age * rate));
        float step = 11 * scale;
        for (int i = 0; i < lines.Length; i++)
        {
            int n = Math.Clamp(left, 0, lines[i].Length);      // (not below 0: the second line has not begun while the first types)
            left -= lines[i].Length + 1;      // (the space the line was broken at)
            _typewriterSound.Letters(lines[i], n);
            if (n <= 0) continue;
            float x = Mathf.Floor(cx - PixelFont.Measure(lines[i], scale) * 0.5f);
            PixelFont.Draw(this, lines[i][..n], new Vector2(x, y + step * i), ink is { } c ? new Color(c, alpha) : new Color(Gold, alpha), scale, outline is { } o ? new Color(o, alpha) : new Color(0.3f, 0, 0, alpha));
            if (n < lines[i].Length && (int)(_clock * 3) % 2 == 0)
                DrawRect(new Rect2(x + PixelFont.Measure(lines[i][..n], scale) + scale, y, 3 * scale, 7 * scale), ink is { } c2 ? new Color(c2, alpha) : new Color(Gold, alpha));      // (the cursor)
        }
    }

    /// <summary>A track tour's caption (set by the preview): types itself out in one line or two, in the large letters whenever the halves fit the screen.</summary>
    public bool PreviewCaptionTyped;
    string _tourCaption = ""; float _tourCaptionSince;
    const float TourCaptionRate = 22f;

    void DrawTourCaption(string text, Rect2 area)
    {
        if (text != _tourCaption) { _tourCaption = text; _tourCaptionSince = _clock; }
        float width = area.Size.X - 16;
        int scale = 2;
        string[] lines;
        if (PixelFont.Measure(text, 2) <= width) lines = new[] { text };
        else
        {
            lines = CaptionLines(text, 0f);      // (always broken in two at the middle space)
            if (lines.Length < 2 || PixelFont.Measure(lines[0], 2) > width || PixelFont.Measure(lines[1], 2) > width)
            {
                scale = 1;
                lines = CaptionLines(text, width);
            }
        }
        float inset = area.Size == Screen ? 84 : Math.Min(84, Mathf.Floor(area.Size.Y * 0.31f));
        float y = Mathf.Floor(area.End.Y - inset) - 11 * scale * (lines.Length - 1);
        DrawTypedLines(lines, area.GetCenter().X, y, 1f, _clock - _tourCaptionSince, TourCaptionRate, scale);
    }

    /// <summary>
    /// The race's speedometer panel (88 px, a little wider for four digits) with the revs where the speed is: RPM for KM/H, the gear a gold N (the car stands in neutral), the same 14-segment
    /// bar, last three red; the boost, when there is any, as a bar under it. At the top-left corner <paramref name="at"/>. (Owner, 2026-12-31: one look for the instrument everywhere.)
    /// </summary>
    void DrawRevPanel(Vector2 at)
    {
        var r = new Rect2(at, new Vector2(98, 36));
        Panel(r);
        string rpm = ((int)(Mathf.Round(CarRpm / 50f) * 50f)).ToString().PadLeft(4);
        PixelFont.Draw(this, rpm, new Vector2(r.Position.X + 5, r.Position.Y + 5), Paper, 2);
        PixelFont.Draw(this, "RPM", new Vector2(r.Position.X + 55, r.Position.Y + 12), Grey);
        PixelFont.Draw(this, "N", new Vector2(r.Position.X + 82, r.Position.Y + 5), Gold, 2);
        const int segs = 14;
        int lit = (int)MathF.Round(Math.Clamp(CarRpm / CarRedline, 0f, 1f) * segs);
        for (int i = 0; i < segs; i++)
        {
            Color c = i >= segs - 3 ? Red : i >= segs - 6 ? Gold : new Color(0.5f, 0.8f, 0.4f);
            if (i >= lit) c = new Color(c, 0.18f);
            DrawRect(new Rect2(r.Position.X + 5 + i * 6.4f, r.Position.Y + 26, 4.4f, 5), c);
        }
        if (CarBoost > 0.02f)
        {
            PixelFont.Draw(this, "BOOST", new Vector2(r.Position.X, r.End.Y + 3), Paper, 1, new Color(0, 0, 0));
            DrawRect(new Rect2(r.Position.X, r.End.Y + 13, r.Size.X, 4), new Color(0, 0, 0, 0.7f));
            DrawRect(new Rect2(r.Position.X + 1, r.End.Y + 14, (r.Size.X - 2) * Math.Clamp(CarBoost, 0f, 1f), 2), Paper);
        }
    }

    void DrawCarTourExtras(Rect2 r)
    {
        if (Clean) return;
        float cx = r.GetCenter().X;
        if (!string.IsNullOrEmpty(CarTourCaption) && CarSpecAlpha <= 0.01f)
        {
            var lines = CaptionLines(CarTourCaption, r.Size.X - 24);
            float y = r.End.Y - 22 - 11 * (lines.Length - 1);
            float w = 0;
            foreach (var l in lines) w = Math.Max(w, PixelFont.Measure(l, 1));
            DrawRect(new Rect2(Mathf.Floor(cx - w / 2 - 8), y - 5, Mathf.Ceil(w) + 16, 11 * lines.Length + 8), new Color(0, 0, 0, 0.62f));
            DrawCaptionTyped(lines, cx, y, 1f);
        }
        // The gauges: the same panel as the race's speedometer with the revs for the speed, and the boost, at the bottom left (the dashboard of a car that stands still).
        if (CarRedline > 0 && !PreviewSpeech)      // (the speech's car presentation draws the same panel: HudTrackPreview.DrawSpeechGauge)
            DrawRevPanel(new Vector2(Mathf.Floor(r.Position.X + 10), Mathf.Floor(r.End.Y - 70)));
        // The data card.
        if (CarSpecAlpha > 0.01f && CarSpecRows.Length > 0)
        {
            float a = CarSpecAlpha;
            float w = Math.Min(r.Size.X - 40, 300), h = 28 + 15 * CarSpecRows.Length;
            var box = new Rect2(Mathf.Floor(cx - w / 2), Mathf.Floor(r.Position.Y + (r.Size.Y - h) / 2 - 14), Mathf.Floor(w), h);      // (whole pixels: the pixel font blurs on halves)
            DrawRect(box, new Color(0.05f, 0, 0, 0.84f * a));
            DrawRect(new Rect2(box.Position.X, box.Position.Y - 2, box.Size.X, 2), new Color(Gold, a));
            DrawRect(new Rect2(box.Position.X, box.End.Y, box.Size.X, 2), new Color(Gold, a));
            PixelFont.DrawCentered(this, CarSpecTitle, cx, box.Position.Y + 8, new Color(Gold, a), 2, new Color(0.3f, 0, 0, a));
            for (int i = 0; i < CarSpecRows.Length; i++)
            {
                string[] kv = CarSpecRows[i].Split('|');
                float y = box.Position.Y + 28 + 15 * i;
                PixelFont.Draw(this, kv[0], new Vector2(box.Position.X + 12, y), new Color(Grey, a), 1, new Color(0, 0, 0, a));
                PixelFont.Draw(this, kv.Length > 1 ? kv[1] : "", new Vector2(box.Position.X + 96, y), new Color(Paper, a), 1, new Color(0, 0, 0, a));
            }
            if (!string.IsNullOrEmpty(CarTourCaption))
                DrawCaptionTyped(new[] { CarTourCaption }, cx, box.End.Y + 12, a);
        }
    }
}
