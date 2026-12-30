using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The wheel of the mill hangs in the river, and the water pushes its lowest boards ("undershot"). Its axle comes out of the southern
// wall of the mill, so it turns around the z axis.
internal static class MillWheel
{
    public const float Radius = 3.2f, Width = 1.6f;
    private const float AxleHeight = 2.55f;          // above the water
    private const float FromWall = 1.4f;           // from the wall to the middle of the wheel

    private static readonly Building Mill = Layout.Buildings.Single(b => b.Name == "Mill");

    public static Vector3 Position
    {
        get
        {
            Vector2 p = Mill.WorldPosition + Obstacle.Turn(new Vector2(1, Mill.Size.Y / 2 + FromWall), Mill.Radians);
            return new(p.X, AxleHeight, p.Y);
        }
    }

    // The outer edge is about as fast as the river. The river flows to the west (-x), and so does the lowest point of the wheel.
    public static float Angle(float time) => -time * Layout.FlowSpeed * 0.85f / Radius;

    public static Obstacle Obstacle => new(Position.Xz, 0, new(Radius, Width / 2 + 0.3f), Mill.Radians);

    // What turns
    public static MeshData CreateWheel()
    {
        const int boards = 16;
        var shapes = new Shapes();
        foreach (float side in new[] { -1f, 1f })
            Things.Wheel(shapes, Matrix4.CreateTranslation(0, 0, side * (Width / 2 - 0.1f)), Radius - 0.2f, 0.18f, 0.36f, boards, 8);
        for (int i = 0; i < boards; i++)
        {
            shapes.Place = Matrix4.CreateRotationZ((i + 0.5f) * MathF.Tau / boards);
            shapes.Material = Trim.Plank;
            shapes.Box(new(0, Radius - 0.4f, 0), new(0.1f, 0.8f, Width));
        }
        shapes.Place = Matrix4.CreateRotationX(MathF.PI / 2);
        shapes.Material = Trim.Beam;
        shapes.Rings(Vector3.Zero, [(0, 1.3f), (0.28f, 1.3f), (0.28f, -FromWall - 0.1f)], 8);
        return shapes.Finish();
    }

    // What carries its outer end
    public static MeshData CreateFrame()
    {
        var shapes = new Shapes { Material = Trim.Beam };
        const float z = 1.12f, wide = 0.95f, bottom = -AxleHeight - 1.6f;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 foot = new(side * wide, bottom), top = new(side * 0.34f, -0.1f);
            shapes.Place = Matrix4.CreateRotationZ(MathF.Atan2(foot.X - top.X, top.Y - foot.Y)) * Matrix4.CreateTranslation((foot.X + top.X) / 2, (foot.Y + top.Y) / 2, z);
            shapes.Box(Vector3.Zero, new(0.26f, (top - foot).Length + 0.3f, 0.26f));
        }
        shapes.Place = Matrix4.Identity;
        shapes.Box(new(0, -0.4f, z), new(1.1f, 0.24f, 0.36f));
        return shapes.Finish();
    }
}
