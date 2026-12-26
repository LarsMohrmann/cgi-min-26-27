using Engine.Geometry;
using Engine.Lighting;
using OpenTK.Mathematics;

namespace Tests;

public class SpotLightTests
{
    // Lights outside the view are left out with this sphere: if it were too small, light would suddenly disappear.
    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(60)]
    [InlineData(80)]
    public void BoundingSphereContainsTheWholeLight(float angle)
    {
        var light = new SpotLight { Position = new(3, 5, -2), Direction = new(1, -2, 0.5f), Range = 12, AngleDegrees = angle };
        (Vector3 center, float radius) = light.BoundingSphere;
        Vector3 side = Vector3.Cross(light.Direction, Vector3.UnitZ).Normalized();
        Assert.True(Vector3.Distance(light.Position, center) <= radius + 0.001f);
        for (float a = -angle; a <= angle; a += angle / 10)
        {
            (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(a));
            Vector3 end = light.Position + (light.Direction * cos + side * sin) * light.Range;
            Assert.True(Vector3.Distance(end, center) <= radius + 0.001f, $"{a} degrees");
        }
    }

    // Counter-clockwise seen from outside, otherwise the light volume would show its wrong side
    [Fact]
    public void ConeFacesLookOutwards()
    {
        MeshData cone = Primitives.CreateCone(2, 3, 8);
        var inside = new Vector3(0, -2, 0);
        for (int i = 0; i < cone.Indices.Length; i += 3)
        {
            Vector3 a = cone.Vertices[(int)cone.Indices[i]].Position, b = cone.Vertices[(int)cone.Indices[i + 1]].Position, c = cone.Vertices[(int)cone.Indices[i + 2]].Position;
            Vector3 normal = Vector3.Cross(b - a, c - a);
            Assert.True(Vector3.Dot(normal, a - inside) > 0, $"triangle {i / 3}");
            Assert.True(Vector3.Dot(normal, cone.Vertices[(int)cone.Indices[i + 1]].Normal) > 0, $"normal of triangle {i / 3}");
        }
    }
}
