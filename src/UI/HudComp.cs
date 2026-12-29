using System;
using System.Collections.Generic;
using Godot;

namespace CCCPRacing.UI;

// SOCIALIST COMPETITION: the join screen, the lottery drum, the stars or points over the race, the name tags, the winner and the leave question.
/// <summary>The competition's screens: the join screen, the lottery drum, the winner and the leave question (None: a race, or nothing).</summary>
public enum CompPage { None, Join, Drum, Winner, Leave }

public partial class Hud
{
    public const string CompLabel = "SOCIALIST COMPETITION", CompShort = "COMPETITION";

    public readonly record struct CompRow(string Name, Color Color, string Controls, bool Ready, bool Typing = false);

    /// <summary>What the competition shows; RaceScene.Comp fills it every frame.</summary>
    public class CompView
    {
        public CompPage Page;
        public float T;
        public readonly List<CompRow> Slots = new();
        public readonly List<string> Offered = new();
        public int DrumWinner, Seed, Round;
        public string PowerName = "";
        public bool Tug, LeaveBack;
        /// <summary>The leave question's cursor: 0 LEAVE, 1 CANCEL (it starts on CANCEL).</summary>
        public int LeaveSel = 1;
        public string Winner;
        public Color WinnerColor = Gold;
        /// <summary>Per comrade: name, colour, stars (two players) or points, out of this round.</summary>
        public readonly List<(string name, Color color, int score, bool outNow)> Scores = new();
        public readonly List<(Vector2 pos, string name, Color color)> Tags = new();
    }

    public readonly CompView Comp = new();
    /// <summary>A competition's race is on: its own stars and tags instead of the lap panel.</summary>
    public bool CompOn;

    void DrawComp()
    {
        var v = Comp;
        var s = Screen;
        if (v.Page == CompPage.Join || v.Page == CompPage.Drum) DrawRect(new Rect2(0, 0, s.X, s.Y), new Color(0, 0, 0, 0.35f));
        else DrawCompRace();
        switch (v.Page)
        {
            case CompPage.Join: DrawCompJoin(); break;
            case CompPage.Drum: DrawCompDrum(); break;
            case CompPage.Winner: DrawCompWinner(); break;
            case CompPage.Leave:
                var r = LanPanel(Math.Min(300, Screen.X - 8), 100);
                float cx = r.Position.X + r.Size.X / 2;
                PixelFont.DrawCentered(this, "LEAVE THE COMPETITION?", cx, r.Position.Y + 10, Gold, 1);
                PixelFont.DrawCentered(this, "THE MATCH IS LOST FOR EVERYONE", cx, r.Position.Y + 26, Grey);
                string[] options = { "LEAVE - BACK TO THE MENU", "CANCEL - BACK TO PARTY MEETING" };
                for (int i = 0; i < options.Length; i++)
                {
                    float y = r.Position.Y + 44 + i * 14;
                    bool selected = i == v.LeaveSel;
                    if (selected) DrawRect(new Rect2(r.Position.X + 4, y - 2, r.Size.X - 8, 12), new Color(Red, 0.55f));
                    PixelFont.DrawCentered(this, options[i], cx, y, selected ? Gold : Paper);
                }
                LanFooter(r, P("UP/DOWN CHOOSE  ENTER SELECT  ESC BACK", "D-PAD CHOOSE  A SELECT  B BACK"));
                break;
        }
    }

    void DrawCompJoin()
    {
        var v = Comp;
        var r = LanPanel(330, 190);
        LanHeading(r, "SOCIALIST COMPETITION", "2 TO 4 COMRADES ON ONE SCREEN");
        float cx = r.Position.X + r.Size.X / 2, y = r.Position.Y + 44;
        for (int i = 0; i < CompMax; i++, y += 16)
        {
            float x0 = r.Position.X + 22;
            if (i < v.Slots.Count)
            {
                var row = v.Slots[i];
                DrawRect(new Rect2(x0, y, 9, 8), row.Color);
                string shown = row.Typing && ((int)(v.T * 2f) & 1) == 0 ? row.Name + "_" : row.Name;      // (the name being typed blinks its cursor)
                PixelFont.Draw(this, shown, new Vector2(x0 + 16, y), row.Typing ? Gold : Paper);
                PixelFont.Draw(this, row.Controls, new Vector2(x0 + 82, y), Grey);
                string state = row.Ready ? "READY" : "PRESS AGAIN";
                PixelFont.Draw(this, state, new Vector2(r.End.X - 22 - PixelFont.Measure(state), y), row.Ready ? Green : Gold);
            }
            else
            {
                DrawRect(new Rect2(x0, y, 9, 8), new Color(Grey, 0.25f));
                PixelFont.Draw(this, "FREE", new Vector2(x0 + 16, y), new Color(Grey, 0.6f));
            }
        }
        y += 4;
        PixelFont.DrawCentered(this, "SPACE: WASD COMRADE    ENTER: ARROWS COMRADE", cx, y, Paper);
        PixelFont.DrawCentered(this, "PAD: A JOINS, B LEAVES, D-PAD CHOOSES A NAME", cx, y + 11, Paper);
        PixelFont.DrawCentered(this, "KEYS: TYPE A NAME, TAB FOR THE NEXT COMRADE", cx, y + 22, Paper);
        LanFooter(r, v.Slots.Count < 2 ? "TWO COMRADES AT LEAST. " + P("ESC BACK", "B BACK") : v.Slots.Exists(x => !x.Ready) ? "EVERYONE PRESSES AGAIN TO BE READY" : "THE DRUM TURNS", v.Slots.Count >= 2 && !v.Slots.Exists(x => !x.Ready));
    }

    void DrawCompDrum()
    {
        var v = Comp;
        var r = LanPanel(Math.Min(330, Screen.X - 8), 170);
        float cx = r.Position.X + r.Size.X / 2;
        LanHeading(r, "THE LOTTERY DRUM", "ONE FUEL FOR EVERY COMRADE");
        var draw = new Net.LanBallot.DrumDraw("FUEL", v.Offered, v.DrumWinner, v.Seed);
        float t = v.T;
        DrawDrum(draw, t, cx, r.Position.Y + 62, null);
        if (t >= Net.LanBallot.DrumSpin)
            PixelFont.DrawCentered(this, "THE PEOPLE HAVE CHOSEN " + v.PowerName, cx, r.End.Y - 30, Gold);
        LanFooter(r, P("ESC", "B") + " LEAVE");
    }

    void DrawCompWinner()
    {
        var v = Comp;
        var r = LanPanel(Math.Min(420, Screen.X - 8), 40 + 14 * Math.Max(2, v.Scores.Count) + 54);
        LanHeading(r, "HERO OF SOCIALIST COMPETITION", null);
        float cx = r.Position.X + r.Size.X / 2, y = r.Position.Y + 30;
        PixelFont.DrawCentered(this, v.Winner ?? "", cx, y, v.WinnerColor, 2, new Color(0.35f, 0, 0));
        y += 26;
        foreach (var (name, color, score, _) in v.Scores)
        {
            DrawRect(new Rect2(r.Position.X + 70, y, 9, 8), color);
            PixelFont.Draw(this, name, new Vector2(r.Position.X + 86, y), Paper);
            string t = (v.Tug ? score + " STARS" : score + (score == 1 ? " ROUND" : " ROUNDS"));
            PixelFont.Draw(this, t, new Vector2(r.End.X - 70 - PixelFont.Measure(t), y), Gold);
            y += 14;
        }
        LanFooter(r, P("ENTER REMATCH   ESC MENU", "A REMATCH   B MENU"), true);
    }

    const int CompMax = 4;

    /// <summary>The race's own HUD: the rope of stars (two comrades) or the points, the round, the name tags.</summary>
    void DrawCompRace()
    {
        var v = Comp;
        var s = Screen;
        DrawRevenge();      // (also the top alert line: GO!, WIPED, the round's winner)
        if (v.Scores.Count == 0) return;
        // Top right, in a box of its own like LAN's RACE ORDER: the round, every comrade with the stars or points, and (two comrades) the rope of eight stars.
        const float width = 154, rowHeight = 11;
        int n = v.Scores.Count;
        bool rope = v.Tug && n == 2;
        var r = new Rect2(s.X - width - 4, 4, width, 18 + n * rowHeight + (rope ? 15 : 0));
        Panel(r, 0.83f);
        PixelFont.Draw(this, "ROUND " + v.Round, r.Position + new Vector2(7, 5), Gold);
        string goal = rope ? "FIRST TO 8" : "FIRST TO 5";
        PixelFont.Draw(this, goal, new Vector2(r.End.X - 7 - PixelFont.Measure(goal), r.Position.Y + 5), Grey);
        for (int i = 0; i < n; i++)
        {
            var (name, color, score, outNow) = v.Scores[i];
            float y = r.Position.Y + 17 + i * rowHeight;
            DrawRect(new Rect2(r.Position.X + 7, y, 6, 6), outNow ? new Color(color, 0.3f) : color);
            PixelFont.Draw(this, name.Length > 12 ? name[..12] : name, new Vector2(r.Position.X + 17, y), outNow ? Grey : Paper);
            string right = outNow ? "OUT  " + score : score.ToString();
            PixelFont.Draw(this, right, new Vector2(r.End.X - 7 - PixelFont.Measure(right), y), outNow ? Grey : Gold);
        }
        if (rope)
        {
            const float pitch = 15f;
            float x0 = r.Position.X + (width - pitch * 7) / 2f, y = r.End.Y - 8;
            for (int i = 0; i < 8; i++)
                DrawStar(new Vector2(x0 + i * pitch, y), 1, i < v.Scores[0].score ? v.Scores[0].color : v.Scores[1].color);
        }
        foreach (var (pos, name, color) in v.Tags)
        {
            var p = new Vector2(Mathf.Clamp(pos.X, 20, s.X - 20), Mathf.Clamp(pos.Y, 30, s.Y - 10));
            PixelFont.DrawCentered(this, name, p.X, p.Y - 10, color);
        }
    }
}
