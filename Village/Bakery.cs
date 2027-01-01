using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The house of the baker: the shop with its counter and the oven, to the left of it a corridor, and at its end the room of the
// daughter. The door is in the front wall (+z).
internal sealed class Bakery : Interior
{
    private const float Ceiling = 2.6f;
    private const float ShopWall = 3.2f;                                // z: behind it is the bakehouse, one cannot go there
    private const float CorridorEast = -4.1f;                           // x
    private const float DaughterSouth = -4.2f, DaughterEast = -0.9f;    // her room
    private const float DaughterDoor = -4.95f;
    private const float ShopWindow = 3.54f, WindowSill = 1.0f, WindowTop = 2.25f;      // to the right of the door

    private static readonly Vector3 Crust = new(0.50f, 0.30f, 0.12f), Golden = new(0.64f, 0.43f, 0.20f), Dough = new(0.88f, 0.80f, 0.64f), Rose = new(0.70f, 0.34f, 0.34f), Green = new(0.26f, 0.40f, 0.14f), Yellow = new(0.86f, 0.62f, 0.16f);

    public static Room[] Rooms(Building building)
    {
        const float a = 0.01f;
        Vector2 size = building.Size / 2 - new Vector2(a);
        return
        [
            new(new(-size.X, 0, ShopWall - a), new(size.X, Ceiling, size.Y), 0),
            // the corridor is open to the shop. It reaches into the wall of the room behind it, so the closed door has its light
            new(new(-size.X, 0, DaughterSouth + a), new(CorridorEast + a, Ceiling, ShopWall), 0),
            new(new(-size.X, 0, -size.Y), new(DaughterEast + a, Ceiling, DaughterSouth + a), 1)
        ];
    }

    private readonly Vector2 _half;         // of the inner size

    public Bakery(OpenHouse house, List<Obstacle> obstacles) : base(house, obstacles)
    {
        _half = house.Building.Size / 2 - new Vector2(house.WallThickness);
        Walls();
        Shop();
        Corridor();
        Light = 1;
        DaughterRoom();
        Block(ShopWindow, house.Building.Size.Y / 2 + 0.35f, 1.6f, 0.6f);       // the board outside, see Front
    }

    private void Walls()
    {
        const float t = PartitionThickness / 2;
        Box(Trim.Plank, new(0, Ceiling - 0.02f, 0), new(2 * _half.X, 0.04f, 2 * _half.Y));
        for (float z = -_half.Y + 0.55f; z < _half.Y; z += 1.15f) Box(Trim.Beam, new(0, Ceiling - 0.12f, z), new(2 * _half.X, 0.18f, 0.18f));
        foreach (Room room in House.Rooms) WallPosts(House.Building.Size, room, Ceiling);

        Turned((CorridorEast + _half.X) / 2, ShopWall - t, 0, () => Partition(_half.X - CorridorEast, Ceiling, [-4.0f]));
        Turned(CorridorEast + t, (ShopWall + DaughterSouth) / 2, -MathF.PI / 2, () => Partition(ShopWall - DaughterSouth - 2 * PartitionThickness, Ceiling, [1.2f]));
        float middle = (DaughterEast - _half.X) / 2;
        // its door swings to the right, on the left is the wall
        Turned(middle, DaughterSouth + t, 0, () => Partition(DaughterEast + _half.X, Ceiling, [], opens: DaughterDoor - middle, hinge: 1));
        Turned(DaughterEast + t, (DaughterSouth - _half.Y) / 2, -MathF.PI / 2, () => Partition(DaughterSouth + _half.Y, Ceiling, []));
        // where the corridor begins
        Box(Trim.Beam, new((CorridorEast - _half.X) / 2, Ceiling - 0.24f, ShopWall - t), new(CorridorEast + _half.X, 0.3f, 0.24f));
    }

    // ---- shop ----

    private void Shop()
    {
        Turned(0.5f, 5.6f, 0, () =>
        {
            Counter(4.6f);
            float top = Floor + 1.09f;
            for (int i = 0; i < 8; i++) Loaf(new(-2.05f + i % 4 * 0.42f, top, i < 4 ? 0.17f : -0.17f), i % 2 == 0);
            Basket(new(-0.1f, top, 0), 0.3f, 9);
            for (int i = 0; i < 3; i++) Pretzel(Paint(Crust, new(0.55f + i * 0.34f, top + 0.03f, 0.06f), Random(-0.3f, 0.3f)), Matrix4.CreateScale(0.42f) * Matrix4.CreateRotationX(-MathF.PI / 2));
            Scales(new(1.75f, top, 0));       // the end of the counter is free: there Elsbeth leans on it
        });
        // behind the counter
        Turned(0.3f, ShopWall, 0, () => BreadShelf(4.6f));
        Turned(4.45f, ShopWall, 0, Oven);
        Turned(_half.X - 0.45f, 7.0f, -MathF.PI / 2, KneadingTable);
        foreach ((float x, float z, float size) in new[] { (5.35f, 8.25f, 0.95f), (4.7f, 8.35f, 0.8f) }) FlourSack(x, z, size);
        // for those who wait
        Turned(-_half.X + 0.3f, 6.0f, MathF.PI / 2, () =>
        {
            Box(Trim.Plank, new(0, Floor + 0.46f, 0), new(1.8f, 0.08f, 0.42f));
            foreach (float x in new[] { -0.7f, 0.7f }) Box(Trim.Beam, new(x, Floor + 0.21f, 0), new(0.12f, 0.42f, 0.34f));
            Basket(new(0.5f, Floor + 0.5f, 0), 0.2f, 0);
            Block(0, 0, 1.8f, 0.45f);
        });
        Lamp(new(0.4f, 2.08f, 6.9f), 0.9f, 1.1f);
        Lamp(new(-0.6f, 2.08f, 4.5f), 0.8f, 0.8f);
        Lamp(new(-4.2f, 2.08f, 5.4f), 0.8f, 0.9f);
    }

    private void Loaf(Vector3 at, bool isRound)
    {
        Shapes bread = Paint(Random(0, 1) < 0.6f ? Golden : Crust, at, isRound ? 0 : Random(-0.15f, 0.15f));
        if (isRound) bread.Ball(new(0, 0.09f, 0), new(0.17f, 0.12f, 0.16f));
        else bread.Ball(new(0, 0.08f, 0), new(0.2f, 0.1f, 0.12f));
    }

    private void Basket(Vector3 at, float radius, int rolls)
    {
        Shapes.Material = Trim.Plank;
        Shapes.Rings(at, [(radius * 0.88f, 0.05f), (radius * 0.92f, 0.2f), (radius * 1.05f, 0.21f), (radius * 1.05f, 0.16f), (radius * 0.8f, 0)], 10);
        Shapes.Rings(at, [(0, 0.05f), (radius * 0.9f, 0.05f)], 10);
        for (int i = 0; i < rolls; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * 2.4f);
            float distance = radius * 0.62f * MathF.Sqrt(i / (float)rolls);
            Paint(i % 3 == 0 ? Yellow : Golden, at + new Vector3(sin * distance, 0.22f - 0.05f * i / rolls, cos * distance), i).Ball(Vector3.Zero, new(0.1f, 0.07f, 0.08f));
        }
    }

    // Two arms that cross, and their ends lie on the thick part. About 1 wide, it stands upright around (0, 0, 0).
    private static void Pretzel(Shapes shapes, Matrix4 place)
    {
        Vector2[] half = [new(-0.2f, -0.34f), new(-0.07f, -0.12f), new(0.06f, 0.06f), new(0.17f, 0.24f), new(0.32f, 0.36f), new(0.47f, 0.29f), new(0.54f, 0.08f), new(0.47f, -0.18f), new(0.28f, -0.39f), new(0, -0.47f)];
        Matrix4 old = shapes.Place;
        foreach (float side in new[] { -1f, 1f })
            for (int i = 0; i + 1 < half.Length; i++)
            {
                Vector2 from = half[i] * new Vector2(side, 1), to = half[i + 1] * new Vector2(side, 1), way = to - from;
                float thickness = 0.10f + 0.07f * i / half.Length;
                shapes.Place = Matrix4.CreateRotationZ(MathF.Atan2(way.Y, way.X)) * Matrix4.CreateTranslation(new Vector3((from + to) / 2)) * place * old;
                // where the arms cross, one lies above the other
                shapes.Box(new(0, 0, i < 3 ? side * 0.03f : 0), new(way.Length + thickness * 0.6f, thickness, thickness));
            }
        shapes.Place = old;
    }

    private void Scales(Vector3 at)
    {
        Shapes brass = Paint(Brass, at);
        brass.Rings(Vector3.Zero, [(0, 0.5f), (0.02f, 0.48f), (0.02f, 0.05f), (0.1f, 0)], 8);
        brass.Box(new(0, 0.44f, 0), new(0.5f, 0.03f, 0.03f));
        foreach (float side in new[] { -1f, 1f })
        {
            brass.Box(new(side * 0.23f, 0.3f, 0), new(0.012f, 0.28f, 0.012f));
            brass.Rings(new(side * 0.23f, 0.12f, 0), [(0, 0.02f), (0.11f, 0.05f), (0, 0)], 10);
        }
    }

    // Four boards full of bread
    private void BreadShelf(float width)
    {
        const float depth = 0.45f;
        foreach (float x in new[] { -1f, -0.33f, 0.33f, 1 }) Box(Trim.Beam, new(x * width / 2, Floor + 1.05f, depth / 2), new(0.09f, 2.1f, depth));
        foreach (float y in new[] { 0.35f, 0.85f, 1.3f, 1.75f })
        {
            Box(Trim.Plank, new(0, Floor + y, depth / 2), new(width, 0.05f, depth));
            for (float x = -width / 2 + 0.3f; x < width / 2 - 0.25f; x += 0.4f)
                if (Random(0, 1) < 0.85f) Loaf(new(x, Floor + y + 0.025f, depth / 2 + Random(-0.03f, 0.05f)), y is 0.85f or 1.75f);
        }
        Block(0, depth / 2, width, depth);
    }

    // Built of stone, with an open mouth. It always burns.
    private void Oven()
    {
        const float width = 2.4f, depth = 1.5f, bottom = 0.85f, top = 1.45f, mouth = 0.45f;
        Box(Trim.Stone, new(0, (Floor + bottom) / 2, depth / 2), new(width, bottom - Floor, depth));
        foreach (float side in new[] { -1f, 1f })
            Box(Trim.Stone, new(side * (width / 2 + mouth) / 2, (bottom + top) / 2, depth / 2), new(width / 2 - mouth, top - bottom, depth));
        Box(Trim.Stone, new(0, (bottom + top) / 2, 0.1f), new(2 * mouth, top - bottom, 0.2f));
        Box(Trim.Stone, new(0, top + 0.12f, depth / 2), new(width + 0.1f, 0.24f, depth + 0.1f));
        Box(Trim.Stone, new(0, bottom + 0.03f, depth + 0.1f), new(1.3f, 0.1f, 0.3f));
        Shapes.Material = Trim.Stone;
        Shapes.Rings(new(0, top + 0.24f, depth / 2 - 0.05f), [(0.32f, 1), (0.36f, 0.5f), (0.62f, 0.36f), (0.72f, 0)], 10);
        for (int i = 0; i < 3; i++) Box(Trim.Beam, new(-0.1f + i * 0.1f, bottom + 0.07f + 0.05f * (i % 2), 0.7f), new(0.09f, 0.09f, 0.7f));
        AddFire(new(0, bottom + 0.14f, 0.8f), 0.42f, true);
        AddFire(new(0, bottom + 0.35f, depth + 0.35f), 0.8f, false);      // its light in front of the mouth
        Block(0, depth / 2, width, depth + 0.1f);
        // the long shovel for the bread leans at the wall
        Bar(new(-width / 2 - 0.12f, Floor, 0.75f), new(-width / 2 - 0.12f, Floor + 1.75f, 0.2f), 0.05f);
        Box(Trim.Plank, new(-width / 2 - 0.12f, Floor + 1.95f, 0.13f), new(0.32f, 0.5f, 0.04f));
    }

    private void KneadingTable()
    {
        Box(Trim.Plank, new(0, Floor + 0.82f, 0), new(1.7f, 0.1f, 0.8f));
        foreach (float x in new[] { -0.72f, 0.72f })
            foreach (float z in new[] { -0.3f, 0.3f }) Box(Trim.Beam, new(x, Floor + 0.39f, z), new(0.12f, 0.78f, 0.12f));
        float top = Floor + 0.87f;
        for (int i = 0; i < 5; i++) Paint(Dough, new(-0.6f + i % 3 * 0.32f, top, i < 3 ? 0.17f : -0.16f)).Ball(new(0, 0.05f, 0), new(0.13f, 0.09f, 0.13f));
        Paint(Vector3.One, new(0.45f, top, 0.05f)).Rings(Vector3.Zero, [(0, 0.02f), (0.3f, 0.008f)], 10);      // flour
        Bar(new(0.2f, top + 0.05f, 0.2f), new(0.72f, top + 0.05f, -0.05f), 0.09f);
        Block(0, 0, 1.7f, 0.8f);
    }

    private void FlourSack(float x, float z, float size)
    {
        Paint(Linen, new(x, Floor, z), Random(0, 6)).Sack(size);
        Block(x, z, 0.6f * size, 0.6f * size);
    }

    // ---- corridor and room ----

    private void Corridor()
    {
        float middle = (CorridorEast - _half.X) / 2;
        Lamp(new(middle, 2.08f, -0.6f), 0.8f, 0.8f);
        Paint(Red, new(middle, Floor, -0.4f)).Box(new(0, 0.012f, 0), new(0.9f, 0.024f, 5.4f));
        // coats and an apron
        Turned(CorridorEast, -2.6f, -MathF.PI / 2, () =>
        {
            Box(Trim.Beam, new(0, Floor + 1.78f, 0.05f), new(1.3f, 0.1f, 0.06f));
            Cloak(Blue, -0.35f);
            Cloak(Linen, 0.3f);
        });
    }

    private void DaughterRoom()
    {
        Turned(DaughterEast - 0.72f, -_half.Y + 1.15f, MathF.PI, () => Bed(Rose));
        Turned(DaughterEast - 0.72f, -_half.Y + 2.65f, MathF.PI, Chest);
        Turned(DaughterEast - 0.85f, DaughterSouth - 0.3f, MathF.PI, Wardrobe);
        // below the window at the back: a table with a letter and flowers
        Turned(-3.54f, -_half.Y + 0.38f, 0, () =>
        {
            Box(Trim.Plank, new(0, Floor + 0.74f, 0), new(1.3f, 0.07f, 0.6f));
            foreach (float x in new[] { -0.56f, 0.56f })
                foreach (float z in new[] { -0.22f, 0.22f }) Box(Trim.Beam, new(x, Floor + 0.36f, z), new(0.08f, 0.72f, 0.08f));
            Block(0, 0, 1.3f, 0.6f);
            Stool(0, 0.58f);
            float top = Floor + 0.775f;
            Paint(Linen, new(0, top + 0.012f, 0.08f), 0.2f).Box(Vector3.Zero, new(0.28f, 0.015f, 0.36f));
            Flowers(new(0.45f, top, -0.05f));
            Lamp(new(-0.46f, top + 0.12f, 0), 0.55f, 0.75f);
        });
        Curtains(new(-3.54f, 0, -_half.Y), 0);
        Curtains(new(-_half.X, 0, -6), MathF.PI / 2);
        Turned(-_half.X + 0.75f, -6.0f, MathF.PI / 2, SpinningWheel);
        // a round rug
        foreach ((float radius, Vector3 color, float height) in new[] { (1.05f, Rose, 0.012f), (0.8f, Linen, 0.018f), (0.55f, Rose, 0.024f) })
            Paint(color, new(-3.3f, Floor, -6.2f)).Rings(Vector3.Zero, [(0, height), (radius, height), (radius, 0)], 16);
        // her dress at the wall next to the bed
        Turned(DaughterEast, -5.45f, -MathF.PI / 2, () =>
        {
            Box(Trim.Beam, new(0, Floor + 1.78f, 0.05f), new(0.5f, 0.1f, 0.06f));
            Shapes dress = Paint(Blue, new(0, Floor + 1.7f, 0.1f));
            dress.Slab([(0.42f, -1.2f), (0.3f, -0.8f), (0.13f, -0.42f), (0.19f, -0.12f), (0.16f, 0), (0.05f, 0.02f)], 0.12f);
            Paint(Red, new(0, Floor + 1.27f, 0.1f)).Box(Vector3.Zero, new(0.3f, 0.07f, 0.14f));      // a belt
        });
        Lamp(new(-2.9f, 2.08f, -6.4f), 0.75f, 0.7f);
    }

    private void Cloak(Vector3 color, float x) => Paint(color, new(x, Floor + 1.7f, 0.1f)).Slab([(0.26f, -0.95f), (0.24f, -0.4f), (0.17f, -0.06f), (0.05f, 0.04f)], 0.12f);

    private void Flowers(Vector3 at)
    {
        Jug(at, 0.75f);
        for (int i = 0; i < 7; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * 2.4f);
            Vector3 flower = at + new Vector3(sin * 0.11f, 0.36f + 0.03f * (i % 3), cos * 0.11f);
            Paint(Green, (at + new Vector3(0, 0.2f, 0) + flower) / 2).Box(Vector3.Zero, new(0.02f, 0.2f, 0.02f));
            Paint(i % 3 == 0 ? Yellow : i % 3 == 1 ? Red : Linen, flower).Ball(Vector3.Zero, new(0.05f, 0.045f, 0.05f));
        }
    }

    // On both sides of a window. at: at the wall below its middle, angle: the wall looks there
    private void Curtains(Vector3 at, float angle) => Turned(at.X, at.Z, angle, () =>
    {
        Bar(new(-1.05f, WindowTop + 0.1f, 0.12f), new(1.05f, WindowTop + 0.1f, 0.12f), 0.05f);
        foreach (float side in new[] { -1f, 1f }) Paint(Linen, new(side * 0.84f, 0, 0.12f)).Slab([(0.13f, WindowSill - 0.2f), (0.09f, 1.45f), (0.2f, WindowTop + 0.1f)], 0.07f);
    });

    private void SpinningWheel()
    {
        const float radius = 0.34f;
        const int count = 12;
        Vector3 middle = new(-0.22f, Floor + 0.72f, 0);
        Vector3 At(int i, float r) => middle + new Vector3(MathF.Sin(i * MathF.Tau / count) * r, MathF.Cos(i * MathF.Tau / count) * r, 0);
        for (int i = 0; i < count; i++)
        {
            Bar(At(i, radius), At(i + 1, radius), 0.06f);
            if (i % 2 == 0) Bar(middle, At(i, radius), 0.03f);
        }
        Bar(new(-0.5f, Floor + 0.28f, 0), new(0.55f, Floor + 0.42f, 0), 0.12f);
        foreach (float z in new[] { -0.08f, 0.08f }) Bar(new(-0.22f, Floor + 0.3f, z), new(-0.22f, Floor + 0.76f, z), 0.05f);
        foreach ((float x, float z) in new[] { (-0.5f, -0.2f), (-0.5f, 0.2f), (0.55f, 0f) }) Bar(new(x, Floor, z), new(x * 0.8f, Floor + 0.34f, 0), 0.06f);
        // the stick with the wool
        Bar(new(0.45f, Floor + 0.4f, 0), new(0.45f, Floor + 1.05f, 0), 0.04f);
        Paint(Linen, new(0.45f, Floor + 1.1f, 0)).Ball(Vector3.Zero, new(0.1f, 0.2f, 0.1f));
        Block(0, 0, 1.2f, 0.5f);
        Stool(0.3f, 0.6f);
    }

    // ---- outside ----

    // Here one can see that it is a bakery: the shutters of one window are open to above and below. The lower one is a table with bread
    // by day, as in the shops of the Middle Ages. And next to the door hangs a pretzel out of wood.
    public IEnumerable<Part> Front()
    {
        float wall = House.Building.Size.Y / 2;
        var wood = new Shapes { Place = House.ToWorld, Material = Trim.Plank };
        var paints = new Paints();
        Shapes Color(Vector3 color, Vector3 at, float angle, int goods) => paints.Get(color, Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(at) * House.ToWorld, goods);

        const float depth = 0.6f, width = 1.5f, table = WindowSill - 0.06f;
        wood.Box(new(ShopWindow, table, wall + 0.08f + depth / 2), new(width, 0.07f, depth));
        // the upper one is a small roof
        Vector3 left = new(-width / 2 + ShopWindow, 0, wall), right = new(width / 2 + ShopWindow, 0, wall);
        Vector3 high = new(0, WindowTop + 0.16f, 0.1f), low = new(0, WindowTop - 0.06f, 0.1f + depth), thick = new(0, 0.06f, 0);
        wood.Quad(left + low + thick, right + low + thick, right + high + thick, left + high + thick, new(0, 1, 0.3f));
        wood.Quad(left + low, right + low, right + high, left + high, new(0, -1, -0.3f));
        wood.Quad(left + low, right + low, right + low + thick, left + low + thick, Vector3.UnitZ);
        wood.Material = Trim.Beam;
        foreach (float side in new[] { -1f, 1f })
        {
            float x = ShopWindow + side * (width / 2 - 0.12f);
            wood.Box(new(x, table - 0.42f, wall + depth), new(0.08f, 0.84f + OpenHouse.Floor, 0.08f));
            wood.Box(new(x, (WindowTop + table) / 2, wall + depth + 0.02f), new(0.05f, WindowTop - table - 0.05f, 0.05f));
        }
        for (int i = 0; i < 8; i++)
        {
            // in the evening only two are left
            int goods = i % 4 == 1 ? 1 : 2;
            var at = new Vector3(ShopWindow - 0.52f + i % 4 * 0.34f, table + 0.035f, wall + (i < 4 ? 0.5f : 0.24f));
            Color(i % 3 == 0 ? Crust : Golden, at, i * 0.7f, goods).Ball(new(0, 0.08f, 0), i % 2 == 0 ? new(0.15f, 0.11f, 0.13f) : new(0.16f, 0.09f, 0.11f));
        }

        // the pretzel on its arm
        const float sign = -1.35f, arm = 2.42f, outside = 0.5f;
        wood.Box(new(sign, arm, wall + outside / 2 + 0.05f), new(0.08f, 0.08f, outside + 0.1f));
        foreach (float side in new[] { -1f, 1f }) wood.Box(new(sign + side * 0.22f, arm - 0.08f, wall + outside), new(0.03f, 0.2f, 0.03f));
        wood.Box(new(sign, arm, wall + outside), new(0.5f, 0.06f, 0.06f));
        Pretzel(Color(new(0.62f, 0.36f, 0.12f), new(sign, arm - 0.4f, wall + outside), 0, 0), Matrix4.CreateScale(0.68f));
        return [new Part("Shop front", wood.Finish(), Vector3.One, Vector3.Zero), .. paints.Finish("Shop front")];
    }
}
