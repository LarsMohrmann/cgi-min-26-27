using Engine.Geometry;
using OpenTK.Mathematics;

namespace Village;

// How a kind of tree grows. All lengths are relative to the height of the tree, angles in degrees.
internal sealed record Species(Vector3 LeafColor, Vector3 BarkColor)
{
    public float TrunkRadius { get; init; } = 0.03f;
    public float TrunkHeight { get; init; } = 0.3f;         // here the first large branches begin
    public float TopHeight { get; init; } = 0.75f;          // and here the trunk ends
    public int Branches { get; init; } = 8;                 // that begin at the trunk
    public float BranchLength { get; init; } = 0.3f;
    public float BranchAngle { get; init; } = 55;           // 0 = straight up, 90 = to the side
    public float Crooked { get; init; } = 0.25f;            // how much a branch changes its direction
    public float Rising { get; init; } = 0.15f;             // branches bend up; negative = they hang down
    public float TuftSize { get; init; } = 0.09f;
    public float TuftHeight { get; init; } = 0.72f;         // relative to its width; a long one hangs down like a curtain
    public float LowestBranch { get; init; } = 0.24f;       // below it, branches bend up again: one has to be able to walk there
    public int LeavesPerTuft { get; init; } = 160;
    public int Whorls { get; init; }                        // conifers: rings of branches around the trunk; 0 = no conifer
    public float Sway { get; init; } = 1;                   // how much it moves in the wind
    public float Colorful { get; init; }                    // how much the leaves of one tree differ from those of the next

    // short and thick, with wide and crooked branches
    public static readonly Species Oak = new(new(0.27f, 0.36f, 0.13f), new(0.30f, 0.25f, 0.20f))
    {
        TrunkRadius = 0.052f, TrunkHeight = 0.27f, TopHeight = 0.62f, Branches = 13, BranchLength = 0.46f, BranchAngle = 74, Crooked = 0.30f, Rising = 0.07f, LowestBranch = 0.30f, TuftSize = 0.092f, LeavesPerTuft = 190
    };
    public static readonly Species Linden = new(new(0.34f, 0.45f, 0.17f), new(0.33f, 0.29f, 0.25f))
    {
        TrunkRadius = 0.034f, TrunkHeight = 0.24f, TopHeight = 0.82f, Branches = 13, BranchLength = 0.27f, BranchAngle = 52, Crooked = 0.2f, TuftSize = 0.092f
    };
    public static readonly Species Birch = new(new(0.45f, 0.53f, 0.22f), new(0.80f, 0.78f, 0.72f))
    {
        TrunkRadius = 0.014f, TrunkHeight = 0.30f, TopHeight = 0.93f, Branches = 13, BranchLength = 0.19f, BranchAngle = 42, Crooked = 0.2f, Rising = -0.30f, TuftSize = 0.055f, LeavesPerTuft = 90
    };
    public static readonly Species Apple = new(new(0.36f, 0.43f, 0.19f), new(0.32f, 0.27f, 0.23f))
    {
        TrunkRadius = 0.036f, TrunkHeight = 0.33f, TopHeight = 0.6f, Branches = 7, BranchLength = 0.34f, BranchAngle = 58, Crooked = 0.5f, Rising = 0.05f, TuftSize = 0.105f, LeavesPerTuft = 130
    };
    // one can hide below it
    public static readonly Species Willow = new(new(0.40f, 0.48f, 0.22f), new(0.31f, 0.27f, 0.22f))
    {
        TrunkRadius = 0.05f, TrunkHeight = 0.36f, TopHeight = 0.62f, Branches = 10, BranchLength = 0.40f, BranchAngle = 58, Crooked = 0.22f, Rising = -0.12f, TuftSize = 0.075f, TuftHeight = 2.6f, Sway = 1.8f,
        LowestBranch = 0.45f, LeavesPerTuft = 130
    };

    // The forest: fewer leaves, because there are thousands of trees
    public static readonly Species Beech = new(new(0.29f, 0.40f, 0.16f), new(0.40f, 0.38f, 0.34f))
    {
        TrunkRadius = 0.022f, TrunkHeight = 0.30f, TopHeight = 0.84f, Branches = 9, BranchLength = 0.29f, BranchAngle = 58, TuftSize = 0.105f, LeavesPerTuft = 34, Colorful = 1
    };
    public static readonly Species ForestOak = new(new(0.27f, 0.36f, 0.13f), new(0.30f, 0.25f, 0.20f))
    {
        TrunkRadius = 0.032f, TrunkHeight = 0.32f, TopHeight = 0.70f, Branches = 9, BranchLength = 0.36f, BranchAngle = 68, Crooked = 0.35f, Rising = 0.1f, TuftSize = 0.11f, LeavesPerTuft = 34, Colorful = 1
    };
    public static readonly Species ForestBirch = Birch with { Branches = 10, TuftSize = 0.065f, LeavesPerTuft = 26, Colorful = 0.6f };
    // a long bare trunk with a flat crown
    public static readonly Species Pine = new(new(0.21f, 0.33f, 0.18f), new(0.44f, 0.28f, 0.18f))
    {
        TrunkRadius = 0.018f, TrunkHeight = 0.60f, TopHeight = 0.92f, Branches = 8, BranchLength = 0.19f, BranchAngle = 68, Crooked = 0.35f, Rising = 0.2f, LowestBranch = 0.5f, TuftSize = 0.07f, TuftHeight = 0.55f, LeavesPerTuft = 34, Colorful = 0.6f
    };
    public static readonly Species Spruce = new(new(0.15f, 0.28f, 0.16f), new(0.30f, 0.23f, 0.17f)) { TrunkRadius = 0.016f, Whorls = 20, Sway = 0.6f, BranchLength = 0.21f, Colorful = 0.6f };
    public static readonly Species Ivy = new(new(0.22f, 0.33f, 0.14f), new(0.30f, 0.25f, 0.20f)) { Sway = 0 };      // only its colors, see Greenery
    public static readonly Species Bush = new(new(0.25f, 0.35f, 0.16f), new(0.30f, 0.25f, 0.20f))
    {
        TrunkRadius = 0.03f, TrunkHeight = 0.05f, TopHeight = 0.5f, Branches = 8, BranchLength = 0.52f, BranchAngle = 66, LowestBranch = 0.15f, TuftSize = 0.17f, LeavesPerTuft = 24, Colorful = 1
    };
}

// How exactly a tree is drawn. Far away nobody sees the single leaves: fewer but larger ones, that give the same outline.
internal enum Detail { Near, Middle, Far }

// A tree with a trunk, branches that divide twice, and a tuft of leaves at every end. Every seed is another tree. 1 meter high, the
// ground is at y = 0. The leaves are real triangles, about as large as a hand is on a small tree: smaller ones would disappear below
// brush strokes. Texture coordinate: x = 0 for bark, 1 to 2 for leaves (a random shade), y = 0 deep inside .. 1 outside.
internal sealed class TreeShape
{
    private readonly Species _species;
    private readonly Random _random;
    private readonly List<Vertex> _vertices = new();
    private readonly List<uint> _indices = new();
    private readonly Detail _detail;
    private readonly List<(Vector3 End, int Level)> _tufts = new();

    private TreeShape(Species species, int seed, Detail detail) => (_species, _random, _detail) = (species, new Random(seed), detail);

    public static MeshData Create(Species species, int seed, Detail detail = Detail.Near)
    {
        var tree = new TreeShape(species, seed, detail);
        if (species.Whorls > 0) tree.GrowConifer();
        else tree.Grow();
        // exactly 1 meter high
        float height = tree._vertices.Max(v => v.Position.Y);
        return new MeshData(tree._vertices.Select(v => new Vertex(v.Position / height, v.Normal, v.TexCoord)).ToArray(), tree._indices.ToArray());
    }

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    private Vector3 RandomDirection()
    {
        float y = Random(-1, 1), angle = Random(0, MathF.Tau), r = MathF.Sqrt(1 - y * y);
        return new(r * MathF.Cos(angle), y, r * MathF.Sin(angle));
    }

    private void Grow()
    {
        Species s = _species;
        // The trunk, wider at the ground
        const int steps = 7;
        var trunk = new Vector3[steps + 1];
        var radius = new float[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            trunk[i] = new Vector3(0, t * s.TopHeight - 0.02f, 0) + RandomDirection() * new Vector3(1, 0, 1) * s.Crooked * 0.07f * t;
            radius[i] = s.TrunkRadius * (1 - 0.8f * t) * (i == 0 ? 1.55f : 1);
        }
        Tube(trunk, radius, _detail == Detail.Near ? 9 : 5);

        float turn = Random(0, MathF.Tau);
        for (int i = 0; i < s.Branches; i++)
        {
            float t = i / (s.Branches - 1f);
            float height = MathHelper.Lerp(s.TrunkHeight, s.TopHeight, t) / s.TopHeight * steps;
            int below = Math.Min((int)height, steps - 1);
            Vector3 start = Vector3.Lerp(trunk[below], trunk[below + 1], height - below);
            // the golden angle: no branch lies exactly above another one. The upper ones are shorter and steeper.
            turn += 2.4f + Random(-0.3f, 0.3f);
            float angle = MathHelper.DegreesToRadians(s.BranchAngle) * (1.1f - 0.7f * t) + Random(-0.12f, 0.12f);
            var direction = new Vector3(MathF.Sin(angle) * MathF.Cos(turn), MathF.Cos(angle), MathF.Sin(angle) * MathF.Sin(turn));
            Branch(start, direction, s.BranchLength * (1 - 0.45f * t) * Random(0.85f, 1.15f), s.TrunkRadius * (0.5f - 0.25f * t), 0);
        }
        AddTufts();
    }

    // level: 0 = begins at the trunk, 2 = the last one, a twig
    private void Branch(Vector3 start, Vector3 direction, float length, float radius, int level)
    {
        const int steps = 4;
        var line = new Vector3[steps + 1];
        var width = new float[steps + 1];
        (line[0], width[0]) = (start, radius);
        for (int i = 1; i <= steps; i++)
        {
            direction = (direction + RandomDirection() * _species.Crooked + Vector3.UnitY * _species.Rising * (level + 1) * 0.5f).Normalized();
            if (line[i - 1].Y < _species.LowestBranch && direction.Y < 0.3f) direction = new Vector3(direction.X, 0.3f, direction.Z).Normalized();
            line[i] = line[i - 1] + direction * length / steps;
            width[i] = radius * (1 - 0.75f * i / steps);
        }
        // the crown hides thin branches
        if (level + (int)_detail <= (_detail == Detail.Near ? 2 : 1)) Tube(line, width, level == 0 && _detail == Detail.Near ? 6 : 4);
        _tufts.Add((line[steps], level));
        if (level == 2) return;
        for (int i = level == 0 ? 2 : 3; i <= steps; i++)
        {
            Vector3 side = Vector3.Cross(direction, RandomDirection()).Normalized();
            Branch(line[i], (direction + side * 0.95f).Normalized(), length * (level == 0 ? 0.46f : 0.5f), width[i] * 0.75f, level + 1);
        }
    }

    // A tube along a line
    private void Tube(Vector3[] line, float[] radius, int sides)
    {
        uint first = (uint)_vertices.Count;
        Vector3 across = Vector3.Cross(line[1] - line[0], Vector3.UnitX + 0.1f * Vector3.UnitZ).Normalized();
        for (int i = 0; i < line.Length; i++)
        {
            Vector3 along = (line[Math.Min(i + 1, line.Length - 1)] - line[Math.Max(i - 1, 0)]).Normalized();
            across = (across - along * Vector3.Dot(across, along)).Normalized();
            Vector3 other = Vector3.Cross(along, across);
            for (int k = 0; k < sides; k++)
            {
                (float sin, float cos) = MathF.SinCos(k * MathF.Tau / sides);
                Vector3 normal = across * cos + other * sin;
                _vertices.Add(new Vertex(line[i] + normal * radius[i], normal, new Vector2(0, 0.75f)));
            }
        }
        for (uint i = 0; i + 1 < line.Length; i++)
            for (uint k = 0; k < sides; k++)
            {
                uint a = first + i * (uint)sides + k, b = first + i * (uint)sides + (k + 1) % (uint)sides;
                _indices.AddRange([a, b, b + (uint)sides, a, b + (uint)sides, a + (uint)sides]);
            }
    }

    private void AddTufts()
    {
        Vector3 min = _tufts.Select(t => t.End).Aggregate(Vector3.ComponentMin), max = _tufts.Select(t => t.End).Aggregate(Vector3.ComponentMax);
        Vector3 middle = (min + max) / 2, half = (max - min) / 2 + new Vector3(_species.TuftSize);
        // Less detail: only the tufts of the thicker branches, but they are larger, and so are their leaves
        (int maxLevel, float larger, int leaves, float leafSize) = _detail switch
        {
            Detail.Near => (2, 1f, _species.LeavesPerTuft, 1f),
            Detail.Middle => (1, 1.35f, 26, 1.8f),
            _ => (0, 2.1f, 9, 3.6f)
        };
        // the core is no longer hidden by many leaves
        (float core, float coreLight) = _detail == Detail.Near ? (0.66f, 0.55f) : _detail == Detail.Middle ? (0.75f, 0.65f) : (0.85f, 0.75f);
        MeshData ball = _detail == Detail.Far ? Primitives.CreateSphere(1, 4, 5) : Primitives.CreateSphere(1, 5, 7);
        float dents = _detail == Detail.Near ? 0 : 0.22f;
        foreach ((Vector3 tip, int level) in _tufts)
        {
            if (level > maxLevel) continue;
            Vector3 end = _detail == Detail.Far ? Vector3.Lerp(tip, middle, 0.2f) : tip;
            float size = _species.TuftSize * larger * Random(0.75f, 1.2f);
            // Long tufts begin at the branch and hang down, but only at the border of the crown: next to the trunk there is room
            float outside = Math.Clamp((end - middle).Xz.Length / MathF.Min(half.X, half.Z) * 1.7f - 0.6f, 0, 1);
            float tall = _species.TuftHeight > 1 ? MathHelper.Lerp(0.6f, _species.TuftHeight, outside) : _species.TuftHeight;
            Vector3 tuft = end - Vector3.UnitY * size * MathF.Max(tall - 1, 0) * 0.8f;
            var shape = new Vector3(size, size * tall, size);
            // Leaves in the middle and at the lower side of the crown get less light
            float Light(Vector3 p) => Math.Clamp(((p - middle) / half).Length * 0.75f + (p.Y - middle.Y) / half.Y * 0.35f, 0, 1);

            // a dark core, so that one cannot look through every tuft; a curtain has none, one looks out from behind it
            if (tall <= 1)
            {
                uint first = (uint)_vertices.Count;
                foreach (Vertex v in ball.Vertices)
                {
                    // the dents only depend on the place, otherwise the seam of the ball would open
                    Vector3 d = v.Position * 4 + tuft * 60;
                    Vector3 p = tuft + v.Position * shape * core * (1 + dents * (MathF.Sin(d.X) + MathF.Sin(d.Y + 1) * MathF.Sin(d.Z)));
                    _vertices.Add(new Vertex(p, v.Position, new Vector2(1.3f, Light(p) * coreLight)));
                }
                _indices.AddRange(ball.Indices.Select(i => i + first));
            }

            for (int i = 0; i < leaves; i++)
            {
                Vector3 out1 = RandomDirection(), p = tuft + out1 * shape * Random(0.6f, 1.15f);
                // The normal does not belong to the single leaf but to the tuft and the whole crown: light and shadow become calm areas
                Vector3 normal = (out1 + ((p - middle) / half) * 0.9f + Vector3.UnitY * 0.25f).Normalized();
                Vector3 facing = (out1 + RandomDirection() * 0.8f).Normalized();
                Vector3 along = Vector3.Cross(facing, RandomDirection()).Normalized(), side = Vector3.Cross(facing, along);
                float length = _species.TuftSize * leafSize * Random(0.13f, 0.25f);
                Leaf(p, along * length, side * length * 0.6f, normal, new Vector2(1 + _random.NextSingle(), Light(p)));
            }
        }
    }

    // Spruce: rings of branches that hang down, the upper ones shorter. The twigs at both sides of a branch are single leaves.
    private void GrowConifer()
    {
        Species s = _species;
        Tube([new(0, -0.02f, 0), new(0, 0.3f, 0), new(0, 0.95f, 0)], [s.TrunkRadius * 1.4f, s.TrunkRadius * 0.8f, 0.002f], _detail == Detail.Near ? 8 : 5);
        const float lowest = 0.09f;
        (int whorls, int branches, int twigs) = _detail switch { Detail.Near => (s.Whorls, 8, 6), Detail.Middle => (s.Whorls * 2 / 3, 7, 2), _ => (s.Whorls / 2, 6, 1) };
        // a dark cone inside, so that one cannot look through the tree
        Cone(lowest + 0.03f, 0.93f, s.BranchLength * 0.55f);
        for (int i = 0; i < whorls; i++)
        {
            float t = (i + Random(-0.25f, 0.25f)) / whorls, bottom = MathHelper.Lerp(lowest, 0.96f, Math.Max(t, 0));
            for (int k = 0; k < branches; k++)
            {
                float turn = (k + 0.5f * (i % 2) + Random(-0.25f, 0.25f)) * MathF.Tau / branches;
                float length = (s.BranchLength * (1 - Math.Clamp(t, 0, 1)) + 0.01f) * Random(0.75f, 1.15f);
                var outward = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn));
                var side = new Vector3(-outward.Z, 0, outward.X);
                // the upper branches rise, the lower ones hang down and only their tips point up
                Vector3 At(float f) => new Vector3(0, bottom, 0) + (outward * f + Vector3.UnitY * ((1.2f * t * t - 0.55f) * f + 0.2f * f * f)) * length;
                var shade = 1 + _random.NextSingle();
                Vector3 normal = (outward + Vector3.UnitY * 0.8f).Normalized();
                if (_detail == Detail.Far)
                {
                    // one wide branch
                    Leaf(At(0.62f), At(1.05f) - At(0.62f), side * length * 0.52f - Vector3.UnitY * length * 0.08f, normal, new Vector2(shade, 0.8f));
                    continue;
                }
                for (int j = 0; j < twigs; j++)
                {
                    float f = 0.3f + 0.6f * (j + 0.5f) / twigs, wide = length * (_detail == Detail.Near ? 0.30f : 0.42f) * (1.25f - 0.6f * f);
                    foreach (int sign in new[] { -1, 1 })
                    {
                        Vector3 along = (outward * 0.75f + side * sign * 0.8f - Vector3.UnitY * 0.45f) * wide * Random(0.8f, 1.2f);
                        Vector3 across = (outward * 0.8f - side * sign * 0.75f) * wide * (_detail == Detail.Near ? 0.28f : 0.45f);
                        Leaf(At(f) + along * 0.8f, along, across, normal, new Vector2(shade, 0.25f + 0.75f * f));
                    }
                }
                Leaf(At(0.85f), (At(1.1f) - At(0.7f)) * 0.7f, side * length * 0.12f, normal, new Vector2(shade, 1));
            }
        }
    }

    private void Cone(float bottom, float top, float radius)
    {
        const int sides = 7;
        uint first = (uint)_vertices.Count;
        for (int i = 0; i < sides; i++)
        {
            var outward = new Vector3(MathF.Cos(i * MathF.Tau / sides), 0, MathF.Sin(i * MathF.Tau / sides));
            _vertices.Add(new Vertex(outward * radius + new Vector3(0, bottom, 0), outward, new Vector2(1.2f, 0.1f)));
        }
        _vertices.Add(new Vertex(new Vector3(0, top, 0), Vector3.UnitY, new Vector2(1.2f, 0.3f)));
        _vertices.Add(new Vertex(new Vector3(0, bottom, 0), -Vector3.UnitY, new Vector2(1.2f, 0)));
        for (uint i = 0; i < sides; i++) _indices.AddRange([first + (i + 1) % sides, first + i, first + sides, first + i, first + (i + 1) % sides, first + sides + 1]);
    }

    // Four corners, visible from both sides. Far away the side that looks outward is enough
    private void Leaf(Vector3 center, Vector3 along, Vector3 side, Vector3 normal, Vector2 shade)
    {
        uint first = (uint)_vertices.Count;
        foreach (Vector3 p in new[] { center - along, center + side, center + along, center - side }) _vertices.Add(new Vertex(p, normal, shade));
        bool isFront = Vector3.Dot(Vector3.Cross(along + side, 2 * along), normal) > 0;
        if (_detail != Detail.Far || isFront) _indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        if (_detail != Detail.Far || !isFront) _indices.AddRange([first, first + 2, first + 1, first, first + 3, first + 2]);
    }
}
