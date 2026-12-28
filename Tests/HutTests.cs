using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Tests;

public class HutTests
{
    private static readonly HutShape Hut = new();
    private static readonly MeshData Mesh = HutShapes.Create(Hut);

    // The light pass calculates with the openings, the mesh is built from them: both have to fit together.
    [Fact]
    public void OpeningsAreReallyOpen()
    {
        foreach (Opening o in Hut.Openings)
        {
            bool front = o.Center.Z >= Hut.HalfLength;
            Vector3 outward = front ? Vector3.UnitZ : Vector3.UnitX * MathF.Sign(o.Center.X);
            Assert.False(IsBlocked(o.Center - outward * 0.05f, o.Center + outward * 0.25f), $"{o} is blocked");
        }
        Assert.True(IsBlocked(new(0.6f, 0.4f, Hut.HalfLength - 0.05f), new(0.6f, 0.4f, Hut.HalfLength + 0.25f)), "there should be a wall");
    }

    // The fire must not be inside of the chimney, and one has to see it through the door.
    [Fact]
    public void LightReachesTheDoor() => Assert.False(IsBlocked(Hut.Light, Hut.Door.Center + new Vector3(0, 0.3f, 1)));

    [Fact]
    public void NothingGrowsInTheHut()
    {
        Assert.True(Huts.Covers(new(-22, 173.5f), 0));
        Assert.False(Huts.Covers(People.Center, 3));
    }

    // Does the line hit one of the triangles?
    private static bool IsBlocked(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        for (int i = 0; i < Mesh.Indices.Length; i += 3)
        {
            Vector3 a = At(i), ab = At(i + 1) - a, ac = At(i + 2) - a;
            Vector3 p = Vector3.Cross(d, ac);
            float determinant = Vector3.Dot(ab, p);
            if (MathF.Abs(determinant) < 1e-9f) continue;
            float u = Vector3.Dot(from - a, p) / determinant;
            Vector3 q = Vector3.Cross(from - a, ab);
            float v = Vector3.Dot(d, q) / determinant, t = Vector3.Dot(ac, q) / determinant;
            if (u >= 0 && v >= 0 && u + v <= 1 && t is >= 0 and <= 1) return true;
        }
        return false;
    }

    private static Vector3 At(int i) => Mesh.Vertices[Mesh.Indices[i]].Position;
}
