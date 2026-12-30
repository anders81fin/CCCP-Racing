using System;
using Godot;

namespace CCCPRacing.UI;

public partial class Hud
{
    /// <summary>
    /// The launch card (the engine's boot splash has the same words, so the picture does not change when the first frames come): a panel low on the cover with the typing heading,
    /// the warning that it takes a while, the bar (an estimate by build checkpoints, RaceScene.LoadProgress.cs) and the wait line. No controls, no key: the card closes itself when the title is ready.
    /// </summary>
    void DrawLoadingBoot()
    {
        var s = Screen;
        float cx = s.X / 2;
        float w = Math.Min(s.X - 8, 300), h = 62;
        var r = new Rect2(Mathf.Floor(cx - w / 2), Mathf.Floor(s.Y * 0.64f), w, h);
        Panel(r, 0.94f);
        DrawHeading(LoadingTrackHeading, cx, r.Position.Y + 6, LoadingHeadingElapsed);
        PixelFont.DrawCentered(this, "THIS MIGHT TAKE A WHILE", cx, r.Position.Y + 24, Paper);
        float barW = Math.Min(w - 24, 240);
        var bar = new Rect2(Mathf.Floor(cx - barW / 2), r.Position.Y + 35, barW, 6);
        float p = Mathf.Clamp(float.IsFinite(LoadingProgress) ? LoadingProgress : 0f, 0f, 1f);
        DrawRect(bar, new Color(Grey, 0.3f));
        DrawRect(new Rect2(bar.Position, new Vector2(Mathf.Floor(bar.Size.X * p), bar.Size.Y)), Gold);
        DrawRect(bar, new Color(Red, 0.9f), false);
        PixelFont.DrawCentered(this, "PLEASE WAIT, TOVARISH", cx, bar.End.Y + 7, Grey);
    }
}
