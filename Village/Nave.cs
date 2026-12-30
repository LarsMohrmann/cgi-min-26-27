using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Inside the church: a hall with two rows of pillars below a vault out of stone. The main portal is in the south (+z) and always closed,
// the altar stands in the north (-z). One comes in through the side entrance in the western wall.
internal sealed class Nave : Interior
{
    private const float PillarX = 3.8f, Spring = 5.2f, Crown = 8.7f;            // the vault begins at Spring
    private const float ChoirAt = -5.9f, StepHeight = 0.15f;                    // from here on the floor is two steps higher
    private const float TowerAt = 6.5f, TowerFrom = -12.95f, TowerTo = -7.05f;  // the tower stands a little inside
    private static readonly Vector3 Gold = new(0.85f, 0.58f, 0.16f), White = new(0.92f, 0.88f, 0.78f), Wax = new(0.95f, 0.85f, 0.62f), Lime = new(0.96f, 0.96f, 1);

    public static Room[] Rooms(Building building)
    {
        var half = new Vector3(building.Size.X / 2 - 0.01f, 0, building.Size.Y / 2 - 0.01f);
        return [new(-half, half + Vector3.UnitY * building.WallHeight, 0)];
    }

    private readonly float _x, _z;          // half of the inner size
    private readonly float[] _bays;         // the pillars stand where the buttresses are outside

    public Nave(OpenHouse house, List<Obstacle> obstacles) : base(house, obstacles)
    {
        Floor = house.GroundFloor;
        (_x, _z) = (house.Building.Size.X / 2 - house.WallThickness, house.Building.Size.Y / 2 - house.WallThickness);
        float[] pillars = TimberHouse.Buttresses(house.Building).Where(b => b.Center.X < 0).Select(b => b.Center.Z).ToArray();
        _bays = [-_z, .. pillars, _z];

        foreach (float z in pillars)
            foreach (float side in new[] { -1f, 1f }) Pillar(side, z);
        Vault();
        Portal();
        Tower();
        Pews();
        Paint(Red, Vector3.Zero).Box(new(0, Floor + 0.012f, (ChoirAt + 8.5f) / 2), new(1.1f, 0.024f, 8.5f - ChoirAt));
        foreach (float z in new[] { _bays[2] + _bays[3], _bays[3] + _bays[4] }) Chandelier(z / 2);
        Turned(-2.7f, pillars[1], 0, Pulpit);
        Turned(-2.3f, 10.6f, 0, Font);
        Turned(_x - 0.4f, pillars[3], -MathF.PI / 2, CandleRack);
        Turned(-_x + 0.35f, pillars[3] + 0.5f, 0, HolyWater);
        Choir();
    }

    // ---- stone ----

    private void Pillar(float side, float z)
    {
        Shapes.Material = Trim.Stone;
        Shapes.Rings(new(side * PillarX, 0, z),
            [(0.78f, Spring + 0.12f), (0.78f, Spring - 0.1f), (0.44f, Spring - 0.5f), (0.44f, Floor + 0.55f), (0.66f, Floor + 0.35f), (0.66f, Floor)], 12);
        Block(side * PillarX, z, 1.05f, 1.05f);
        // at the outer wall the ribs stand on a console
        float wall = side > 0 && z > TowerFrom && z < TowerTo ? TowerAt : _x;
        Box(Trim.Stone, new(side * (wall - 0.12f), Spring - 0.05f, z), new(0.3f, 0.35f, 0.6f));
    }

    // A pointed arch: its height above the middle (0) and above the pillar (1 or -1)
    private static float Arch(float t) => MathHelper.Lerp(Spring, Crown, MathF.Sqrt(MathF.Max(4 - (1 + MathF.Abs(t)) * (1 + MathF.Abs(t)), 0) / 3));

    // Two tunnels cross in every bay, and the higher one is the ceiling. Their edges are the ribs.
    private void Vault()
    {
        const int cells = 12;
        foreach ((float west, float east) in new[] { (-_x, -PillarX), (-PillarX, PillarX), (PillarX, _x) })
            for (int bay = 0; bay + 1 < _bays.Length; bay++)
            {
                var middle = new Vector2(west + east, _bays[bay] + _bays[bay + 1]) / 2;
                Vector2 half = new Vector2(east - west, _bays[bay + 1] - _bays[bay]) / 2;
                Vector3 At(float s, float t) => new(middle.X + s * half.X, MathF.Max(Arch(s), Arch(t)), middle.Y + t * half.Y);
                Shapes vault = Paint(Lime, Vector3.Zero);
                for (int i = 0; i < cells; i++)
                    for (int j = 0; j < cells; j++)
                    {
                        float s = i * 2f / cells - 1, t = j * 2f / cells - 1, step = 2f / cells;
                        vault.Quad(At(s, t), At(s + step, t), At(s + step, t + step), At(s, t + step), -Vector3.UnitY);
                    }
                Rib(At, new(-1, -1), new(1, 1), 0.2f);
                Rib(At, new(-1, 1), new(1, -1), 0.2f);
                Rib(At, new(-1, -1), new(1, -1), 0.4f);
                if (east < _x) Rib(At, new(1, -1), new(1, 1), 0.4f);
                if (bay + 2 == _bays.Length) Rib(At, new(-1, 1), new(1, 1), 0.4f);
            }
    }

    private void Rib(Func<float, float, Vector3> at, Vector2 from, Vector2 to, float width)
    {
        const int pieces = 14;
        Shapes.Material = Trim.Stone;
        for (int i = 0; i < pieces; i++)
        {
            Vector2 a = Vector2.Lerp(from, to, i / (float)pieces), b = Vector2.Lerp(from, to, (i + 1f) / pieces);
            Vector3 p = at(a.X, a.Y), q = at(b.X, b.Y), along = (q - p).Normalized();
            Vector3 down = (-Vector3.UnitY + along * along.Y).Normalized();
            Shapes.Beam(p - down * 0.05f, q - down * 0.05f, down, width, 0.22f);
        }
    }

    // The main portal from inside
    private void Portal() => Turned(0, _z, MathF.PI, () =>
    {
        const float half = 1.3f, top = 2.9f, tip = 5.5f;
        Shapes.Material = Trim.Plank;
        Shapes.Slab([(half, Floor), (half, top), (0, tip)], 0.12f);
        foreach (float y in new[] { 0.9f, 2.4f }) Box(Trim.Beam, new(0, Floor + y, 0.08f), new(2 * half, 0.18f, 0.08f));
        Box(Trim.Beam, new(0, (Floor + tip) / 2, 0.08f), new(0.12f, tip - Floor, 0.06f));
        Shapes.Material = Trim.Stone;
        foreach (float side in new[] { -1f, 1f })
        {
            Shapes.Beam(new(side * half, Floor, 0), new(side * half, top, 0), Vector3.UnitZ, 0.35f, 0.2f);
            Shapes.Beam(new(side * half, top, 0), new(0, tip, 0), Vector3.UnitZ, 0.35f, 0.2f);
        }
    });

    // One corner of the tower, with the door to the bell
    private void Tower()
    {
        float middle = (TowerFrom + TowerTo) / 2, length = TowerTo - TowerFrom;
        Paint(Vector3.One, Vector3.Zero).Box(new((TowerAt + _x) / 2, Crown / 2, middle), new(_x - TowerAt, Crown, length));
        Block((TowerAt + _x) / 2, middle, _x - TowerAt, length);
        Turned(TowerAt, middle - 1.4f, -MathF.PI / 2, () =>
        {
            float foot = Floor + 2 * StepHeight;
            Shapes.Material = Trim.Plank;
            Shapes.Beam(new(0, foot, 0), new(0, foot + 2, 0), Vector3.UnitZ, 1, 0.05f);
            Shapes.Material = Trim.Stone;
            foreach (float side in new[] { -1f, 1f }) Shapes.Beam(new(side * 0.6f, foot, 0), new(side * 0.6f, foot + 2.2f, 0), Vector3.UnitZ, 0.25f, 0.12f);
            Shapes.Beam(new(-0.7f, foot + 2.1f, 0), new(0.7f, foot + 2.1f, 0), Vector3.UnitZ, 0.25f, 0.13f);
        });
    }

    // ---- for the people ----

    // They look to the altar
    private void Pews()
    {
        const float first = -2.4f, distance = 1.05f, middle = 2.05f, width = 2.4f;
        const int count = 8;
        foreach (float side in new[] { -1f, 1f })
        {
            for (int i = 0; i < count; i++)
            {
                float x = side * middle, z = first + i * distance;
                Box(Trim.Plank, new(x, Floor + 0.46f, z), new(width, 0.07f, 0.42f));
                Box(Trim.Plank, new(x, Floor + 0.72f, z + 0.23f), new(width, 0.5f, 0.06f));
                foreach (float end in new[] { -1f, 1f }) Box(Trim.Beam, new(x + end * width / 2, Floor + 0.52f, z + 0.03f), new(0.09f, 1.04f, 0.52f));
            }
            Block(side * middle, first + (count - 1) * distance / 2, width + 0.1f, (count - 1) * distance + 0.5f);
        }
    }

    private void Candle(Vector3 at, float height = 0.22f)
    {
        Paint(Wax, at).Box(new(0, height / 2, 0), new(0.06f, height, 0.06f));
        Shapes.Material = Trim.Glass;
        Shapes.WindowLight = Shapes.LanternLight;
        Shapes.Rings(at, [(0, height + 0.15f), (0.035f, height + 0.05f), (0, height)], 6);
        Shapes.WindowLight = 0;
    }

    // A wheel with candles that hangs from the vault
    private void Chandelier(float z)
    {
        const float radius = 1.05f, height = 4.1f;
        const int count = 8;
        Vector3 At(int i) => new(radius * MathF.Sin(i * MathF.Tau / count), height, z + radius * MathF.Cos(i * MathF.Tau / count));
        for (int i = 0; i < count; i++)
        {
            Bar(At(i), At(i + 1), 0.13f);
            Candle(At(i) + new Vector3(0, 0.06f, 0));
            if (i % 2 == 0) Bar(At(i), new(0, height + 1.3f, z), 0.05f);
        }
        Bar(new(0, height + 1.2f, z), new(0, Crown, z), 0.07f);
        AddFire(new(0, height + 0.35f, z), 1.6f, false);
    }

    private void Pulpit()
    {
        const float foot = 1.35f;
        Shapes.Material = Trim.Beam;
        Shapes.Rings(new(0, Floor, 0), [(0.62f, foot), (0.16f, foot - 0.45f), (0.16f, 0.12f), (0.4f, 0)], 8);
        Shapes.Material = Trim.Plank;
        Shapes.Rings(new(0, Floor, 0), [(0.62f, foot + 1), (0.62f, foot)], 8);
        Shapes.Rings(new(0, Floor, 0), [(0.55f, foot + 0.05f), (0.55f, foot + 1)], 8);
        Shapes.Rings(new(0, Floor, 0), [(0, foot + 0.05f), (0.56f, foot + 0.05f)], 8);
        Shapes.Material = Trim.Beam;
        foreach (float y in new[] { foot, foot + 1 }) Shapes.Rings(new(0, Floor, 0), [(0.54f, y + 0.06f), (0.7f, y + 0.06f), (0.7f, y - 0.06f), (0.54f, y - 0.06f)], 8);
        // the roof above, which brings the voice down to the people
        Shapes.Rings(new(0, Floor + foot + 2.35f, 0), [(0, 0.75f), (0.2f, 0.35f), (0.85f, 0.12f), (0.85f, 0), (0, 0)], 8);
        Box(Trim.Plank, new(-0.55f, Floor + foot + 1.45f, 0), new(0.08f, 1.9f, 0.7f));
        Paint(Red, new(0.5f, Floor + foot + 1.09f, 0), 0.2f).Box(Vector3.Zero, new(0.3f, 0.07f, 0.42f));
        Block(0, 0, 1.3f, 1.3f);
        // the stairs
        for (int i = 0; i < 5; i++)
        {
            float top = (i + 1) * foot / 5.5f;
            Box(Trim.Plank, new(-0.1f, Floor + top / 2, 1.85f - i * 0.27f), new(0.7f, top, 0.27f));
        }
        Block(-0.1f, 1.3f, 0.7f, 1.4f);
    }

    // For the baptism, with a lid out of wood
    private void Font()
    {
        Shapes.Material = Trim.Stone;
        Shapes.Rings(new(0, Floor, 0), [(0.6f, 0.95f), (0.6f, 0.7f), (0.25f, 0.45f), (0.25f, 0.2f), (0.55f, 0.12f), (0.55f, 0)], 8);
        Shapes.Material = Trim.Beam;
        Shapes.Rings(new(0, Floor, 0), [(0, 1.45f), (0.1f, 1.2f), (0.64f, 1.02f), (0.64f, 0.93f), (0, 0.93f)], 8);
        Block(0, 0, 1.1f, 1.1f);
    }

    private void CandleRack()
    {
        for (int row = 0; row < 3; row++)
        {
            float y = Floor + 0.75f + row * 0.17f, z = 0.18f - row * 0.18f;
            Box(Trim.Beam, new(0, y, z), new(1.3f, 0.06f, 0.18f));
            for (int i = 0; i < 6; i++) if (Random(0, 1) < 0.75f) Candle(new(-0.52f + i * 0.21f, y + 0.03f, z), Random(0.08f, 0.2f));
        }
        foreach (float x in new[] { -0.58f, 0.58f }) Box(Trim.Beam, new(x, Floor + 0.4f, 0), new(0.09f, 0.8f, 0.45f));
        AddFire(new(0, Floor + 1.35f, 0.25f), 0.8f, false);
        Block(0, 0, 1.3f, 0.6f);
    }

    private void HolyWater()
    {
        Shapes.Material = Trim.Stone;
        Shapes.Rings(new(0, Floor, 0), [(0, 0.88f), (0.24f, 0.88f), (0.3f, 0.98f), (0.32f, 0.82f), (0.12f, 0.6f), (0.12f, 0.15f), (0.26f, 0)], 8);
        Block(0, 0, 0.5f, 0.5f);
    }

    // ---- choir ----

    private void Choir()
    {
        // two steps, and a third one below the altar
        Step(-_x, _x, ChoirAt, 1);
        Step(-_x, _x, ChoirAt - 0.38f, 2);
        Step(-2, 2, -10.9f, 3);
        Paint(Red, Vector3.Zero).Box(new(0, Floor + 2 * StepHeight + 0.012f, -8.6f), new(1.1f, 0.024f, 4.6f));

        Floor += 2 * StepHeight;
        foreach (float side in new[] { -1f, 1f })
        {
            Turned(side * 2.95f, -8.75f, -side * MathF.PI / 2, Stalls);
            // a large candle next to the altar
            Box(Trim.Beam, new(side * 2.45f, Floor + 0.6f, -11.7f), new(0.12f, 1.2f, 0.12f));
            Box(Trim.Beam, new(side * 2.45f, Floor + 0.05f, -11.7f), new(0.45f, 0.1f, 0.45f));
            Candle(new(side * 2.45f, Floor + 1.2f, -11.7f), 0.5f);
            Block(side * 2.45f, -11.7f, 0.4f, 0.4f);
        }
        Floor += StepHeight;
        Turned(0, -12.05f, 0, Altar);

        // the cross above the entrance of the choir, on a beam between two pillars
        const float beam = 4.4f;
        float z = _bays[2];
        Box(Trim.Beam, new(0, beam, z), new(2 * PillarX, 0.26f, 0.26f));
        Box(Trim.Beam, new(0, beam + 1.25f, z), new(0.22f, 2.4f, 0.16f));
        Box(Trim.Beam, new(0, beam + 1.75f, z), new(1.5f, 0.22f, 0.17f));
    }

    private void Step(float west, float east, float south, int number)
    {
        float top = Floor + number * StepHeight;
        Box(Trim.Stone, new((west + east) / 2, (Floor + top) / 2, (south - _z) / 2), new(east - west, top - Floor, south + _z));
        House.Steps.Add((new(west, -_z), new(east, south), top));
    }

    // Four seats with a high back, and a desk for the books in front of them
    private void Stalls()
    {
        const int seats = 4;
        const float width = 0.95f, length = seats * width;
        Box(Trim.Plank, new(0, Floor + 1.15f, -0.3f), new(length, 2.3f, 0.08f));
        Box(Trim.Beam, new(0, Floor + 2.36f, -0.06f), new(length + 0.2f, 0.14f, 0.62f));
        Box(Trim.Plank, new(0, Floor + 0.46f, -0.02f), new(length, 0.08f, 0.48f));
        Box(Trim.Plank, new(0, Floor + 0.22f, 0.12f), new(length, 0.44f, 0.05f));
        for (int i = 0; i <= seats; i++)
        {
            float x = (i - seats / 2f) * width;
            Box(Trim.Beam, new(x, Floor + 0.5f, 0), new(0.1f, 1, 0.56f));
            Box(Trim.Beam, new(x, Floor + 1.65f, -0.22f), new(0.1f, 1.3f, 0.12f));
            Shapes.Material = Trim.Beam;
            Shapes.Ball(new(x, Floor + 1.06f, 0.2f), new(0.09f));
            Shapes.Ball(new(x, Floor + 2.52f, 0.18f), new(0.08f, 0.13f, 0.08f));
        }
        Box(Trim.Plank, new(0, Floor + 0.47f, 0.95f), new(length, 0.94f, 0.07f));
        Box(Trim.Beam, new(0, Floor + 0.97f, 0.88f), new(length + 0.1f, 0.08f, 0.38f));
        foreach (float end in new[] { -1f, 1f }) Box(Trim.Beam, new(end * length / 2, Floor + 0.5f, 0.88f), new(0.1f, 1, 0.36f));
        for (int i = 0; i < seats; i++)
            if (i != 2) Paint(i % 2 == 0 ? Red : Blue, new((i - 1.5f) * width, Floor + 1.04f, 0.88f), Random(-0.15f, 0.15f)).Box(Vector3.Zero, new(0.3f, 0.07f, 0.24f));
        Candle(new(0.5f * width, Floor + 1.01f, 0.88f));
        AddFire(new(0.5f * width, Floor + 1.35f, 0.88f), 0.6f, false);
        Block(0, 0.33f, length + 0.1f, 1.4f);
    }

    private void Altar()
    {
        Box(Trim.Stone, new(0, Floor + 0.47f, 0), new(2.3f, 0.94f, 0.85f));
        // a white cloth that hangs down in front, and a red one above it
        Shapes cloth = Paint(White, new(0, Floor, 0));
        cloth.Box(new(0, 0.97f, 0), new(2.6f, 0.06f, 1));
        cloth.Box(new(0, 0.72f, 0.48f), new(2.56f, 0.5f, 0.04f));
        Paint(Red, new(0, Floor, 0)).Box(new(0, 0.68f, 0.5f), new(0.8f, 0.62f, 0.05f));
        Paint(Gold, new(0, Floor, 0)).Box(new(0, 0.37f, 0.505f), new(0.8f, 0.07f, 0.05f));
        foreach (float side in new[] { -1f, 1f })
        {
            Paint(Gold, new(side * 0.8f, Floor + 1, 0.1f)).Rings(Vector3.Zero, [(0.09f, 0.3f), (0.04f, 0.24f), (0.04f, 0.08f), (0.12f, 0)], 8);
            Candle(new(side * 0.8f, Floor + 1.3f, 0.1f), 0.3f);
        }
        // the cross, and the book
        Shapes gold = Paint(Gold, new(0, Floor + 1, 0));
        gold.Box(new(0, 0.05f, 0), new(0.36f, 0.1f, 0.26f));
        gold.Box(new(0, 0.5f, 0), new(0.09f, 0.9f, 0.07f));
        gold.Box(new(0, 0.66f, 0), new(0.52f, 0.09f, 0.075f));
        Paint(Linen, new(0.38f, Floor + 1.06f, 0.24f), -0.25f).Box(Vector3.Zero, new(0.42f, 0.06f, 0.3f));

        // behind it three painted boards in a frame of gold, below the window
        foreach ((float x, float width, float height, Vector3 color) in new[] { (-0.93f, 0.62f, 1.35f, Blue), (0, 1.1f, 1.6f, Red), (0.93f, 0.62f, 1.35f, Blue) })
        {
            var at = new Vector3(x, Floor + 0.95f, -0.62f);
            Paint(Gold, at).Box(new(0, height / 2, 0), new(width + 0.14f, height, 0.1f));
            Paint(color, at).Box(new(0, height / 2, 0.04f), new(width - 0.04f, height - 0.18f, 0.06f));
            // somebody with a halo
            Shapes figure = Paint(White, at);
            figure.Slab([(0.17f, 0.12f), (0.15f, height * 0.4f), (0.07f, height * 0.62f)], 0.17f);
            Paint(Gold, at).Ball(new(0, height * 0.72f, 0.07f), new(0.15f, 0.15f, 0.03f));
            Paint(Bread, at).Ball(new(0, height * 0.71f, 0.09f), new(0.08f, 0.1f, 0.04f));
        }
        Box(Trim.Stone, new(0, Floor + 0.47f, -0.62f), new(2.7f, 0.94f, 0.3f));
        AddFire(new(0, Floor + 1.75f, 0.45f), 1.3f, false);
        Block(0, -0.1f, 2.6f, 1.3f);
    }
}
