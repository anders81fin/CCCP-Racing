using System;
using System.Collections.Generic;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Car;

/// <summary>
/// Cosmetic crash damage on the player's Pyatyorka: the body dents where it was hit, the bumpers
/// hang crooked and then fall off, headlights pop out, the windscreen cracks. Works on a
/// per-instance copy of the glb body, subdivided so dents stay local; rebuilt only on a hit.
/// Handling is never touched. Lives in the car's frame (child of CarVisual).
/// </summary>
public partial class CarDamage : Node3D
{
    const float DentThreshold = 3.5f;      // m/s; a firm landing on the bumper corners stays clean
    const float MaxDent = 0.5f;            // cap per vertex so the car never turns inside out
    const float SubdivEdge = 0.3f;         // longest edge left after subdividing the body
    static readonly Color Paint = new(0.75f, 0.74f, 0.27f);
    static readonly Color Chrome = new(0.85f, 0.85f, 0.86f);
    static readonly Color Glass = new(0.85f, 0.92f, 1f);

    /// <summary>Triangle soup of one material: original (body-frame) positions plus dent offsets.</summary>
    class Surf
    {
        public Material Mat;
        public readonly List<Vector3> Orig = new();
        public readonly List<Vector3> Normal = new();     // original face normal, one per vertex
        public Vector3[] Off;
        public int[] Weld;                 // the sheet's corner each vertex belongs to: the same place on the same flat panel
        public int Welds;
    }

    enum PartState { On, Loose, Off }

    /// <summary>A loose piece split out of the body mesh: bumpers and headlights.</summary>
    class Part
    {
        public string Name;
        public Aabb Box;                   // body-frame region its triangles lie in
        public string[] Materials;
        public readonly List<Surf> Surfs = new();
        public MeshInstance3D Node;
        public ArrayMesh Mesh;
        public Vector3 Centre, Size;
        public bool Fixed;                 // never hangs loose or falls off (the SPUTNIK's kit: slats, skirts, lamps, scoop; it only dents with the body)
        public float MinHitY = -9f;        // hits below this body-frame height do not touch it (the roof rack)
        public bool Hidden;                // a rear wing the car does not wear (the fuel picks one): not drawn, never hit
        public float Damage;               // 1 = hangs crooked, Detach = falls off
        public float Detach = 2f;
        public PartState State;
        public float HangSide;             // +1: the right end dropped (pivot on the left)
        // Debris once off.
        public Vector3 Pos, Vel, AngVel;
        public Basis Rot;
        public bool Resting;
    }

    MeshInstance3D _body;
    ArrayMesh _mesh;
    readonly List<Surf> _surfs = new();
    readonly List<Part> _parts = new();
    MeshInstance3D _crack;
    ImageTexture[] _crackTex;
    float _glass;
    int _crackStage;
    float _hitCd, _peak;
    readonly RandomNumberGenerator _rng = new() { Seed = 2105 };

    // Windscreen in the body frame, from build_pyatyorka.py ("windscreen" face, glass at u 0.08-0.92,
    // v 0.14-0.88) after its SX/SY/SZ scale, CG shift and Y-up conversion.
    static readonly Vector3 WsBL = new(-0.844f, 0.284f, -0.827f), WsBR = new(0.844f, 0.284f, -0.827f);
    static readonly Vector3 WsTL = new(-0.733f, 0.900f, -0.282f), WsTR = new(0.733f, 0.900f, -0.282f);

    /// <summary>Off in Stakhanov laps: hits leave no mark, the car stays as it left the factory.</summary>
    public bool Enabled = true;

    /// <summary>Total damage so far, for tests and the debug print.</summary>
    public int Dents { get; private set; }

    /// <summary>Anything to fix: dents, a cracked windscreen or a bumper or door hanging off.</summary>
    public bool IsDamaged
    {
        get
        {
            if (Dents > 0 || _glass > 0 || HasBulletState) return true;
            foreach (var p in _parts) if (!p.Hidden && (p.State != PartState.On || p.Damage > 0)) return true;
            return false;
        }
    }

    /// <summary>The headlight on this side is still in the car (a hard frontal hit pops it out; Reset puts it back).</summary>
    public bool HeadlightWorks(bool left)
    {
        foreach (var p in _parts)
            if (p.Name == (left ? "left headlight" : "right headlight")) return p.State != PartState.Off;
        return true;
    }

    public static CarDamage Create(MeshInstance3D body)
    {
        var d = new CarDamage { Name = "Damage", _body = body };
        d.Build();
        return d;
    }

    /// <summary>A single pistol impact breaks only the left lamp, without crash damage to the engine or body.</summary>
    public void ShootHeadlamp(CarSim car, TyreEffects fx)
    {
        if (TapeDriven) return;
        DamageChanged();
        Vector3 local = new(-0.585f, 0.03f, -1.955f);
        foreach (var p in _parts)
            if (p.Name == "left headlight" && p.State != PartState.Off) { p.Damage = p.Detach; Detach(p, local, car); }
        Vector3 hit = car.Pos + car.Rot * local;
        for (int i = 0; i < 14; i++)
            DamageBurst(fx, hit, car.Rot * new Vector3(_rng.RandfRange(-2, 2), _rng.RandfRange(1, 3), _rng.RandfRange(-3, -1)),
                Glass, 1, 0.12f, 0.07f, 1.1f, 14, 0.8f, true);
    }

    // ------------------------------------------------------------ build

    void Build()
    {
        string[] bumperMats = { "Chrome", "Black_Plastic" };
        // Bumper boxes: chrome bar, black under-strip and corner caps (build_pyatyorka.py bumper()).
        _parts.Add(new Part { Name = "front bumper", Materials = bumperMats, Box = new Aabb(new Vector3(-0.97f, -0.39f, -2.07f), new Vector3(1.94f, 0.235f, 0.235f)) });
        _parts.Add(new Part { Name = "rear bumper", Materials = bumperMats, Box = new Aabb(new Vector3(-0.97f, -0.39f, 1.835f), new Vector3(1.94f, 0.235f, 0.225f)), Detach = 2.2f });
        foreach (int s in new[] { -1, 1 })
            _parts.Add(new Part
            {
                Name = s < 0 ? "left headlight" : "right headlight", Materials = new[] { "Headlight" }, Detach = 1f,
                Box = new Aabb(new Vector3(s < 0 ? -0.72f : 0.45f, -0.1f, -1.98f), new Vector3(0.27f, 0.26f, 0.05f)),
            });

        // The rear wings, one part per height (build_pyatyorka.py): the car wears the one of its fuel (Wing), the others are hidden.
        for (int w = 0; w < WingNames.Length; w++)
            _parts.Add(new Part
            {
                Name = "rear wing " + WingNames[w].ToLowerInvariant(), Materials = new[] { "Wing_" + WingNames[w], "Wing_Emblem_" + WingNames[w] }, Detach = 2.4f,
                Box = new Aabb(new Vector3(-0.9f, 0.2f, 1.2f), new Vector3(1.8f, 0.8f, 1.1f)),
            });

        // The roof rack with the spare tyre (the SPUTNIK has none) and the SPUTNIK's kit (build_pyatyorka.py); Equip picks what the fuel's car wears.
        _parts.Add(new Part
        {
            Name = "roof rack", Materials = new[] { "Rubber_Seal", "Tyre", "Steel_Wheel", "Black_Plastic" }, MinHitY = 0.35f,
            Box = new Aabb(new Vector3(-0.95f, 0.895f, -0.55f), new Vector3(1.9f, 0.62f, 1.4f)),
        });
        _parts.Add(new Part
        {
            Name = "sputnik kit", Materials = new[] { "Kit_Dark", "Kit_Lamp", "Kit_Chrome", "Kit_Red" }, Fixed = true,
            Box = new Aabb(new Vector3(-1.2f, -0.6f, -2.3f), new Vector3(2.4f, 2f, 4.6f)),
        });
        // The body's twin exhaust pipes: the Petrol wears them (the Diesel has one pipe and the Jet fuel four, built by CarVisual.SetPipes; the Sputnik one fat pipe in its kit).
        _parts.Add(new Part
        {
            Name = "twin exhaust", Materials = new[] { "Pipe_Chrome", "Pipe_Dark" }, Fixed = true,
            Box = new Aabb(new Vector3(0.2f, -0.5f, 1.7f), new Vector3(0.5f, 0.2f, 0.6f)),
        });

        // The tail pipes the Diesel (one) and the Jet fuel (four) wear: no part of the model, built here as triangles (PipeTris) with the colours of the body's own pipes. They dent with
        // the body, hang crooked and fall off in a hard hit from behind, like the bumper. The Petrol wears the body's twin pipes above; the Sputnik its kit's fat one.
        var pipeParts = new[]
        {
            new Part { Name = "single exhaust", Materials = new[] { "Pipe1_Chrome", "Pipe1_Dark" }, Detach = 1.8f, Box = new Aabb(new Vector3(0.30f, -0.50f, 1.90f), new Vector3(0.20f, 0.20f, 0.35f)) },
            new Part { Name = "quad exhaust", Materials = new[] { "Pipe4_Chrome", "Pipe4_Dark" }, Detach = 1.8f, Box = new Aabb(new Vector3(-0.55f, -0.50f, 1.90f), new Vector3(1.10f, 0.20f, 0.35f)) },
        };
        _parts.AddRange(pipeParts);

        var src = _body.Mesh;
        Material pipeChrome = null, pipeDark = null;
        for (int si = 0; si < src.GetSurfaceCount(); si++)
        {
            var m0 = _body.GetSurfaceOverrideMaterial(si) ?? src.SurfaceGetMaterial(si);
            if (m0?.ResourceName == "Pipe_Chrome") pipeChrome = m0; else if (m0?.ResourceName == "Pipe_Dark") pipeDark = m0;
        }
        for (int si = 0; si < src.GetSurfaceCount(); si++)
        {
            var arrays = src.SurfaceGetArrays(si);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            Material mat = _body.GetSurfaceOverrideMaterial(si) ?? src.SurfaceGetMaterial(si);
            string mname = mat?.ResourceName ?? "";
            if (idx.Length == 0) { idx = new int[verts.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = i; }

            // Split the loose parts out first (whole original faces), then subdivide each group.
            var groups = new Dictionary<Part, List<Tri>>();
            var rest = new List<Tri>();
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                var tri = new Tri(verts[idx[t]], verts[idx[t + 1]], verts[idx[t + 2]],
                    (normals[idx[t]] + normals[idx[t + 1]] + normals[idx[t + 2]]).Normalized());
                var dst = rest;
                foreach (var p in _parts)
                    if (Array.IndexOf(p.Materials, mname) >= 0 && Inside(p.Box, tri.A) && Inside(p.Box, tri.B) && Inside(p.Box, tri.C))
                    {
                        if (!groups.TryGetValue(p, out dst)) groups[p] = dst = new List<Tri>();
                        break;
                    }
                dst.Add(tri);
            }
            bool fine = mname != "Gold";                    // the plate lettering is tiny already
            var body = ToSurf(fine ? Subdivide(rest) : rest, mat);
            foreach (var (p, list) in groups) p.Surfs.Add(ToSurf(fine ? Subdivide(list) : list, mat));
            _surfs.Add(body);
        }
        // The pipes' own triangles (same subdivision as the body, so a dent bends them): the lone wide pipe and the four.
        foreach (var (part, xs, radius, tag) in new[] { (pipeParts[0], PipeSingleXs, 0.06f, "Pipe1_"), (pipeParts[1], PipeQuadXs, 0.045f, "Pipe4_") })
        {
            var chrome = new List<Tri>(); var dark = new List<Tri>();
            foreach (float x in xs) PipeTris(x, radius, chrome, dark);
            Material mc = pipeChrome?.Duplicate() as Material ?? new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.85f, 0.86f), Metallic = 0.6f, Roughness = 0.3f };
            Material md = pipeDark?.Duplicate() as Material ?? new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.13f, 0.14f) };
            mc.ResourceName = tag + "Chrome"; md.ResourceName = tag + "Dark";
            part.Surfs.Add(ToSurf(Subdivide(chrome), mc));
            part.Surfs.Add(ToSurf(Subdivide(dark), md));
        }
        foreach (var s in AllSurfs()) { s.Off = new Vector3[s.Orig.Count]; WeldCorners(s); }

        _mesh = new ArrayMesh();
        for (int si = 0; si < src.GetSurfaceCount(); si++) _body.SetSurfaceOverrideMaterial(si, null);      // (the surfaces carry their materials themselves: a rebuilt mesh would lose or shift an override)
        _body.Mesh = _mesh;
        RebuildBody();

        foreach (var p in _parts)
        {
            var box = new Aabb();
            bool first = true;
            foreach (var s in p.Surfs)
                foreach (var v in s.Orig) { if (first) { box = new Aabb(v, Vector3.Zero); first = false; } else box = box.Expand(v); }
            p.Centre = box.GetCenter();
            p.Size = box.Size;
            p.Mesh = new ArrayMesh();
            p.Node = new MeshInstance3D { Name = p.Name, Mesh = p.Mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(p.Node);
            RebuildPart(p);
            if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"damage: {p.Name} {p.Surfs.Count} surfaces, centre {p.Centre}, size {p.Size}");
        }

        ApplyWing();
        ApplyEquip();
        _crackTex = new[] { ImageTexture.CreateFromImage(CrackImage(1)), ImageTexture.CreateFromImage(CrackImage(2)) };
        _crack = new MeshInstance3D
        {
            Name = "Cracks",
            Mesh = WindscreenQuad(),
            MaterialOverride = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                AlbedoTexture = _crackTex[0],
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_crack);
        int n0 = 0;
        foreach (var s in AllSurfs()) n0 += s.Orig.Count / 3;
        if (OS.HasEnvironment("DAMAGEDBG")) GD.Print($"damage: body subdivided to {n0} triangles");
    }

    /// <summary>Triangles of the body proper (not of the loose parts) in materials that start with the prefix; the wings, the kit, the spare must all have moved into their parts (tests).</summary>
    internal int BodyTriangles(params string[] prefixes)
    {
        int n = 0;
        foreach (var s in _surfs)
            foreach (var pre in prefixes)
                if ((s.Mat?.ResourceName ?? "").StartsWith(pre)) n += s.Orig.Count / 3;
        return n;
    }

    public static readonly string[] WingNames = { "Low", "Mid", "High", "Duck" };
    int _wing;

    /// <summary>The rear wing the car wears: 0 low (PETROL), 1 middle (JET FUEL), 2 high (SPUTNIK), 3 the duck-tail lip of the DIESEL (-1: none). The other wings are hidden and take no damage.</summary>
    public int Wing
    {
        get => _wing;
        set { if (_wing == value) return; _wing = value; ApplyWing(); }
    }

    void ApplyWing()
    {
        for (int w = 0; w < WingNames.Length; w++)
            foreach (var p in _parts)
                if (p.Name == "rear wing " + WingNames[w].ToLowerInvariant() && p.Node != null)
                { p.Hidden = w != _wing; p.Node.Visible = !p.Hidden; }
    }

    bool _bumpers = true, _rack = true, _kit;
    PipeSet _pipes = PipeSet.Twin;
    /// <summary>Which tail pipes the car wears: the body's twin pipes (Petrol), one wide pipe (Diesel) or four (Jet fuel). The Sputnik's kit has its own and hides them all.</summary>
    public enum PipeSet { Twin, Single, Quad }

    /// <summary>The SPUTNIK's kit is on (its four auxiliary lamps light up after dark: CarLights).</summary>
    public bool KitWorn => _kit;

    /// <summary>What the car wears besides its wing: the bumpers (the JET FUEL and the SPUTNIK run without them), the roof rack with the spare tyre (not the SPUTNIK) and the SPUTNIK's kit. What is not worn is hidden and takes no damage.</summary>
    public void Equip(bool bumpers, bool roofRack, bool kit, PipeSet pipes = PipeSet.Twin)
    {
        if (_bumpers == bumpers && _rack == roofRack && _kit == kit && _pipes == pipes) return;
        _bumpers = bumpers; _rack = roofRack; _kit = kit; _pipes = pipes;
        ApplyEquip();
    }

    void ApplyEquip()
    {
        foreach (var p in _parts)
        {
            bool? worn = p.Name switch { "front bumper" or "rear bumper" => _bumpers, "roof rack" => _rack, "sputnik kit" => _kit, "twin exhaust" => !_kit && _pipes == PipeSet.Twin, "single exhaust" => !_kit && _pipes == PipeSet.Single, "quad exhaust" => !_kit && _pipes == PipeSet.Quad, _ => null };
            if (worn is bool w && p.Node != null) { p.Hidden = !w; p.Node.Visible = w; }
        }
    }

    static bool Inside(Aabb b, Vector3 p) =>
        p.X >= b.Position.X && p.Y >= b.Position.Y && p.Z >= b.Position.Z && p.X <= b.End.X && p.Y <= b.End.Y && p.Z <= b.End.Z;

    IEnumerable<Surf> AllSurfs()
    {
        foreach (var s in _surfs) yield return s;
        foreach (var p in _parts) foreach (var s in p.Surfs) yield return s;
    }

    readonly record struct Tri(Vector3 A, Vector3 B, Vector3 C, Vector3 N);

    /// <summary>Where the Diesel's pipe and the Jet fuel's four stand (x in the body frame; FuelGrades.PipeXs says the same to the smoke and the flames).</summary>
    static readonly float[] PipeSingleXs = { 0.40f }, PipeQuadXs = { -0.47f, -0.33f, 0.33f, 0.47f };
    const float PipeY = -0.40f, PipeZ0 = 1.95f, PipeZ1 = 2.115f;      // (the pipe stands 0.055 m out of the rear panel)

    /// <summary>One tail pipe as triangles: a chrome tube along z with a closed end and a dark mouth on it.</summary>
    static void PipeTris(float x, float r, List<Tri> chrome, List<Tri> dark)
    {
        const int seg = 8;
        var c0 = new Vector3(x, PipeY, PipeZ0); var c1 = new Vector3(x, PipeY, PipeZ1);
        for (int k = 0; k < seg; k++)
        {
            float a0 = Mathf.Tau * k / seg, a1 = Mathf.Tau * (k + 1) / seg;
            Vector3 d0 = new(MathF.Cos(a0), MathF.Sin(a0), 0), d1 = new(MathF.Cos(a1), MathF.Sin(a1), 0);
            Vector3 p00 = c0 + d0 * r, p01 = c0 + d1 * r, p10 = c1 + d0 * r, p11 = c1 + d1 * r;
            Vector3 n = (d0 + d1).Normalized();
            chrome.Add(new Tri(p00, p10, p11, n)); chrome.Add(new Tri(p00, p11, p01, n));
            chrome.Add(new Tri(c1, p10, p11, Vector3.Back));      // the closed end
            Vector3 m0 = c1 + d0 * r * 0.68f, m1 = c1 + d1 * r * 0.68f, e = c1 + Vector3.Back * 0.004f;
            dark.Add(new Tri(e, m0 + Vector3.Back * 0.004f, m1 + Vector3.Back * 0.004f, Vector3.Back));      // the dark mouth, a hair proud of the end
        }
    }

    static Surf ToSurf(List<Tri> tris, Material mat)
    {
        var s = new Surf { Mat = mat };
        foreach (var t in tris)
        {
            s.Orig.Add(t.A); s.Orig.Add(t.B); s.Orig.Add(t.C);
            s.Normal.Add(t.N); s.Normal.Add(t.N); s.Normal.Add(t.N);
        }
        return s;
    }

    /// <summary>
    /// Splits every edge longer than SubdivEdge at its midpoint until none is left. The decision
    /// depends on the edge alone, so faces sharing an edge split it alike and dents stay closed.
    /// </summary>
    static List<Tri> Subdivide(List<Tri> tris)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            var next = new List<Tri>(tris.Count * 2);
            bool any = false;
            foreach (var t in tris)
            {
                Vector3 a = t.A, b = t.B, c = t.C, n = t.N;
                bool sab = a.DistanceTo(b) > SubdivEdge, sbc = b.DistanceTo(c) > SubdivEdge, sca = c.DistanceTo(a) > SubdivEdge;
                int k = (sab ? 1 : 0) + (sbc ? 1 : 0) + (sca ? 1 : 0);
                if (k == 0) { next.Add(t); continue; }
                any = true;
                if (k == 3)
                {
                    Vector3 mab = (a + b) * 0.5f, mbc = (b + c) * 0.5f, mca = (c + a) * 0.5f;
                    next.Add(new Tri(a, mab, mca, n)); next.Add(new Tri(mab, b, mbc, n));
                    next.Add(new Tri(mca, mbc, c, n)); next.Add(new Tri(mab, mbc, mca, n));
                }
                else if (k == 1)
                {
                    // Rotate (keeping the winding) so the split edge is ab.
                    if (sbc) (a, b, c) = (b, c, a);
                    else if (sca) (a, b, c) = (c, a, b);
                    Vector3 m = (a + b) * 0.5f;
                    next.Add(new Tri(a, m, c, n)); next.Add(new Tri(m, b, c, n));
                }
                else
                {
                    // Rotate so the split edges are ab and bc.
                    if (!sab) (a, b, c) = (b, c, a);
                    else if (!sbc) (a, b, c) = (c, a, b);
                    Vector3 m1 = (a + b) * 0.5f, m2 = (b + c) * 0.5f;
                    next.Add(new Tri(m1, b, m2, n)); next.Add(new Tri(a, m1, m2, n)); next.Add(new Tri(a, m2, c, n));
                }
            }
            tris = next;
            if (!any) break;
        }
        return tris;
    }

    const float CreaseShare = 0.35f;

    /// <summary>Finds which vertices are one corner of one flat panel (they share a place and an original normal).</summary>
    static void WeldCorners(Surf s)
    {
        var ids = new Dictionary<(Vector3I, Vector3I), int>();
        s.Weld = new int[s.Orig.Count];
        for (int i = 0; i < s.Weld.Length; i++)
        {
            var key = ((Vector3I)(s.Orig[i] * 2000f).Round(), (Vector3I)(s.Normal[i] * 20f).Round());
            if (!ids.TryGetValue(key, out int id)) ids[key] = id = ids.Count;
            s.Weld[i] = id;
        }
        s.Welds = ids.Count;
    }

    static void AddSurf(ArrayMesh mesh, Surf s, Vector3 shift)
    {
        int n = s.Orig.Count;
        if (n == 0) return;
        var pos = new Vector3[n];
        var nrm = new Vector3[n];
        for (int i = 0; i < n; i++) pos[i] = s.Orig[i] + s.Off[i] - shift;
        // A bent sheet shades as one surface: a corner takes the mean of its panel's triangles (weighted by their size), with a little of its own triangle left for the
        // creases. Panels that meet at an edge of the body keep that edge sharp, and a flat panel looks as it always did.
        var sum = new Vector3[s.Welds];
        for (int i = 0; i + 2 < n; i += 3)
        {
            Vector3 f = (pos[i + 1] - pos[i]).Cross(pos[i + 2] - pos[i]);
            if (f.Dot(s.Normal[i]) < 0) f = -f;
            for (int k = 0; k < 3; k++) { nrm[i + k] = f.LengthSquared() > 1e-12f ? f.Normalized() : s.Normal[i]; sum[s.Weld[i + k]] += f; }
        }
        for (int i = 0; i < n; i++)
        {
            Vector3 mean = sum[s.Weld[i]];
            if (mean.LengthSquared() > 1e-12f) nrm[i] = (mean.Normalized() * (1f - CreaseShare) + nrm[i] * CreaseShare).Normalized();
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = pos;
        arrays[(int)Mesh.ArrayType.Normal] = nrm;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, s.Mat);
    }

    void RebuildBody()
    {
        _mesh.ClearSurfaces();
        foreach (var s in _surfs) AddSurf(_mesh, s, Vector3.Zero);
    }

    /// <summary>The mechanic's hammer knocks the dents partly out: every offset keeps this fraction (0..1) of its depth.
    /// Hanging and missing parts, the windscreen and the dent count wait for the last blow (Reset).</summary>
    public void Straighten(float keep)
    {
        if (TapeDriven || keep >= 1f) return;
        if (Dents == 0 && _holes.Count == 0) return;
        DamageChanged();
        StraightenBullets(keep);
        if (Dents == 0) return;
        foreach (var s in _surfs) ScaleOff(s, keep);
        RebuildBody();
        foreach (var p in _parts)
        {
            if (p.State != PartState.On || p.Damage <= 0) continue;
            foreach (var s in p.Surfs) ScaleOff(s, keep);
            p.Damage *= keep;
            RebuildPart(p);
        }
    }

    static void ScaleOff(Surf s, float k)
    {
        for (int i = 0; i < s.Off.Length; i++) s.Off[i] *= k;
    }

    void RebuildPart(Part p)
    {
        p.Mesh.ClearSurfaces();
        foreach (var s in p.Surfs) AddSurf(p.Mesh, s, p.Centre);
        PlacePart(p);
    }

    /// <summary>Attached: at home, or hanging off one end, drooping and sticking out a little.</summary>
    void PlacePart(Part p)
    {
        if (p.State == PartState.Off) return;
        if (p.State == PartState.On) { p.Node.Transform = new Transform3D(Basis.Identity, p.Centre); return; }
        float end = Math.Sign(p.Centre.Z);                        // -1 front, +1 rear
        bool onTop = p.Name.StartsWith("rear wing") || p.Name == "roof rack";
        // A bumper's or a pipe's free end droops and swings away from the car. What stands on the lid or the roof has the sheet under it: its torn end is kicked up and back instead.
        float droop = onTop ? (p.Name == "roof rack" ? -0.10f : -0.16f) : 0.26f, swing = onTop ? 0.26f : 0.22f;
        var pivot = p.Centre + new Vector3(-p.HangSide * p.Size.X * (onTop ? 0.5f : 0.45f), onTop ? -p.Size.Y * 0.5f : 0, 0);
        var rot = new Basis(Vector3.Up, -p.HangSide * (onTop ? 1f : end) * swing) * new Basis(Vector3.Back, -p.HangSide * droop);
        p.Node.Transform = new Transform3D(rot, pivot + rot * (p.Centre - pivot));
    }

    // ------------------------------------------------------------ hits

    /// <summary>Everything as it left the factory in Tolyatti (race restart).</summary>
    public void Reset()
    {
        if (TapeDriven) Enabled = _liveEnabled;
        TapeDriven = false; _appliedGeometry = null; DamageChanged();
        _chips.Clear(); _chipClock = 0;
        bool dirty = Dents > 0;
        Dents = 0;
        foreach (var s in AllSurfs()) Array.Clear(s.Off);
        if (dirty) RebuildBody();
        foreach (var p in _parts)
        {
            bool was = p.State != PartState.On || p.Damage > 0;
            p.Damage = 0;
            if (p.State == PartState.Off)
            {
                p.Node.TopLevel = false;
                p.Node.Visible = !p.Hidden;
            }
            p.State = PartState.On;
            p.Resting = false;
            if (was || dirty) RebuildPart(p);
        }
        _glass = 0;
        _crackStage = 0;
        _crack.Visible = false;
        ResetBullets();
        _hitCd = _peak = 0;
    }

    /// <summary>
    /// A collision of the given strength (m/s) at a body-frame point; dir is the body-frame
    /// direction the panel was pushed (into the car). Potholes should not come here.
    /// </summary>
    public void Hit(float strength, Vector3 local, Vector3 dir, CarSim car, TyreEffects fx)
    {
        // One crash lasts a few ticks (body points sink in, obstacles push back): only its
        // strongest tick counts, not every one of them.
        if (TapeDriven || !Enabled || strength < DentThreshold || strength <= _peak) return;
        DamageChanged();
        _peak = strength;
        local = new Vector3(Math.Clamp(local.X, -0.95f, 0.95f), Math.Clamp(local.Y, -0.4f, 0.95f), Math.Clamp(local.Z, -2.05f, 2.05f));
        dir = dir.LengthSquared() > 1e-6f ? dir.Normalized() : -local.Normalized();
        var broke = new List<string>();

        // Dent: vertices near the hit move along dir. The weight only depends on a vertex's
        // original position, so coincident corners of neighbouring faces move together.
        float depth = Math.Min(MaxDent, (strength - DentThreshold + 2f) * 0.05f);   // exaggerated: the car is ~25 px long
        float radius = Math.Clamp(0.5f + strength * 0.02f, 0.5f, 0.8f);
        int moved = 0;
        foreach (var s in AllSurfs()) moved += Dent(s, local, dir, depth, radius);
        if (moved > 0) Dents++;

        // Loose parts: the end that was hit.
        foreach (var p in _parts)
        {
            if (p.State == PartState.Off || p.Hidden || p.Fixed || local.Y < p.MinHitY) continue;
            Vector3 d = local - p.Centre;
            bool headlight = p.Detach <= 1f;
            float reach = headlight ? 0.55f : 0.9f;
            if (Math.Abs(d.Z) > reach || Math.Abs(d.X) > p.Size.X * 0.5f + reach) continue;
            float k = (strength - DentThreshold) / (headlight ? 7f : 6f);
            if (dir.Y > 0.7f) k *= 0.5f;                            // scraping the ground, not a wall
            p.Damage += Math.Max(0, k);
            if (p.Damage >= p.Detach) { Detach(p, local, car); broke.Add(p.Name + " off"); }
            else if (p.Damage >= 1f && p.State == PartState.On)
            {
                p.State = PartState.Loose;
                p.HangSide = local.X >= p.Centre.X ? 1 : -1;
                broke.Add(p.Name + " loose");
            }
            if (p.State != PartState.Off) RebuildPart(p);
        }
        // The fixed parts (the twin pipes, the kit) are dented with the body too: their meshes follow, as a tape-driven car's do (the world tape rebuilds every part).
        foreach (var p in _parts) if (p.Fixed && !p.Hidden && p.State != PartState.Off) RebuildPart(p);

        // Windscreen: roof hits (rollovers) and hard frontal ones crack it.
        float g = 0;
        if (local.Y > 0.45f) g = (strength - 2.5f) / 4f;
        else if (local.Z < -1.2f && strength > 7f) g = (strength - 6f) / 7f;
        else if (strength > 12f) g = (strength - 11f) / 8f;
        if (g > 0)
        {
            _glass += g;
            int stage = _glass >= 2.2f ? 2 : _glass >= 1f ? 1 : 0;
            if (stage > _crackStage)
            {
                _crackStage = stage;
                ((StandardMaterial3D)_crack.MaterialOverride).AlbedoTexture = _crackTex[stage - 1];
                _crack.Visible = true;
                broke.Add(stage == 1 ? "windscreen cracked" : "windscreen shattered");
            }
        }

        if (moved > 0 || broke.Count > 0) RebuildBody();

        // Paint chips and glass bits, only for a proper bang and not every tick of a scrape.
        if (strength > 6f && _hitCd <= 0 && fx != null)
        {
            _hitCd = 1f;
            Vector3 wp = car.Pos + car.Rot * local;
            Vector3 out_ = car.Rot * -dir;
            int n = Math.Min(24, (int)(strength * 1.2f));
            for (int i = 0; i < n; i++)
            {
                bool glass = i % 3 == 0;
                Color c = glass ? Glass : i % 3 == 1 ? Paint : Chrome;
                DamageBurst(fx, wp, car.Vel * 0.4f + out_ * _rng.RandfRange(2f, 5f) + new Vector3(_rng.RandfRange(-2.5f, 2.5f), _rng.RandfRange(2f, 5f), _rng.RandfRange(-2.5f, 2.5f)),
                    c, 1f, 0.14f, 0.1f, _rng.RandfRange(0.8f, 1.6f), 14f, 0.8f, true);
            }
        }

        if (OS.HasEnvironment("DAMAGEDBG"))
            GD.Print($"damage: hit {strength:F1} m/s at ({local.X:F2},{local.Y:F2},{local.Z:F2}) dir ({dir.X:F2},{dir.Y:F2},{dir.Z:F2}) depth {depth:F2} r {radius:F2} verts {moved} glass {_glass:F2}"
                + (broke.Count > 0 ? " -> " + string.Join(", ", broke) : ""));
    }

    /// <summary>Pushes the vertices near the hit in along dir; returns how many moved.</summary>
    static int Dent(Surf s, Vector3 hit, Vector3 dir, float depth, float radius)
    {
        int moved = 0;
        bool sideOn = Math.Abs(dir.X) > 0.6f && hit.Y < 0.3f;
        float lift = s.Mat?.ResourceName switch { "Glass" => 0.08f, "Rubber_Seal" => 0.035f, _ => 0f };
        for (int i = 0; i < s.Orig.Count; i++)
        {
            Vector3 dp = s.Orig[i] - hit;
            float along = dp.Dot(dir);                              // > 0: deeper inside the car
            float lateral = (dp - dir * along).Length();
            float w = Falloff(lateral / radius) * (along > 0 ? Falloff(along / (radius * 1.3f)) : 1f);
            float w0 = w;
            if (sideOn) w *= 1f - 0.75f * Mathf.SmoothStep(0.22f, 0.42f, s.Orig[i].Y);      // (the pillars and the window line hold where the door caves in)
            if (w <= 0) continue;
            // Crumple: the metal is pressed in along dir and buckles outward in folds across it. Everything here changes slowly from place to place (never
            // faster than the mesh can follow), so neighbouring corners move together and the sheet bends; a wander of its own for each corner tore it into spikes.
            Vector3 at = s.Orig[i];
            Vector3 outward = at - new Vector3(0, 0.1f, at.Z * 0.6f);
            outward -= dir * outward.Dot(dir);
            outward = outward.LengthSquared() > 0.01f ? outward.Normalized() : Vector3.Zero;
            float press = 1f + 0.45f * SmoothNoise(at / FoldLength + hit);
            float fold = 1f - 2f * Math.Abs(SmoothNoise(at / FoldLength + hit * 3f + new Vector3(17.3f, 5.1f, 9.7f)));      // a ridge where the noise crosses zero: a pressed crease
            Vector3 push = (dir * press + outward * fold * 0.36f) * depth * w;
            // The deeper the metal already is, the less it gives: a second hit never runs into the cap like a wall.
            float room = push.Dot(s.Off[i]) > 0 ? 1f - Math.Min(1f, s.Off[i].Length() / MaxDent) : 1f;
            Vector3 off = s.Off[i] + push * room;
            if (off.Length() > MaxDent) off = off.Normalized() * MaxDent;
            // A pane lies a hair outside its seal, and the seal outside the sheet, each cut into other triangles: they give a little less, or the bent sheet would show through.
            if (lift > 0 && Math.Abs(s.Normal[i].Dot(dir)) > 0.5f) off -= dir * lift * w0 * room;
            s.Off[i] = off;
            moved++;
        }
        return moved;
    }

    internal MeshInstance3D BodyNode => _body;      // (tests)
    /// <summary>How much of the dented sheet has folded over itself (tests): moved triangles turned more than 80 degrees from where they faced, and all the moved ones.</summary>
    internal (int Turned, int Moved) FoldedOver()
    {
        int turned = 0, moved = 0;
        foreach (var s in _surfs)
            for (int i = 0; i + 2 < s.Orig.Count; i += 3)
            {
                if (s.Off[i].Length() + s.Off[i + 1].Length() + s.Off[i + 2].Length() < 0.03f) continue;
                Vector3 a = s.Orig[i], b = s.Orig[i + 1], c = s.Orig[i + 2];
                Vector3 was = (b - a).Cross(c - a), now = (b + s.Off[i + 1] - a - s.Off[i]).Cross(c + s.Off[i + 2] - a - s.Off[i]);
                if (was.LengthSquared() < 1e-10f || now.LengthSquared() < 1e-12f) continue;
                moved++;
                if (was.Normalized().Dot(now.Normalized()) < 0.17f) turned++;
            }
        return (turned, moved);
    }

    static float Falloff(float x) => x >= 1f ? 0f : (1f - x * x) * (1f - x * x);

    const float FoldLength = 0.34f;       // m between the noise's grid points: two of the mesh's longest edges make one fold

    /// <summary>Noise of -1..1 that changes smoothly over one unit, the same at the same place every time.</summary>
    static float SmoothNoise(Vector3 p)
    {
        int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y), z = Mathf.FloorToInt(p.Z);
        float fx = p.X - x, fy = p.Y - y, fz = p.Z - z;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        static float G(int x, int y, int z)
        {
            uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (h & 0xffff) / 32767.5f - 1f;
        }
        float X(int j, int k) => Mathf.Lerp(G(x, j, k), G(x + 1, j, k), fx);
        return Mathf.Lerp(Mathf.Lerp(X(y, z), X(y + 1, z), fy), Mathf.Lerp(X(y, z + 1), X(y + 1, z + 1), fy), fz);
    }

    void Detach(Part p, Vector3 hit, CarSim car)
    {
        Transform3D xf = p.Node.GlobalTransform;
        p.State = PartState.Off;
        // Rebuild once more with the latest dents, then it flies on its own.
        p.Mesh.ClearSurfaces();
        foreach (var s in p.Surfs) AddSurf(p.Mesh, s, p.Centre);
        p.Node.TopLevel = true;
        p.Node.GlobalTransform = xf;
        p.Pos = xf.Origin;
        p.Rot = xf.Basis;
        p.Resting = false;
        Vector3 away = car.Rot * new Vector3(0, 0, Math.Sign(p.Centre.Z));
        p.Vel = car.Vel * 0.5f + away * _rng.RandfRange(1.5f, 3f) + Vector3.Up * _rng.RandfRange(2f, 3.5f);
        p.AngVel = car.Rot * new Vector3(_rng.RandfRange(-3f, 3f), _rng.RandfRange(-4f, 4f), _rng.RandfRange(-6f, 6f));
    }

    /// <summary>Loose parts tumble, clatter and lie on the road until the restart.</summary>
    public void Tick(float dt, IGround ground)
    {
        if (TapeDriven) return;
        _chipClock += dt;
        _chips.RemoveAll(c => _chipClock - c.Born >= c.Life + (c.Solid ? 2.5f : 0));
        _hitCd -= dt;
        _peak = Math.Max(0, _peak - 12f * dt);
        foreach (var p in _parts)
        {
            if (p.State != PartState.Off || p.Resting) continue;
            p.Vel.Y -= 9.81f * dt;
            p.Pos += p.Vel * dt;
            float w = p.AngVel.Length();
            if (w > 1e-4f) p.Rot = (new Basis(p.AngVel / w, w * dt) * p.Rot).Orthonormalized();
            float half = Math.Max(0.03f, Math.Min(p.Size.X, Math.Min(p.Size.Y, p.Size.Z)) * 0.5f);
            float g = (ground is TrackData t ? t.MeshHeight(p.Pos.X, p.Pos.Z) : ground.Sample(p.Pos.X, p.Pos.Z).Height) + half;
            if (p.Pos.Y < g)
            {
                p.Pos.Y = g;
                if (p.Vel.Y < -1.5f)
                {
                    p.Vel = new Vector3(p.Vel.X * 0.5f, -p.Vel.Y * 0.3f, p.Vel.Z * 0.5f);
                    p.AngVel *= 0.6f;
                }
                else
                {
                    p.Vel = new Vector3(p.Vel.X * 0.8f, 0, p.Vel.Z * 0.8f);
                    p.AngVel *= 0.8f;
                    p.Rot = p.Rot.Slerp(LieFlat(p.Rot), Math.Min(1f, 8f * dt)).Orthonormalized();
                    if (p.Vel.LengthSquared() < 0.05f && p.AngVel.LengthSquared() < 0.2f)
                    {
                        p.Rot = LieFlat(p.Rot);
                        p.Resting = true;
                    }
                }
            }
            p.Node.GlobalTransform = new Transform3D(p.Rot, p.Pos);
        }
    }

    /// <summary>Nearest orientation with a local axis straight up, keeping the heading.</summary>
    static Basis LieFlat(Basis r)
    {
        r = r.Orthonormalized();
        Vector3[] axes = { r.X, r.Y, r.Z };
        int up = 1;
        for (int i = 0; i < 3; i++) if (Math.Abs(axes[i].Y) > Math.Abs(axes[up].Y)) up = i;
        Vector3 from = axes[up] * Math.Sign(axes[up].Y == 0 ? 1 : axes[up].Y);
        Vector3 axis = from.Cross(Vector3.Up);
        if (axis.LengthSquared() < 1e-8f) return r;
        return (new Basis(axis.Normalized(), from.AngleTo(Vector3.Up)) * r).Orthonormalized();
    }

    // ------------------------------------------------------------ windscreen

    static ArrayMesh WindscreenQuad()
    {
        Vector3 Q(float u, float v) => WsBL.Lerp(WsBR, u).Lerp(WsTL.Lerp(WsTR, u), v);
        Vector3 n = (WsBR - WsBL).Cross(WsTL - WsBL).Normalized();
        if (n.Z > 0) n = -n;                                        // faces forward (-Z)
        Vector3 lift = n * 0.02f;
        Vector3 bl = Q(0.08f, 0.14f) + lift, br = Q(0.92f, 0.14f) + lift, tl = Q(0.08f, 0.88f) + lift, tr = Q(0.92f, 0.88f) + lift;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void V(Vector3 p, float u, float v) { st.SetNormal(n); st.SetUV(new Vector2(u, v)); st.AddVertex(p); }
        // Both windings, so it shows whichever way Godot culls.
        V(bl, 0, 1); V(br, 1, 1); V(tr, 1, 0);
        V(bl, 0, 1); V(tr, 1, 0); V(tl, 0, 0);
        V(bl, 0, 1); V(tr, 1, 0); V(br, 1, 1);
        V(bl, 0, 1); V(tl, 0, 0); V(tr, 1, 0);
        return st.Commit();
    }

    /// <summary>
    /// Spider-web cracks drawn big and pale so they read at 480×270: one star on the driver's
    /// side, then a second one and a milky, crazed pane.
    /// </summary>
    static Image CrackImage(int stage)
    {
        const int W = 16, H = 8;              // about one texel per screen pixel at 480×270
        var img = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
        img.Fill(new Color(0.95f, 0.97f, 1f, stage >= 2 ? 0.45f : 0f));
        var rng = new RandomNumberGenerator { Seed = (ulong)(77 + stage) };
        var line = new Color(1f, 1f, 1f, 0.95f);

        void Line(Vector2 a, Vector2 b)
        {
            int steps = (int)Math.Ceiling(a.DistanceTo(b) * 1.5f) + 1;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = a.Lerp(b, i / (float)steps);
                int x = (int)p.X, y = (int)p.Y;
                if (x >= 0 && y >= 0 && x < W && y < H) img.SetPixel(x, y, line);
            }
        }

        void Web(Vector2 c, int spokes, float len)
        {
            var ends = new Vector2[spokes];
            for (int k = 0; k < spokes; k++)
            {
                float a = MathF.Tau * k / spokes + rng.RandfRange(-0.25f, 0.25f);
                Vector2 dirv = new(MathF.Cos(a), MathF.Sin(a) * 0.6f);
                // Jagged spoke in two legs.
                Vector2 mid = c + dirv * len * rng.RandfRange(0.4f, 0.6f) + new Vector2(rng.RandfRange(-0.7f, 0.7f), rng.RandfRange(-0.5f, 0.5f));
                ends[k] = c + dirv * len * rng.RandfRange(0.8f, 1.3f);
                Line(c, mid);
                Line(mid, ends[k]);
            }
            // Rings between the spokes.
            for (int y = -1; y <= 0; y++) for (int x = -1; x <= 0; x++) img.SetPixel((int)c.X + x, (int)c.Y + y, line);   // the stone chip
            foreach (float r in new[] { 0.55f })
                for (int k = 0; k < spokes; k++)
                {
                    Vector2 a = c + (ends[k] - c) * r, b = c + (ends[(k + 1) % spokes] - c) * r;
                    Line(a, b);
                }
        }

        Web(new Vector2(W * 0.32f, H * 0.5f), 7, 6f);
        if (stage >= 2)
        {
            Web(new Vector2(W * 0.72f, H * 0.55f), 6, 5f);
            for (int k = 0; k < 3; k++)
                Line(new Vector2(rng.RandfRange(0, W), rng.RandfRange(0, H)), new Vector2(rng.RandfRange(0, W), rng.RandfRange(0, H)));
        }
        return img;
    }
}
