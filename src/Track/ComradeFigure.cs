using System;
using System.Collections.Generic;
using System.Linq;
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
    public const float Scale = 1.17f;      // 2027-01-01: 1.17 (was 1.2, then 1.38; the owner: player 15 % smaller than that): about 2.4 m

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

    /// <summary>A face for a close portrait (eyes, brows, a moustache and a firm mouth): on the road and in the films he is too small to need one.</summary>
    public static void AddFace(Node3D body)
    {
        Color white = new(.93f, .91f, .86f), dark = new(.1f, .08f, .07f), hair = new(.24f, .16f, .1f), lip = new(.6f, .33f, .28f);
        body.AddChild(Props.Part(Props.Cyl(.1f, .16f, 10), new Color(.8f, .58f, .48f), new Vector3(0, 1.59f, 0)));      // the neck, in an open collar over a white shirt
        body.AddChild(Props.Part(Props.Box(.13f, .1f, .02f), white, new Vector3(0, 1.5f, -.158f)));
        foreach (float sx in new[] { -1f, 1f })
            body.AddChild(Props.Part(Props.Box(.05f, .15f, .03f), new Color(.15f, .18f, .26f), new Vector3(sx * .07f, 1.5f, -.165f), new Vector3(0, 0, sx * -24)));
        foreach (float sx in new[] { -1f, 1f })
        {
            var eye = Props.Part(Props.Ball(.03f, 8), white, new Vector3(sx * .078f, 1.865f, -.19f)); eye.Scale = new Vector3(1.1f, .8f, .6f); body.AddChild(eye);
            body.AddChild(Props.Part(Props.Ball(.014f, 8), dark, new Vector3(sx * .076f, 1.867f, -.207f)));
            body.AddChild(Props.Part(Props.Box(.075f, .018f, .02f), hair, new Vector3(sx * .08f, 1.908f, -.2f), new Vector3(0, 0, sx * 8)));
            body.AddChild(Props.Part(Props.Box(.07f, .028f, .03f), hair, new Vector3(sx * .034f, 1.752f, -.212f), new Vector3(0, 0, sx * -10)));
        }
        body.AddChild(Props.Part(Props.Box(.07f, .012f, .02f), lip, new Vector3(0, 1.722f, -.197f)));
    }

    const int PinsInRow = 4;      // (a row for each fuel's four tracks would be full at 16)
    /// <summary>The n'th medal's place on the jacket (its front is at z -.15; his left breast is -x): from the middle of the chest outwards, so that whoever faces him reads them from left to right, rows downwards.</summary>
    public static Vector3 PinPlace(int n) => new(-.055f - (n % PinsInRow) * .056f, 1.37f - (n / PinsInRow) * .056f, -.158f);

    /// <summary>The medals as star pins on the left breast of the jacket in the order of their worth (the owner, 2027-01-01): golds, silvers, bronzes, from left to right as seen from the front; the student's duck when there are none.</summary>
    public static void SetMedals(Node3D pins, IReadOnlyList<NormPlan.Medal> medals)
    {
        foreach (var old in pins.GetChildren()) { pins.RemoveChild(old); old.QueueFree(); }
        if (medals.Count == 0) { pins.AddChild(BuildDuck()); return; }      // (no medal yet: the student's duck, until the first one on the first track)
        var bronze = new Color(.8f, .5f, .25f); var silver = new Color(.84f, .86f, .92f); var gold = new Color(1f, .82f, .2f);
        var star = StarMesh(.034f);
        var ranked = medals.OrderByDescending(m => m).Take(20).ToList();
        for (int i = 0; i < ranked.Count; i++)
        {
            var m = ranked[i];
            pins.AddChild(Props.Part(star, m == NormPlan.Medal.Gold ? gold : m == NormPlan.Medal.Silver ? silver : bronze,
                PinPlace(i)));
        }
    }

    /// <summary>
    /// The student's patch (the owner's picture, 2026-12-31): an embroidered rubber duck in red on red, the patch cut to the duck's own outline with a darker stitched edge, the eye, the wing and the beak's line in a deeper
    /// red and a lighter red shine on the belly. The duck looks to the viewer's left when seen from the front (+x here). The army joke it comes from: the pilot trainee wears it until his first solo. Placed where the
    /// medal pins go, on the left breast; the origin is the pins' own (the jacket's front is at z -.15).
    /// </summary>
    public static Node3D BuildDuck()
    {
        var duck = new Node3D { Name = "StudentDuck" };
        Color red = new(.78f, .09f, .09f), dark = new(.42f, .03f, .05f), light = new(.96f, .34f, .26f), beak = new(.92f, .27f, .14f);
        const float cx = -.11f, cy = 1.355f, z0 = -.158f;
        void Blob(Color c, float x, float y, float rx, float ry, float layer, float tilt = 0f)
        {
            var m = Props.Part(Props.Ball(1, 12), c, new Vector3(cx + x, cy + y, z0 - layer), new Vector3(0, 0, tilt)); m.Scale = new Vector3(rx, ry, .006f); duck.AddChild(m);
        }
        // the outline (the stitched edge) and the red cloth inside it: body, head, the raised tail, the beak
        foreach (var (grow, color, layer) in new[] { (1.14f, dark, 0f), (1f, red, .004f) })
        {
            Blob(color, -.008f, -.034f, .066f * grow, .05f * grow, layer);          // the round body
            Blob(color, .024f, .038f, .04f * grow, .043f * grow, layer);            // the head
            Blob(color, -.056f, -.004f, .028f * grow, .032f * grow, layer, 25f);    // the tail, up at the right
            Blob(color == dark ? dark : beak, .068f, .026f, .034f * grow, .018f * grow, layer);      // the beak, to the left
        }
        Blob(dark, .066f, .018f, .02f, .0035f, .011f);          // the line of the mouth
        Blob(dark, .034f, .05f, .0125f, .0125f, .010f);         // the eye's ring
        Blob(red, .034f, .05f, .0085f, .0085f, .012f);
        Blob(dark, .035f, .05f, .0045f, .0045f, .014f);         // the pupil
        Blob(dark, -.018f, -.03f, .031f, .021f, .010f, 15f);    // the wing's outline
        Blob(red, -.018f, -.03f, .027f, .017f, .012f, 15f);
        Blob(light, .012f, -.052f, .008f, .016f, .010f, -20f);  // the shine
        return duck;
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
