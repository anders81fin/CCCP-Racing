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
            float x = cx - 1.5f * MedalStep + 3;
            for (int k = 0; k < 3; k++, x += MedalStep)
            {
                DrawStar(new Vector2(x, y + 3), 1, k == 0 ? Gold : k == 1 ? Silver : Bronze);
                PixelFont.Draw(this, PortraitMedals[k].ToString(), new Vector2(x + 6, y), Paper);
            }
        }
        else PixelFont.DrawCentered(this, "THE DUCK STAYS UNTIL THE FIRST MEDAL", cx, y, Paper);
        PixelFont.DrawCentered(this, P("ESC BACK", "B BACK"), cx, s.Y - 10, Grey);
    }
}
