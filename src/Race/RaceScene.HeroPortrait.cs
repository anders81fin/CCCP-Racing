using System.Linq;
using Godot;
using CCCPRacing.Track;
using CCCPRacing.UI;

namespace CCCPRacing.Race;

/// <summary>
/// HERO OF THE STATE (the owner's order of 2027-01-01): KGB ARCHIVE, H (a pad: LB) on a driver's row shows that driver's portrait: the comrade's upper body with every medal star on the breast (one for each track
/// and fuel; a driver without one still wears the student's duck). The figure stands in a small world of its own, drawn only while the picture is up. It reads that file's own campaign.cfg; nothing is written.
/// </summary>
public partial class RaceScene
{
    SubViewport _portrait;

    void PortraitOpen(int file)
    {
        PortraitDrop();
        var campaign = file == _file ? _campaign : new Campaign(PlayerFiles.Dir(_records.Dir, file));
        var name = PlayerFiles.Read(_records.Dir, file).Name;
        var (gold, silver, bronze) = campaign.Count(System.Array.ConvertAll(Tracks, t => t.id));
        AddChild(_portrait = PortraitWorld(MedalPins(campaign).OrderByDescending(m => m).ToList()));      // (the golds first)
        _hud.PortraitPicture = _portrait.GetTexture();
        _hud.PortraitName = name.Length > 0 ? name : Leaderboard.DefaultName;
        _hud.PortraitMedals = new[] { gold, silver, bronze };
        _hud.PortraitOn = true;
        _overlayFrame = Engine.GetProcessFrames();
    }

    void PortraitDrop()
    {
        if (_hud != null) { _hud.PortraitOn = false; _hud.PortraitPicture = null; }
        if (_portrait != null && IsInstanceValid(_portrait)) _portrait.QueueFree();
        _portrait = null;
    }

    /// <summary>The portrait's keys while it is up (true: it has the key): Esc, Enter or H, a pad's B, A, Start or VIEW go back to the files.</summary>
    bool PortraitInput(InputEvent e)
    {
        if (!_hud.PortraitOn) return false;
        if (Engine.GetProcessFrames() <= _overlayFrame) return true;      // (the press that opened it)
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Enter or Key.KpEnter or Key.H }
            or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.A or JoyButton.Start or JoyButton.Back })
        {
            PortraitDrop();
            _overlayFrame = _overlayExitFrame = Engine.GetProcessFrames();
            FilesHud();
        }
        return true;
    }

    /// <summary>The comrade from the belt up against a red cloth, lit from the front; every pin of the breast is inside the picture (PhysicsTest HeroPortraitTest).</summary>
    internal static SubViewport PortraitWorld(System.Collections.Generic.IReadOnlyList<NormPlan.Medal> medals)
    {
        var view = new SubViewport { Name = "HeroPortrait", OwnWorld3D = true, Size = Hud.PortraitSize, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, HandleInputLocally = false, AudioListenerEnable3D = false };
        var figure = ComradeFigure.Build(false);
        figure.Root.Scale = Vector3.One;
        ComradeFigure.SetMedals(figure.Pins, medals);
        ComradeFigure.AddFace(figure.Body);
        figure.Root.Rotation = new Vector3(0, -0.1f, 0);
        view.AddChild(figure.Root);
        var cam = new Camera3D { Position = new Vector3(0, 1.6f, -3f), RotationDegrees = new Vector3(0, 180, 0), Projection = Camera3D.ProjectionType.Orthogonal, Size = 0.96f, Near = 0.1f, Far = 10f, Current = true };
        cam.Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.5f, 0.07f, 0.06f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(1f, 0.92f, 0.85f), AmbientLightEnergy = 0.55f };
        view.AddChild(cam);
        view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-28, 152, 0), LightEnergy = 1.1f, LightColor = new Color(1f, 0.95f, 0.85f) });
        return view;
    }
}
