using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CCCPRacing.UI;

/// <summary>The Ministry's telegram over the title (RaceScene.Story.cs, StoryScript.cs): a form band, a heading and the text in short lines closed with STOP, big enough to read on a handheld; any key or button turns the page, Esc or B skips the rest.</summary>
public partial class Hud
{
    public bool StoryOn;
    public string StoryTitle = "";
    public string[] StoryBody = Array.Empty<string>();
    public int StoryPage, StoryPages;
    /// <summary>The page ends with a stamp that the reader may bring down at once (it lands by itself after the text has been readable for a while): the hint says STAMP.</summary>
    public bool StoryAckPending;
    /// <summary>A rubber stamp on the page (null: none); it thuds on shortly after the telegram has typed itself out.</summary>
    public string StoryStamp;
    float _storyT0;
    public void StoryPageShown() { _storyT0 = _clock; _storyTotal = 1e9f; _storyFinishNow = false; _storyShownSum = 0; _storyStampAt = -1; }
    /// <summary>The letter belongs to the rally's briefing (RaceScene.Briefing.cs): its keys are Enter, S SKIP BRIEFING and Esc BACK; the films show the same two.</summary>
    public bool BriefingOn;
    float _storyStampAt = -1;
    /// <summary>The reader acknowledged the page: its stamp lands now, with its thud (the briefing's ISSUED and POSTED).</summary>
    public void StoryStampNow(string text) { StoryStamp = text; _storyStampAt = _clock; _typewriterSound.Stamp(); }
    /// <summary>The acknowledged stamp has landed: the letter goes on by itself.</summary>
    public bool StoryStamped => _storyStampAt >= 0;
    const float StoryRate = 22f, StoryDotPause = 0.7f, StoryAskPause = 1.1f, StoryParagraphPause = 0.8f;
    float _storyTotal = 1e9f;
    /// <summary>True while the letter is still typing itself out.</summary>
    public bool StoryTyping => _clock - _storyT0 < _storyTotal;
    /// <summary>The first key shows the whole page at once (the stamp then lands at once).</summary>
    public void StoryFinish() { if (StoryTyping) _storyFinishNow = true; }
    bool _storyFinishNow;

    /// <summary>Letters shown on each row after elapsed seconds: a fixed rate, a pause after a sentence (longer after a question, so the answer lands as a punchline) and between paragraphs. total: the time of the whole page.</summary>
    static int[] StoryReveal(List<string> rows, float elapsed, out float total)
    {
        var counts = new int[rows.Count];
        float t = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string row = rows[i];
            if (row.Length == 0) { t += StoryParagraphPause; continue; }
            for (int c = 0; c < row.Length; c++)
            {
                t += 1f / StoryRate;
                if (t <= elapsed) counts[i] = c + 1;
                if (c != row.Length - 1) continue;      // (a pause at the end of a sentence's last line: STOP, ? or !)
                if (row.EndsWith("STOP") || row[c] == '!') t += StoryDotPause;
                else if (row[c] == '?') t += StoryAskPause;
            }
        }
        total = t;
        return counts;
    }

    static readonly Color NoShadow = new(0, 0, 0, 0), InkShadow = new(0.3f, 0, 0);
    const float StoryStampDelay = 1.2f;      // (the stamp of a plain letter lands this long after it stands written whole)
    int _storyShownSum;
    float _storyMoveT = -9;

    /// <summary>The officer of the telegram: his mouth moves while letters come, he blinks now and then, and he flinches down when the stamp lands.</summary>
    static string[] StoryOfficerSprite(bool mouthOpen, bool blink)
    {
        var rows = (string[])Officer.Clone();
        if (blink) rows[7] = "...KkkKKKKkkK...";
        if (mouthOpen) rows[11] = "...KKKEEEEKKK...";
        return rows;
    }

    /// <summary>A five-pointed star (the point up) of radius r.</summary>
    void DrawFiveStar(Vector2 c, float r, Color col)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, k = i % 2 == 0 ? r : r * 0.42f;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * k;
        }
        DrawColoredPolygon(pts, col);
    }

    /// <summary>The Ministry's message as a state telegram: a red form band with stars, the number and priority, the heading, and the text in short lines, each sentence of its own and closed with STOP. It types itself out.</summary>
    void DrawStory()
    {
        var s = Screen;
        bool narrow = s.X < 248;
        DrawRect(new Rect2(0, 0, s.X, s.Y), new Color(0, 0, 0, 0.3f));
        float w = Math.Min(s.X - 8, 464), h = s.Y - 20;
        var r = new Rect2(Mathf.Floor(s.X / 2 - w / 2), 10, Mathf.Floor(w), h);
        Panel(r, 0.97f);
        DrawRect(new Rect2(r.Position.X, r.Position.Y - 2, r.Size.X, 2), Gold);
        DrawRect(new Rect2(r.Position.X, r.End.Y, r.Size.X, 2), Gold);
        float cx = s.X / 2;
        // the form's band: STATE TELEGRAM between two stars
        float bandH = 20;
        var band = new Rect2(r.Position.X, r.Position.Y + 6, r.Size.X, bandH);
        DrawRect(band, new Color(Red, 0.92f));
        DrawRect(new Rect2(band.Position.X, band.Position.Y - 1, band.Size.X, 1), Gold);
        DrawRect(new Rect2(band.Position.X, band.End.Y, band.Size.X, 1), Gold);
        const string form = "STATE TELEGRAM";
        float fw = PixelFont.Measure(form, 2);
        PixelFont.DrawCentered(this, form, cx, band.Position.Y + (bandH - 14) / 2, Gold, 2, InkShadow);
        DrawFiveStar(new Vector2(cx - fw / 2 - 14, band.Position.Y + bandH / 2), 6, Gold);
        DrawFiveStar(new Vector2(cx + fw / 2 + 14, band.Position.Y + bandH / 2), 6, Gold);
        // number and priority, as printed on the form
        int number = 100;
        foreach (char ch in StoryTitle) number = (number * 31 + ch) % 900;
        if (!narrow)
        {
            PixelFont.Draw(this, $"NO. {100 + number}", new Vector2(band.Position.X + 8, band.Position.Y + 7), Gold, 1, InkShadow);
            string pr = "URGENT STATE";
            PixelFont.Draw(this, pr, new Vector2(band.End.X - 8 - PixelFont.Measure(pr, 1), band.Position.Y + 7), Gold, 1, InkShadow);
        }

        int ps = narrow ? 1 : 2;
        float portrait = 16 * ps, inset = portrait + 18;
                float textX = r.Position.X + inset, textW = r.Size.X - inset - 8;
        float y0 = band.End.Y + 8;
        int hs = PixelFont.Measure(StoryTitle, 2) <= textW ? 2 : 1;
        PixelFont.Draw(this, StoryTitle, new Vector2(textX, y0), Gold, hs, InkShadow);
        float top = y0 + 7 * hs + 7, bottom = r.End.Y - 12;
        DrawRect(new Rect2(textX, top - 4, textW, 1), new Color(Gold, 0.5f));
        // One body size for every card (the longest cards do not fit the large one, and cards that differ in size look unfinished).
        const int scale = 1;
        var rows = BodyRows(scale, textW);
        int step = 10;
        float y = top;
        float elapsed = _clock - _storyT0;
        var counts = StoryReveal(rows, elapsed, out _storyTotal);
        if (_storyFinishNow) { _storyFinishNow = false; _storyT0 = _clock - _storyTotal - StoryStampDelay; elapsed = _storyTotal + StoryStampDelay; counts = StoryReveal(rows, elapsed, out _); }
        int shown = 0;
        foreach (int n in counts) shown += n;
        if (shown != _storyShownSum) { _storyShownSum = shown; _storyMoveT = _clock; }
        bool talking = StoryTyping && _clock - _storyMoveT < 0.15f && (int)(_clock * 9) % 2 == 0;
        bool blink = (_clock % 3.4f) < 0.12f;
        float stampAge = _storyStampAt >= 0 ? _clock - _storyStampAt : StoryStamp != null ? elapsed - _storyTotal - StoryStampDelay : -1;
        float flinch = stampAge >= 0 && stampAge < 0.2f ? 2 * ps : 0;      // (the stamp thuds: a nod down)
        Instructor(new Vector2(r.Position.X + 8, band.End.Y + 10 + flinch), null, ps, StoryOfficerSprite(talking, blink));
        bool first = true;
        for (int i = 0; i < rows.Count; i++)
        {
            string row = rows[i];
            if (row.Length > 0)
            {
                int n = counts[i];
                var col = first ? Gold : Paper;      // (the salutation in gold, the message in paper white)
                _typewriterSound.Letters(row, n);
                if (n > 0) PixelFont.Draw(this, row[..n], new Vector2(textX, y), col, scale, InkShadow);
                if (n < row.Length && (i == 0 || counts[i - 1] == rows[i - 1].Length || rows[i - 1].Length == 0) && (int)(_clock * 3) % 2 == 0)
                    DrawRect(new Rect2(textX + PixelFont.Measure(row[..n], scale), y, 3 * scale, 7 * scale), col);      // (the cursor, where the next letter comes)
            }
            else first = false;
            y += row.Length > 0 ? step : 4;
        }
        if (StoryStamp != null) DrawStamp(StoryStamp, new Vector2(cx + 40, r.Position.Y + r.Size.Y * 0.68f), stampAge);
        if (BriefingOn)
        {
            // The briefing: Enter reads on, S skips the whole briefing, Esc goes back to the choice that opened it. Nothing more to press once the stamp has landed.
            string next = StoryTyping ? P("ENTER: SHOW ALL", "A: SHOW ALL") : StoryAckPending ? P("ENTER: STAMP", "A: STAMP") : P("ENTER: NEXT", "A: NEXT");
            string line = StoryStamped ? "" : $"{next}   " + P("S: SKIP BRIEFING   ESC: BACK", "X: SKIP BRIEFING   B: BACK");
            if (line.Length > 0) PixelFont.DrawCentered(this, line, cx, r.End.Y - 14, (int)(_clock * 2) % 2 == 0 ? Gold : Grey);
            return;
        }
        string hint = StoryTyping ? P("ANY KEY: SHOW ALL   ESC: SKIP", "A: SHOW ALL   B: SKIP")
            : StoryPage + 1 < StoryPages
            ? P("ANY KEY: NEXT   ESC: SKIP", "A: NEXT   B: SKIP")
            : P("ANY KEY: CONTINUE", "A: CONTINUE");
        PixelFont.DrawCentered(this, hint, cx, r.End.Y - 14, (int)(_clock * 2) % 2 == 0 ? Gold : Grey);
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

    /// <summary>The paragraphs as a telegram: every sentence starts a new line and a full stop becomes STOP; a blank row between paragraphs.</summary>
    List<string> BodyRows(int scale, float width)
    {
        int cols = Math.Max(10, (int)(width / (PixelFont.Advance * scale)));
        var rows = new List<string>();
        foreach (string paragraph in StoryBody)
        {
            if (rows.Count > 0) rows.Add("");
            foreach (string sentence in Sentences(paragraph)) rows.AddRange(Wrap(sentence, cols));
        }
        return rows;
    }

    /// <summary>Splits a paragraph after . ? and ! (and a mark like ... stays together); a closing full stop is written STOP.</summary>
    internal static List<string> Sentences(string paragraph)
    {
        var list = new List<string>();
        int from = 0;
        for (int i = 0; i < paragraph.Length; i++)
        {
            bool mark = paragraph[i] is '.' or '?' or '!';
            if (!mark || (i + 1 < paragraph.Length && paragraph[i + 1] != ' ')) continue;
            string sentence = paragraph[from..(i + 1)].Trim();
            list.Add(paragraph[i] == '.' ? sentence[..^1].TrimEnd() + " STOP" : sentence);
            from = i + 1;
        }
        if (from < paragraph.Length) list.Add(paragraph[from..].Trim());
        return list;
    }
}
