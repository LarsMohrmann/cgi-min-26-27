using Engine.Geometry;
using OpenTK.Mathematics;

namespace Landscape;

// The colors of a figure; the order is the same as in figure.frag.glsl
internal enum Part { Skin, Hair, Cloth, SecondCloth, Leather, Metal, White, Dark }

// What a person looks like. Lengths in meters for a height of 1.75, the finished figure is scaled.
internal sealed record PersonShape
{
    public float Height { get; init; } = 1.75f;
    public float HeadSize { get; init; } = 1;           // children have larger heads
    public float Width { get; init; } = 1;
    public float Hem { get; init; } = 0.62f;            // the robe ends at this height
    public float HemWidth { get; init; } = 0.23f;
    public bool Sits { get; init; }
    public bool LongHair { get; init; }
    public bool Beard { get; init; }
    public bool Hood { get; init; }
    public bool Headscarf { get; init; }
    public bool Helmet { get; init; }
    public bool StrawHat { get; init; }
    public bool Cloak { get; init; }
    public bool Sword { get; init; }
    public bool Staff { get; init; }
    public bool Spear { get; init; }
    public Vector3 LeftHand { get; init; } = new(0.27f, 0.86f, 0.05f);      // x = outwards, z = to the front
    public Vector3 RightHand { get; init; } = new(0.27f, 0.86f, 0.05f);
    public Vector2 Look { get; init; }                  // turns the head: to the left, down (radians)
}

// Builds people from tubes and balls. A person looks along +z and stands at y = 0.
// The texture coordinate x says which color a vertex has (Part).
internal sealed class FigureShapes
{
    private readonly List<Vector3> _positions = new();
    private readonly List<float> _parts = new();
    private readonly List<uint> _indices = new();

    public static MeshData Person(PersonShape p, bool face)
    {
        var shape = new FigureShapes();
        float seat = p.Sits ? -0.44f : 0;       // everything above the hips is lower when sitting
        shape.Body(p, seat);
        shape.Legs(p, seat);
        shape.Arm(p, seat, p.LeftHand, 1);
        shape.Arm(p, seat, p.RightHand, -1);

        // the head is built around the origin, then turned and put on the neck
        int first = shape._positions.Count;
        shape.Head(p, face);
        Matrix4 turn = Matrix4.CreateScale(p.HeadSize) * Matrix4.CreateRotationX(p.Look.Y) * Matrix4.CreateRotationY(p.Look.X)
                     * Matrix4.CreateTranslation(0, 1.53f + 0.105f * p.HeadSize + seat, 0.015f);
        for (int i = first; i < shape._positions.Count; i++) shape._positions[i] = Vector3.TransformPosition(shape._positions[i], turn);

        shape.Equipment(p, seat);
        return shape.Finish(p.Height / 1.75f);
    }

    private void Body(PersonShape p, float seat)
    {
        float w = p.Width, hips = 0.92f + seat;
        // robe: one tube from the hem to the neck; it hangs in folds that become smaller towards the belt
        var path = new List<(Vector3, Vector2, float)>();
        if (!p.Sits)
            for (int i = 0; i < 6; i++)
            {
                float t = i / 6f;
                path.Add((new(0, MathHelper.Lerp(p.Hem, hips, t), 0), Vector2.Lerp(new(p.HemWidth * w, p.HemWidth * 0.88f * w), new(0.168f * w, 0.135f * w), t), 0.10f * (1 - t)));
            }
        path.AddRange([
            (new(0, hips, 0), new(0.168f * w, 0.135f * w), 0.01f), (new(0, hips + 0.13f, 0), new(0.140f * w, 0.112f * w), 0),
            (new(0, hips + 0.26f, 0), new(0.160f * w, 0.120f * w), 0), (new(0, hips + 0.38f, 0), new(0.185f * w, 0.122f * w), 0),
            (new(0, hips + 0.46f, -0.005f), new(0.188f * w, 0.108f * w), 0), (new(0, hips + 0.515f, -0.005f), new(0.158f * w, 0.092f), 0), (new(0, hips + 0.55f, -0.003f), new(0.105f * w, 0.075f), 0),
            (new(0, hips + 0.58f, 0), new(0.059f, 0.060f), 0)]);
        Tube(path, Part.Cloth, 40);
        Tube([(new(0, hips + 0.55f, 0), new(0.052f, 0.052f), 0), (new(0, hips + 0.72f, 0.01f), new(0.046f, 0.050f), 0)], Part.Skin, 16);
        // belt with buckle
        Tube([(new(0, hips + 0.105f, 0), new(0.152f * w, 0.124f * w), 0), (new(0, hips + 0.15f, 0), new(0.151f * w, 0.122f * w), 0)], Part.Leather, 32);
        Ball(new(0, hips + 0.128f, 0.123f * w), new(0.022f, 0.022f, 0.008f), Part.Metal);
        if (p.Cloak)
            Tube([(new(0, 0.22f, -0.20f), new(0.30f, 0.09f), 0.12f), (new(0, 0.8f, -0.17f), new(0.26f, 0.085f), 0.09f),
                (new(0, 1.25f, -0.11f), new(0.235f, 0.08f), 0.04f), (new(0, 1.42f, -0.05f), new(0.205f, 0.10f), 0), (new(0, 1.50f, -0.01f), new(0.10f, 0.085f), 0)], Part.SecondCloth, 40);
    }

    private void Legs(PersonShape p, float seat)
    {
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 hip = new(side * 0.072f, 0.87f + seat, 0), knee = new(side * 0.095f, 0.50f, 0.02f), ankle = new(side * 0.10f, 0.09f, 0);
            if (p.Sits)
            {
                knee = new(side * 0.13f, 0.50f, 0.42f);
                ankle = new(side * 0.12f, 0.09f, 0.40f);
                // the robe lies over the thighs
                Tube([(hip, new(0.115f), 0), (Vector3.Lerp(hip, knee, 0.5f), new(0.105f), 0.04f), (knee + new Vector3(0, 0, 0.03f), new(0.09f), 0.06f)], Part.Cloth, 20);
            }
            Tube([(hip, new(0.068f), 0), (knee, new(0.056f), 0), (Vector3.Lerp(knee, ankle, 0.35f), new(0.056f), 0), (ankle, new(0.040f), 0)], Part.SecondCloth, 14);
            Tube([(ankle + new Vector3(0, 0.17f, 0), new(0.060f), 0), (ankle, new(0.050f), 0), (ankle - new Vector3(0, 0.06f, 0), new(0.050f), 0)], Part.Leather, 14);
            Ball(ankle + new Vector3(side * 0.01f, -0.045f, 0.065f), new(0.047f, 0.046f, 0.125f), Part.Leather);
        }
    }

    private void Arm(PersonShape p, float seat, Vector3 hand, float side)
    {
        Vector3 shoulder = new(side * 0.158f * p.Width, 1.372f + seat, -0.005f);
        hand = new Vector3(side * hand.X, hand.Y + seat, hand.Z);
        // the elbow is where both halves of the arm have the right length, outwards and down
        Vector3 middle = (shoulder + hand) / 2, along = hand - shoulder;
        float bend = MathF.Sqrt(MathF.Max(0.27f * 0.27f - along.LengthSquared / 4, 0));
        Vector3 outwards = new(side * 0.55f, -0.7f, -0.55f);
        outwards = (outwards - along * Vector3.Dot(outwards, along) / along.LengthSquared).Normalized();
        Vector3 elbow = middle + outwards * bend;

        Ball(shoulder, new(0.057f, 0.056f, 0.060f), Part.Cloth);
        Vector3 wrist = Vector3.Lerp(elbow, hand, 0.92f);
        float sleeve = p.Hood ? 0.078f : 0.043f;            // a monk has wide sleeves
        Tube([(shoulder, new(0.056f), 0), (Vector3.Lerp(shoulder, elbow, 0.5f), new(0.055f), 0), (elbow, new(0.050f), 0),
            (Vector3.Lerp(elbow, wrist, 0.5f), new((0.05f + sleeve) / 2), 0), (wrist, new(sleeve), 0)], Part.Cloth, 16);

        // hand with thumb and four fingers, a little bent
        Vector3 forward = (hand - elbow).Normalized(), across = Vector3.Cross(forward, Vector3.UnitY).Normalized();
        Tube([(wrist - forward * 0.02f, new(0.028f), 0), (hand, new(0.034f, 0.024f), 0), (hand + forward * 0.055f, new(0.038f, 0.020f), 0)], Part.Skin, 12);
        for (int i = 0; i < 4; i++)
        {
            Vector3 knuckle = hand + forward * 0.05f + across * (i - 1.5f) * 0.019f;
            Tube([(knuckle, new(0.0105f), 0), (knuckle + forward * 0.035f, new(0.010f), 0), (knuckle + forward * 0.06f - Vector3.UnitY * 0.018f, new(0.008f), 0)], Part.Skin, 8);
        }
        Vector3 thumb = hand - across * side * 0.03f;
        Tube([(thumb, new(0.013f), 0), (thumb + forward * 0.045f - across * side * 0.018f, new(0.010f), 0)], Part.Skin, 8);
    }

    // The surface of the head in this direction. grow > 1: a shell around it, for hair and hats.
    private static Vector3 HeadSurface(Vector3 d, bool face, float grow = 1)
    {
        Vector3 p = d * new Vector3(0.080f, 0.116f, 0.096f) * grow;
        if (d.Y < 0) p.X *= 1 - 0.30f * MathF.Pow(-d.Y, 1.5f);                      // the jaw is narrower
        if (d.Y < 0 && d.Z < 0) p.Z *= 1 + 0.35f * d.Y;                             // the neck begins
        if (d.Z < 0) return p;
        p.Z += 0.014f * Bump(d, 0, -0.80f, 0.30f, 0.22f);                           // chin
        if (!face) return p;

        // nose: narrow above, wide below, with a clear lower edge
        float down = Math.Clamp((0.22f - d.Y) / 0.48f, 0, 1);
        float width = 0.10f + 0.10f * down;
        float lowerEdge = Terrain.Smooth(-0.40f, -0.27f, d.Y);
        p.Z += (0.006f + 0.026f * down) * MathF.Exp(-d.X * d.X / (width * width)) * lowerEdge * Terrain.Smooth(0.36f, 0.12f, d.Y);
        foreach (float side in new[] { -1f, 1f })
        {
            p.Z -= 0.013f * Bump(d, side * 0.38f, 0.10f, 0.20f, 0.12f);             // eye sockets
            p.Z += 0.006f * Bump(d, side * 0.36f, 0.30f, 0.26f, 0.08f);             // brows
            p.Z += 0.006f * Bump(d, side * 0.52f, -0.20f, 0.20f, 0.18f);            // cheeks
        }
        p.Z += 0.007f * Bump(d, 0, -0.52f, 0.30f, 0.12f);                           // around the mouth
        return p;
    }

    // 1 at the place x, y of the face, 0 further away
    private static float Bump(Vector3 d, float x, float y, float width, float height)
    {
        float a = (d.X - x) / width, b = (d.Y - y) / height;
        return MathF.Exp(-a * a - b * b);
    }

    private void Head(PersonShape p, bool face)
    {
        Ball(d => HeadSurface(d, face), Part.Skin, 56, 72);
        foreach (float side in new[] { -1f, 1f }) Ball(new(side * 0.078f, -0.002f, -0.008f), new(0.011f, 0.029f, 0.019f), Part.Skin);
        if (face) Face();

        // hair, beard, scarf and hood are shells around the head; where the skin is visible they are inside the head
        if (!p.Hood && !p.Headscarf)
            Ball(d =>
            {
                float covered = MathF.Max(Terrain.Smooth(0.42f, 0.62f, d.Y - 0.25f * d.Z), Terrain.Smooth(0.22f, -0.05f, d.Z) * Terrain.Smooth(p.LongHair ? -1.2f : -0.55f, -0.35f, d.Y));
                Vector3 s = HeadSurface(d, false, MathHelper.Lerp(0.86f, 1.10f + 0.012f * MathF.Sin(28 * MathF.Atan2(d.X, d.Z)), covered));
                if (p.LongHair && d.Y < 0.1f) s += new Vector3(0, -0.17f, -0.03f) * Terrain.Smooth(0.1f, -0.9f, d.Y) * Terrain.Smooth(0.2f, -0.1f, d.Z);
                return s;
            }, Part.Hair, 40, 72);
        if (p.Beard)
            Ball(d =>
            {
                float covered = Terrain.Smooth(-0.36f, -0.50f, d.Y - 0.22f * MathF.Abs(d.X) + 0.10f) * Terrain.Smooth(-0.15f, 0.1f, d.Z);
                Vector3 s = HeadSurface(d, false, MathHelper.Lerp(0.88f, 1.14f, covered));
                if (d.Y < -0.6f) s += new Vector3(0, -0.07f, 0.012f) * Terrain.Smooth(-0.6f, -0.95f, d.Y);
                return s;
            }, Part.Hair, 40, 48);
        if (p.Hood || p.Headscarf)
        {
            Part cloth = p.Hood ? Part.Cloth : Part.White;
            float size = p.Hood ? 1.30f : 1.13f;
            Ball(d =>
            {
                // open where the face is
                float open = Terrain.Smooth(0.30f, 0.55f, d.Z) * Terrain.Smooth(0.74f, 0.52f, d.Y);
                Vector3 s = HeadSurface(d, false, MathHelper.Lerp(size, 0.84f, open));
                if (d.Y < 0) s += new Vector3(0, -0.05f, 0) * -d.Y * (1 - open);
                return s;
            }, cloth, 40, 48);
        }
        if (p.Helmet)
        {
            Ball(d => HeadSurface(d.Y < 0.16f ? new Vector3(d.X, 0.16f, d.Z).Normalized() : d, false, d.Y < 0.16f ? 0.9f : 1.17f) + new Vector3(0, MathF.Max(d.Y - 0.8f, 0) * 0.12f, 0), Part.Metal, 30, 40);
            Tube([(new(0, 0.05f, 0.108f), new(0.012f, 0.006f), 0), (new(0, -0.03f, 0.128f), new(0.010f, 0.005f), 0)], Part.Metal, 8);
        }
        if (p.StrawHat)
        {
            Tube([(new(0, 0.045f, 0), new(0.22f, 0.22f), 0.02f), (new(0, 0.066f, 0), new(0.10f, 0.12f), 0), (new(0, 0.13f, -0.005f), new(0.085f, 0.10f), 0), (new(0, 0.15f, -0.005f), new(0.05f, 0.06f), 0)], Part.SecondCloth, 36);
            Tube([(new(0, 0.066f, 0), new(0.104f, 0.124f), 0), (new(0, 0.085f, 0), new(0.100f, 0.119f), 0)], Part.Leather, 36);
        }
    }

    private void Face()
    {
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 eye = HeadSurface(new Vector3(side * 0.38f, 0.10f, 0.92f).Normalized(), true) - new Vector3(0, 0, 0.0065f);
            Ball(eye, new(0.0165f, 0.0120f, 0.0115f), Part.White);
            Ball(eye + new Vector3(0, -0.0005f, 0.0070f), new(0.0075f, 0.0080f, 0.0056f), Part.Dark);
            Ball(eye + new Vector3(0, 0.0072f, 0.0006f), new(0.0185f, 0.0074f, 0.0135f), Part.Skin);          // eyelid
            Vector3 OnBrow(float x, float y) => HeadSurface(new Vector3(side * x, y, 0.9f).Normalized(), true) + new Vector3(0, 0, 0.0005f);
            Tube([(OnBrow(0.17f, 0.27f), new(0.0035f), 0), (OnBrow(0.38f, 0.33f), new(0.0045f), 0), (OnBrow(0.60f, 0.25f), new(0.002f), 0)], Part.Hair, 8);
        }
        // the mouth: a dark line between two lips
        Vector3 mouth = HeadSurface(new Vector3(0, -0.50f, 0.86f).Normalized(), true);
        Ball(mouth, new(0.021f, 0.0016f, 0.0032f), Part.Dark);
        Ball(mouth + new Vector3(0, 0.0035f, -0.0010f), new(0.019f, 0.0035f, 0.0045f), Part.Skin);
        Ball(mouth + new Vector3(0, -0.0048f, -0.0012f), new(0.017f, 0.0045f, 0.0050f), Part.Skin);
    }

    private void Equipment(PersonShape p, float seat)
    {
        Vector3 hand = new(-p.RightHand.X, p.RightHand.Y + seat, p.RightHand.Z + 0.05f);
        if (p.Staff) Tube([(new(hand.X, 0, hand.Z), new(0.016f), 0), (new(hand.X, 1.72f, hand.Z), new(0.020f), 0)], Part.Leather, 8);
        if (p.Spear)
        {
            Tube([(new(hand.X, 0, hand.Z), new(0.015f), 0), (new(hand.X, 2.15f, hand.Z), new(0.013f), 0)], Part.Leather, 8);
            Tube([(new(hand.X, 2.12f, hand.Z), new(0.018f), 0), (new(hand.X, 2.20f, hand.Z), new(0.034f, 0.008f), 0), (new(hand.X, 2.42f, hand.Z), new(0.001f), 0)], Part.Metal, 8);
        }
        if (p.Sword)
        {
            Vector3 top = new(0.19f, 1.02f, 0.10f), tip = new(0.27f, 0.32f, -0.22f), up = (top - tip).Normalized();
            Tube([(top, new(0.026f, 0.012f), 0), (tip, new(0.018f, 0.009f), 0)], Part.Leather, 10);        // in its sheath
            Tube([(top, new(0.011f), 0), (top + up * 0.15f, new(0.011f), 0)], Part.Leather, 8);
            Ball(top + up * 0.165f, new(0.02f), Part.Metal);
            Tube([(top + new Vector3(0, 0.01f, -0.09f), new(0.009f), 0), (top + new Vector3(0, 0.01f, 0.09f), new(0.009f), 0)], Part.Metal, 8);
        }
    }

    // A tube through several rings: center, half width and depth, and how deep its folds are. Both ends are closed.
    public void Tube(IReadOnlyList<(Vector3 Center, Vector2 Size, float Folds)> rings, Part part, int segments)
    {
        Vector3 total = (rings[^1].Center - rings[0].Center).Normalized();
        Vector3 reference = MathF.Abs(total.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        uint first = (uint)_positions.Count;
        for (int r = 0; r < rings.Count; r++)
        {
            Vector3 along = (rings[Math.Min(r + 1, rings.Count - 1)].Center - rings[Math.Max(r - 1, 0)].Center).Normalized();
            Vector3 side = Vector3.Cross(along, reference).Normalized(), front = Vector3.Cross(side, along);
            for (int s = 0; s < segments; s++)
            {
                (float sin, float cos) = MathF.SinCos(s * MathF.Tau / segments);
                float fold = 1 + rings[r].Folds * MathF.Cos(9 * s * MathF.Tau / segments + 0.6f * MathF.Sin(2 * s * MathF.Tau / segments));
                Add(rings[r].Center + (side * cos * rings[r].Size.X + front * sin * rings[r].Size.Y) * fold, part);
            }
        }
        Connect(first, rings.Count, segments);
        uint start = Add(rings[0].Center, part), end = Add(rings[^1].Center, part), last = first + (uint)((rings.Count - 1) * segments);
        for (uint s = 0; s < segments; s++)
        {
            uint next = (s + 1) % (uint)segments;
            _indices.AddRange([start, first + s, first + next, end, last + next, last + s]);
        }
    }

    public void Ball(Vector3 center, Vector3 size, Part part) => Ball(d => center + d * size, part, 10, 14);

    // surface: gives the position for every direction
    private void Ball(Func<Vector3, Vector3> surface, Part part, int rings, int segments)
    {
        uint first = (uint)_positions.Count;
        for (int r = 0; r <= rings; r++)
        {
            (float ring, float y) = MathF.SinCos(MathF.PI * (1 - r / (float)rings));        // from below to above
            for (int s = 0; s < segments; s++)
            {
                (float sin, float cos) = MathF.SinCos(s * MathF.Tau / segments);
                // the same order as in Tube: side = x, front = z
                Add(surface(new Vector3(cos * ring, y, sin * ring)), part);
            }
        }
        Connect(first, rings + 1, segments);
    }

    private void Connect(uint first, int rings, int segments)
    {
        for (uint r = 0; r + 1 < rings; r++)
            for (uint s = 0; s < segments; s++)
            {
                uint a = first + r * (uint)segments + s, b = first + r * (uint)segments + (s + 1) % (uint)segments;
                _indices.AddRange([a, a + (uint)segments, b, b, a + (uint)segments, b + (uint)segments]);
            }
    }

    private uint Add(Vector3 position, Part part)
    {
        _positions.Add(position);
        _parts.Add((float)part);
        return (uint)_positions.Count - 1;
    }

    // The normal of a vertex is the average of the triangles around it.
    public MeshData Finish(float scale = 1)
    {
        var normals = new Vector3[_positions.Count];
        for (int i = 0; i < _indices.Count; i += 3)
        {
            int a = (int)_indices[i], b = (int)_indices[i + 1], c = (int)_indices[i + 2];
            Vector3 normal = Vector3.Cross(_positions[b] - _positions[a], _positions[c] - _positions[a]);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }
        var vertices = new Vertex[_positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 normal = normals[i].LengthSquared > 1e-20f ? normals[i].Normalized() : Vector3.UnitY;
            vertices[i] = new Vertex(_positions[i] * scale, normal, new Vector2(_parts[i], 0));
        }
        return new MeshData(vertices, _indices.ToArray());
    }
}
