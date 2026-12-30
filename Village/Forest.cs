using Landscape;
using OpenTK.Mathematics;

namespace Village;

// A tree of the forest. Shape: its place in Forest.Shapes. Foot: on the ground, Height in meters
internal readonly record struct Plant(int Shape, Vector3 Foot, float Height);

// What grows here: the forest around the village, and thick bushes where one cannot walk any further. Single trees and
// willows: see Layout.Trees. Which plant stands where follows from the terrain, always in the same way. No OpenGL here.
internal sealed class Forest
{
    // Thousands of trees, but only these different ones (species and seed)
    public static readonly (Species Species, int Seed)[] Shapes =
    [
        (Species.Spruce, 1), (Species.Spruce, 2), (Species.Pine, 3), (Species.Beech, 4), (Species.Beech, 5), (Species.ForestOak, 6), (Species.ForestBirch, 7), (Species.Bush, 8), (Species.Bush, 9)
    ];
    public const int Bush = 7;              // here and at the next place
    private const int Spruce = 0, Pine = 2, Beech = 3, Oak = 5, Birch = 6;

    private const float TreeDistance = 5;       // meters between two trees
    private const float BushDistance = 1.7f;

    private readonly Terrain _terrain;

    public List<Plant> Plants { get; } = new();

    public Forest(Terrain terrain)
    {
        _terrain = terrain;
        var random = new Random(7);
        AddForest(random);
        AddBushes(random);
    }

    private void Add(int shape, Vector2 p, float height) => Plants.Add(new Plant(shape, new Vector3(p.X, _terrain.Height(p) - 0.02f * height, p.Y), height));

    // A grid, but every plant stands somewhere in its square
    private static IEnumerable<Vector2> Grid(float halfSize, float distance, Random random)
    {
        for (float z = -halfSize; z < halfSize; z += distance)
            for (float x = -halfSize; x < halfSize; x += distance) yield return new Vector2(x + random.NextSingle() * distance, z + random.NextSingle() * distance);
    }

    private void AddForest(Random random)
    {
        const float end = Terrain.Tiles * Terrain.TileSize / 2 - 6;
        foreach (Vector2 p in Grid(end, TreeDistance, random))
        {
            float chance = random.NextSingle(), size = random.NextSingle(), kind = random.NextSingle();
            Terrain.Point point = _terrain.At(p);
            if (point.Forest < 0.5f || point.Way > -1.6f || point.Height < 0.7f) continue;
            // far away fewer trees are enough
            if (chance > (p.Length < 230 ? 0.95f : 0.6f)) continue;
            bool isConifer = kind < 0.30f + 0.9f * Noise.Hills(p / 90, 2);
            Add(isConifer ? Conifer(p, chance) : Broadleaf(p, chance), p, isConifer ? 12 + 9 * size : 9 + 7 * size);
        }
    }

    // The same trees stand together, but the borders between them are not sharp
    private static int Conifer(Vector2 p, float chance) => Noise.Hills(p / 45 + new Vector2(11, 5), 2) + 0.5f * (chance - 0.5f) > 0.22f ? Pine : Spruce + Variant(chance);

    private static int Broadleaf(Vector2 p, float chance)
    {
        float place = Noise.Hills(p / 40 + new Vector2(3, 17), 2) + 0.6f * (chance - 0.5f);
        return place > 0.28f ? Birch : place < -0.22f ? Oak : Beech + Variant(chance);
    }

    private static int Variant(float chance) => (int)(chance * 1000) % 2;

    // Around the area where one can walk: there one shall see why it does not go on. The ways stay open.
    private void AddBushes(Random random)
    {
        const float width = 3;
        foreach (Vector2 p in Grid(Layout.HalfSize + 2 * width, BushDistance, random))
        {
            float size = random.NextSingle();
            Terrain.Point point = _terrain.At(p);
            if (_terrain.IsOnMap(p) || point.Way > -1.5f || point.Height < 0.7f) continue;
            if (_terrain.IsOnMap(p + new Vector2(width, 0)) || _terrain.IsOnMap(p - new Vector2(width, 0)) || _terrain.IsOnMap(p + new Vector2(0, width)) || _terrain.IsOnMap(p - new Vector2(0, width)))
                Add(Bush + Variant(size), p, 1.5f + 1.0f * size);
        }
    }

    public IEnumerable<Obstacle> Obstacles()
    {
        foreach (Tree tree in Layout.Trees) yield return new Obstacle(Layout.ToWorld(tree.Position), 1.2f * tree.Species.TrunkRadius * tree.Height);
        foreach (Plant plant in Plants)
            yield return new Obstacle(plant.Foot.Xz, plant.Height * plant.Shape switch
            {
                < Pine => 0.06f,        // the lowest branches of a spruce are close to the ground
                >= Bush => 0.5f,
                _ => 0.04f              // the trunk
            });
    }
}
