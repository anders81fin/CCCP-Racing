using System;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Car;

/// <summary>
/// The player's medal stars on the bonnet (owner, 2026-12-31): up to four flat stars, bronze, silver or gold, one for each track's best medal on the fuel in use, in a row across the flat of the bonnet
/// (it is flat at y 0.284 from z -0.95 to -1.95 in the body frame, measured on the glb). Only earned stars are drawn, centred; a point of each star is towards the windscreen, so that the stars stand upright for a viewer in front of the car, the first on his left.
/// </summary>
public partial class CarVisual
{
    static readonly Color StarBronze = new(.8f, .5f, .25f), StarSilver = new(.86f, .88f, .94f), StarGold = new(1f, .82f, .2f);
    static readonly Color StarRim = new(.07f, .03f, .03f);
    Node3D _starRoot;
    string _stars = "";

    /// <summary>The letters on the bonnet now ("GSB": gold, silver, bronze).</summary>
    public string Stars => _stars;

    /// <summary>Puts up to four stars on the bonnet: letters B, S, G; anything else is skipped. An empty text takes them off. Cheap on a repeat.</summary>
    public void SetStars(string letters)
    {
        string clean = "";
        foreach (char c in letters ?? "") if ((c == 'B' || c == 'S' || c == 'G') && clean.Length < 4) clean += c;
        if (_ghost) clean = "";
        if (clean == _stars) return;
        _stars = clean;
        if (_starRoot == null) { _starRoot = new Node3D { Name = "MedalStars" }; AddChild(_starRoot); }
        foreach (var old in _starRoot.GetChildren()) old.Free();
        var mesh = ComradeFigure.StarMesh(.17f); var outline = ComradeFigure.StarMesh(.21f);      // (a dark rim under each star: the cars come in many paints, and a gold star on a yellow bonnet vanishes)
        for (int i = 0; i < clean.Length; i++)
        {
            Color c = clean[i] == 'G' ? StarGold : clean[i] == 'S' ? StarSilver : StarBronze;
            float x = ((clean.Length - 1) / 2f - i) * .36f;      // (the first star on the left of a viewer standing in front of the car)
            _starRoot.AddChild(Props.Part(outline, StarRim, new Vector3(x, .289f, -1.45f), new Vector3(-90, 180, 0)));
            _starRoot.AddChild(Props.Part(mesh, c, new Vector3(x, .292f, -1.45f), new Vector3(-90, 180, 0)));      // (lying flat, one point towards the windscreen: they read as stars to someone looking at the car from the front)
        }
    }
}
