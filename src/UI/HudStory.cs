using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CCCPRacing.UI;

/// <summary>The Ministry's letter over the title (RaceScene.Story.cs, StoryScript.cs): a heading and paragraphs on the panel, big enough to read on a handheld; any key or button turns the page, Esc or B skips the rest.</summary>
public partial class Hud
{
    public bool StoryOn;
    public string StoryTitle = "";
    public string[] StoryBody = Array.Empty<string>();
    public int StoryPage, StoryPages;
    /// <summary>A rubber stamp on the page (null: none); it thuds on 0.7 s after the page comes up.</summary>
    public string StoryStamp;
    float _storyT0;
    public void StoryPageShown() => _storyT0 = _clock;

    void DrawStory()
    {
        var s = Screen;
        bool narrow = s.X < 248;
        DrawRect(new Rect2(0, 0, s.X, s.Y), new Color(0, 0, 0, 0.5f));
        float w = Math.Min(s.X - 8, 464), h = s.Y - 20;
        var r = new Rect2(Mathf.Floor(s.X / 2 - w / 2), 10, Mathf.Floor(w), h);
        Panel(r, 0.98f);
        DrawRect(new Rect2(r.Position.X, r.Position.Y - 2, r.Size.X, 2), Gold);
        DrawRect(new Rect2(r.Position.X, r.End.Y, r.Size.X, 2), Gold);
        // the heading band of the lessons: red, gold edges, a star each side of the title
        float bandH = 24;
        var band = new Rect2(r.Position.X, r.Position.Y + 6, r.Size.X, bandH);
        DrawRect(band, new Color(Red, 0.92f));
        DrawRect(new Rect2(band.Position.X, band.Position.Y - 1, band.Size.X, 1), Gold);
        DrawRect(new Rect2(band.Position.X, band.End.Y, band.Size.X, 1), Gold);
        float cx = s.X / 2;
        int ts = PixelFont.Measure(StoryTitle, 2) <= r.Size.X - 60 ? 2 : 1;
        float tw = PixelFont.Measure(StoryTitle, ts);
        PixelFont.DrawCentered(this, StoryTitle, cx, band.Position.Y + (bandH - 7 * ts) / 2, Gold, ts, new Color(0.3f, 0, 0));
        if (tw <= r.Size.X - 60)
        {
            DrawStar(new Vector2(cx - tw / 2 - 14, band.Position.Y + bandH / 2), 2, Gold);
            DrawStar(new Vector2(cx + tw / 2 + 14, band.Position.Y + bandH / 2), 2, Gold);
        }

        // the KGB instructor on the left, the letter beside him
        int ps = narrow ? 1 : 2;
        float portrait = 16 * ps, inset = portrait + 18;
        float top = band.End.Y + 10, bottom = r.End.Y - 22;
        Instructor(new Vector2(r.Position.X + 8, top + 2), null, ps);
        float textX = r.Position.X + inset, textW = r.Size.X - inset - 8;
        var rows = BodyRows(2, textW);
        int scale = 2;
        if (BodyHeight(rows, 16, 6) > bottom - top) { scale = 1; rows = BodyRows(1, textW); }
        int step = scale == 2 ? 16 : 10;
        float y = top;
        bool first = true;
        foreach (string row in rows)
        {
            if (row.Length > 0)
            {
                PixelFont.Draw(this, row, new Vector2(textX, y), first ? Gold : Paper, scale, new Color(0.3f, 0, 0));
            }
            else first = false;      // (the first paragraph is in gold, the rest in paper, as on the instructor cards)
            y += row.Length > 0 ? step : step / 2 - 2;
        }
        if (StoryStamp != null) DrawStamp(StoryStamp, new Vector2(cx + 40, r.Position.Y + r.Size.Y * 0.68f), _clock - _storyT0 - 0.7f);
        string hint = StoryPage + 1 < StoryPages
            ? P("ANY KEY: NEXT   ESC: SKIP", "A: NEXT   B: SKIP")
            : P("ANY KEY: CONTINUE", "A: CONTINUE");
        PixelFont.DrawCentered(this, $"{StoryPage + 1}/{StoryPages}   " + hint, cx, r.End.Y - 14, (int)(_clock * 2) % 2 == 0 ? Gold : Grey);
    }

    /// <summary>A red rubber stamp, slanted, landing big and shrinking to its size in a quarter of a second (age below 0: not yet).</summary>
    void DrawStamp(string text, Vector2 at, float age)
    {
        if (age < 0) return;
        float k = age < 0.25f ? 1f + (1f - age / 0.25f) * 1.2f : 1f;
        int sc = 3;
        float w = PixelFont.Measure(text, sc) + 16, h = 7 * sc + 14;
        var red = new Color(0.85f, 0.1f, 0.08f, age < 0.25f ? 0.6f + age * 1.6f : 1f);
        DrawSetTransform(at, -0.2f, new Vector2(k, k));
        DrawRect(new Rect2(-w / 2 - 3, -h / 2 - 3, w + 6, h + 6), red, false, 2);
        DrawRect(new Rect2(-w / 2, -h / 2, w, h), red, false, 2);
        PixelFont.DrawCentered(this, text, 0, -h / 2 + 7, red, sc, new Color(0, 0, 0, 0));
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    static float BodyHeight(List<string> rows, int step, int gap) => rows.Sum(r => r.Length > 0 ? step : gap);

    /// <summary>The paragraphs wrapped to the panel at a pixel scale, a blank row between them.</summary>
    List<string> BodyRows(int scale, float width)
    {
        int cols = Math.Max(10, (int)(width / (PixelFont.Advance * scale)));
        var rows = new List<string>();
        foreach (string paragraph in StoryBody)
        {
            if (rows.Count > 0) rows.Add("");
            rows.AddRange(Wrap(paragraph, cols));
        }
        return rows;
    }
}
