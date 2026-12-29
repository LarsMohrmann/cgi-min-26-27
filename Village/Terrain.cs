using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The ground: the village is almost flat, hills begin at the edge of the forest and directly at the other bank. Everything is
// calculated once for a grid of points; the triangles and the feet of the walker use the same points. No OpenGL here.
internal sealed class Terrain
{
    public const float TileSize = 64;
    public const int Tiles = 16;                                // per side
    private const int Quads = 32;                               // per side of a tile: one quad is 2 x 2 meters
    private const float QuadSize = TileSize / Quads;
    private const int Points = Tiles * Quads + 1;
    private const float Corner = -TileSize * Tiles / 2;         // smallest x and z
    private const float VillageHeight = 2;                      // above the river
    private const float MarketRise = 0.55f;                     // the middle of the market square is higher, so that the rain runs off

    // What is known about a point. Way and Market: distance to their border, positive inside; the same for Forest
    public readonly record struct Point(float Height, float Way, float Market, float Forest)
    {
        public static Point operator +(Point a, Point b) => new(a.Height + b.Height, a.Way + b.Way, a.Market + b.Market, a.Forest + b.Forest);
        public static Point operator *(Point a, float f) => new(a.Height * f, a.Way * f, a.Market * f, a.Forest * f);
    }

    private readonly Point[] _points = new Point[Points * Points];
    private readonly River _river;
    private readonly Vector2[] _clearing = Layout.ToWorld(Layout.Clearing), _market = Layout.ToWorld(Layout.MarketSquare), _yard = Layout.ToWorld(Layout.Yard);
    private readonly Vector2[][] _ways = Layout.Ways.Select(Layout.ToWorld).ToArray();

    public Terrain(River river)
    {
        _river = river;
        Parallel.For(0, _points.Length, i => _points[i] = Calculate(new Vector2(i % Points, i / Points) * QuadSize + new Vector2(Corner)));
    }

    private Point Calculate(Vector2 p)
    {
        float forest = -Lines.DistanceInside(p, _clearing);
        float market = Lines.DistanceInside(p, _market);
        float way = MathF.Max(Layout.WayWidth / 2 - _ways.Min(line => Lines.Distance(p, line)), Lines.DistanceInside(p, _yard));

        float land = -_river.Depth(p, out bool isSouth);
        float height;
        if (land < 0) height = -3.5f * Smooth(0, 9, -land);
        else if (isSouth)
        {
            // the hill at the other bank begins without any shore
            height = 46 * (1 - MathF.Exp(-land / 75)) * (0.9f + 0.7f * Noise.Hills(p / 120, 3));
            forest = MathF.Max(forest, land);
        }
        else
        {
            float hills = 5 * Smooth(0, 45, forest) * (1 + Noise.Hills(p / 35, 2))
                + 44 * Smooth(10, 280, forest) * (0.8f + 0.9f * Noise.Hills(p / 140 + new Vector2(3.1f, 7.7f), 3));
            height = (VillageHeight + 0.15f * Noise.Hills(p / 22, 2) + MarketRise * Smooth(-2, 22, market) + 0.12f * Noise.Hills(p / 9, 2) * Smooth(0, 5, market)) * Smooth(0, 6, land) + hills * Smooth(0, 90, land);
        }
        return new Point(height, way, market, forest);
    }

    public Point At(Vector2 p)
    {
        float x = (p.X - Corner) / QuadSize, z = (p.Y - Corner) / QuadSize;
        int i = Math.Clamp((int)x, 0, Points - 2), k = Math.Clamp((int)z, 0, Points - 2);
        (x, z) = (x - i, z - k);
        // the two triangles of a quad, see CreateTile
        Point a = _points[k * Points + i], b = _points[(k + 1) * Points + i], c = _points[(k + 1) * Points + i + 1], d = _points[k * Points + i + 1];
        return z > x ? a * (1 - z) + b * (z - x) + c * x : a * (1 - x) + d * (x - z) + c * z;
    }

    public float Height(Vector2 p) => At(p).Height;

    // May somebody walk here? In the village, a few meters into the forest, and on the ways up to the border of the plan
    public bool IsOnMap(Vector2 p)
    {
        Vector2 plan = Layout.ToPlan(p);
        if (MathF.Max(MathF.Abs(plan.X), MathF.Abs(plan.Y)) > Layout.HalfSize) return false;
        Point point = At(p);
        return point.Forest < 7 || point.Way > -2.5f;
    }

    public static Vector2 TileCenter(int tile) => new Vector2(tile % Tiles + 0.5f, tile / Tiles + 0.5f) * TileSize + new Vector2(Corner);

    // Positions are measured from the center of the tile. Texture coordinate: distance to the border of a way and of the market square
    public MeshData CreateTile(int tile)
    {
        const int side = Quads + 1;
        int firstX = tile % Tiles * Quads, firstZ = tile / Tiles * Quads;
        var vertices = new Vertex[side * side];
        for (int i = 0; i < vertices.Length; i++)
        {
            int x = i % side, z = i / side;
            Point point = _points[(firstZ + z) * Points + firstX + x];
            var position = new Vector3(x * QuadSize - TileSize / 2, point.Height, z * QuadSize - TileSize / 2);
            vertices[i] = new Vertex(position, Normal(firstX + x, firstZ + z), new Vector2(point.Way, point.Market));
        }

        var indices = new List<uint>();
        for (uint z = 0; z < Quads; z++)
            for (uint x = 0; x < Quads; x++)
            {
                uint a = z * side + x, b = a + side;
                indices.AddRange([a, b, b + 1, a, b + 1, a + 1]);
            }
        return new MeshData(vertices, indices.ToArray());
    }

    // The slope between the neighbors of a point
    private Vector3 Normal(int x, int z)
    {
        float Height(int i, int k) => _points[Math.Clamp(k, 0, Points - 1) * Points + Math.Clamp(i, 0, Points - 1)].Height;
        return new Vector3(Height(x - 1, z) - Height(x + 1, z), 2 * QuadSize, Height(x, z - 1) - Height(x, z + 1)).Normalized();
    }

    public static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
