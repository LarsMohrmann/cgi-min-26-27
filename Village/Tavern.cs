using Landscape;
using OpenTK.Mathematics;

namespace Village;

// What stands in the taproom of the tavern. All places in the coordinates of the house: the door is in its front wall (+z).
internal sealed class Tavern
{
    private const float Floor = Room.Floor, BackWall = -3.8f;     // behind it is the kitchen, one cannot go there

    private static readonly Vector3 Clay = new(0.55f, 0.27f, 0.15f), Linen = new(0.82f, 0.74f, 0.58f), Bread = new(0.56f, 0.31f, 0.12f), Plaster = new(0.86f, 0.74f, 0.58f);

    private readonly Room _room;
    private readonly Action<Vector2, Vector2> _addObstacle;       // middle and size
    private readonly Shapes _shapes = new();
    private readonly Paints _paints = new();
    private readonly Random _random = new(4);

    public List<Fire> Fires { get; } = new();

    public Tavern(Room room, Action<Vector2, Vector2> addObstacle)
    {
        (_room, _addObstacle) = (room, addObstacle);
        _shapes.Place = room.ToWorld;
        Frame();
        Hearth(-3.7f);
        Counter();
        foreach ((float x, float z) in new[] { (-4.6f, 1.3f), (-4.6f, 5.3f), (4.6f, 1.9f), (4.6f, 5.6f) }) Table(x, z);
        // two lanterns below the beams
        foreach (float x in new[] { -2.6f, 2.6f }) Lamp(new(x, 1.93f, 2.5f), 1, 0.9f);
    }

    public IEnumerable<Part> Finish() => [new Part("Tavern, inside", _shapes.Finish(), Vector3.One, Vector3.Zero), .. _paints.Finish("Tavern, things")];

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    private Shapes Paint(Vector3 color, Vector3 at, float angle = 0) => _paints.Get(color, Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(at) * _room.ToWorld);

    private void Box(Trim material, Vector3 center, Vector3 size)
    {
        _shapes.Material = material;
        _shapes.Box(center, size);
    }

    // Ceiling, posts and the wall to the kitchen
    private void Frame()
    {
        Vector2 size = _room.InnerSize;
        float ceiling = _room.Ceiling, joists = ceiling - 0.13f, beams = ceiling - 0.35f;
        Box(Trim.Plank, new(0, ceiling - 0.02f, 0), new(size.X, 0.04f, size.Y));
        for (float z = BackWall + 0.6f; z < size.Y / 2; z += 1.15f) Box(Trim.Beam, new(0, joists, z), new(size.X, 0.18f, 0.18f));
        foreach (float x in new[] { -2.6f, 2.6f })
        {
            Box(Trim.Beam, new(x, beams, (BackWall + size.Y / 2) / 2), new(0.28f, 0.27f, size.Y / 2 - BackWall));
            foreach (float z in new[] { 0.1f, 4.6f })
            {
                Box(Trim.Beam, new(x, (Floor + beams) / 2, z), new(0.26f, beams - Floor, 0.26f));
                _addObstacle(new(x, z), new(0.26f));
                foreach (float side in new[] { -1f, 1f })
                {
                    _shapes.Place = Matrix4.CreateRotationX(side * 0.8f) * Matrix4.CreateTranslation(x, beams - 0.4f, z + side * 0.35f) * _room.ToWorld;
                    Box(Trim.Beam, Vector3.Zero, new(0.16f, 0.95f, 0.16f));
                    _shapes.Place = _room.ToWorld;
                }
            }
        }
        // posts at the walls
        foreach (Side side in TimberHouse.Sides(size))
            for (float x = -side.Length / 2; x <= side.Length / 2 + 0.01f; x += side.Length / MathF.Round(side.Length / 1.85f))
            {
                _shapes.Material = Trim.Beam;
                _shapes.Beam(side.At(x, Floor), side.At(x, ceiling), -side.Normal, 0.22f, 0.06f);
            }

        Paint(Plaster, Vector3.Zero).Box(new(0, (Floor + ceiling) / 2, BackWall - 0.1f), new(size.X, ceiling - Floor, 0.2f));
        _addObstacle(new(0, BackWall - 0.1f), new(size.X, 0.2f));
        _shapes.Material = Trim.Beam;
        foreach (float x in new[] { -6.8f, -5.4f, -2, 0.35f, 1.65f, 3.4f, 5.2f, 6.8f }) _shapes.Beam(new(x, Floor, BackWall), new(x, ceiling, BackWall), Vector3.UnitZ, 0.24f, 0.07f);
        _shapes.Beam(new(0.35f, 2.15f, BackWall), new(1.65f, 2.15f, BackWall), Vector3.UnitZ, 0.22f, 0.08f);
        _shapes.Material = Trim.Plank;
        _shapes.Beam(new(1, Floor, BackWall), new(1, 2.05f, BackWall), Vector3.UnitZ, 1.1f, 0.05f);
    }

    // An open fireplace out of stone; it always burns
    private void Hearth(float x)
    {
        const float depth = 1.1f, middle = BackWall + depth / 2;
        Box(Trim.Stone, new(x, Floor + 0.14f, middle + 0.15f), new(2.7f, 0.28f, depth + 0.3f));
        Box(Trim.Stone, new(x, 1.0f, BackWall + 0.06f), new(2.1f, 1.8f, 0.12f));
        foreach (float side in new[] { -1f, 1f }) Box(Trim.Stone, new(x + side * 1.1f, 0.9f, middle), new(0.35f, 1.4f, depth));
        Box(Trim.Beam, new(x, 1.68f, middle + 0.05f), new(2.75f, 0.24f, depth + 0.1f));
        Box(Trim.Stone, new(x, (1.8f + _room.Ceiling) / 2, middle - 0.1f), new(2.1f, _room.Ceiling - 1.8f, depth - 0.2f));
        for (int i = 0; i < 4; i++)
        {
            _shapes.Place = Matrix4.CreateRotationZ(0.15f) * Matrix4.CreateRotationY(0.5f + i * 0.75f) * Matrix4.CreateTranslation(x, Floor + 0.36f + 0.05f * i, middle) * _room.ToWorld;
            Box(Trim.Beam, Vector3.Zero, new(0.95f, 0.14f, 0.14f));
        }
        _shapes.Place = _room.ToWorld;
        Fires.Add(new(Vector3.TransformPosition(new(x, Floor + 0.45f, middle), _room.ToWorld), 0.8f, true, IsInside: true));
        _addObstacle(new(x, middle + 0.15f), new(2.7f, depth + 0.3f));
    }

    private void Counter()
    {
        const float x = 4.45f, z = -1.75f, width = 4.9f;
        Box(Trim.Plank, new(x, Floor + 0.5f, z), new(width, 1, 0.55f));
        Box(Trim.Beam, new(x, Floor + 1.04f, z), new(width + 0.15f, 0.1f, 0.8f));
        _addObstacle(new(x, z), new(width, 0.7f));
        // behind it a shelf, and barrels on their side
        foreach (float y in new[] { 1.45f, 1.95f })
        {
            Box(Trim.Plank, new(x, y, BackWall + 0.2f), new(4.2f, 0.06f, 0.34f));
            for (float at = x - 1.9f; at < x + 2; at += Random(0.24f, 0.42f)) Jug(new(at, y + 0.03f, BackWall + 0.2f), Random(0.8f, 1.15f));
        }
        for (int i = 0; i < 4; i++)
            Things.Barrel(_shapes, Matrix4.CreateScale(0.92f) * Matrix4.CreateTranslation(0, -0.45f, 0) * Matrix4.CreateRotationX(MathF.PI / 2) * Matrix4.CreateTranslation(x - 1.65f + i * 1.0f, Floor + 0.42f, BackWall + 0.5f) * _room.ToWorld);
        _shapes.Place = _room.ToWorld;
        _addObstacle(new(x, BackWall + 0.5f), new(4.2f, 1));
        for (int i = 0; i < 6; i++) Jug(new(x - 2 + i * 0.75f + Random(-0.15f, 0.15f), Floor + 1.09f, z + Random(-0.2f, 0.2f)), Random(0.7f, 1));
        for (int i = 0; i < 3; i++) Stool(new(x - 1.6f + i * 1.5f, Floor, z + 0.95f));
    }

    private void Stool(Vector3 at)
    {
        _shapes.Place = Matrix4.CreateRotationY(Random(0, 3)) * Matrix4.CreateTranslation(at) * _room.ToWorld;
        _shapes.Material = Trim.Plank;
        _shapes.Rings(Vector3.Zero, [(0, 0.66f), (0.22f, 0.66f), (0.22f, 0.58f), (0, 0.58f)], 10);
        for (int i = 0; i < 3; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / 3);
            Box(Trim.Beam, new(sin * 0.14f, 0.3f, cos * 0.14f), new(0.07f, 0.6f, 0.07f));
        }
        _shapes.Place = _room.ToWorld;
        _addObstacle(at.Xz, new(0.3f));
    }

    // With two benches, and what the guests have left on it
    private void Table(float x, float z)
    {
        Box(Trim.Plank, new(x, Floor + 0.78f, z), new(2.3f, 0.09f, 0.95f));
        foreach (float side in new[] { -1f, 1f })
        {
            Box(Trim.Beam, new(x + side * 0.85f, Floor + 0.37f, z), new(0.14f, 0.74f, 0.7f));
            Box(Trim.Plank, new(x, Floor + 0.46f, z + side * 0.85f), new(2.1f, 0.08f, 0.34f));
            foreach (float end in new[] { -0.8f, 0.8f }) Box(Trim.Beam, new(x + end, Floor + 0.21f, z + side * 0.85f), new(0.1f, 0.42f, 0.28f));
        }
        _addObstacle(new(x, z), new(2.3f, 2.0f));
        float top = Floor + 0.825f;
        for (int i = 0; i < 4; i++) Mug(new(x + Random(0.25f, 0.95f) * (i % 2 == 0 ? 1 : -1), top, z + (i < 2 ? 0.27f : -0.27f)));
        Jug(new(x + 0.3f, top, z + 0.02f), 0.95f);
        if (_random.NextSingle() < 0.7f) Paint(Bread, new(x - 0.45f, top + 0.08f, z), Random(-0.5f, 0.5f)).Ball(Vector3.Zero, new(0.22f, 0.1f, 0.13f));
        Lamp(new(x, top + 0.13f, z), 0.62f, 0.5f);
    }

    private void Jug(Vector3 at, float size)
    {
        Shapes jug = Paint(_random.NextSingle() < 0.75f ? Clay : Linen, at);
        jug.Place = Matrix4.CreateScale(size) * jug.Place;
        jug.Rings(Vector3.Zero, [(0, 0.24f), (0.05f, 0.26f), (0.07f, 0.30f), (0.05f, 0.23f), (0.11f, 0.14f), (0.10f, 0.05f), (0.07f, 0)], 10);
    }

    private void Mug(Vector3 at)
    {
        _shapes.Place = Matrix4.CreateTranslation(at) * _room.ToWorld;
        _shapes.Material = Trim.Beam;
        _shapes.Rings(Vector3.Zero, [(0, 0.10f), (0.05f, 0.10f), (0.05f, 0.14f), (0.062f, 0.14f), (0.07f, 0)], 8);
        _shapes.Place = _room.ToWorld;
    }

    private void Lamp(Vector3 at, float size, float light)
    {
        _shapes.Place = Matrix4.CreateScale(size) * Matrix4.CreateTranslation(at) * _room.ToWorld;
        Things.Lantern(_shapes, Vector3.Zero);
        _shapes.WindowLight = 0;
        _shapes.Place = _room.ToWorld;
        Fires.Add(new(Vector3.TransformPosition(at, _room.ToWorld), light, false, IsInside: true));
    }
}
