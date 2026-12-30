using Landscape;
using OpenTK.Mathematics;

namespace Village;

// A light outside of the houses: a lantern, or an open fire with flames
internal readonly record struct Fire(Vector3 Position, float Size, bool HasFlames);

// Small things that people leave next to their houses: barrels, crates, firewood, benches, a cart; and what burns at night. They are a
// little larger than in reality, as everything here. All of them are one mesh, so they cost a single draw call.
internal sealed class Things
{
    private readonly Terrain _terrain;
    private readonly List<Obstacle> _obstacles;
    private readonly Shapes _shapes = new();
    private readonly Random _random = new(3);       // the same places at every start
    private Matrix4 _place;                         // of the thing that is built now

    public List<Fire> Fires { get; } = new();

    public Things(Terrain terrain, List<Obstacle> obstacles)
    {
        (_terrain, _obstacles) = (terrain, obstacles);
        foreach (Building building in Layout.Buildings) AtHouse(building);
        foreach ((Thing thing, Vector2 position, float angle) in Layout.Things) Add(thing, Layout.ToWorld(position), MathHelper.DegreesToRadians(angle));
        Torch(Layout.Walls[0][^1]);
        Torch(Layout.Walls[1][0]);
        JettyLantern();
        MillLantern(Layout.Buildings.Single(b => b.Name == "Mill"));
    }

    public Part Finish() => new("Things", _shapes.Finish(), Vector3.One, Vector3.Zero);

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    // Next to the door there are barrels or a bench, at the other walls firewood below the roof
    private void AtHouse(Building building)
    {
        if (building.Kind == BuildingKind.Church) return;
        foreach (Side side in TimberHouse.Sides(building.Size))
        {
            void Put(Thing thing, float x)
            {
                float depth = thing is Thing.Barrels or Thing.Crates ? 0.62f : 0.5f;
                Vector3 local = side.At(x, 0, depth);
                float angle = building.Radians + MathF.Atan2(side.Normal.X, side.Normal.Z);
                Add(thing, building.WorldPosition + Obstacle.Turn(local.Xz, building.Radians), angle);
            }

            float half = side.Length / 2, chance = _random.NextSingle();
            if (building.Kind != BuildingKind.House)
            {
                if (chance < 0.5f) Put(chance < 0.25f ? Thing.Barrels : Thing.Crates, Random(-0.6f, 0.6f) * half);
            }
            else if (TimberHouse.IsFront(building, side))
            {
                float door = TimberHouse.DoorAt(side);
                if (building.HasSign) Put(Thing.Barrels, door - 3.4f);
                if (building.HasSign || chance < 0.5f) Put(Thing.Bench, door + 2.9f);
                else if (chance < 0.85f) Put(Thing.Barrels, door + 2.6f);
            }
            else if (chance < 0.35f) Put(Thing.Firewood, Random(-0.4f, 0.4f) * half);
            else if (chance < 0.55f) Put(Thing.Barrels, Random(-0.6f, 0.6f) * half);
            else if (chance < 0.65f) Put(Thing.Crates, Random(-0.6f, 0.6f) * half);
        }
    }

    // Half width and half depth of the place it needs
    private static Vector2 Room(Thing thing) => thing switch
    {
        Thing.Barrels => new(0.95f, 0.5f), Thing.Crates => new(0.85f, 0.5f), Thing.Firewood => new(1.1f, 0.42f), Thing.Bench => new(0.9f, 0.25f), Thing.Cart => new(0.95f, 2.0f), _ => new(0.45f)
    };

    // Where something else stands already, or in the water, nothing is added
    private void Add(Thing thing, Vector2 p, float angle)
    {
        Vector2 room = Room(thing);
        float height = _terrain.Height(p);
        bool isFree = height > 1.2f && new[] { -1f, 0, 1f }.All(k => _obstacles.All(o => o.Push(p + Obstacle.Turn(new(k * (room.X - room.Y), 0), angle), MathF.Min(room.X, room.Y) - 0.05f) == Vector2.Zero));
        if (!isFree) return;
        _obstacles.Add(new(p, 0, room, angle));
        _place = Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(p.X, height - 0.04f, p.Y);
        _shapes.Place = _place;
        switch (thing)
        {
            case Thing.Barrels:
                Barrel(new(-0.45f, 0, 0), Random(0.95f, 1.1f));
                if (_random.NextSingle() < 0.7f) Barrel(new(0.42f, 0, 0.04f), Random(0.8f, 1));
                break;
            case Thing.Crates:
                Crate(new(-0.35f, 0, 0), 0.85f, 0.06f);
                Crate(new(0.45f, 0, 0.08f), 0.62f, -0.2f);
                if (_random.NextSingle() < 0.6f) Crate(new(-0.32f, 0.85f, -0.02f), 0.55f, 0.35f);
                break;
            case Thing.Firewood: Firewood(); break;
            case Thing.Bench:
                _shapes.Material = Trim.Plank;
                _shapes.Box(new(0, 0.5f, 0), new(1.8f, 0.1f, 0.42f));
                _shapes.Material = Trim.Beam;
                foreach (float x in new[] { -0.7f, 0.7f }) _shapes.Box(new(x, 0.22f, 0), new(0.12f, 0.5f, 0.34f));
                break;
            case Thing.Cart: Cart(); break;
            case Thing.FireBasket:
                FireBasket();
                Fires.Add(new(new(p.X, height + 0.85f, p.Y), 1, true));
                break;
        }
    }

    private void Barrel(Vector3 at, float size)
    {
        _shapes.Place = Matrix4.CreateScale(size) * Matrix4.CreateRotationY(Random(0, 6)) * Matrix4.CreateTranslation(at) * _place;
        _shapes.Material = Trim.Plank;
        _shapes.Rings(Vector3.Zero, [(0, 0.94f), (0.27f, 0.94f), (0.27f, 1), (0.32f, 1), (0.40f, 0.66f), (0.40f, 0.34f), (0.31f, 0)], 10);
        _shapes.Material = Trim.Beam;
        _shapes.Rings(Vector3.Zero, [(0.35f, 0.87f), (0.375f, 0.87f), (0.40f, 0.76f), (0.36f, 0.76f)], 10);
        _shapes.Rings(Vector3.Zero, [(0.35f, 0.25f), (0.40f, 0.25f), (0.375f, 0.13f), (0.33f, 0.13f)], 10);
    }

    private void Crate(Vector3 at, float size, float angle)
    {
        _shapes.Place = Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(at) * _place;
        _shapes.Material = Trim.Plank;
        _shapes.Box(new(0, size / 2, 0), new(size * 0.94f));
        _shapes.Material = Trim.Beam;
        float edge = size * 0.13f, half = (size - edge) / 2;
        foreach (float x in new[] { -half, half })
        {
            foreach (float z in new[] { -half, half }) _shapes.Box(new(x, size / 2, z), new(edge, size, edge));
            foreach (float y in new[] { edge / 2, size - edge / 2 })
            {
                _shapes.Box(new(x, y, 0), new(edge, edge, size - 2 * edge));
                _shapes.Box(new(0, y, x), new(size - 2 * edge, edge, edge));
            }
        }
    }

    // Split logs in rows, one sees their ends
    private void Firewood()
    {
        const float radius = 0.13f, length = 0.75f;
        for (int row = 0; row < 5; row++)
            for (int i = 0; i < 8 - row % 2; i++)
            {
                var at = new Vector3((i - 3.5f + 0.5f * (row % 2)) * 2 * radius, radius + row * radius * 1.75f, Random(-0.04f, 0.04f));
                _shapes.Place = Matrix4.CreateRotationY(Random(0, 6)) * Matrix4.CreateRotationX(MathF.PI / 2) * Matrix4.CreateTranslation(at) * _place;
                _shapes.Material = Trim.Plank;
                _shapes.Rings(Vector3.Zero, [(0, length / 2), (radius * Random(0.85f, 1.05f), length / 2)], 6);
                _shapes.Material = Trim.Beam;
                _shapes.Rings(Vector3.Zero, [(radius, length / 2), (radius, -length / 2)], 6);
            }
        _shapes.Place = _place;
        foreach (float x in new[] { -1.08f, 1.08f }) _shapes.Box(new(x, 0.65f, 0), new(0.1f, 1.35f, 0.12f));
    }

    // With two wheels; its shafts lie on the ground
    private void Cart()
    {
        Matrix4 tilted = Matrix4.CreateRotationX(0.16f) * Matrix4.CreateTranslation(0, 0.72f, -0.5f) * _place;
        _shapes.Place = tilted;
        _shapes.Material = Trim.Plank;
        _shapes.Box(new(0, 0.05f, 0), new(1.3f, 0.1f, 2.3f));
        foreach (float x in new[] { -0.65f, 0.65f }) _shapes.Box(new(x, 0.3f, 0), new(0.08f, 0.5f, 2.3f));
        _shapes.Box(new(0, 0.3f, -1.12f), new(1.3f, 0.5f, 0.08f));
        _shapes.Material = Trim.Beam;
        foreach (float x in new[] { -0.45f, 0.45f }) _shapes.Box(new(x, -0.05f, 1.6f), new(0.1f, 0.1f, 2.0f));
        foreach (float x in new[] { -0.85f, 0.85f })
        {
            Matrix4 wheel = Matrix4.CreateRotationY(MathF.PI / 2) * Matrix4.CreateTranslation(x, 0.68f, -0.5f) * _place;
            Wheel(_shapes, wheel, 0.68f, 0.12f, 0.14f, 10, 6);
        }
        _shapes.Place = _place;
        _shapes.Box(new(0, 0.68f, -0.5f), new(1.7f, 0.12f, 0.12f));
    }

    // A wheel around the z axis: a rim out of straight pieces, and spokes
    public static void Wheel(Shapes shapes, Matrix4 place, float radius, float width, float rim, int pieces, int spokes)
    {
        shapes.Material = Trim.Beam;
        float length = 2 * radius * MathF.Tan(MathF.PI / pieces);
        for (int i = 0; i < pieces; i++)
        {
            shapes.Place = Matrix4.CreateRotationZ(i * MathF.Tau / pieces) * place;
            shapes.Box(new(0, radius - rim / 2, 0), new(length, rim, width));
        }
        for (int i = 0; i < spokes; i++)
        {
            shapes.Place = Matrix4.CreateRotationZ((i + 0.5f) * MathF.Tau / spokes) * place;
            shapes.Box(new(0, (radius - rim) / 2, 0), new(rim * 0.8f, radius - rim, width * 0.7f));
        }
    }

    // ---- light ----

    // A box with windows on all sides and a small roof. at: its middle
    public static void Lantern(Shapes shapes, Vector3 at)
    {
        const float half = 0.15f, height = 0.38f;
        Matrix4 place = shapes.Place;
        shapes.Place = Matrix4.CreateTranslation(at) * place;
        shapes.Material = Trim.Glass;
        shapes.WindowLight = Shapes.LanternLight;
        foreach (Vector3 normal in new Vector3[] { new(0, 0, 1), new(0, 0, -1), new(1, 0, 0), new(-1, 0, 0) })
        {
            Vector3 right = Vector3.Cross(Vector3.UnitY, normal) * half, middle = normal * half, up = new(0, height / 2, 0);
            shapes.Quad(middle - right - up, middle + right - up, middle + right + up, middle - right + up, normal);
        }
        shapes.Material = Trim.Beam;
        foreach (float x in new[] { -half, half })
            foreach (float z in new[] { -half, half }) shapes.Box(new(x, 0, z), new(0.06f, height, 0.06f));
        shapes.Box(new(0, -height / 2, 0), new(2 * half + 0.1f, 0.06f, 2 * half + 0.1f));
        shapes.PointedRoof(new(2 * half), height / 2, 0.2f, 0.08f);
        shapes.Place = place;
    }

    // An iron basket on three legs, full of wood
    private void FireBasket()
    {
        _shapes.Material = Trim.Beam;
        for (int i = 0; i < 6; i++)
        {
            _shapes.Place = Matrix4.CreateRotationX(-0.18f) * Matrix4.CreateTranslation(0, 0, 0.30f) * Matrix4.CreateRotationY(i * MathF.Tau / 6) * _place;
            _shapes.Box(new(0, 0.55f, 0), new(0.07f, i % 2 == 0 ? 1.15f : 0.6f, 0.07f));
        }
        _shapes.Place = _place;
        foreach (float y in new[] { 0.45f, 0.95f })
        {
            float radius = 0.24f + 0.18f * y;
            _shapes.Rings(Vector3.Zero, [(radius - 0.05f, y + 0.08f), (radius, y + 0.08f), (radius, y), (radius - 0.05f, y), (radius - 0.05f, y + 0.08f)], 12);
        }
        _shapes.Material = Trim.Plank;
        for (int i = 0; i < 5; i++)
        {
            _shapes.Place = Matrix4.CreateRotationZ(0.3f) * Matrix4.CreateRotationY(i * 2.4f) * Matrix4.CreateTranslation(0, 0.6f + 0.06f * i, 0) * _place;
            _shapes.Box(Vector3.Zero, new(0.62f, 0.13f, 0.13f));
        }
    }

    // On the pillars of the gate, on the side of the village
    private void Torch(Vector2 plan)
    {
        Vector2 pillar = Layout.GateToWorld(plan);
        Vector2 p = pillar + new Vector2(0, -0.92f);
        float height = _terrain.Height(pillar) + 2.3f;
        _shapes.Place = Matrix4.CreateRotationX(-0.35f) * Matrix4.CreateTranslation(p.X, height, p.Y);
        _shapes.Material = Trim.Beam;
        _shapes.Box(new(0, -0.35f, 0), new(0.1f, 0.9f, 0.1f));
        _shapes.Rings(Vector3.Zero, [(0.10f, 0.16f), (0.14f, 0.16f), (0.09f, -0.12f)], 8);
        Fires.Add(new(new(p.X, height + 0.08f, p.Y - 0.03f), 0.55f, true));
    }

    // Next to the wheel, so that one sees it turning at night
    private void MillLantern(Building mill)
    {
        var at = new Vector3(5.4f, 2.0f, mill.Size.Y / 2 + 0.8f);
        Vector2 p = mill.WorldPosition + Obstacle.Turn(at.Xz, mill.Radians);
        _shapes.Place = Matrix4.CreateRotationY(mill.Radians) * Matrix4.CreateTranslation(mill.WorldPosition.X, Buildings.GroundHeight, mill.WorldPosition.Y);
        _shapes.Material = Trim.Beam;
        _shapes.Box(at + new Vector3(0, 0.43f, -0.35f), new(0.12f, 0.12f, 1.0f));
        Lantern(_shapes, at);
        Fires.Add(new(new(p.X, Buildings.GroundHeight + at.Y, p.Y), 1.6f, false));
    }

    private void JettyLantern()
    {
        Building jetty = Layout.Jetty;
        Vector2 p = jetty.WorldPosition + Obstacle.Turn(new Vector2(jetty.Size.X / 2 - 0.1f, -jetty.Size.Y / 2 + 0.4f), jetty.Radians);
        _shapes.Place = Matrix4.CreateTranslation(p.X, Layout.JettyHeight, p.Y);
        _shapes.Material = Trim.Beam;
        _shapes.Box(new(0, 0.9f, 0), new(0.16f, 3.4f, 0.16f));
        _shapes.Box(new(-0.25f, 2.45f, 0), new(0.7f, 0.1f, 0.1f));
        Lantern(_shapes, new(-0.45f, 2.02f, 0));
        Fires.Add(new(new(p.X - 0.45f, Layout.JettyHeight + 2.02f, p.Y), 1, false));
        _obstacles.Add(new(p, 0.1f));
    }
}
