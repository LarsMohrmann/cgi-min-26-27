using OpenTK.Mathematics;

namespace Village;

// What lies on the tables of the market: many goods by day, few in the evening, none at night (VillageMoods.Goods).
// Every table has two rows of six places. In the evening every third place still has something, but the heaps are lower.
internal sealed class Goods
{
    private const float TableHeight = 1, PlaceWidth = 1.45f;
    private const int Many = 2;

    private static readonly Vector3 Red = new(0.62f, 0.10f, 0.06f), Yellow = new(0.86f, 0.62f, 0.16f), Green = new(0.30f, 0.46f, 0.13f), Brown = new(0.56f, 0.31f, 0.12f),
        Clay = new(0.62f, 0.28f, 0.15f), Blue = new(0.14f, 0.24f, 0.45f), Linen = new(0.82f, 0.74f, 0.58f), Wood = new(0.36f, 0.23f, 0.13f);

    private readonly Paints _paints;
    private readonly Random _random = new(8);
    private Matrix4 _place;         // of the goods that are built now, on the table
    private bool _isFew;            // is something left here in the evening?

    public Goods(Paints paints)
    {
        _paints = paints;
        Building[] stalls = Layout.Buildings.Where(b => b.Kind == BuildingKind.Stall).ToArray();
        // food on the first one, on the second one what people need in the house
        Action[] food = [Apples, Bread, Cabbage, Cheese, Pears, Bread], house = [Cloth, Pots, Apples, Cloth, Sacks, Pots];
        for (int stall = 0; stall < stalls.Length; stall++)
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 6; i++)
                {
                    if (stall == 1 && row == 0 && i == 1) continue;       // FoldedCloth
                    _isFew = (i + row) % 3 == 1;
                    _place = Matrix4.CreateRotationY(Random(-0.06f, 0.06f)) * OnTable(stalls[stall], (i - 2.5f) * PlaceWidth, row == 0 ? 0.64f : -0.64f);
                    // the second row begins at another place, so that not the same things lie behind each other
                    (stall % 2 == 0 ? food : house)[(i + 2 * row) % 6]();
                }
        _isFew = true;
        _place = OnTable(stalls[1], -1.5f * PlaceWidth, 0.64f);
        FoldedCloth();
    }

    private static Matrix4 OnTable(Building stall, float x, float z) => Matrix4.CreateTranslation(x, TableHeight, z) * Matrix4.CreateRotationY(stall.Radians)
        * Matrix4.CreateTranslation(stall.WorldPosition.X, Buildings.GroundHeight, stall.WorldPosition.Y);

    private float Random(float from, float to) => from + (to - from) * _random.NextSingle();

    // layer 0 lies on the table, the ones above are sold first
    private Shapes Get(Vector3 color, Vector3 at, int layer = 0, float angle = 0) =>
        _paints.Get(color, Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(at) * _place, _isFew && layer == 0 ? 1 : Many);

    // A flat box without a lid
    private void Tray()
    {
        Shapes wood = Get(Wood, Vector3.Zero);
        wood.Box(new(0, 0.03f, 0), new(1.2f, 0.06f, 1));
        foreach (float side in new[] { -1f, 1f })
        {
            wood.Box(new(0, 0.1f, side * 0.5f), new(1.28f, 0.2f, 0.07f));
            wood.Box(new(side * 0.6f, 0.1f, 0), new(0.07f, 0.2f, 1));
        }
    }

    private void Apples() => Fruits(Red, 0.12f);
    private void Pears() => Fruits(Yellow, 0.115f);

    private void Fruits(Vector3 color, float radius)
    {
        Tray();
        for (int layer = 0; layer < 3; layer++)
            for (int x = 0; x < 5 - layer; x++)
                for (int z = 0; z < 4 - layer; z++)
                {
                    var at = new Vector3(x - (4 - layer) / 2f, 0, z - (3 - layer) / 2f) * 2 * radius * 0.95f;
                    Get(color, at + new Vector3(0, 0.05f + radius * (1 + 1.4f * layer), 0), layer).Ball(Vector3.Zero, new(radius));
                }
    }

    private void Cabbage()
    {
        for (int i = 0; i < 8; i++)
        {
            int layer = i < 6 ? 0 : 1;
            var at = layer == 0 ? new Vector3((i % 3 - 1) * 0.42f, 0.18f, (i / 3 - 0.5f) * 0.44f) : new Vector3((i - 6.5f) * 0.42f, 0.46f, 0);
            Get(Green, at, layer, Random(0, 6)).Ball(Vector3.Zero, new Vector3(0.21f, 0.19f, 0.21f) * Random(0.9f, 1.08f));
        }
    }

    private void Bread()
    {
        for (int i = 0; i < 9; i++)
        {
            int layer = i < 6 ? 0 : 1;
            var at = layer == 0 ? new Vector3((i % 2 - 0.5f) * 0.6f, 0.1f, (i / 2 - 1) * 0.34f) : new Vector3((i % 2 - 0.5f) * 0.5f, 0.29f, (i / 2 - 3.5f) * 0.34f);
            Get(Brown, at, layer, Random(-0.2f, 0.2f)).Ball(Vector3.Zero, new(0.29f, 0.12f, 0.16f));
        }
    }

    // Wheels in two stacks and one that was cut
    private void Cheese()
    {
        for (int i = 0; i < 5; i++)
        {
            var at = new Vector3(i % 2 == 0 ? -0.3f : 0.32f, i / 2 * 0.17f, i % 2 == 0 ? 0.05f : -0.1f);
            Get(Yellow, at, i / 2, Random(0, 6)).Rings(Vector3.Zero, [(0, 0.17f), (0.24f, 0.17f), (0.28f, 0.13f), (0.28f, 0.03f), (0.25f, 0)], 12);
        }
    }

    // Rolls of cloth
    private void Cloth()
    {
        Vector3[] colors = [Blue, Linen, Red, Green, Yellow];
        for (int i = 0; i < 7; i++)
        {
            int layer = i < 4 ? 0 : 1;
            var at = layer == 0 ? new Vector3(0, 0.13f, (i - 1.5f) * 0.27f) : new Vector3(0, 0.35f, (i - 5) * 0.27f);
            Shapes cloth = Get(colors[_random.Next(colors.Length)], at, layer);
            cloth.Place = Matrix4.CreateRotationZ(MathF.PI / 2) * cloth.Place;
            float half = Random(0.5f, 0.6f);
            cloth.Rings(Vector3.Zero, [(0, half), (0.13f, half), (0.13f, -half), (0, -half)], 10);
        }
    }

    // The best cloth of the merchant, who leans on the lower heap (see Layout.Villagers, LEAN_WRIST in humans.py)
    private void FoldedCloth()
    {
        const float thickness = 0.052f;
        (float half, float height)[] fold = [(0.20f, 0), (0.225f, 0.006f), (0.235f, 0.018f), (0.235f, 0.034f), (0.225f, 0.046f), (0.20f, 0.051f)];
        Vector3 purple = new(0.26f, 0.13f, 0.27f), teal = new(0.16f, 0.32f, 0.34f), blue = new(0.20f, 0.29f, 0.42f), moss = new(0.30f, 0.38f, 0.17f), ochre = new(0.72f, 0.50f, 0.15f), rust = new(0.50f, 0.13f, 0.09f);
        void Heap(float x, Vector3[] colors)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var at = new Vector3(x + Random(-0.01f, 0.01f), i * thickness, 0.55f + Random(-0.008f, 0.008f));
                Get(colors[i], at, 0, MathF.PI / 2 + Random(-0.02f, 0.02f)).Slab(fold, 0.66f + Random(-0.02f, 0.02f));
            }
        }
        Heap(0, [moss, purple, ochre, rust]);
        Heap(0.72f, [rust, Linen, teal, moss, purple, ochre, blue]);
        // a striped one hangs down from the table
        Get(rust, new(0.72f, -0.22f, 0.735f)).Box(Vector3.Zero, new(0.56f, 0.46f, 0.03f));
        foreach (float x in new[] { -0.20f, -0.16f, 0.16f, 0.20f }) Get(Linen, new(0.72f + x, -0.22f, 0.737f)).Box(Vector3.Zero, new(0.018f, 0.462f, 0.031f));
    }

    private void Pots()
    {
        for (int i = 0; i < 6; i++)
        {
            float size = Random(0.85f, 1.25f);
            var at = new Vector3((i % 3 - 1) * 0.42f, 0, (i / 3 - 0.5f) * 0.46f);
            // every second one is sold until the evening
            Shapes pot = Get(Clay, at, i % 2);
            pot.Place = Matrix4.CreateScale(size) * pot.Place;
            pot.Rings(Vector3.Zero, [(0, 0.24f), (0.08f, 0.26f), (0.11f, 0.33f), (0.08f, 0.27f), (0.16f, 0.17f), (0.14f, 0.07f), (0.09f, 0)], 10);
        }
    }

    private void Sacks()
    {
        foreach (float x in new[] { -0.3f, 0.3f }) Get(Linen, new(x, 0, Random(-0.1f, 0.1f)), x < 0 ? 0 : 1, Random(-0.4f, 0.4f)).Sack(0.72f);
    }
}
