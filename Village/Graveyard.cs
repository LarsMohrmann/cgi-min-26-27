using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Old gravestones in rows behind the church. A path leads from the gate through them to a large cross. No two stones are the same:
// their shape, size and how far they have sunk to one side are random (always the same at every start).
internal sealed class Graveyard
{
    private static readonly Vector3 Stone = new(0.47f, 0.48f, 0.46f), DarkStone = new(0.35f, 0.37f, 0.35f), Wood = new(0.34f, 0.24f, 0.16f), Earth = new(0.46f, 0.33f, 0.21f);
    private const float RowDistance = 3.7f, GraveDistance = 2.3f, PathWidth = 3;

    // The corner next to the church is the origin: "along" goes away from the gate, "across" goes away from the way outside
    private static readonly Vector2 Corner = Layout.ToWorld(Layout.Graveyard[0]);
    private static readonly Vector2 Size = new((Layout.ToWorld(Layout.Graveyard[1]) - Corner).Length, (Layout.ToWorld(Layout.Graveyard[2]) - Layout.ToWorld(Layout.Graveyard[1])).Length);
    private static readonly Vector2 Along = (Layout.ToWorld(Layout.Graveyard[1]) - Corner).Normalized();
    private static readonly Vector2 Across = (Layout.ToWorld(Layout.Graveyard[2]) - Layout.ToWorld(Layout.Graveyard[1])).Normalized();

    private readonly Terrain _terrain;
    private readonly List<Obstacle> _obstacles;
    private readonly Paints _paints;
    private readonly Random _random = new(21);
    private Matrix4 _place;

    public int Graves { get; private set; }

    public Graveyard(Terrain terrain, List<Obstacle> obstacles, Paints paints)
    {
        (_terrain, _obstacles, _paints) = (terrain, obstacles, paints);
        float path = Size.Y * 0.71f;            // the gate is here
        for (float along = 5; along < Size.X - 5; along += RowDistance)
            for (float across = 3; across < Size.Y - 2; across += GraveDistance)
            {
                Vector2 p = Corner + Along * (along + Random(-0.25f, 0.25f)) + Across * (across + Random(-0.25f, 0.25f));
                bool isOnPath = MathF.Abs(across - path) < PathWidth / 2 + 0.5f;
                bool isBelowTree = Layout.Trees.Any(tree => (Layout.ToWorld(tree.Position) - p).Length < 2.5f);
                if (isOnPath || isBelowTree || _random.NextSingle() < 0.22f || _obstacles.Any(o => o.Touches(p, 1))) continue;
                Grave(p);
            }
        LargeCross(Corner + Along * (Size.X - 3.5f) + Across * path);
    }

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    // Stones look towards the gate
    private Matrix4 PlaceAt(Vector2 p, float lean) =>
        Matrix4.CreateRotationX(Random(-lean, lean)) * Matrix4.CreateRotationZ(Random(-lean, lean)) * Matrix4.CreateRotationY(MathF.Atan2(-Along.X, -Along.Y) + Random(-lean, lean))
        * Matrix4.CreateTranslation(p.X, _terrain.Height(p) - 0.05f, p.Y);

    private void Grave(Vector2 p)
    {
        Graves++;
        _place = PlaceAt(p, 0.09f);
        float half = Random(0.34f, 0.46f), height = Random(0.8f, 1.25f), depth = Random(0.17f, 0.24f), kind = _random.NextSingle();
        Shapes stone = _paints.Get(_random.NextSingle() < 0.6f ? Stone : DarkStone, _place);
        if (kind < 0.34f)       // round
            stone.Slab([(half, -0.4f), (half, height - half), (half * 0.92f, height - half * 0.6f), (half * 0.7f, height - half * 0.28f), (half * 0.38f, height - half * 0.07f), (0, height)], depth);
        else if (kind < 0.52f)  // pointed, on a base
        {
            stone.Slab([(half * 0.85f, -0.4f), (half * 0.85f, height - 0.35f), (0, height)], depth);
            stone.Box(new(0, 0.06f, 0), new(half * 2.3f, 0.28f, depth * 2.2f));
        }
        else if (kind < 0.64f)  // low and broken
            stone.Slab([(half, -0.4f), (half, height * 0.35f), (half * 0.55f, height * 0.55f), (half * 0.3f, height * 0.5f), (0, height * 0.52f)], depth);
        else if (kind < 0.82f) Cross(stone, height + 0.25f, 0.19f);
        else Cross(_paints.Get(Wood, _place), height + 0.1f, 0.12f);
        _obstacles.Add(new(p, 0.05f, new(half, depth / 2), MathF.Atan2(-Along.X, -Along.Y)));

        // in front of some of them the earth is still a little higher
        if (_random.NextSingle() < 0.14f) _paints.Get(Earth, _place).Ball(new(0, 0, 1.15f), new(0.48f, 0.17f, 0.95f));
    }

    private static void Cross(Shapes shapes, float height, float width)
    {
        shapes.Box(new(0, height / 2 - 0.2f, 0), new(width, height + 0.4f, width * 0.9f));
        shapes.Box(new(0, height * 0.7f, 0), new(height * 0.62f, width, width * 0.86f));
    }

    private void LargeCross(Vector2 p)
    {
        _place = PlaceAt(p, 0.015f);
        Shapes stone = _paints.Get(Stone, _place);
        stone.Box(new(0, 0, 0), new(1.9f, 0.5f, 1.9f));
        stone.Box(new(0, 0.35f, 0), new(1.2f, 0.4f, 1.2f));
        Cross(stone, 3.4f, 0.34f);
        _obstacles.Add(new(p, 0, new(0.95f), MathF.Atan2(-Along.X, -Along.Y)));
    }
}
