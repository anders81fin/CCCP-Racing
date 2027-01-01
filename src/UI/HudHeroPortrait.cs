using Godot;

namespace CCCPRacing.UI;

public partial class Hud
{
    /// <summary>HERO OF THE STATE (KGB ARCHIVE > H, RaceScene.HeroPortrait.cs): the driver's portrait with every medal star on the breast, in a gilt frame on red.</summary>
    public bool PortraitOn;
    public Texture2D PortraitPicture;
    public string PortraitName = "";
    public int[] PortraitMedals = new int[3];      // gold, silver, bronze
    /// <summary>The picture's size in the HUD's pixels.</summary>
    public static readonly Vector2I PortraitSize = new(136, 164);

    void DrawPortrait()
    {
        var s = Screen; float cx = Mathf.Floor(s.X / 2);
        bool hero = PortraitMedals[0] + PortraitMedals[1] + PortraitMedals[2] > 0;
        DrawRect(new Rect2(Vector2.Zero, s), new Color(0.2f, 0.02f, 0.02f));
        // the banner's folds behind the frame
        for (float x = 0; x < s.X; x += 24) DrawRect(new Rect2(x, 0, 10, s.Y), new Color(0.34f, 0.03f, 0.03f, 0.55f));
        string title = hero ? "HERO OF THE STATE" : "STUDENT OF THE STATE";
        PixelFont.DrawCentered(this, title, cx, 8, Gold, 2, HeadingShadow);
        var r = new Rect2(cx - PortraitSize.X / 2, 29, PortraitSize.X, PortraitSize.Y);
        DrawRect(r.Grow(6), new Color(0.42f, 0.28f, 0.07f)); DrawRect(r.Grow(5), Gold, false, 1); DrawRect(r.Grow(2), new Color(0.95f, 0.78f, 0.35f), false, 1);
        if (PortraitPicture != null) DrawTextureRect(PortraitPicture, r, false);
        float y = r.End.Y + 9;
        PixelFont.DrawCentered(this, "COMRADE " + PortraitName, cx, y, Paper, 1, HeadingShadow);
        y += 10;
        if (hero)
        {
            // double size on a dark plate: the counts are read from a handheld's screen
            const float step = 46;
            y += 3;
            var plate = new Rect2(cx - 1.5f * step - 4, y - 3, 3 * step + 8, 20);
            DrawRect(plate, new Color(0.07f, 0.01f, 0.01f)); DrawRect(plate, new Color(0.42f, 0.28f, 0.07f), false, 1);
            for (int k = 0; k < 3; k++)
            {
                string count = PortraitMedals[k].ToString(); float w = 15 + PixelFont.Measure(count, 2), x = Mathf.Floor(cx + (k - 1) * step - w / 2);
                DrawStar(new Vector2(x + 5, y + 7), 2, k == 0 ? Gold : k == 1 ? Silver : Bronze);
                PixelFont.Draw(this, count, new Vector2(x + 15, y), Paper, 2);
            }
        }
        else PixelFont.DrawCentered(this, "THE DUCK STAYS UNTIL THE FIRST MEDAL", cx, y, Paper);
        PixelFont.DrawCentered(this, P("ESC BACK", "B BACK"), cx, s.Y - 10, Grey);
    }
}
