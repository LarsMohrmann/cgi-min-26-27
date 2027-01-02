using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The taproom of the tavern. The door is in the front wall of the house (+z).
internal sealed class Tavern : Interior
{
    private const float Ceiling = 2.7f, BackWall = -3.8f;     // behind it is the kitchen, one cannot go there

    public static Room[] Rooms(Building building)
    {
        var half = new Vector3(building.Size.X / 2 - 0.01f, 0, building.Size.Y / 2 - 0.01f);
        return [new(-half, half + Vector3.UnitY * Ceiling, 0)];
    }

    public Tavern(OpenHouse house, List<Obstacle> obstacles) : base(house, obstacles)
    {
        Frame();
        Turned(0, BackWall - PartitionThickness / 2, 0, () => Partition(House.Building.Size.X - 2 * OpenHouse.TimberWall, Ceiling, [1]));
        Turned(-3.7f, BackWall, 0, () => Hearth(Ceiling));
        Turned(4.45f, -1.75f, 0, () =>
        {
            Counter(4.9f);
            for (int i = 0; i < 6; i++) Jug(new(-2 + i * 0.75f + Random(-0.15f, 0.15f), Floor + 1.09f, Random(-0.2f, 0.2f)), Random(0.7f, 1));
            for (int i = 0; i < 3; i++) Stool(-1.6f + i * 1.5f, 0.95f);
        });
        // behind it a shelf, and barrels on their side
        Turned(4.45f, BackWall, 0, () =>
        {
            Shelf(4.2f);
            for (int i = 0; i < 4; i++) Barrel(Matrix4.CreateScale(0.92f) * Matrix4.CreateTranslation(0, -0.45f, 0) * Matrix4.CreateRotationX(MathF.PI / 2) * Matrix4.CreateTranslation(-1.65f + i, Floor + 0.42f, 0.5f));
            Block(0, 0.5f, 4.2f, 1);
        });
        foreach ((float x, float z) in new[] { (-4.6f, 1.3f), (-4.6f, 5.3f), (4.6f, 1.9f), (4.6f, 5.6f) }) Table(x, z);
        // two lanterns below the beams
        foreach (float x in new[] { -2.6f, 2.6f }) Lamp(new(x, 1.93f, 2.5f), 1, 0.9f);
        Lamp(new(2.6f, 1.93f, -0.85f), 1, 1.2f);          // in front of the counter
    }

    // Ceiling, beams and posts
    private void Frame()
    {
        Vector2 size = House.Building.Size - new Vector2(2 * OpenHouse.TimberWall);
        const float joists = Ceiling - 0.13f, beams = Ceiling - 0.35f;
        Box(Trim.Plank, new(0, Ceiling - 0.02f, 0), new(size.X, 0.04f, size.Y));
        for (float z = BackWall + 0.6f; z < size.Y / 2; z += 1.15f) Box(Trim.Beam, new(0, joists, z), new(size.X, 0.18f, 0.18f));
        foreach (float x in new[] { -2.6f, 2.6f })
        {
            Box(Trim.Beam, new(x, beams, (BackWall + size.Y / 2) / 2), new(0.28f, 0.27f, size.Y / 2 - BackWall));
            foreach (float z in new[] { 0.1f, 4.6f })
            {
                Box(Trim.Beam, new(x, (Floor + beams) / 2, z), new(0.26f, beams - Floor, 0.26f));
                Block(x, z, 0.26f, 0.26f);
                foreach (float side in new[] { -1f, 1f }) Bar(new(x, beams - 0.72f, z), new(x, beams - 0.08f, z + side * 0.68f), 0.16f);
            }
        }
        WallPosts(House.Building.Size, House.Rooms[0], Ceiling);
    }
}
