using System.Diagnostics;
using StbImageSharp;
using StbImageWriteSharp;
using ColorComponents = StbImageSharp.ColorComponents;

namespace Tests;

// Draws scenes and compares the images with the ones in Tests/References ("golden images"). So a change of
// the engine that makes a picture look different is noticed, wherever the reason is.
// If a difference is intended: set the environment variable UPDATE_REFERENCES=1, run the tests once and
// look at the new images before committing them.
public class ImageTests
{
    // Another graphics card or driver calculates slightly different colors, so a few deviations are allowed.
    private const int AllowedColorDifference = 24;          // of 255
    private const double AllowedPixels = 0.005;             // part of all pixels

    // The physics scene is only compared before the objects collide: after a collision, tiny differences
    // between processors can lead to a different result.
    [Theory]
    [InlineData("steampunk", "final", "2.5")]
    [InlineData("steampunk", "normal", "0")]
    [InlineData("physics", "final", "1")]
    [InlineData("exhibition", "final", "0")]
    [InlineData("spotlights", "final", "0")]
    public void SceneLooksLikeTheReference(string scene, string view, string time)
    {
        string name = $"{scene}_{view}";
        string reference = Path.Combine(Repository.Root, "Tests", "References", name + ".png");
        string actual = Path.Combine(AppContext.BaseDirectory, "Images", name + ".png");
        Draw(Repository.Asset(scene + ".scene.json"), view, time, actual);

        if (Environment.GetEnvironmentVariable("UPDATE_REFERENCES") == "1")
        {
            File.Copy(actual, reference, overwrite: true);
            return;
        }

        string difference = Path.ChangeExtension(actual, ".difference.png");
        double part = Compare(reference, actual, difference);
        Assert.True(part <= AllowedPixels, $"{part:P2} of the pixels differ from the reference.\n" +
            $"Reference:  {reference}\nNow:        {actual}\nDifference: {difference} (white = different)");
    }

    // The painted styles have no reference image: they are an experiment and their look still changes. But they have
    // to work, change the image, and keep it recognizable.
    [Theory]
    [InlineData("oil")]
    [InlineData("watercolor")]
    [InlineData("brushstrokes")]
    [InlineData("finebrushstrokes")]
    public void PaintedImageStaysSimilar(string style)
    {
        string normal = Path.Combine(AppContext.BaseDirectory, "Images", $"painting_{style}_normal.png");
        string painted = Path.Combine(AppContext.BaseDirectory, "Images", $"painting_{style}.png");
        Draw(Repository.Asset("steampunk.scene.json"), "final", "0", normal);
        Draw(Repository.Asset("steampunk.scene.json"), "final", "0", painted, "--style", style);

        byte[] a = Load(normal).Data, b = Load(painted).Data;
        double difference = a.Zip(b, (x, y) => Math.Abs(x - y)).Average();
        Assert.InRange(difference, 3, 60);
    }

    private static void Draw(string scene, string view, string time, string image, params string[] more)
    {
        // the same build configuration (Debug or Release) as the tests: .../bin/Debug/net10.0/
        string[] output = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar)[^2..];
        string viewer = Path.Combine([Repository.Root, "SceneViewer", "bin", .. output, "SceneViewer.dll"]);
        using Process process = Process.Start(new ProcessStartInfo("dotnet",
            [viewer, scene, "--screenshot", image, "--view", view, "--time", time, "--size", "480x270", .. more]) { RedirectStandardError = true })!;
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, errors);
    }

    // The part of the pixels that differ clearly; they are white in the difference image.
    private static double Compare(string referencePath, string actualPath, string differencePath)
    {
        ImageResult reference = Load(referencePath), actual = Load(actualPath);
        Assert.Equal((reference.Width, reference.Height), (actual.Width, actual.Height));

        var difference = new byte[reference.Data.Length];
        int count = 0;
        for (int i = 0; i < difference.Length; i += 3)
        {
            bool differs = false;
            for (int c = 0; c < 3; c++) differs |= Math.Abs(reference.Data[i + c] - actual.Data[i + c]) > AllowedColorDifference;
            if (!differs) continue;
            count++;
            difference.AsSpan(i, 3).Fill(255);
        }

        using FileStream stream = File.Create(differencePath);
        new ImageWriter().WritePng(difference, reference.Width, reference.Height, StbImageWriteSharp.ColorComponents.RedGreenBlue, stream);
        return count / (double)(reference.Width * reference.Height);
    }

    private static ImageResult Load(string path)
    {
        Assert.True(File.Exists(path), $"{path} does not exist. Create references with UPDATE_REFERENCES=1.");
        return ImageResult.FromMemory(File.ReadAllBytes(path), ColorComponents.RedGreenBlue);
    }
}
