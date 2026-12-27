using Landscape;
using OpenTK.Mathematics;

namespace Tests;

public class PlantsTests
{
    [Fact]
    public void PlantsStandOnTheGroundAndNotInTheLake()
    {
        int trees = 0;
        for (int tile = 0; tile < Terrain.TileCount; tile++)
        {
            List<Vector4>[] places = Plants.FindPlaces(tile);
            foreach (Vector4 p in places.SelectMany(list => list))
            {
                float ground = Terrain.Height(p.X, p.Z);
                Assert.True(ground > 0, $"in the water: {p}");
                Assert.InRange(ground - p.Y, 0, 0.5f);
            }
            foreach (Vector4 tree in places[(int)Plants.Kind.Conifer].Concat(places[(int)Plants.Kind.Broadleaf]))
            {
                trees++;
                Assert.True(Terrain.Normal(tree.X, tree.Z).Y >= 0.8f, $"too steep: {tree}");
            }
        }
        Assert.InRange(trees, 5000, 60000);
    }

    [Fact]
    public void SameTileGetsTheSamePlants() => Assert.Equal(Plants.FindPlaces(150), Plants.FindPlaces(150));
}
