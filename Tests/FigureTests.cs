using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Tests;

public class FigureTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PersonStandsOnTheGroundAndHasTheRightHeight(bool face)
    {
        MeshData person = FigureShapes.Person(new PersonShape { Height = 1.80f }, face);
        Assert.InRange(person.Bounds.Min.Y, -0.02f, 0.02f);
        Assert.InRange(person.Bounds.Max.Y, 1.74f, 1.86f);
    }

    // Triangles in the wrong order would make a ball visible from inside only. The volume of a closed surface is
    // positive when all triangles are counter-clockwise seen from outside.
    [Fact]
    public void SurfacesPointOutwards()
    {
        var ball = new FigureShapes();
        ball.Ball(new Vector3(1, 2, 3), new Vector3(0.5f), Part.Skin);
        Assert.InRange(Volume(ball.Finish()), 0.40f, 0.53f);        // exact: 0.52
        var tube = new FigureShapes();
        tube.Tube([(Vector3.Zero, new Vector2(0.5f), 0), (new Vector3(0, 2, 0), new Vector2(0.5f), 0)], Part.Skin, 24);
        Assert.InRange(Volume(tube.Finish()), 1.45f, 1.58f);        // exact: 1.57
    }

    private static float Volume(MeshData mesh)
    {
        float volume = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 At(int k) => mesh.Vertices[mesh.Indices[i + k]].Position;
            volume += Vector3.Dot(At(0), Vector3.Cross(At(1), At(2))) / 6;
        }
        return volume;
    }
}
