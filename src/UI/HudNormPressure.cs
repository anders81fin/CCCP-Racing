using Godot;

namespace CCCPRacing.UI;

public partial class Hud
{
    /// <summary>The last norm's red edge, 0..1: it pulses with the driver's heart (RaceScene.NormPressure.cs).</summary>
    public float NormPulse;
    /// <summary>The last norm's last lap was missed: no stamp and no brass, only silence.</summary>
    public bool NormMissSilent;

    /// <summary>A thin frame that fades inwards (eight pixels), under the panels: the road stays clear.</summary>
    void DrawNormPressure()
    {
        if (NormPulse <= 0.02f) return;
        var s = Screen;
        for (int i = 0; i < 4; i++)
            DrawRect(new Rect2(i * 2 + 1, i * 2 + 1, s.X - i * 4 - 2, s.Y - i * 4 - 2), new Color(0.85f, 0.05f, 0.04f, NormPulse * (1f - i * 0.23f)), false, 2f);
    }
}
