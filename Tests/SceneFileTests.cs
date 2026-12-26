using Engine.AI;
using Engine.Gltf;

namespace Tests;

public sealed class SceneFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scene-tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Theory]
    [InlineData("steampunk")]
    [InlineData("physics")]
    [InlineData("exhibition")]
    [InlineData("spotlights")]
    public void ExampleScenesAreValidAndSurviveSaving(string name)
    {
        SceneFile file = SceneFile.Load(Repository.Asset(name + ".scene.json"));
        // saved next to the original, because the file names in a scene are relative
        string copy = Repository.Asset($"{name}-{Guid.NewGuid():N}.scene.json");
        try
        {
            SceneFile.Save(copy, file.Data);
            Assert.Equal(file.ToText(), SceneFile.Load(copy).ToText());
        }
        finally
        {
            File.Delete(copy);
        }
    }

    // Every mistake has to be explained: what is wrong and what is allowed.
    [Theory]
    [InlineData("""{ "nodes": [{ "name": "A", "positon": [0, 0, 0] }] }""", "Unknown property 'positon'")]
    [InlineData("""{ "nodes": [{ "name": "A", "position": [0, 0] }] }""", "Expected three numbers")]
    [InlineData("""{ "nodes": [{ "mesh": "cube" }] }""", "Missing: 'name'")]
    [InlineData("""{ "nodes": [{ "name": "A", "mesh": "cube", "material": "gold" }] }""", "unknown material 'gold'")]
    [InlineData("""{ "nodes": [{ "name": "A" }, { "name": "A" }] }""", "already a node with this name")]
    [InlineData("""{ "materials": { "a": { "roughness": 2 } } }""", "outside of 0 to 1")]
    [InlineData("""{ "environment": "sky.hdr" }""", "does not exist")]
    [InlineData("""{ "rendering": { "toneMapping": "Filmic" } }""", "Expected one of: Off, Reinhard, Exposure, Aces")]
    [InlineData("""{ "nodes": [{ "name": "A", "body": { "type": "Dynamic" } }] }""", "a body needs a mesh")]
    [InlineData("", "The file is empty")]
    public void MistakesAreExplained(string text, string expected)
    {
        var exception = Assert.Throws<SceneFileException>(() => SceneFile.Load(Write("a.scene.json", text)));
        Assert.Contains(expected, exception.Message);
    }

    [Fact]
    public void WrongChangeDoesNotTouchTheFile()
    {
        string path = Write("a.scene.json", """{ "nodes": [{ "name": "A" }] }""");
        string before = File.ReadAllText(path);
        Assert.Throws<SceneFileException>(() => SceneFile.Edit(path, scene => scene["nodes"]![0]!["material"] = "gold"));
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void FilesOutsideOfTheAllowedFolderAreRefused()
    {
        string path = Write("a.scene.json", """{ "environment": "../sky.hdr" }""");
        var exception = Assert.Throws<SceneFileException>(() => SceneFile.Load(path, _folder));
        Assert.Contains("outside of the allowed folder", exception.Message);
    }

    [Fact]
    public void SchemaFileIsUpToDate() => Assert.Equal(SceneFile.Schema(),
        File.ReadAllText(Repository.Asset("scene.schema.json")).ReplaceLineEndings("\n"));

    [Fact]
    public void GltfModelIsReadWithItsMaterials()
    {
        GltfModel lantern = GltfModel.Load(Repository.Asset("lantern.glb"));
        Assert.Equal(["dark iron", "candle glow"], lantern.Parts.Select(p => p.Name));
        Assert.Equal(0, lantern.Bounds.Min.Y, 0.001f);
        Assert.Equal(1.18f, lantern.Bounds.Max.Y, 0.001f);
        Assert.Equal(6, lantern.Parts[1].Material.EmissionColor.X, 0.001f);
        Assert.Empty(lantern.Warnings);
    }

    [Fact]
    public void GltfModelCannotReadFilesOutsideOfItsFolder()
    {
        string path = Write("a.gltf", """{ "asset": { "version": "2.0" }, "buffers": [{ "uri": "../secret.bin", "byteLength": 4 }] }""");
        Assert.Contains("outside of its folder", Assert.Throws<InvalidDataException>(() => GltfModel.Load(path)).Message);
    }
}
