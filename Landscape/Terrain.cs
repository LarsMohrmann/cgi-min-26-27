using Engine.Geometry;
using Engine.Materials;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Landscape;

// The ground: a valley with a lake, meadows around it and mountains in the north (-z). The height is calculated, there
// is no file. The ground is divided into square tiles, so that only the visible ones are drawn.
internal sealed class Terrain : IDisposable
{
    public const float TileSize = 128;
    private const int Quads = 32;           // per side of a tile: one quad is 4 x 4 meters
    private const float QuadSize = TileSize / Quads;
    private const int TilesX = 20, TilesZ = 20;
    public const int TileCount = TilesX * TilesZ;
    private static readonly Vector2 Corner = new(-TileSize * TilesX / 2, -1700);     // smallest x and z

    // the lake, an ellipse; the water is at the height 0
    public static readonly Vector2 LakeCenter = new(0, -130), LakeSize = new(170, 290);

    private readonly List<Mesh> _meshes = new();

    public Terrain(Scene scene, Material material)
    {
        // calculating the heights takes the longest and works on all processor cores; OpenGL needs this thread
        var data = new MeshData[TileCount];
        Parallel.For(0, data.Length, i => data[i] = CreateTile(TileCorner(i)));
        for (int i = 0; i < data.Length; i++)
        {
            var mesh = new Mesh(data[i]) { Name = $"tile {i}" };
            _meshes.Add(mesh);
            Vector2 center = TileCorner(i) + new Vector2(TileSize / 2);
            scene.Add(new SceneNode($"Tile {i}", mesh, material) { Position = new Vector3(center.X, 0, center.Y), IsStatic = true });
        }
    }

    public static Vector2 TileCorner(int i) => Corner + new Vector2(i % TilesX, i / TilesX) * TileSize;

    public static int TileAt(Vector2 p) =>
        Math.Clamp((int)((p.X - Corner.X) / TileSize), 0, TilesX - 1) + Math.Clamp((int)((p.Y - Corner.Y) / TileSize), 0, TilesZ - 1) * TilesX;

    // Is this place on the terrain and not close to its border?
    public static bool Contains(Vector2 p) =>
        p.X > Corner.X + 5 && p.X < Corner.X + TilesX * TileSize - 5 && p.Y > Corner.Y + 5 && p.Y < Corner.Y + TilesZ * TileSize - 5;

    // 1 at the shore, smaller in the lake, larger outside. The noise makes bays.
    private static float LakeDistance(Vector2 p)
    {
        Vector2 d = (p - LakeCenter) / LakeSize;
        return d.Length + Noise.Hills(p / 130, 3) * 0.28f;
    }

    public static float Height(float x, float z)
    {
        var p = new Vector2(x, z);
        float lake = LakeDistance(p);
        if (lake < 1) return -14 * (1 - lake * lake);

        // the meadow rises gently from the shore and becomes hilly
        float outside = lake - 1;
        float height = outside * 16 + (Noise.Hills(p / 170, 4) + 0.35f) * 34 * Smooth(0.05f, 0.9f, outside);

        // the mountains begin behind the meadow; in the south, behind the viewer, there are only hills
        float north = MathHelper.Lerp(0.2f, 1, Smooth(300, -500, z));
        // the valley continues behind the lake, so that one can look far; at its end is the highest mountain
        float valley = MathHelper.Lerp(1, 0.3f, Smooth(420, 90, MathF.Abs(x + 60 + 0.12f * z)));
        float peak = MathF.Max(1 - (p - new Vector2(130, -1330)).Length / 620, 0);
        float ridges = Noise.Ridges(p / 900 + new Vector2(3.4f, 1.7f), 5);
        return height + (ridges * 430 * valley * north + peak * (0.55f + 0.75f * ridges) * 560) * Smooth(0.6f, 4.5f, outside);
    }

    // The height of the drawn triangles in a square; between their corners it differs a little from Height. Fast for many
    // points: the heights are calculated only once per corner. The square must fit to the quads of the terrain.
    public static Func<float, float, float> GroundOfPatch(Vector2 corner, float size)
    {
        int points = (int)MathF.Round(size / QuadSize) + 1;
        var heights = new float[points, points];
        for (int z = 0; z < points; z++)
            for (int x = 0; x < points; x++) heights[x, z] = Height(corner.X + x * QuadSize, corner.Y + z * QuadSize);

        return (worldX, worldZ) =>
        {
            float x = (worldX - corner.X) / QuadSize, z = (worldZ - corner.Y) / QuadSize;
            int i = Math.Clamp((int)x, 0, points - 2), k = Math.Clamp((int)z, 0, points - 2);
            (x, z) = (x - i, z - k);
            // the two triangles of a quad, see CreateTile
            float a = heights[i, k], b = heights[i, k + 1], c = heights[i + 1, k + 1], d = heights[i + 1, k];
            return z > x ? a + (b - a) * z + (c - b) * x : a + (d - a) * x + (c - d) * z;
        };
    }

    // The slope is measured between two points left and right, and in front and behind.
    public static Vector3 Normal(float x, float z, float distance = 2)
    {
        float dx = Height(x + distance, z) - Height(x - distance, z), dz = Height(x, z + distance) - Height(x, z - distance);
        return new Vector3(-dx, 2 * distance, -dz).Normalized();
    }

    private static MeshData CreateTile(Vector2 corner)
    {
        const int points = Quads + 1;
        const float step = TileSize / Quads;
        var vertices = new Vertex[points * points];
        for (int i = 0; i < vertices.Length; i++)
        {
            // position measured from the center of the tile
            float x = i % points * step - TileSize / 2, z = i / points * step - TileSize / 2;
            float worldX = corner.X + TileSize / 2 + x, worldZ = corner.Y + TileSize / 2 + z;
            vertices[i] = new Vertex(new Vector3(x, Height(worldX, worldZ), z), Normal(worldX, worldZ), new Vector2(x, z));
        }

        var indices = new List<uint>();
        for (uint z = 0; z < Quads; z++)
            for (uint x = 0; x < Quads; x++)
            {
                uint a = z * points + x, b = a + points;        // two rows
                indices.AddRange([a, b, b + 1, a, b + 1, a + 1]);
            }
        return new MeshData(vertices, indices.ToArray());
    }

    public static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Dispose()
    {
        foreach (Mesh mesh in _meshes) mesh.Dispose();
    }
}
