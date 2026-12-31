using System;
using System.Collections.Generic;
using CCCPRacing.Race;
using Godot;

namespace CCCPRacing.Track;

/// <summary>
/// The player character on foot: the comrade of the track briefings (a padded jacket, a flat cap, a cardboard suitcase) and, since 2026-12-31, the prisoner who climbs onto the Gulag truck.
/// One builder for both, with the joints (legs and arms on pivots) given back so that each scene can walk him; his medals are pinned on the jacket.
/// </summary>
public static class ComradeFigure
{
    /// <summary>Smaller than the 1.6 of the workers: at that size he stood too big beside the Hind and the officers (owner, 2026-12-30).</summary>
    public const float Scale = 1.2f;

    public sealed record Figure(Node3D Root, Node3D Body, Node3D LegL, Node3D LegR, Node3D ArmL, Node3D ArmR, Node3D Pins);

    /// <param name="suitcase">The cardboard suitcase in the right hand (the film); the prisoner carries nothing.</param>
    public static Figure Build(bool suitcase)
    {
        Color jacket = new(.2f, .24f, .33f), trousers = new(.14f, .14f, .16f), boot = new(.06f, .06f, .07f), skin = new(.88f, .66f, .56f), cap = new(.27f, .27f, .23f), case_ = new(.5f, .36f, .2f), strap = new(.18f, .12f, .08f);
        var root = new Node3D { Name = "Comrade", Scale = Vector3.One * Scale };
        var b = new Node3D(); root.AddChild(b);
        Node3D legL = null, legR = null, armL = null, armR = null;
        foreach (float sx in new[] { -1f, 1f })
        {
            var leg = new Node3D { Position = new Vector3(sx * .11f, .9f, 0) };
            leg.AddChild(Props.Part(Props.Box(.17f, .74f, .2f), trousers, new Vector3(0, -.37f, 0)));
            leg.AddChild(Props.Part(Props.Box(.18f, .16f, .32f), boot, new Vector3(0, -.82f, -.05f)));
            b.AddChild(leg);
            if (sx < 0) legL = leg; else legR = leg;
        }
        b.AddChild(Props.Part(Props.Box(.52f, .62f, .3f), jacket, new Vector3(0, 1.2f, 0)));      // the padded jacket
        b.AddChild(Props.Part(Props.Box(.54f, .12f, .32f), trousers, new Vector3(0, .93f, 0)));      // the belt rope
        b.AddChild(Props.Part(Props.Box(.62f, .14f, .32f), jacket, new Vector3(0, 1.48f, 0)));      // the shoulders
        var head = new Node3D { Position = new Vector3(0, 1.62f, 0) }; b.AddChild(head);
        head.AddChild(Props.Part(Props.Ball(.22f, 8), skin, new Vector3(0, .2f, 0)));
        head.AddChild(Props.Part(Props.Ball(.06f), new Color(.86f, .44f, .4f), new Vector3(0, .18f, -.22f)));
        head.AddChild(Props.Part(Props.Cyl(.24f, .1f, 10), cap, new Vector3(0, .38f, 0)));      // the flat cap
        head.AddChild(Props.Part(Props.Box(.34f, .03f, .16f), cap, new Vector3(0, .35f, -.22f), new Vector3(-12, 0, 0)));
        foreach (float sx in new[] { -1f, 1f })
        {
            var arm = new Node3D { Position = new Vector3(sx * .35f, 1.5f, 0) };
            arm.AddChild(Props.Part(Props.Box(.14f, .55f, .15f), jacket, new Vector3(0, -.27f, 0)));
            arm.AddChild(Props.Part(Props.Ball(.07f), skin, new Vector3(0, -.58f, 0)));
            b.AddChild(arm);
            if (sx < 0) armL = arm; else armR = arm;
        }
        var pins = new Node3D { Name = "MedalPins" }; b.AddChild(pins);
        if (suitcase)
        {
            armR.AddChild(Props.Part(Props.Box(.12f, .3f, .46f), case_, new Vector3(0, -.76f, 0)));      // the suitcase
            armR.AddChild(Props.Part(Props.Box(.13f, .04f, .5f), strap, new Vector3(0, -.76f, 0)));
        }
        return new Figure(root, b, legL, legR, armL, armR, pins);
    }

    /// <summary>The medals as star pins on the left breast of the jacket: five to a row, rows downwards, bronze, silver or gold; none when there are none.</summary>
    public static void SetMedals(Node3D pins, IReadOnlyList<NormPlan.Medal> medals)
    {
        foreach (var old in pins.GetChildren()) old.QueueFree();
        var bronze = new Color(.8f, .5f, .25f); var silver = new Color(.84f, .86f, .92f); var gold = new Color(1f, .82f, .2f);
        var star = StarMesh(.034f);
        for (int i = 0; i < medals.Count && i < 20; i++)
        {
            var m = medals[i];
            pins.AddChild(Props.Part(star, m == NormPlan.Medal.Gold ? gold : m == NormPlan.Medal.Silver ? silver : bronze,
                new Vector3(-.21f + (i % 5) * .056f, 1.37f - (i / 5) * .056f, -.158f)));      // (the jacket's front is at z -.15; his left breast is -x)
        }
    }

    /// <summary>A flat five-pointed star facing forward (seen from both sides).</summary>
    public static ArrayMesh StarMesh(float radius)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < 10; i++)
        {
            Vector3 Point(int j) { float a = j * MathF.PI / 5f, r = j % 2 == 0 ? radius : radius * .43f; return new Vector3(MathF.Sin(a) * r, MathF.Cos(a) * r, 0); }
            st.SetNormal(Vector3.Forward); st.AddVertex(Vector3.Zero); st.AddVertex(Point(i + 1)); st.AddVertex(Point(i));
            st.SetNormal(Vector3.Back); st.AddVertex(Vector3.Zero); st.AddVertex(Point(i)); st.AddVertex(Point(i + 1));
        }
        return st.Commit();
    }
}
