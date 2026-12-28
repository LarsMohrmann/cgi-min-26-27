using Landscape;

namespace Tests;

public class LightningTests
{
    // Many flashes per second can cause seizures: never more than three.
    [Fact]
    public void LightningFlashesRarely()
    {
        const float step = 0.01f;
        var begins = new List<float>();
        for (float t = step; t < 300; t += step)
            if (Lightning.At(t).Strength > Lightning.At(t - step).Strength + 0.2f) begins.Add(t);

        Assert.InRange(begins.Count, 40, 80);
        for (int i = 2; i < begins.Count; i++) Assert.True(begins[i] - begins[i - 2] > 1, $"three flashes within a second at {begins[i]}");
    }
}
