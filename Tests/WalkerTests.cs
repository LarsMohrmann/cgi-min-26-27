using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Tests;

public class WalkerTests
{
    private const float Frame = 1 / 60f;
    private static readonly HutShape[] Shapes = [new(), new() { HalfWidth = 1.7f, HalfLength = 2.1f, WallHeight = 2.1f, RidgeHeight = 3.8f, PlankWalls = true }];
    private static readonly (Vector2 Place, float Angle)[] Places = [(new(-22, 173.5f), 0.50f), (new(-6, 171.5f), -0.42f)];

    private static Walker At(Vector2 position)
    {
        var walker = new Walker(new Obstacles([]));
        walker.Place(position, -Vector3.UnitZ);
        return walker;
    }

    // Looks at the target and walks for some time
    private static void WalkTo(Walker walker, Vector2 target, float seconds, bool isFast = false, float frame = Frame)
    {
        for (float t = 0; t < seconds && (target - walker.Position).Length > 0.1f; t += frame)
        {
            Vector2 d = target - walker.Position;
            walker.Look(MathF.Atan2(d.X, -d.Y) - walker.Yaw, 0);
            walker.Walk(0, 1, isFast, frame);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OneCanWalkThroughTheDoorToTheFire(int hut)
    {
        Vector2 World(float x, float z) => Places[hut].Place + Obstacle.Turn(new(x, z), Places[hut].Angle);
        float length = Shapes[hut].HalfLength;
        Walker walker = At(World(-0.35f, length + 2));
        foreach (Vector2 target in new[] { World(-0.35f, length - 0.6f), World(0.32f, length - 1.3f), World(0.32f, -length + 1.4f) })
        {
            WalkTo(walker, target, 6);
            Assert.True((walker.Position - target).Length < 0.15f, $"stopped at {walker.Position}, wanted {target}");
        }
        Assert.Equal(Huts.FloorAt(walker.Position)!.Value + Walker.EyeHeight, walker.Eye.Y, 0.02f);
    }

    // Even when running, and with a very slow computer
    [Theory]
    [InlineData(1 / 60f)]
    [InlineData(0.1f)]
    public void WallsStopFromAllSides(float frame)
    {
        for (int hut = 0; hut < 2; hut++)
            for (float angle = 0; angle < MathF.Tau; angle += 0.3f)
            {
                Vector2 outside = Obstacle.Turn(new(MathF.Sin(angle) * 5.5f, MathF.Cos(angle) * 5.5f), Places[hut].Angle);
                if (MathF.Cos(angle) > 0.5f) continue;      // the side with the door
                Walker walker = At(Places[hut].Place + outside);
                for (float t = 0; t < 3; t += frame)
                {
                    WalkTo(walker, Places[hut].Place, frame, true, frame);
                    Vector2 local = Obstacle.Turn(walker.Position - Places[hut].Place, -Places[hut].Angle);
                    Assert.False(MathF.Abs(local.X) < Shapes[hut].HalfWidth && MathF.Abs(local.Y) < Shapes[hut].HalfLength, $"inside of hut {hut}, from {angle}");
                }
            }
    }

    // Where one can stand, the body must not be in a wall, a table or another thing of the mesh.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ObstaclesFitToTheMeshOfTheHut(int hut)
    {
        HutShape shape = Shapes[hut];
        MeshData mesh = HutShapes.Create(shape);
        Obstacle[] obstacles = shape.Obstacles().ToArray();
        int free = 0;
        for (float x = -3.5f; x < 3.5f; x += 0.15f)
            for (float z = -4; z < 4.5f; z += 0.15f)
            {
                if (obstacles.Any(o => o.Touches(new(x, z), Walker.BodyRadius))) continue;
                free++;
                foreach (float y in new[] { 0.45f, 1.0f, 1.6f })
                    foreach (Vector3 side in new[] { Vector3.UnitX, Vector3.UnitZ })
                        Assert.False(IsBlocked(mesh, new Vector3(x, y, z) - side * 0.15f, new Vector3(x, y, z) + side * 0.15f), $"something at {x}, {y}, {z}");
            }
        Assert.True(free > 500);
    }

    [Fact]
    public void NobodyWalksIntoTheLake()
    {
        Walker walker = At(new(20, 190));
        WalkTo(walker, Terrain.LakeCenter, 40, true);
        Assert.InRange(Terrain.Height(walker.Position.X, walker.Position.Y), -0.36f, 0.3f);
    }

    [Fact]
    public void TreesStopButOneSlidesAlongThem()
    {
        int tile = Terrain.TileAt(new(-300, 100));
        Vector4 tree = Plants.FindPlaces(tile)[(int)Plants.Kind.Conifer][0];
        Walker walker = At(tree.Xz + new Vector2(0.1f, 6));
        for (float t = 0; t < 15; t += Frame)
        {
            walker.Walk(0, 1, false, Frame);        // to the north
            Assert.DoesNotContain(new Obstacles([]).Near(walker.Position), o => o.Touches(walker.Position, Walker.BodyRadius));
        }
        Assert.True(walker.Position.Y < tree.Z, "did not come past the tree");
    }

    private static bool IsBlocked(MeshData mesh, Vector3 from, Vector3 to)
    {
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 At(int k) => mesh.Vertices[mesh.Indices[i + k]].Position;
            if (Triangles.Hit(from, to, At(0), At(1), At(2))) return true;
        }
        return false;
    }
}
