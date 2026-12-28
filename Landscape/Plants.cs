using Engine.Geometry;
using Engine.Materials;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Landscape;

// Everything that grows or lies around. For every tile of the terrain there is one mesh per kind with the places of all
// its plants (instancing): thousands of trees are only a few hundred draw calls.
internal sealed class Plants : IDisposable
{
    public enum Kind { Conifer, Broadleaf, Bush, Rock }

    private const int PerSide = 18;     // possible places per side of a tile: about 7 meters apart

    private readonly List<Mesh> _meshes = new();

    public int Count { get; private set; }

    public Plants(Scene scene)
    {
        // a few shapes for each kind; all plants of a tile have the same
        MeshData[][] shapes =
        [
            [PlantShapes.Conifer(1), PlantShapes.Conifer(2, 6), PlantShapes.Conifer(3, 4)],
            [PlantShapes.Broadleaf(4), PlantShapes.Broadleaf(5)],
            [PlantShapes.Bush(6), PlantShapes.Bush(7)],
            [PlantShapes.Rock(8), PlantShapes.Rock(9), PlantShapes.Rock(10)]
        ];
        Material[] materials =
        [
            new PlantMaterial(new Vector3(0.17f, 0.31f, 0.17f)), new PlantMaterial(new Vector3(0.29f, 0.40f, 0.16f)),
            new PlantMaterial(new Vector3(0.28f, 0.37f, 0.17f)), new PlantMaterial(Vector3.Zero)
        ];

        var places = new List<Vector4>[Terrain.TileCount][];
        Parallel.For(0, places.Length, i => places[i] = FindPlaces(i));
        for (int tile = 0; tile < places.Length; tile++)
        {
            Vector2 center = Terrain.TileCorner(tile) + new Vector2(Terrain.TileSize / 2);
            for (int kind = 0; kind < shapes.Length; kind++)
            {
                List<Vector4> found = places[tile][kind];
                if (found.Count == 0) continue;
                // the node is in the middle of its plants, so that the bounding sphere is small
                float height = found.Average(p => p.Y);
                Vector4[] instances = found.Select(p => p - new Vector4(center.X, height, center.Y, 0)).ToArray();
                var mesh = new Mesh(shapes[kind][tile % shapes[kind].Length], instances) { Name = $"{(Kind)kind}s of tile {tile}" };
                _meshes.Add(mesh);
                Count += found.Count;
                scene.Add(new SceneNode(mesh.Name, mesh, materials[kind]) { Position = new Vector3(center.X, height, center.Y), IsStatic = true });
            }
        }
    }

    // The places in the world (x, y, z, size) for every kind. The same tile always gets the same plants.
    public static List<Vector4>[] FindPlaces(int tile)
    {
        List<Vector4>[] places = [new(), new(), new(), new()];
        var random = new Random(tile);
        for (int i = 0; i < PerSide * PerSide; i++)
        {
            // a grid, but every plant stands somewhere in its square
            Vector2 p = Terrain.TileCorner(tile) + new Vector2(i % PerSide + random.NextSingle(), i / PerSide + random.NextSingle()) * (Terrain.TileSize / PerSide);
            float chance = random.NextSingle(), size = random.NextSingle();
            if (Choose(p, chance) is not Kind kind) continue;

            float meters = kind switch
            {
                Kind.Conifer => 9 + 13 * size,
                Kind.Broadleaf => 7 + 8 * size,
                Kind.Bush => 0.8f + 1.4f * size,
                _ => 0.4f + 2.2f * size * size * size
            };
            // a little below the ground, because of the slope
            places[(int)kind].Add(new Vector4(p.X, Terrain.Height(p.X, p.Y) - 0.02f * meters, p.Y, meters));
        }
        return places;
    }

    // What stops somebody who walks: how wide are the plants of a tile?
    public static IEnumerable<Obstacle> Obstacles(int tile)
    {
        List<Vector4>[] places = FindPlaces(tile);
        for (int kind = 0; kind < places.Length; kind++)
            foreach (Vector4 p in places[kind])
                yield return new Obstacle(p.Xz, (Kind)kind switch
                {
                    Kind.Conifer => ConiferRadius(p.W),
                    Kind.Broadleaf => 0.04f * p.W,          // the trunk
                    Kind.Bush => 0.6f * p.W,                // one gets a little into the leaves
                    _ => 0.9f * p.W
                });
    }

    // The branches of a fir begin at a tenth of its height (see PlantShapes.Conifer). One can walk below those of a large fir,
    // the branches of a small one are in front of the eyes.
    private static float ConiferRadius(float height)
    {
        float aboveBranches = Walker.EyeHeight + 0.15f - 0.10f * height;
        return aboveBranches < 0 ? 0.03f * height : 0.9f * 0.20f * height * (1 - aboveBranches / (0.34f * height));
    }

    // What grows at this place? chance: random value 0..1
    private static Kind? Choose(Vector2 p, float chance)
    {
        float height = Terrain.Height(p.X, p.Y);
        if ((p - People.Center).Length < 6) return null;                     // room for the campfire
        if (Huts.Covers(p, 3)) return null;
        if (height < 0.3f || height > 170) return null;                      // water, and snow higher up
        if (height < 1.6f) return chance < 0.10f ? Kind.Rock : null;         // gravel at the shore
        if (Terrain.Normal(p.X, p.Y).Y < 0.80f) return chance < 0.03f ? Kind.Rock : null;

        // forests have clear borders; outside of them only few trees stand alone
        float forest = Terrain.Smooth(-0.02f, 0.16f, Noise.Hills(p / 210 + new Vector2(8.3f, 2.1f), 4)) * 0.85f + 0.012f;
        float treeLine = 135 + 90 * Noise.Hills(p / 90, 3);
        if (height > treeLine) forest = 0;
        if (IsView(p)) forest = 0;

        if (chance < forest)
        {
            // broadleaf trees only grow low in the valley
            float low = 1 - Terrain.Smooth(14, 40, height + 40 * Noise.Hills(p / 60, 2));
            return chance / forest < low * 0.8f ? Kind.Broadleaf : Kind.Conifer;
        }
        if (chance > 0.985f) return Kind.Rock;
        return chance > 0.955f && height < treeLine + 20 ? Kind.Bush : null;
    }

    // The southern shore up to the way of the camera stays free, otherwise trees would hide the lake.
    private static bool IsView(Vector2 p)
    {
        Vector2 d = (p - Terrain.LakeCenter) / Terrain.LakeSize;
        return d.Y > 0.35f && d.Length < LandscapeWindow.RideDistance + 0.09f;
    }

    public void Dispose()
    {
        foreach (Mesh mesh in _meshes) mesh.Dispose();
    }
}
