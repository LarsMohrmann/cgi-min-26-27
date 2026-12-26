using Engine.Physics;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Tests;

// Compares the physics with values that can be calculated by hand.
public class PhysicsTests
{
    private const float Step = 1 / 60f;
    private const float Gravity = 9.81f;

    private static PhysicsWorld WorldWithGround(float friction = 0.5f)
    {
        var world = new PhysicsWorld();
        world.AddFixed(new SceneNode("Ground"), new Collider.Box(new Vector3(200, 1, 200)) { Offset = new Vector3(0, -0.5f, 0) }, friction);
        return world;
    }

    private static void Run(PhysicsWorld world, float seconds)
    {
        for (int i = 0; i < seconds / Step; i++) world.Step(Step);
        world.ApplyPoses();
    }

    [Fact]
    public void FallingObjectCoversHalfGTimesTimeSquared()
    {
        using var world = new PhysicsWorld();
        var ball = new SceneNode("Ball");
        world.AddDynamic(ball, new Collider.Sphere(1));
        Run(world, 1);
        Assert.Equal(-Gravity / 2, ball.Position.Y, 0.15f);
    }

    [Theory]
    [InlineData(0.2f)]
    [InlineData(0.5f)]
    public void SlidingBoxStopsAfterVSquaredOver2MuG(float friction)
    {
        using PhysicsWorld world = WorldWithGround(friction);
        var box = new SceneNode("Box") { Position = new Vector3(0, 0.5f, 0) };
        world.AddDynamic(box, new Collider.Box(Vector3.One), friction: friction, velocity: new Vector3(5, 0, 0));
        Run(world, 5);
        Assert.Equal(5 * 5 / (2 * friction * Gravity), box.Position.X, 0.1f);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.8f)]
    public void BallBouncesBackToHeightTimesBouncinessSquared(float bounciness)
    {
        using PhysicsWorld world = WorldWithGround();
        var ball = new SceneNode("Ball") { Position = new Vector3(0, 5.5f, 0) };
        world.AddDynamic(ball, new Collider.Sphere(0.5f), bounciness: bounciness);

        float highest = 0;
        bool hasBounced = false;
        float before = ball.Position.Y;
        for (int i = 0; i < 180; i++)
        {
            world.Step(Step);
            world.ApplyPoses();
            hasBounced |= ball.Position.Y > before;
            if (hasBounced) highest = MathF.Max(highest, ball.Position.Y - 0.5f);
            before = ball.Position.Y;
        }
        float expected = 5 * bounciness * bounciness;
        Assert.InRange(highest, 0.8f * expected, 1.05f * expected);
    }

    [Fact]
    public void ElevatorTakesTheBoxAlong()
    {
        using var world = new PhysicsWorld();
        var elevator = new SceneNode("Elevator");
        var box = new SceneNode("Box") { Position = new Vector3(0, 0.6f, 0) };
        world.AddMoved(elevator, new Collider.Box(new Vector3(3, 0.2f, 3)));
        world.AddDynamic(box, new Collider.Box(Vector3.One));
        for (int i = 0; i < 120; i++)
        {
            elevator.Position += new Vector3(0, Step, 0);
            world.Step(Step);
        }
        world.ApplyPoses();
        Assert.Equal(elevator.Position.Y + 0.6f, box.Position.Y, 0.05f);
    }

    [Fact]
    public void SameStepsLeadToTheSameResult()
    {
        Assert.Equal(Pile(), Pile());

        static Vector3[] Pile()
        {
            using PhysicsWorld world = WorldWithGround();
            SceneNode[] nodes = Enumerable.Range(0, 30).Select(i => new SceneNode($"{i}") { Position = new Vector3(i % 5 * 0.3f, 1 + i * 0.8f, i % 3 * 0.4f) }).ToArray();
            foreach (SceneNode node in nodes) world.AddDynamic(node, new Collider.Box(Vector3.One));
            Run(world, 5);
            return nodes.Select(n => n.Position).ToArray();
        }
    }
}
