using System;
using CCCPRacing.Audio;
using System.Threading.Tasks;
using Godot;

namespace CCCPRacing.UI;

/// <summary>A pixel-aligned loading card that survives rebuilding the current scene.</summary>
public partial class TrackLoadingScreen : CanvasLayer
{
    public static TrackLoadingScreen Active { get; private set; }
    /// <summary>The launch's card (ShowBoot): no menu behind it, no controls, no key; the launch code closes it.</summary>
    public bool IsBoot { get; private set; }
    ColorRect _backdrop;
    SubViewport _viewport;
    TextureRect _image;
    TextureRect _background;
    ImageTexture _menuTexture;
    Hud _hud;
    Action _continue;
    ulong _readyFrame;
    RadioMusic _music;
    float _progress;

    /// <summary>The bar (0..1): only grows, stays below 1 until the world is ready (Loaded sets 1).</summary>
    public float Progress => _progress;
    /// <summary>For tests: the bar is drawn on the card.</summary>
    public bool BarShown => _hud?.LoadingBarShown ?? false;
    /// <summary>The world is built and drawn once; a press now continues.</summary>
    public bool IsReady => _continue != null;

    /// <summary>Build-stage progress from the scene that builds for this card (RaceScene.LoadProgress.cs). Ignored for a LAN card, after ready and when lower than before.</summary>
    public void ReportBuild(float fraction)
    {
        if (IsLan || _hud == null || _continue != null || _hud.LoadingTrackReady || !float.IsFinite(fraction)) return;
        _hud.LoadingBarShown = true;      // (the bar is the normal card's only: a LAN card never gets here)
        _progress = Math.Max(_progress, Math.Clamp(fraction, 0f, Race.LoadProgress.Cap));
        _hud.LoadingProgress = _progress;
    }

    /// <summary>The title music carries on over the card (the scene that played it is replaced while the world builds).</summary>
    public bool HasMusic => _music != null;
    public void AdoptMusic(RadioMusic from)
    {
        if (from == null || !from.Playing || _music != null) return;
        _music = from.Continuation(this);
        from.CutNow();
    }

    /// <summary>
    /// The card of a plain launch: the cover picture on the boot splash's dark red with the LOADING panel and the bar, shown while the world builds in slices (PixelFrame.BootWithCard).
    /// It takes no screenshot (there is no menu yet) and a key press does nothing.
    /// </summary>
    public static TrackLoadingScreen ShowBoot(Node parent)
    {
        var screen = new TrackLoadingScreen { Layer = 100, IsBoot = true, _menuTexture = null };
        Active = screen;
        parent.AddChild(screen);      // (the root is still setting up its children while PixelFrame starts: the card belongs to PixelFrame)
        return screen;
    }

    /// <summary>Lets the first frames of the card be drawn before the world build starts to hold the main thread.</summary>
    public async Task PresentBoot()
    {
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }

    public static TrackLoadingScreen Show(SceneTree tree, bool pad)
    {
        var screen = new TrackLoadingScreen
        {
            Layer = 100,
            // Keep the menu visible even when its scene is freed during a track change.
            _menuTexture = ImageTexture.CreateFromImage(tree.Root.GetTexture().GetImage()),
        };
        Active = screen;
        tree.Root.AddChild(screen);
        screen._hud.Pad = pad;
        return screen;
    }

    public override void _Ready()
    {
        if (IsBoot)
        {
            _backdrop = new ColorRect { Color = new Color(0.227f, 0.031f, 0.024f), MouseFilter = Control.MouseFilterEnum.Ignore };      // (the boot splash's colour: project.godot boot_splash/bg_color)
            AddChild(_backdrop);
        }
        _background = new TextureRect
        {
            Texture = IsBoot ? GD.Load<Texture2D>("res://assets/ui/loading_cover.jpg") : _menuTexture,
            TextureFilter = IsBoot ? CanvasItem.TextureFilterEnum.Linear : CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = IsBoot ? TextureRect.StretchModeEnum.KeepAspectCentered : TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_background);
        _viewport = new SubViewport
        {
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            HandleInputLocally = false,
            CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest,
        };
        AddChild(_viewport);
        _hud = new Hud { LoadingTrack = true, LoadingBoot = IsBoot, LoadingBarShown = IsBoot };
        _viewport.AddChild(_hud);
        _image = new TextureRect
        {
            Texture = _viewport.GetTexture(), TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_image);
        GetTree().Root.SizeChanged += Relayout;
        Relayout();
    }

    void Relayout()
    {
        Vector2 s = GetTree().Root.GetVisibleRect().Size;
        _background.Size = s;
        if (_backdrop != null) _backdrop.Size = s;
        int scale = Math.Max(1, (int)MathF.Round(s.Y / PixelFrame.TargetHeight));
        var size = new Vector2I((int)MathF.Ceiling(s.X / scale), (int)MathF.Ceiling(s.Y / scale));
        _viewport.Size = size;
        _image.Size = size * scale;
    }

    public async Task PresentLoadingHeading()
    {
        // The synchronous build cannot animate a heading. Finish revealing it before that work begins.
        do
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        } while (!_hud.LoadingTrackHeadingComplete);
    }

    public async void Loaded(Action resume)
    {
        // Let the rebuilt world's first frame render before offering to continue.
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        _continue = resume;
        if (!IsLan) { _progress = 1f; _hud.LoadingProgress = 1f; _hud.LoadingBarShown = true; }
        _readyFrame = Engine.GetProcessFrames();
        _hud.LoadingTrackReady = true;
    }

    public void Press(InputEvent e)
    {
        if(PressLan(e)) return;
        if (e is InputEventJoypadButton { Pressed: true }) _hud.Pad = true;
        else if (e is InputEventKey { Pressed: true }) _hud.Pad = false;
        bool pressed = e is InputEventKey { Pressed: true, Echo: false }
            or InputEventMouseButton { Pressed: true }
            or InputEventJoypadButton { Pressed: true };
        if (!pressed || _continue == null || Engine.GetProcessFrames() <= _readyFrame) return;
        var resume = _continue;
        _continue = null;
        Cancel();
        resume();
    }

    /// <summary>The launch card melts away over the live world (the cut from card to world was abrupt); it takes no input from the first moment.</summary>
    public void Dissolve(float seconds)
    {
        if (Active == this) Active = null;
        var tween = CreateTween().SetParallel();
        foreach (CanvasItem c in new CanvasItem[] { _backdrop, _background, _image })
            if (c != null) tween.TweenProperty(c, "modulate:a", 0f, seconds);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }

    public void Cancel()
    {
        if (Active == this) Active = null;
        Hide();
        // The music fades out as the run starts; the card (and its player) goes once it is silent.
        if (_music != null) { _music.Stop(); GetTree().CreateTimer(1.6).Timeout += QueueFree; }
        else QueueFree();
    }

    public override void _ExitTree()
    {
        GetTree().Root.SizeChanged -= Relayout;
        if (Active == this) Active = null;
    }
}
