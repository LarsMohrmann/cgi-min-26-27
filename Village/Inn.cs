using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The inn: a taproom with the counter of the innkeeper, stairs, and upstairs a corridor with five rooms. The house is long from west to
// east (x), and its door is in the eastern wall (+x), towards the market square. One can enter one of the rooms, the one at the corner
// with a window to the market square.
internal sealed class Inn : Interior
{
    private const float Ceiling = 2.72f, UpperFloor = 2.95f, UpperCeiling = 5.72f, Between = 2.84f;
    private const float KitchenWall = -3.8f;                                // behind it is the kitchen, one cannot go there
    private const float CorridorNorth = -1.9f, CorridorSouth = -0.1f;       // z
    private const float LandingWest = -1.6f, LandingEast = 5.0f;            // x, the place around the stairs
    private const float GuestWest = 5.7f, GuestNorth = 0.1f;
    private const float GuestDoor = 6.5f;

    public static readonly Stairs TheStairs = new(FootX: 5.2f, TopX: 1.0f, HoleX: 4.1f, LowZ: -6, HighZ: -4.15f, UpperFloor);

    private static readonly Vector2 Upper = new(TimberHouse.Overhang);      // the upper floor is so much larger, on every side

    public static Room[] Rooms(Building building)
    {
        const float a = 0.01f;      // the surface of a wall belongs to the room in front of it
        Vector2 half = building.Size / 2 - new Vector2(a), up = half + Upper;
        return
        [
            // the corridor reaches into its southern wall, so the closed door of the guest room has its light
            new(new(-half.X, 0, -half.Y), new(half.X, Between, half.Y), 0),
            new(new(-up.X, Between, CorridorNorth - a), new(up.X, building.WallHeight, GuestNorth - a), 1),
            new(new(LandingWest - a, Between, -up.Y), new(LandingEast + a, building.WallHeight, CorridorNorth - a), 1),
            new(new(GuestWest - a, Between, GuestNorth - a), new(up.X, building.WallHeight, up.Y), 2)
        ];
    }

    private readonly Vector2 _lower, _upper;        // half of the inner size of both floors

    public Inn(OpenHouse house, List<Obstacle> obstacles) : base(house, obstacles)
    {
        _lower = house.Building.Size / 2 - new Vector2(OpenHouse.TimberWall);
        _upper = _lower + Upper;
        Taproom();
        BuildStairs();
        (Floor, Light) = (UpperFloor, 1);
        Corridor();
        Light = 2;
        GuestRoom();
    }

    // ---- ground floor ----

    private void Taproom()
    {
        float north = -_lower.Y, south = _lower.Y, east = _lower.X;
        // the ceiling is the floor above, with a hole for the stairs
        void Slab(float west, float to, float low, float high) => Box(Trim.Plank, new((west + to) / 2, (Ceiling + UpperFloor) / 2, (low + high) / 2), new(to - west, UpperFloor - Ceiling, high - low));
        Slab(-_upper.X, TheStairs.TopX, -_upper.Y, _upper.Y);
        Slab(TheStairs.HoleX, _upper.X, -_upper.Y, _upper.Y);
        Slab(TheStairs.TopX, TheStairs.HoleX, TheStairs.HighZ, _upper.Y);
        for (float x = KitchenWall + 0.7f; x < east; x += 1.15f)
        {
            float from = x > TheStairs.TopX - 0.1f && x < TheStairs.HoleX + 0.1f ? TheStairs.HighZ : north;
            Box(Trim.Beam, new(x, Ceiling - 0.08f, (from + south) / 2), new(0.18f, 0.18f, south - from));
        }
        foreach (float z in new[] { TheStairs.HighZ + 0.12f, 1.55f }) Box(Trim.Beam, new((KitchenWall + east) / 2, Ceiling - 0.28f, z), new(east - KitchenWall, 0.26f, 0.26f));
        foreach (float x in new[] { -0.6f, 5.9f })
        {
            const float top = Ceiling - 0.3f;
            Box(Trim.Beam, new(x, (Floor + top) / 2, 1.55f), new(0.26f, top - Floor, 0.26f));
            Block(x, 1.55f, 0.26f, 0.26f);
            foreach (float side in new[] { -1f, 1f }) Bar(new(x, top - 0.7f, 1.55f), new(x + side * 0.66f, top - 0.08f, 1.55f), 0.16f);
        }
        WallPosts(House.Building.Size, House.Rooms[0], Ceiling);

        const float turned = MathF.PI / 2;      // the front to the east, where the guests come in
        Turned(KitchenWall - PartitionThickness / 2, 0, turned, () => Partition(2 * _lower.Y, Ceiling, [1.4f]));
        Turned(KitchenWall, 2.9f, turned, () => Hearth(Ceiling));
        Turned(4.1f, -0.8f, turned, () =>
        {
            Counter(3.5f);
            // the book of the guests, a jug and a lantern
            Paint(Linen, new(0.35f, Floor + 1.12f, 0.05f), 0.2f).Box(Vector3.Zero, new(0.5f, 0.05f, 0.34f));
            Paint(Red, new(0.35f, Floor + 1.10f, 0.05f), 0.2f).Box(Vector3.Zero, new(0.54f, 0.03f, 0.38f));
            Jug(new(-0.9f, Floor + 1.09f, -0.1f), 1);
            Mug(new(-0.55f, Floor + 1.09f, 0.1f));
            Lamp(new(1.3f, Floor + 1.22f, 0), 0.62f, 0.7f);
        });
        // behind the innkeeper: a wall with a shelf and the keys of the rooms, one of them is missing
        Turned(1.95f, -0.8f, turned, () =>
        {
            Partition(3.6f, Ceiling, []);
            Shapes.Material = Trim.Plank;
            Shapes.Box(new(-0.85f, Floor + 1.6f, 0.13f), new(1.25f, 0.5f, 0.05f));
            for (int i = 0; i < 5; i++)
            {
                float x = -1.33f + i * 0.24f;
                Box(Trim.Beam, new(x, Floor + 1.72f, 0.19f), new(0.05f, 0.05f, 0.1f));
                if (i == 3) continue;
                Shapes key = Paint(Brass, new(x, Floor + 1.57f, 0.2f));
                key.Box(new(0, 0.06f, 0), new(0.10f, 0.10f, 0.03f));
                key.Box(new(0, -0.05f, 0), new(0.035f, 0.18f, 0.03f));
            }
        });
        Turned(2.05f, 0.05f, turned, () => Shelf(1.7f));
        foreach (float x in new[] { -0.2f, 3.6f, 8.0f }) Table(x, 3.9f);
        foreach (float x in new[] { 1.6f, 8.2f }) Lamp(new(x, 2.03f, 1.55f), 1, 0.9f);
        Lamp(new(6.1f, 2.2f, -1.0f), 1, 1.2f);          // in front of the counter
        Turned(-3.1f, -4.7f, 0, () =>
        {
            Barrel(Matrix4.CreateTranslation(0, Floor, 0));
            Barrel(Matrix4.CreateScale(0.9f) * Matrix4.CreateTranslation(0.9f, Floor, 0.1f));
            Block(0.45f, 0, 1.8f, 0.9f);
        });
    }

    private void BuildStairs()
    {
        const int count = 14;
        const float middle = (-5.45f + -4.15f) / 2, width = 1.3f, edge = -4.15f;
        float tread = (TheStairs.FootX - TheStairs.TopX) / count, rise = (UpperFloor - Floor) / count;
        for (int i = 0; i < count; i++)
        {
            float x = TheStairs.FootX - (i + 0.5f) * tread, top = Floor + (i + 1) * rise;
            Box(Trim.Plank, new(x, (Floor + top) / 2, middle), new(tread, top - Floor, width));
        }
        // a rail at the open side
        for (int i = 0; i <= 4; i++)
        {
            float x = MathHelper.Lerp(TheStairs.FootX - 0.1f, TheStairs.TopX + 0.1f, i / 4f), foot = TheStairs.HeightAt(x);
            Box(Trim.Beam, new(x, foot + 0.45f, edge + 0.04f), new(0.1f, 1, 0.1f));
        }
        Bar(new(TheStairs.FootX, Floor + 1, edge + 0.04f), new(TheStairs.TopX, UpperFloor + 1, edge + 0.04f), 0.11f);
        Block((TheStairs.FootX + TheStairs.TopX) / 2, edge + 0.04f, TheStairs.FootX - TheStairs.TopX, 0.1f);
        Block(TheStairs.TopX - 0.05f, middle, 0.1f, width);        // nobody walks below them from behind
    }

    // ---- upper floor ----

    private void Corridor()
    {
        UpperCeilingOver(-_upper.X, _upper.X, CorridorNorth, CorridorSouth);
        UpperCeilingOver(LandingWest, LandingEast, -_upper.Y, CorridorNorth);
        Vector2 outer = House.Building.Size + 2 * Upper;
        WallPosts(outer, House.Rooms[1], UpperCeiling);
        WallPosts(outer, House.Rooms[2], UpperCeiling);
        BlockOuterWalls();

        // the doors look to the corridor
        const float t = PartitionThickness / 2;
        Turned(0, CorridorSouth + t, MathF.PI, () => Partition(2 * _upper.X, UpperCeiling, [-2, 5], opens: -GuestDoor));
        float west = (LandingWest - _upper.X) / 2, east = (LandingEast + _upper.X) / 2;
        Turned(west, CorridorNorth - t, 0, () => Partition(_upper.X + LandingWest, UpperCeiling, [0.4f]));
        Turned(east, CorridorNorth - t, 0, () => Partition(_upper.X - LandingEast, UpperCeiling, [0.2f]));
        // both sides of the landing
        float deep = _upper.Y + CorridorNorth, half = (-_upper.Y + CorridorNorth) / 2;
        Turned(LandingWest - t, half, MathF.PI / 2, () => Partition(deep, UpperCeiling, []));
        Turned(LandingEast + t, half, -MathF.PI / 2, () => Partition(deep, UpperCeiling, []));

        // a rail around the hole of the stairs
        void Rail(Vector2 from, Vector2 to)
        {
            Vector3 At(Vector2 p, float height) => new(p.X, UpperFloor + height, p.Y);
            foreach (float y in new[] { 0.5f, 1 }) Bar(At(from, y), At(to, y), y == 1 ? 0.11f : 0.07f);
            int posts = (int)MathF.Ceiling((to - from).Length / 0.9f);
            for (int i = 0; i <= posts; i++) Box(Trim.Beam, At(Vector2.Lerp(from, to, i / (float)posts), 0.5f), new(0.1f, 1, 0.1f));
            Vector2 middle = (from + to) / 2, size = Vector2.ComponentMax(from, to) - Vector2.ComponentMin(from, to);
            Block(middle.X, middle.Y, size.X + 0.1f, size.Y + 0.1f);
        }
        float edge = TheStairs.HighZ + 0.05f;
        Rail(new(TheStairs.TopX, edge), new(TheStairs.HoleX, edge));
        Rail(new(TheStairs.HoleX + 0.05f, -_upper.Y), new(TheStairs.HoleX + 0.05f, edge));

        foreach (float x in new[] { -6.5f, 7.5f }) Lamp(new(x, UpperCeiling - 0.55f, -1), 0.8f, 0.7f);
        Lamp(new(2.4f, UpperCeiling - 0.55f, -2.9f), 0.9f, 0.9f);
    }

    private void UpperCeilingOver(float west, float east, float north, float south)
    {
        Box(Trim.Plank, new((west + east) / 2, UpperCeiling + 0.02f, (north + south) / 2), new(east - west, 0.04f, south - north));
        for (float x = west + 0.6f; x < east; x += 1.2f) Box(Trim.Beam, new(x, UpperCeiling - 0.09f, (north + south) / 2), new(0.18f, 0.18f, south - north));
    }

    private void BlockOuterWalls()
    {
        foreach (float side in new[] { -1f, 1f })
        {
            Block(0, side * (_upper.Y + 0.15f), 2 * _upper.X + 0.6f, 0.3f);
            Block(side * (_upper.X + 0.15f), 0, 0.3f, 2 * _upper.Y);
        }
    }

    // Bed, chest, a table at the window to the market square, a place to wash, a wardrobe, a rug
    private void GuestRoom()
    {
        UpperCeilingOver(GuestWest, _upper.X, GuestNorth, _upper.Y);
        WallPosts(House.Building.Size + 2 * Upper, House.Rooms[3], UpperCeiling);
        const float t = PartitionThickness / 2;
        Turned(GuestWest - t, (GuestNorth + _upper.Y) / 2, MathF.PI / 2, () => Partition(_upper.Y - GuestNorth, UpperCeiling, []));

        Turned(GuestWest + 0.72f, _upper.Y - 1.2f, 0, Bed);
        Turned(GuestWest + 0.72f, _upper.Y - 2.75f, 0, Chest);
        // the window to the market square is at z = 3
        Turned(_upper.X - 0.42f, 2.98f, -MathF.PI / 2, () =>
        {
            Box(Trim.Plank, new(0, Floor + 0.74f, 0), new(1.35f, 0.07f, 0.66f));
            foreach (float x in new[] { -0.58f, 0.58f })
                foreach (float z in new[] { -0.25f, 0.25f }) Box(Trim.Beam, new(x, Floor + 0.36f, z), new(0.09f, 0.72f, 0.09f));
            Block(0, 0, 1.35f, 0.66f);
            Stool(0.1f, 0.62f);
            float top = Floor + 0.775f;
            Lamp(new(-0.5f, top + 0.13f, 0.05f), 0.6f, 0.6f);
            Mug(new(0.5f, top, 0.05f));
            Paint(Linen, new(0.08f, top + 0.012f, 0.08f), 0.25f).Box(Vector3.Zero, new(0.3f, 0.015f, 0.4f));       // a letter
        });
        Turned(_upper.X - 0.42f, _upper.Y - 0.45f, -MathF.PI / 2, () =>
        {
            Box(Trim.Plank, new(0, Floor + 0.42f, 0), new(0.7f, 0.84f, 0.5f));
            Block(0, 0, 0.7f, 0.5f);
            Paint(Linen, new(0, Floor + 0.84f, 0.02f)).Rings(Vector3.Zero, [(0, 0.05f), (0.17f, 0.12f), (0.21f, 0.12f), (0.12f, 0)], 12);
            Jug(new(-0.24f, Floor + 0.84f, -0.12f), 0.9f);
        });
        Turned(9.3f, GuestNorth + 0.3f, 0, Wardrobe);
        // a rug, a cloak on a hook, and a lantern at the ceiling
        Paint(Red, new(8.4f, Floor, 2.6f)).Box(new(0, 0.012f, 0), new(1.7f, 0.024f, 2.3f));
        Paint(Linen, new(8.4f, Floor, 2.6f)).Box(new(0, 0.016f, 0), new(1.35f, 0.024f, 1.95f));
        Paint(Blue, new(8.4f, Floor, 2.6f)).Box(new(0, 0.02f, 0), new(1.15f, 0.024f, 1.75f));
        Box(Trim.Beam, new(7.7f, Floor + 1.78f, GuestNorth + 0.08f), new(0.7f, 0.1f, 0.06f));
        Paint(Blue, new(7.62f, Floor + 1.7f, GuestNorth + 0.12f)).Slab([(0.26f, -0.95f), (0.24f, -0.4f), (0.17f, -0.06f), (0.05f, 0.04f)], 0.12f);
        Lamp(new(8.2f, UpperCeiling - 0.5f, 2.7f), 0.8f, 0.8f);
    }

    // Its head is at the wall (+z)
    private void Bed()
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
        Paint(Red, Vector3.Zero).Box(new(0, Floor + 0.49f, -0.3f), new(1.18f, 0.24f, 1.42f));
        Paint(Linen, Vector3.Zero).Box(new(0, Floor + 0.50f, 0.36f), new(1.19f, 0.25f, 0.2f));       // the sheet, folded back
        Block(0, 0, 1.3f, 2.2f);
    }

    private void Chest()
    {
        Box(Trim.Plank, new(0, Floor + 0.24f, 0), new(1.05f, 0.48f, 0.55f));
        Box(Trim.Plank, new(0, Floor + 0.53f, 0), new(1.09f, 0.1f, 0.6f));
        foreach (float x in new[] { -0.38f, 0.38f }) Box(Trim.Beam, new(x, Floor + 0.3f, 0), new(0.08f, 0.58f, 0.62f));
        Paint(Brass, Vector3.Zero).Box(new(0, Floor + 0.42f, -0.29f), new(0.12f, 0.14f, 0.05f));
        Block(0, 0, 1.1f, 0.62f);
    }

    private void Wardrobe()
    {
        Box(Trim.Plank, new(0, Floor + 1.0f, 0), new(1.4f, 1.9f, 0.55f));
        foreach (float x in new[] { -0.7f, 0, 0.7f }) Box(Trim.Beam, new(x, Floor + 1.0f, 0.01f), new(x == 0 ? 0.05f : 0.1f, 1.94f, 0.6f));
        foreach (float y in new[] { 0.06f, 1.98f }) Box(Trim.Beam, new(0, Floor + y, 0.01f), new(1.54f, 0.12f, 0.64f));
        foreach (float x in new[] { -0.1f, 0.1f }) Paint(Brass, Vector3.Zero).Box(new(x, Floor + 1.0f, 0.3f), new(0.05f, 0.12f, 0.05f));
        Block(0, 0, 1.5f, 0.6f);
    }
}
