using Engine.Geometry;
using OpenTK.Mathematics;

namespace Landscape;

// Simple shapes for plants and stones, built from cones and round lumps. All are 1 meter high, the ground is at y = 0.
// The texture coordinate says what it is: x = part (see plant.vert.glsl), y = 0 deep inside .. 1 outside.
internal sealed class PlantShapes(int seed)
{
    private const float Bark = 0, Leaves = 1, Stone = 2;

    private readonly Random _random = new(seed);
    private readonly List<Vertex> _vertices = new();
    private readonly List<uint> _indices = new();

    // Fir: layers of cones, the upper ones smaller
    public static MeshData Conifer(int seed, int layers = 5)
    {
        var shape = new PlantShapes(seed);
        shape.Cone(Vector3.Zero, 0.028f, 0.5f, 6, Bark, 0);
        for (int i = 0; i < layers; i++)
        {
            float t = i / (float)layers;
            float bottom = 0.10f + 0.74f * t;
            float top = MathF.Min(bottom + 0.34f, 1);
            shape.Cone(new Vector3(0, bottom, 0), MathHelper.Lerp(0.20f, 0.065f, t), top - bottom, 14, Leaves, 0.28f);
        }
        return shape.Finish();
    }

    // Tree with a round crown of several lumps
    public static MeshData Broadleaf(int seed)
    {
        var shape = new PlantShapes(seed);
        shape.Cone(Vector3.Zero, 0.04f, 0.7f, 6, Bark, 0);
        shape.Lump(new Vector3(0, 0.66f, 0), new Vector3(0.27f, 0.32f, 0.27f), Leaves, 0.12f);
        for (int i = 0; i < 5; i++)
        {
            (float sin, float cos) = MathF.SinCos((i + shape.Chance() * 0.6f) * MathF.Tau / 5);
            float radius = 0.15f + 0.06f * shape.Chance();
            shape.Lump(new Vector3(sin * 0.20f, 0.44f + 0.22f * shape.Chance(), cos * 0.20f), new Vector3(radius), Leaves, 0.12f);
        }
        return shape.Finish();
    }

    public static MeshData Bush(int seed)
    {
        var shape = new PlantShapes(seed);
        shape.Lump(new Vector3(0, 0.38f, 0), new Vector3(0.6f, 0.6f, 0.55f), Leaves, 0.15f);
        shape.Lump(new Vector3(0.5f, 0.24f, 0.2f), new Vector3(0.4f), Leaves, 0.15f);
        shape.Lump(new Vector3(-0.4f, 0.22f, 0.3f), new Vector3(0.38f), Leaves, 0.15f);
        return shape.Finish();
    }

    public static MeshData Rock(int seed)
    {
        var shape = new PlantShapes(seed);
        shape.Lump(new Vector3(0, 0.25f, 0), new Vector3(0.95f, 0.72f, 0.75f), Stone, 0.28f);
        return shape.Finish();
    }

    private float Chance() => _random.NextSingle();

    private MeshData Finish() => new(_vertices.ToArray(), _indices.ToArray());

    // Cone with a closed base. ragged: how much the points at the rim differ, like branches
    private void Cone(Vector3 bottom, float radius, float height, int segments, float part, float ragged)
    {
        uint tip = (uint)_vertices.Count, below = tip + 1, rim = tip + 2;
        _vertices.Add(new Vertex(bottom + new Vector3(0, height, 0), Vector3.UnitY, new Vector2(part, 1)));
        _vertices.Add(new Vertex(bottom + new Vector3(0, height * 0.25f * MathF.Min(ragged * 4, 1), 0), -Vector3.UnitY, new Vector2(part, 0)));
        for (int i = 0; i < segments; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / segments);
            bool isInner = i % 2 == 1;
            float r = radius * (1 - ragged * (isInner ? 1 : 0.5f * Chance()));
            float y = ragged * radius * (isInner ? 0.5f : -0.6f * Chance());        // the tips of the branches hang down
            var normal = new Vector3(sin * height, radius * 1.5f, cos * height).Normalized();
            _vertices.Add(new Vertex(bottom + new Vector3(sin * r, y, cos * r), normal, new Vector2(part, isInner ? 0.25f : 0.8f)));
        }
        for (uint i = 0; i < segments; i++)
        {
            uint a = rim + i, b = rim + (i + 1) % (uint)segments;
            _indices.AddRange([tip, a, b, below, b, a]);
        }
    }

    // Sphere with dents
    private void Lump(Vector3 center, Vector3 size, float part, float dents)
    {
        MeshData sphere = Primitives.CreateSphere(1, 6, 9);
        uint first = (uint)_vertices.Count;
        Vector3 offset = new(Chance() * 50, Chance() * 50, Chance() * 50);
        foreach (Vertex v in sphere.Vertices)
        {
            // the same place always gets the same dent, otherwise the seam of the sphere would open
            Vector3 p = v.Position;
            float dent = MathF.Sin(p.X * 3.1f + offset.X) * MathF.Sin(p.Y * 3.7f + offset.Y) + MathF.Sin(p.Z * 4.3f + offset.Z) * 0.6f;
            Vector3 position = center + p * size * (1 + dents * dent);
            _vertices.Add(new Vertex(position, (p / size).Normalized(), new Vector2(part, Math.Clamp(0.55f + 0.45f * p.Y + 0.25f * dent, 0, 1))));
        }
        _indices.AddRange(sphere.Indices.Select(i => i + first));
    }
}
