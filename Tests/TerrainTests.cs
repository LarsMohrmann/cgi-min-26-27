using Landscape;
using OpenTK.Mathematics;

namespace Tests;

public class TerrainTests
{
    [Fact]
    public void LakeIsUnderWaterAndMountainsAreHigh()
    {
        Assert.True(Terrain.Height(Terrain.LakeCenter.X, Terrain.LakeCenter.Y) < -5);
        float highest = 0;
        for (float x = -1200; x <= 1200; x += 40)
            for (float z = -1650; z <= -700; z += 40) highest = MathF.Max(highest, Terrain.Height(x, z));
        Assert.InRange(highest, 300, 1500);
    }

    // The tiles are calculated one by one: without cliffs in the height there are no gaps between them.
    [Fact]
    public void GroundHasNoCliffsAtTheShore()
    {
        for (float angle = 0; angle < MathF.Tau; angle += 0.05f)
        {
            Vector2 direction = new(MathF.Cos(angle), MathF.Sin(angle));
            for (float d = 0.6f; d < 1.6f; d += 0.01f)
            {
                Vector2 a = Terrain.LakeCenter + direction * Terrain.LakeSize * d, b = a + direction * 0.1f;
                Assert.InRange(MathF.Abs(Terrain.Height(a.X, a.Y) - Terrain.Height(b.X, b.Y)), 0, 0.3f);
            }
        }
    }

    [Fact]
    public void NormalPointsUp()
    {
        for (float x = -1000; x <= 1000; x += 90)
        {
            Vector3 normal = Terrain.Normal(x, -900);
            Assert.True(normal.Y > 0);
            Assert.InRange(normal.Length, 0.999f, 1.001f);
        }
    }
}
