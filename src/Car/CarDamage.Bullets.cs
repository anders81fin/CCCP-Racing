using System;
using System.Collections.Generic;
using System.IO;
using CCCPRacing.Track;
using Godot;

namespace CCCPRacing.Car;

/// <summary>
/// Gunfire on the body (the duty officer's submachine gun, 2026-12-31). A shot is a ray in the body frame against the car's own triangles (<see cref="Trace"/>), so a hole lies on the surface it
/// hit: paint, the rear window (holes, and the pane cracks as they gather), a tail lamp (knocked out), a pipe or the bumper or the wing (they take damage like a crash does). Holes are small
/// decals on the body frame (24 at most, the oldest replaced); a repair takes them away. Nothing here touches the dents, so a bullet never changes the mesh. Held in the damage tape state as an
/// optional trailing block, so recordings and saved rallies from before it still read.
/// </summary>
public partial class CarDamage
{
    public enum BulletKind { Miss, Paint, Glass, Lamp, Pipe, Bumper, Wing }
    public readonly record struct BulletHit(BulletKind Kind, Vector3 Local, Vector3 Normal, float Distance)
    {
        public bool Hit => Kind != BulletKind.Miss;
    }

    public const int MaxHoles = 24;
    sealed record Hole(Vector3 Pos, Vector3 Normal, byte Kind);
    readonly List<Hole> _holes = new();
    readonly List<MeshInstance3D> _holeNodes = new();
    int _rearGlassHits, _rearStage;
    byte _tailOut;      // bit 0 left, bit 1 right
    MeshInstance3D _rearCrack;
    static Material[] _holeMats;

    static readonly Vector3 TailLeft = new(-0.78f, 0.02f, 1.96f), TailRight = new(0.78f, 0.02f, 1.96f);

    public int Holes => _holes.Count;
    public int RearGlassStage => _rearStage;
    public bool TailLampWorks(bool left) => (_tailOut & (left ? 1 : 2)) == 0;
    bool HasBulletState => _holes.Count > 0 || _rearGlassHits > 0 || _tailOut != 0;
    /// <summary>The bullet damage still to be repaired (holes, a cracked rear window, a lamp out).</summary>
    public bool BulletsDamaged => HasBulletState;

    // ------------------------------------------------------------ the ray

    /// <summary>The first thing a ray (body frame, from, unit direction) meets within maxLen: the car's triangles, tail lamps by position. Miss when it passes the car.</summary>
    public BulletHit Trace(Vector3 from, Vector3 dir, float maxLen)
    {
        float best = maxLen; Vector3 normal = Vector3.Up; string material = null; string part = null; bool found = false;
        void Scan(Surf s, string partName)
        {
            var o = s.Orig; var off = s.Off;
            for (int i = 0; i + 2 < o.Count; i += 3)
            {
                Vector3 a = o[i] + off[i], b = o[i + 1] + off[i + 1], c = o[i + 2] + off[i + 2];
                var hitAt = Geometry3D.RayIntersectsTriangle(from, dir, a, b, c);
                if (hitAt.VariantType == Variant.Type.Vector3)
                {
                    float d = from.DistanceTo(hitAt.AsVector3());
                    if (d < best && d > 0.001f)
                    {
                        best = d; found = true; material = s.Mat?.ResourceName ?? ""; part = partName;
                        normal = (b - a).Cross(c - a).Normalized();
                        if (normal.Dot(dir) > 0) normal = -normal;
                    }
                }
            }
        }
        foreach (var s in _surfs) Scan(s, null);
        foreach (var p in _parts)
            if (p.State != PartState.Off && !p.Hidden) foreach (var s in p.Surfs) Scan(s, p.Name);
        if (!found) return new BulletHit(BulletKind.Miss, Vector3.Zero, Vector3.Up, 0);
        Vector3 at = from + dir * best;
        BulletKind kind = BulletKind.Paint;
        if (at.DistanceTo(TailLeft) < 0.24f || at.DistanceTo(TailRight) < 0.24f) kind = BulletKind.Lamp;
        else if (material == "Glass") kind = BulletKind.Glass;
        else if (material.StartsWith("Pipe")) kind = BulletKind.Pipe;
        else if (part == "rear bumper") kind = BulletKind.Bumper;
        else if (part != null && part.StartsWith("rear wing")) kind = BulletKind.Wing;
        return new BulletHit(kind, at, normal, best);
    }

    // ------------------------------------------------------------ the damage

    /// <summary>A bullet lands: the hole, the chips, and what the hit breaks. fx may be null (tests).</summary>
    public void ApplyBullet(BulletHit hit, CarSim car, TyreEffects fx)
    {
        if (TapeDriven || !Enabled || !hit.Hit) return;
        DamageChanged();
        Color chip = hit.Kind switch { BulletKind.Glass => Glass, BulletKind.Lamp => new Color(0.85f, 0.1f, 0.06f), BulletKind.Paint => Paint, _ => Chrome };
        int n = hit.Kind is BulletKind.Glass or BulletKind.Lamp ? 5 : 3;
        for (int i = 0; i < n; i++)
            DamageBurst(fx, car.Pos + car.Rot * hit.Local,
                car.Rot * (hit.Normal * _rng.RandfRange(1.2f, 3.2f) + new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(0.2f, 1.6f), _rng.RandfRange(-1, 1))) + car.Vel * 0.3f,
                chip, 1, 0.07f, 0.03f, 0.55f, 12, 0.9f, hit.Kind != BulletKind.Glass);
        switch (hit.Kind)
        {
            case BulletKind.Glass:
                if (hit.Local.Z > 0.3f) { _rearGlassHits++; UpdateRearCrack(); }
                else { _glass += 0.25f; int stage = _glass >= 2.2f ? 2 : _glass >= 1f ? 1 : 0; if (stage > _crackStage) { _crackStage = stage; _crack.Visible = true; ((StandardMaterial3D)_crack.MaterialOverride).AlbedoTexture = _crackTex[stage - 1]; } }
                AddHole(hit, 1);
                break;
            case BulletKind.Lamp:
                _tailOut |= (byte)(hit.Local.X < 0 ? 1 : 2);
                AddHole(hit, 2);
                break;
            case BulletKind.Pipe: HitPart(hit, "exhaust", 0.4f, car); break;
            case BulletKind.Bumper: HitPart(hit, "rear bumper", 0.25f, car); AddHole(hit, 0); break;
            case BulletKind.Wing: HitPart(hit, "rear wing", 0.25f, car); AddHole(hit, 0); break;
            default: AddHole(hit, 0); break;
        }
    }

    void HitPart(BulletHit hit, string name, float damage, CarSim car)
    {
        foreach (var p in _parts)
        {
            if (p.State == PartState.Off || p.Hidden || p.Fixed || !p.Name.Contains(name)) continue;
            if (hit.Local.DistanceTo(p.Centre) > Math.Max(p.Size.X, p.Size.Z) * 0.8f + 0.3f) continue;
            p.Damage += damage;
            if (p.Damage >= p.Detach) Detach(p, hit.Local, car);
            else if (p.Damage >= 1f && p.State == PartState.On) { p.State = PartState.Loose; p.HangSide = hit.Local.X >= p.Centre.X ? 1 : -1; }
            if (p.State != PartState.Off) RebuildPart(p);
        }
    }

    // ------------------------------------------------------------ holes

    static Material HoleMaterial(int kind)
    {
        _holeMats ??= new Material[3];
        if (_holeMats[kind] != null) return _holeMats[kind];
        const int S = 16;
        var img = Image.CreateEmpty(S, S, false, Image.Format.Rgba8);
        img.Fill(new Color(0, 0, 0, 0));
        Vector2 c = new(S / 2f - 0.5f, S / 2f - 0.5f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = new Vector2(x, y).DistanceTo(c);
                Color col = default; bool on = false;
                if (kind == 0) { if (d < 2.4f) { col = new Color(0.05f, 0.04f, 0.04f); on = true; } else if (d < 4.2f) { col = new Color(0.78f, 0.72f, 0.58f); on = true; } else if (d < 5.2f && ((x + y) & 1) == 0) { col = new Color(0.3f, 0.26f, 0.2f); on = true; } }
                else if (kind == 1)
                {
                    if (d < 1.8f) { col = new Color(0.04f, 0.05f, 0.07f); on = true; }
                    else
                    {
                        double ang = Math.Atan2(y - c.Y, x - c.X) / (Math.PI / 4); bool spoke = Math.Abs(ang - Math.Round(ang)) < 0.12 && d < 7.2f; bool ring = Math.Abs(d - 4.4f) < 0.7f;
                        if (spoke || ring) { col = new Color(0.97f, 0.98f, 1f); on = true; }
                    }
                }
                else { if (d < 5.5f && ((x * 7 + y * 3) % 5) != 0) { col = ((x + y) & 1) == 0 ? new Color(0.08f, 0.03f, 0.03f) : new Color(0.55f, 0.06f, 0.04f); on = true; } }
                if (on) img.SetPixel(x, y, col);
            }
        _holeMats[kind] = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(img), Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = 0.5f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return _holeMats[kind];
    }

    void AddHole(BulletHit hit, byte kind)
    {
        _holes.Add(new Hole(hit.Local, hit.Normal, kind));
        if (_holes.Count > MaxHoles) _holes.RemoveAt(0);
        RebuildHoles();
    }

    void RebuildHoles()
    {
        foreach (var n in _holeNodes) n.QueueFree();
        _holeNodes.Clear();
        foreach (var h in _holes)
        {
            float size = h.Kind == 1 ? 0.3f : h.Kind == 2 ? 0.36f : 0.22f;
            Vector3 z = h.Normal.Normalized(), x = Math.Abs(z.Y) > 0.95f ? Vector3.Right : Vector3.Up.Cross(z).Normalized(), y = z.Cross(x);
            var node = new MeshInstance3D
            {
                Name = "BulletHole", Mesh = new QuadMesh { Size = new Vector2(size, size) }, MaterialOverride = HoleMaterial(h.Kind), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = new Transform3D(new Basis(x, y, z), h.Pos + z * 0.012f),
            };
            AddChild(node);
            _holeNodes.Add(node);
        }
    }

    // ------------------------------------------------------------ the rear window

    Vector3[] _rearQuad;      // BL, BR, TL, TR (body frame), measured once from the glass facing the back

    Vector3[] RearQuad()
    {
        if (_rearQuad != null) return _rearQuad;
        float minY = float.MaxValue, maxY = float.MinValue;
        var pts = new List<Vector3>();
        foreach (var s in _surfs)
        {
            if (s.Mat?.ResourceName != "Glass") continue;
            for (int i = 0; i + 2 < s.Orig.Count; i += 3)
            {
                Vector3 a = s.Orig[i], b = s.Orig[i + 1], c = s.Orig[i + 2];
                Vector3 n = (b - a).Cross(c - a).Normalized();
                if (Math.Abs(n.Z) > 0.3f && (a.Z + b.Z + c.Z) / 3f > 0.3f) { pts.AddRange(new[] { a, b, c }); }
            }
        }
        if (pts.Count == 0) return _rearQuad = new[] { new Vector3(-0.8f, 0.3f, 0.85f), new Vector3(0.8f, 0.3f, 0.85f), new Vector3(-0.7f, 0.85f, 0.3f), new Vector3(0.7f, 0.85f, 0.3f) };
        foreach (var p in pts) { minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
        float lowX = 0, highX = 0, lowZ = 0, highZ = 0; int nl = 0, nh = 0;
        foreach (var p in pts)
        {
            if (p.Y < minY + 0.05f) { lowX = Math.Max(lowX, Math.Abs(p.X)); lowZ += p.Z; nl++; }
            if (p.Y > maxY - 0.05f) { highX = Math.Max(highX, Math.Abs(p.X)); highZ += p.Z; nh++; }
        }
        lowZ /= Math.Max(1, nl); highZ /= Math.Max(1, nh);
        return _rearQuad = new[] { new Vector3(-lowX, minY, lowZ), new Vector3(lowX, minY, lowZ), new Vector3(-highX, maxY, highZ), new Vector3(highX, maxY, highZ) };
    }

    void UpdateRearCrack()
    {
        int stage = _rearGlassHits >= 6 ? 2 : _rearGlassHits >= 2 ? 1 : 0;
        _rearStage = stage;
        if (stage == 0) { if (_rearCrack != null) _rearCrack.Visible = false; return; }
        if (_rearCrack == null)
        {
            var q = RearQuad();
            Vector3 Q(float u, float v) => q[0].Lerp(q[1], u).Lerp(q[2].Lerp(q[3], u), v);
            Vector3 n = (q[1] - q[0]).Cross(q[2] - q[0]).Normalized(); if (n.Z < 0) n = -n;      // faces the rear (+Z)
            Vector3 lift = n * 0.02f;
            Vector3 bl = Q(0.08f, 0.14f) + lift, br = Q(0.92f, 0.14f) + lift, tl = Q(0.08f, 0.88f) + lift, tr = Q(0.92f, 0.88f) + lift;
            var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
            void V(Vector3 p, float u, float v) { st.SetNormal(n); st.SetUV(new Vector2(u, v)); st.AddVertex(p); }
            V(bl, 1, 1); V(br, 0, 1); V(tr, 0, 0); V(bl, 1, 1); V(tr, 0, 0); V(tl, 1, 0);      // (mirrored u: the web sits on the other side from the windscreen's)
            V(bl, 1, 1); V(tr, 0, 0); V(br, 0, 1); V(bl, 1, 1); V(tl, 1, 0); V(tr, 0, 0);
            _rearCrack = new MeshInstance3D
            {
                Name = "RearCracks", Mesh = st.Commit(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, AlbedoTexture = _crackTex[0] },
            };
            AddChild(_rearCrack);
        }
        ((StandardMaterial3D)_rearCrack.MaterialOverride).AlbedoTexture = _crackTex[stage - 1];
        _rearCrack.Visible = true;
    }

    // ------------------------------------------------------------ repair

    void ResetBullets()
    {
        _holes.Clear(); RebuildHoles();
        _rearGlassHits = 0; _rearStage = 0; _tailOut = 0;
        if (_rearCrack != null) _rearCrack.Visible = false;
    }

    /// <summary>The mechanic's hammer (Straighten): each blow takes the same share of the holes away, oldest first.</summary>
    void StraightenBullets(float keep)
    {
        if (_holes.Count > 0)
        {
            int want = (int)MathF.Round(_holes.Count * Math.Clamp(keep, 0f, 1f));
            if (want < _holes.Count) { _holes.RemoveRange(0, _holes.Count - want); RebuildHoles(); }
        }
    }

    // ------------------------------------------------------------ the tape block (optional, after the parts)

    const byte BulletBlock = 0xB1;

    void WriteBullets(BinaryWriter w)
    {
        if (!HasBulletState) return;
        w.Write(BulletBlock); w.Write((byte)_rearStage); w.Write(_rearGlassHits); w.Write(_tailOut); w.Write(_holes.Count);
        foreach (var h in _holes) { Write(w, h.Pos); Write(w, h.Normal); w.Write(h.Kind); }
    }

    static bool ValidateBullets(BinaryReader r)
    {
        try
        {
            if (r.ReadByte() != BulletBlock) return false;
            int stage = r.ReadByte(), hits = r.ReadInt32(), tail = r.ReadByte(), n = r.ReadInt32();
            if (stage > 2 || hits < 0 || tail > 3 || n < 0 || n > MaxHoles) return false;
            for (int i = 0; i < n; i++) { if (!ReadVector(r).IsFinite() || !ReadVector(r).IsFinite() || r.ReadByte() > 2) return false; }
            return true;
        }
        catch (Exception e) when (e is IOException or EndOfStreamException) { return false; }
    }

    /// <summary>After the parts: the bullet block when the data has one, else none (a recording from before the guns).</summary>
    void ReadBullets(BinaryReader r)
    {
        _holes.Clear(); _rearGlassHits = 0; _rearStage = 0; _tailOut = 0;
        if (r.BaseStream.Position < r.BaseStream.Length)
        {
            r.ReadByte(); r.ReadByte(); _rearGlassHits = r.ReadInt32(); _tailOut = r.ReadByte();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++) _holes.Add(new Hole(ReadVector(r), ReadVector(r), r.ReadByte()));
        }
        RebuildHoles(); UpdateRearCrack();
    }
}
