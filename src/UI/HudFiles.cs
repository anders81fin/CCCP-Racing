using Godot;

namespace CCCPRacing.UI;

/// <summary>The KGB ARCHIVE (RaceScene.Files.cs): five personnel files, their drivers, medals, KGB file and last run.</summary>
public partial class Hud
{
    /// <summary>A file's row: in use at all, the driver, how many golds, silvers and bronzes (one medal for each track and fuel), last played, the file in use.</summary>
    public readonly record struct FileRow(bool Used, string Name, int[] Medals, string Played, bool InUse, int Recordings = -1, bool CaseClosed = false);

    public FileRow[] Files = System.Array.Empty<FileRow>();
    public int FilesSelection;
    public bool FilesErase;
    /// <summary>The archive at launch: Esc quits (it is the top), the driver is asked to open a file.</summary>
    public bool FilesAtLaunch;
    /// <summary>The title's corner: the file in use.</summary>
    public string FileLabel = "";

    static readonly Color Silver = new(0.8f, 0.82f, 0.86f), Bronze = new(0.78f, 0.48f, 0.22f), NoMedal = new(0.3f, 0.29f, 0.27f);

    const float MedalStep = 27;

    void DrawFiles()
    {
        var s = Screen;
        float cx = s.X / 2;
        DrawRect(new Rect2(0, 0, s.X, s.Y), new Color(0, 0, 0, 0.35f * StartupBackdropOpacity));
        DrawTitleBanner();
        if (StartupArchivePending) return;
        const int RowH = 16;
        const int TextGap = 10;
        float w = 372, h = 40 + TextGap + Files.Length * RowH + 42;
        var r = new Rect2(Mathf.Floor(cx - w / 2), Mathf.Floor((s.Y - h) / 2 + 14), w, h);
        DrawRect(r, new Color(0.05f, 0.03f, 0.03f, 0.88f));
        DrawRect(r, new Color(Red, 0.9f), false, 1f);
        DrawTypewriter("KGB ARCHIVE", cx, r.Position.Y + 7, Gold, _menuTextClock, HeadingRate, 2, HeadingShadow);
        PixelFont.DrawCentered(this, FilesAtLaunch ? "OPEN YOUR FILE, TOVARISH, OR A NEW ONE" : "PERSONNEL FILES - THE PARTY KNOWS EVERY DRIVER",
            cx, r.Position.Y + 25 + TextGap, Grey);
        float x0 = r.Position.X + 14, y = r.Position.Y + 40 + TextGap;
        for (int i = 0; i < Files.Length; i++, y += RowH)
        {
            var f = Files[i];
            bool sel = i == FilesSelection;
            if (sel) DrawRect(new Rect2(r.Position.X + 4, y - 4, w - 8, RowH - 1), new Color(Red, FilesErase ? 0.85f : 0.55f));
            Color c = sel ? Gold : f.Used ? Paper : Grey;
            PixelFont.Draw(this, $"{i + 1}.", new Vector2(x0, y), c);
            PixelFont.Draw(this, f.Used ? (f.Name.Length > 0 ? f.Name : Race.Leaderboard.DefaultName) : "- NEW FILE -", new Vector2(x0 + 16, y), c);
            if (!f.Used) continue;
            // A star of each worth and how many of them the driver has (owner, 2027-01-01: a star for each track told nothing of the four fuels).
            float mx = x0 + 16 + 13 * PixelFont.Advance;
            for (int k = 0; k < f.Medals.Length; k++)
            {
                bool any = f.Medals[k] > 0;
                DrawStar(new Vector2(mx + k * MedalStep + 3, y + 3), 1, !any ? NoMedal : k == 0 ? Gold : k == 1 ? Silver : Bronze);
                PixelFont.Draw(this, f.Medals[k].ToString(), new Vector2(mx + k * MedalStep + 9, y), any ? c : NoMedal);
            }
            mx += 3 * MedalStep - 40;      // (what follows stood after four bare stars)
            if (f.Recordings > 0) PixelFont.Draw(this, "R:" + f.Recordings, new Vector2(mx + 48, y), sel ? Gold : Grey);
            if (f.CaseClosed)      // the finale's stamp on the file
            {
                float sx = mx + 74;
                DrawRect(new Rect2(sx - 3, y - 2, PixelFont.Measure("CASE CLOSED") + 6, 11), new Color(0.85f, 0.1f, 0.08f), false, 1);
                PixelFont.Draw(this, "CASE CLOSED", new Vector2(sx, y), new Color(0.95f, 0.25f, 0.2f));
            }      // (how many recordings the driver has)
            PixelFont.Draw(this, f.Played, new Vector2(r.End.X - 14 - PixelFont.Measure(f.Played), y), sel ? Gold : Grey);
            if (f.InUse) PixelFont.Draw(this, "<", new Vector2(r.End.X - 10, y), Gold);
        }
        string foot = FilesErase
            ? P("ERASE FROM HISTORY?  ENTER YES  ESC NO", "ERASE FROM HISTORY?  A YES  B NO")
            : FilesAtLaunch ? P("UP/DOWN CHOOSE  ENTER OPEN  DEL ERASE  ESC QUIT", "D-PAD CHOOSE  A OPEN  Y ERASE  B QUIT")
            : P("UP/DOWN CHOOSE  ENTER OPEN  DEL ERASE  ESC BACK", "D-PAD CHOOSE  A OPEN  Y ERASE  B BACK");
        if (!FilesErase && FilesSelection >= 0 && FilesSelection < Files.Length && Files[FilesSelection].Used)
            PixelFont.DrawCentered(this, P("H  HERO PORTRAIT   G  SPUTNIK GALLERY   R  RECORDINGS", "LB  HERO PORTRAIT   X  SPUTNIK GALLERY   RB  RECORDINGS"), cx, r.End.Y - 26, Paper);
        if (!FilesErase || (int)(_clock * 2) % 2 == 0)
            PixelFont.DrawCentered(this, foot, cx, r.End.Y - 14, FilesErase ? Red : Grey);
        DrawMenuNote(cx, Mathf.Floor(r.GetCenter().Y - 12));      // FILE OPENED, ... WAS NEVER HERE: over the window's middle
    }
}
