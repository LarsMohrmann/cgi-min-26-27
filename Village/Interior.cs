using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Walls, furniture and lamps that the rooms of all houses share. Everything is in the coordinates of the house, or of the place that
// was chosen with Turned; the front is +z. Heights are measured from the ground, Floor is the floor of the storey that is built now.
internal abstract class Interior
{
    protected static readonly Vector3 Clay = new(0.55f, 0.27f, 0.15f), Linen = new(0.82f, 0.74f, 0.58f), Bread = new(0.56f, 0.31f, 0.12f), Plaster = new(0.86f, 0.74f, 0.58f),
        Red = new(0.45f, 0.10f, 0.08f), Blue = new(0.14f, 0.24f, 0.45f), Brass = new(0.80f, 0.56f, 0.18f);
    protected const float PartitionThickness = 0.2f, DoorHeight = 2.04f;
    private const float DoorHalf = 0.52f;

    private readonly List<Obstacle> _obstacles;     // of the ground floor
    private readonly Paints _paints = new();
    private readonly Random _random = new(4);
    private Matrix4 _place;
    private Vector2 _middle;
    private float _angle;

    protected OpenHouse House { get; }
    protected Shapes Shapes { get; } = new();
    protected float Floor { get; set; } = OpenHouse.Floor;
    protected int Light { get; set; }               // of the room that is furnished now, see Room

    public List<Fire> Fires { get; } = new();

    protected Interior(OpenHouse house, List<Obstacle> obstacles)
    {
        (House, _obstacles, _place) = (house, obstacles, house.ToWorld);
        Shapes.Place = _place;
    }

    public IEnumerable<Part> Finish() => [new Part("Inside", Shapes.Finish(), Vector3.One, Vector3.Zero), .. _paints.Finish("Inside")];

    // What is built by the action stands here
    protected void Turned(float x, float z, float angle, Action build)
    {
        (_middle, _angle) = (new(x, z), angle);
        _place = Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(x, 0, z) * House.ToWorld;
        Shapes.Place = _place;
        build();
        (_middle, _angle, _place) = (Vector2.Zero, 0, House.ToWorld);
        Shapes.Place = _place;
    }

    protected float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    protected Shapes Paint(Vector3 color, Vector3 at, float angle = 0) => _paints.Get(color, Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(at) * _place);

    protected void Box(Trim material, Vector3 center, Vector3 size)
    {
        Shapes.Material = material;
        Shapes.Box(center, size);
    }

    // Between any two points
    protected void Bar(Vector3 from, Vector3 to, float width)
    {
        Vector3 along = (to - from).Normalized(), side = Vector3.Cross(along, MathF.Abs(along.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY).Normalized(), up = Vector3.Cross(side, along);
        Shapes.Place = new Matrix4(new Vector4(along, 0), new Vector4(up, 0), new Vector4(side, 0), new Vector4((from + to) / 2, 1)) * _place;
        Box(Trim.Beam, Vector3.Zero, new((to - from).Length, width, width));
        Shapes.Place = _place;
    }

    // Here nobody can walk
    protected void Block(float x, float z, float width, float depth)
    {
        Vector2 p = _middle + Obstacle.Turn(new Vector2(x, z), _angle);
        Building building = House.Building;
        var obstacle = new Obstacle(building.WorldPosition + Obstacle.Turn(p, building.Radians), 0, new Vector2(width, depth) / 2, building.Radians + _angle);
        (Floor > 1.5f ? House.UpstairsObstacles : _obstacles).Add(obstacle);
    }

    // ---- walls ----

    // Posts at the outer walls of a room: the same ones as outside, so none of them stands in front of a window
    protected void WallPosts(Vector2 outerSize, Room room, float ceiling)
    {
        Shapes.Material = Trim.Beam;
        foreach (Side side in TimberHouse.Sides(outerSize))
            foreach (float x in TimberHouse.PostsAt(side))
            {
                Vector3 p = side.At(x, (Floor + ceiling) / 2, -OpenHouse.TimberWall);
                if (room.Contains(p + side.Right * 0.15f) && room.Contains(p - side.Right * 0.15f))
                    Shapes.Beam(side.At(x, Floor, -OpenHouse.TimberWall), side.At(x, ceiling, -OpenHouse.TimberWall), -side.Normal, 0.22f, 0.06f);
            }
    }

    // An inner wall in the middle of the chosen place. Its front looks to +z, there one sees the doors. opens: this one is a real door,
    // the others are always locked. hinge: -1 = at its left side, 1 = at its right side
    protected void Partition(float length, float ceiling, float[] doors, float? opens = null, float hinge = -1)
    {
        const float front = PartitionThickness / 2;
        void Piece(float left, float right, float bottom)
        {
            Paint(Plaster, Vector3.Zero).Box(new((left + right) / 2, (bottom + ceiling) / 2, 0), new(right - left, ceiling - bottom, PartitionThickness));
            if (bottom == Floor) Block((left + right) / 2, 0, right - left, PartitionThickness);
        }
        void Post(float x, float bottom, float top, float width = 0.2f)
        {
            Shapes.Material = Trim.Beam;
            foreach (float side in new[] { -1f, 1f }) Shapes.Beam(new(x, bottom, side * front), new(x, top, side * front), Vector3.UnitZ * side, width, 0.06f);
        }

        float half = length / 2;
        if (opens is float door)
        {
            Piece(-half, door - DoorHalf, Floor);
            Piece(door + DoorHalf, half, Floor);
            Piece(door - DoorHalf, door + DoorHalf, Floor + DoorHeight);
            Vector2 middle = _middle + Obstacle.Turn(new Vector2(0, front), _angle), right = Obstacle.Turn(Vector2.UnitX, _angle), normal = Obstacle.Turn(Vector2.UnitY, _angle);
            var side = new Side(new(middle.X, 0, middle.Y), new(right.X, 0, right.Y), new(normal.X, 0, normal.Y), length);
            House.Doors.Add(new Door(House.Building, new Opening(side, door, DoorHalf, Floor, Floor + DoorHeight, true), PartitionThickness, hinge));
        }
        else Piece(-half, half, Floor);

        float[] all = opens is float one ? [.. doors, one] : doors;
        foreach (float x in all)
        {
            foreach (float side in new[] { -1f, 1f }) Post(x + side * (DoorHalf + 0.1f), Floor, ceiling);
            Shapes.Material = Trim.Beam;
            foreach (float side in new[] { -1f, 1f })
                Shapes.Beam(new(x - DoorHalf - 0.2f, Floor + DoorHeight + 0.1f, side * front), new(x + DoorHalf + 0.2f, Floor + DoorHeight + 0.1f, side * front), Vector3.UnitZ * side, 0.2f, 0.07f);
            if (x == opens) continue;
            Shapes.Material = Trim.Plank;
            Shapes.Beam(new(x, Floor, front), new(x, Floor + DoorHeight, front), Vector3.UnitZ, 2 * DoorHalf, 0.03f);
            Shapes.Material = Trim.Beam;
            foreach (float y in new[] { 0.35f, 1.5f }) Shapes.Beam(new(x - DoorHalf, Floor + y, front), new(x + DoorHalf, Floor + y, front), Vector3.UnitZ, 0.13f, 0.05f);
        }
        for (float x = -half + 0.1f; x < half; x += (length - 0.2f) / MathF.Max(MathF.Round(length / 1.9f), 1))
            if (all.All(d => MathF.Abs(x - d) > DoorHalf + 0.35f)) Post(x, Floor, ceiling);
    }

    // ---- furniture ----

    // An open fireplace out of stone at a wall; it always burns
    protected void Hearth(float ceiling)
    {
        const float depth = 1.1f, middle = depth / 2;
        Box(Trim.Stone, new(0, Floor + 0.14f, middle + 0.15f), new(2.7f, 0.28f, depth + 0.3f));
        Box(Trim.Stone, new(0, 1.0f, 0.06f), new(2.1f, 1.8f, 0.12f));
        foreach (float side in new[] { -1f, 1f }) Box(Trim.Stone, new(side * 1.1f, 0.9f, middle), new(0.35f, 1.4f, depth));
        Box(Trim.Beam, new(0, 1.68f, middle + 0.05f), new(2.75f, 0.24f, depth + 0.1f));
        Box(Trim.Stone, new(0, (1.8f + ceiling) / 2, middle - 0.1f), new(2.1f, ceiling - 1.8f, depth - 0.2f));
        for (int i = 0; i < 4; i++)
        {
            Shapes.Place = Matrix4.CreateRotationZ(0.15f) * Matrix4.CreateRotationY(0.5f + i * 0.75f) * Matrix4.CreateTranslation(0, Floor + 0.36f + 0.05f * i, middle) * _place;
            Box(Trim.Beam, Vector3.Zero, new(0.95f, 0.14f, 0.14f));
        }
        Shapes.Place = _place;
        AddFire(new(0, Floor + 0.45f, middle), 0.8f, true);
        Block(0, middle + 0.15f, 2.7f, depth + 0.3f);
    }

    protected void AddFire(Vector3 at, float size, bool hasFlames) =>
        Fires.Add(new(Vector3.TransformPosition(at, _place), size, hasFlames, House, House.LightBox(Light)));

    protected void Lamp(Vector3 at, float size, float light)
    {
        Shapes.Place = Matrix4.CreateScale(size) * Matrix4.CreateTranslation(at) * _place;
        Things.Lantern(Shapes, Vector3.Zero);
        Shapes.WindowLight = 0;
        Shapes.Place = _place;
        AddFire(at, light, false);
    }

    protected void Counter(float width)
    {
        Box(Trim.Plank, new(0, Floor + 0.5f, 0), new(width, 1, 0.55f));
        Box(Trim.Beam, new(0, Floor + 1.04f, 0), new(width + 0.15f, 0.1f, 0.8f));
        Block(0, 0, width, 0.7f);
    }

    // Boards with jugs at a wall
    protected void Shelf(float width)
    {
        foreach (float y in new[] { 1.35f, 1.85f })
        {
            Box(Trim.Plank, new(0, Floor + y, 0.17f), new(width, 0.06f, 0.34f));
            for (float x = -width / 2 + 0.2f; x < width / 2 - 0.1f; x += Random(0.24f, 0.42f)) Jug(new(x, Floor + y + 0.03f, 0.2f), Random(0.8f, 1.15f));
        }
    }

    protected void Barrel(Matrix4 place)
    {
        Things.Barrel(Shapes, place * _place);
        Shapes.Place = _place;
    }

    protected void Stool(float x, float z)
    {
        Shapes.Place = Matrix4.CreateRotationY(Random(0, 3)) * Matrix4.CreateTranslation(x, Floor, z) * _place;
        Shapes.Material = Trim.Plank;
        Shapes.Rings(Vector3.Zero, [(0, 0.60f), (0.22f, 0.60f), (0.22f, 0.52f), (0, 0.52f)], 10);
        for (int i = 0; i < 3; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / 3);
            Box(Trim.Beam, new(sin * 0.14f, 0.27f, cos * 0.14f), new(0.07f, 0.54f, 0.07f));
        }
        Shapes.Place = _place;
        Block(x, z, 0.3f, 0.3f);
    }

    // With two benches, and what the guests have left on it
    protected void Table(float x, float z)
    {
        Box(Trim.Plank, new(x, Floor + 0.78f, z), new(2.3f, 0.09f, 0.95f));
        foreach (float side in new[] { -1f, 1f })
        {
            Box(Trim.Beam, new(x + side * 0.85f, Floor + 0.37f, z), new(0.14f, 0.74f, 0.7f));
            Box(Trim.Plank, new(x, Floor + 0.46f, z + side * 0.85f), new(2.1f, 0.08f, 0.34f));
            foreach (float end in new[] { -0.8f, 0.8f }) Box(Trim.Beam, new(x + end, Floor + 0.21f, z + side * 0.85f), new(0.1f, 0.42f, 0.28f));
        }
        Block(x, z, 2.3f, 2.0f);
        float top = Floor + 0.825f;
        for (int i = 0; i < 4; i++) Mug(new(x + Random(0.25f, 0.95f) * (i % 2 == 0 ? 1 : -1), top, z + (i < 2 ? 0.27f : -0.27f)));
        Jug(new(x + 0.3f, top, z + 0.02f), 0.95f);
        if (_random.NextSingle() < 0.7f) Paint(Bread, new(x - 0.45f, top + 0.08f, z), Random(-0.5f, 0.5f)).Ball(Vector3.Zero, new(0.22f, 0.1f, 0.13f));
        Lamp(new(x, top + 0.13f, z), 0.62f, 0.5f);
    }

    protected void Jug(Vector3 at, float size)
    {
        Shapes jug = Paint(_random.NextSingle() < 0.75f ? Clay : Linen, at);
        jug.Place = Matrix4.CreateScale(size) * jug.Place;
        jug.Rings(Vector3.Zero, [(0, 0.24f), (0.05f, 0.26f), (0.07f, 0.30f), (0.05f, 0.23f), (0.11f, 0.14f), (0.10f, 0.05f), (0.07f, 0)], 10);
    }

    protected void Mug(Vector3 at)
    {
        Shapes.Place = Matrix4.CreateTranslation(at) * _place;
        Shapes.Material = Trim.Beam;
        Shapes.Rings(Vector3.Zero, [(0, 0.10f), (0.05f, 0.10f), (0.05f, 0.14f), (0.062f, 0.14f), (0.07f, 0)], 8);
        Shapes.Place = _place;
    }

    // Its head is at the wall (+z)
    protected void Bed(Vector3 blanket)
    {
        Box(Trim.Beam, new(0, Floor + 0.28f, 0), new(1.25f, 0.2f, 2.15f));
        foreach (float x in new[] { -0.6f, 0.6f })
        {
            Box(Trim.Beam, new(x, Floor + 0.6f, 1.05f), new(0.12f, 1.2f, 0.12f));
            Box(Trim.Beam, new(x, Floor + 0.4f, -1.05f), new(0.12f, 0.8f, 0.12f));
        }
        Box(Trim.Plank, new(0, Floor + 0.75f, 1.05f), new(1.15f, 0.65f, 0.07f));
        Box(Trim.Plank, new(0, Floor + 0.52f, -1.05f), new(1.15f, 0.4f, 0.07f));
        Paint(Linen, Vector3.Zero).Box(new(0, Floor + 0.46f, 0), new(1.1f, 0.2f, 2.0f));
        Paint(Linen, new(0, Floor + 0.62f, 0.72f)).Ball(Vector3.Zero, new(0.44f, 0.11f, 0.24f));
        Paint(blanket, Vector3.Zero).Box(new(0, Floor + 0.49f, -0.3f), new(1.18f, 0.24f, 1.42f));
        Paint(Linen, Vector3.Zero).Box(new(0, Floor + 0.50f, 0.36f), new(1.19f, 0.25f, 0.2f));       // the sheet, folded back
        Block(0, 0, 1.3f, 2.2f);
    }

    protected void Chest()
    {
        Box(Trim.Plank, new(0, Floor + 0.24f, 0), new(1.05f, 0.48f, 0.55f));
        Box(Trim.Plank, new(0, Floor + 0.53f, 0), new(1.09f, 0.1f, 0.6f));
        foreach (float x in new[] { -0.38f, 0.38f }) Box(Trim.Beam, new(x, Floor + 0.3f, 0), new(0.08f, 0.58f, 0.62f));
        Paint(Brass, Vector3.Zero).Box(new(0, Floor + 0.42f, -0.29f), new(0.12f, 0.14f, 0.05f));
        Block(0, 0, 1.1f, 0.62f);
    }

    protected void Wardrobe()
    {
        Box(Trim.Plank, new(0, Floor + 1.0f, 0), new(1.4f, 1.9f, 0.55f));
        foreach (float x in new[] { -0.7f, 0, 0.7f }) Box(Trim.Beam, new(x, Floor + 1.0f, 0.01f), new(x == 0 ? 0.05f : 0.1f, 1.94f, 0.6f));
        foreach (float y in new[] { 0.06f, 1.98f }) Box(Trim.Beam, new(0, Floor + y, 0.01f), new(1.54f, 0.12f, 0.64f));
        foreach (float x in new[] { -0.1f, 0.1f }) Paint(Brass, Vector3.Zero).Box(new(x, Floor + 1.0f, 0.3f), new(0.05f, 0.12f, 0.05f));
        Block(0, 0, 1.5f, 0.6f);
    }
}
