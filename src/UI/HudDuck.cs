using System;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.UI;

/// <summary>The duck ceremony's picture over the 3D view (DuckCeremonyScene.cs, RaceScene.DuckCeremony.cs): the black the film cuts through, the cinema bands and the typed caption.</summary>
public partial class Hud
{
    public bool DuckOn;
    public float DuckVeil;
    public string DuckCaption = "";
    public bool DuckEnd;
    string _duckCap = ""; float _duckCapSince;

    void DrawDuck()
    {
        float cx = Screen.X / 2, band = Math.Min(Screen.Y * 0.14f, 36);
        DrawRect(new Rect2(0, 0, Screen.X, band), new Color(0, 0, 0, 0.85f));
        DrawRect(new Rect2(0, Screen.Y - band, Screen.X, band), new Color(0, 0, 0, 0.85f));
        if (DuckCaption != _duckCap) { _duckCap = DuckCaption; _duckCapSince = _clock; }
        if (_duckCap.Length > 0 && DuckVeil < 0.9f)
            DrawTypedLines(new[] { _duckCap }, cx, Screen.Y - band + band / 2 - 4, 1f, _clock - _duckCapSince, 24f, 1);
        if (DuckEnd && (int)(_clock * 2) % 2 == 0) PixelFont.DrawCentered(this, AnyKey, cx, 8, Paper);
        if (DuckVeil > 0) DrawRect(new Rect2(Vector2.Zero, Screen), new Color(0, 0, 0, Math.Clamp(DuckVeil, 0f, 1f)));
    }
}
