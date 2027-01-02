using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Ivy on old walls and shrubs at their foot. Ivy: several tendrils climb from one place, and around them lie leaves, close to the wall.
// The leaves are single triangles as in TreeShape and have the same material. No OpenGL here.
internal sealed class Greenery
{
    private const float GroupSize = 48;     // ivy that stands close together is one mesh

    private readonly Terrain _terrain;
    private readonly List<Obstacle> _obstacles;
    private readonly Random _random = new(11);
    private readonly Dictionary<Vector2i, (List<Vertex> Vertices, List<uint> Indices)> _groups = new();

    public List<Plant> Shrubs { get; } = new();

    public Greenery(Terrain terrain, List<Obstacle> obstacles)
    {
        (_terrain, _obstacles) = (terrain, obstacles);
        foreach (Vector2[] wall in Layout.Walls) OnTownWall(Layout.ToWorld(wall));
        OnChurch(Layout.Buildings.Single(b => b.Kind == BuildingKind.Church));
        // its western side is inside of the church
        foreach (Side side in TimberHouse.Sides(Layout.ChurchTower.Size).Where(side => side.Normal.X >= 0)) Climb(Layout.ChurchTower, side, 0, 2.6f, 9.5f, 0.2f);
        foreach (Building building in Layout.Buildings) OnHouse(building);
    }

    // The ivy of one group, measured from Position
    public IEnumerable<(Vector3 Position, MeshData Mesh)> Ivy()
    {
        foreach (var (vertices, indices) in _groups.Values)
        {
            Vector3 middle = vertices.Aggregate(Vector3.Zero, (sum, v) => sum + v.Position) / vertices.Count;
            yield return (middle, new MeshData(vertices.Select(v => new Vertex(v.Position - middle, v.Normal, v.TexCoord)).ToArray(), indices.ToArray()));
        }
    }

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    private void OnTownWall(Vector2[] line)
    {
        const float half = 0.4f, height = 3.1f;
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector2 way = line[i + 1] - line[i], along = way.Normalized();
            foreach (float sign in new[] { -1f, 1f })
            {
                Vector2 outside = new Vector2(-along.Y, along.X) * sign;
                for (float x = Random(0, 3); x < way.Length; x += Random(1.3f, 3.6f))
                {
                    Vector2 p = line[i] + along * x + outside * half;
                    if (_random.NextSingle() < 0.8f) Ivy(p, outside, Random(2.4f, 5), height * Random(0.65f, 1.05f), Math.Min(x, way.Length - x) + 0.9f);
                    for (int k = _random.Next(0, 4); k > 0; k--) Shrub(p + along * Random(-1.8f, 1.8f) + outside * Random(0.5f, 0.9f));
                }
            }
        }
    }

    // Between the windows, and next to the buttresses
    private void OnChurch(Building church)
    {
        foreach (Side side in TimberHouse.Sides(church.Size))
        {
            bool isLong = side.Length > church.Size.X + 0.1f;
            int bays = Math.Max((int)MathF.Round(side.Length / 4.6f), 1);
            for (int i = 0; i <= bays; i++)
            {
                if (_random.NextSingle() < 0.35f) continue;
                float x = (i / (float)bays - 0.5f) * side.Length, toMiddle = i == 0 ? 1 : i == bays ? -1 : isLong ? (_random.Next(2) * 2 - 1) : 0;
                // nothing in front of the side entrance: on the other side of the buttress
                float door = TimberHouse.SideDoorAt * side.Length;
                bool isAtDoor = side.Normal.X < 0 && MathF.Abs(x - door) < 3;
                if (isAtDoor) toMiddle = MathF.Sign(x - door);
                Climb(church, side, x + toMiddle, toMiddle == 0 ? 2 : 1.1f, Random(3.5f, 8.2f), 0.18f);
                if (_random.NextSingle() >= 0.6f) continue;
                float shrub = isAtDoor ? x + toMiddle * Random(0.8f, 1.2f) : x + Random(-1, 1);
                if (side.Normal.Z > 0 && MathF.Abs(shrub) < 3.1f) shrub = MathF.CopySign(3.1f, shrub);          // next to the steps of the main portal
                Shrub(ToWorld(church, side.At(shrub, 0, 1)));
            }
        }
    }

    // Only on some of the low houses, at a corner: there are no windows
    private void OnHouse(Building building)
    {
        if (building.Kind != BuildingKind.House || building.WallHeight > 4.5f) return;
        foreach (Side side in TimberHouse.Sides(building.Size).Where(side => !TimberHouse.IsFront(building, side)))
        {
            float corner = (side.Length / 2 - 0.85f) * (_random.Next(2) * 2 - 1);
            if (_random.NextSingle() < 0.3f) Climb(building, side, corner, 1.6f, building.WallHeight * Random(0.6f, 0.92f), 0.08f);
            if (_random.NextSingle() < 0.4f) Shrub(ToWorld(building, side.At(corner * Random(0.6f, 1), 0, 0.8f)));
        }
    }

    private static Vector2 ToWorld(Building building, Vector3 local) => building.WorldPosition + Obstacle.Turn(local.Xz, building.Radians);

    private void Climb(Building building, Side side, float x, float width, float height, float outside)
    {
        Vector2 normal = Obstacle.Turn(side.Normal.Xz, building.Radians), p = ToWorld(building, side.At(x, 0, outside));
        // not where another building stands, e.g. between the church and its tower
        if (_obstacles.Any(o => o.Push(p + normal * 0.8f, 0.4f) != Vector2.Zero && o.HalfSize.X > 1.5f)) return;
        Ivy(p, normal, width, height, 100);
    }

    // p: on the surface of the wall. room: so far it may reach to the sides
    private void Ivy(Vector2 p, Vector2 outside, float width, float height, float room)
    {
        var normal = new Vector3(outside.X, 0, outside.Y);
        Vector3 right = Vector3.Cross(Vector3.UnitY, normal), root = new(p.X, _terrain.Height(p) - 0.1f, p.Y);
        float half = MathF.Min(width / 2, room);
        int tendrils = 2 + (int)(width * 2.2f);
        for (int i = 0; i < tendrils; i++)
        {
            float x = Random(-0.85f, 0.85f) * half, top = height * Random(0.5f, 1) * (1 - 0.35f * MathF.Abs(x) / half), lean = Random(-0.12f, 0.12f);
            for (float y = 0; y < top; y += 0.27f)
            {
                Clump(root + right * x + Vector3.UnitY * y, right, normal, 0.42f * (1 - 0.5f * y / top), 0.55f + 0.45f * y / height);
                x = Math.Clamp(x + lean + Random(-0.16f, 0.16f), -half, half);
            }
        }
    }

    private void Clump(Vector3 middle, Vector3 right, Vector3 normal, float radius, float light)
    {
        var square = new Vector2i((int)MathF.Floor(middle.X / GroupSize), (int)MathF.Floor(middle.Z / GroupSize));
        if (!_groups.TryGetValue(square, out var group)) _groups[square] = group = (new(), new());
        int leaves = 5 + (int)(radius * 26);
        for (int i = 0; i < leaves; i++)
        {
            float angle = Random(0, MathF.Tau), away = MathF.Sqrt(_random.NextSingle());
            Vector3 toSide = right * MathF.Cos(angle) * away + Vector3.UnitY * MathF.Sin(angle) * away;
            Vector3 p = middle + toSide * radius + normal * (0.03f + 0.15f * (1 - away * away) * _random.NextSingle());
            // as for the trees, light belongs to the clump and not to the single leaf
            Vector3 shading = (normal + toSide * 0.55f + Vector3.UnitY * 0.2f).Normalized();
            Vector3 facing = (normal + right * Random(-0.5f, 0.5f) + Vector3.UnitY * Random(-0.1f, 0.7f)).Normalized();
            float turn = Random(-0.9f, 0.9f), size = Random(0.09f, 0.14f);
            Vector3 down = (-Vector3.UnitY * MathF.Cos(turn) + right * MathF.Sin(turn)), along = (down - facing * Vector3.Dot(down, facing)).Normalized();
            Vector3 side = Vector3.Cross(facing, along) * size * 0.8f;
            along *= size;
            var shade = new Vector2(1.05f + 0.9f * _random.NextSingle(), light * Random(0.75f, 1));
            uint first = (uint)group.Vertices.Count;
            foreach (Vector3 corner in new[] { p - along, p - along * 0.2f - side, p + along, p - along * 0.2f + side }) group.Vertices.Add(new Vertex(corner, shading, shade));
            group.Indices.AddRange(Vector3.Dot(Vector3.Cross(-side, along), normal) > 0 ? [first, first + 1, first + 2, first, first + 2, first + 3] : [first, first + 2, first + 1, first, first + 3, first + 2]);
        }
    }

    // Not on a way, not on the paving, not in the water and not where something else stands
    private void Shrub(Vector2 p)
    {
        float height = Random(0.6f, 1.25f);
        Terrain.Point point = _terrain.At(p);
        if (point.Way > -1 || point.Market > -0.3f || point.Height < 1.2f || _obstacles.Any(o => o.Push(p, 0.3f * height) != Vector2.Zero)) return;
        _obstacles.Add(new(p, 0.35f * height));
        Shrubs.Add(new Plant(Forest.Bush + _random.Next(2), new Vector3(p.X, point.Height - 0.3f * height, p.Y), 1.3f * height));     // deep in the ground, its stem is not seen
    }
}
