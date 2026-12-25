using Engine.AI;

namespace SceneServer;

// The folder the AI may work in, and the scene that is open. The scene itself is not kept in memory: every
// tool reads the file again, so a person can change it in an editor at the same time.
internal sealed class SceneFolder(string root)
{
    private string? _scenePath;

    public string Root { get; } = root;

    // Only one change at a time, even if the assistant calls several tools at once.
    public Lock Lock { get; } = new();

    public string ScenePath
    {
        get => _scenePath ?? throw new ArgumentException($"No scene is open, call open_scene first. {ListScenes()}");
        set => _scenePath = value;
    }

    // Translates a name from the AI into a path and refuses everything outside of the folder.
    public string Resolve(string name)
    {
        string path = Path.GetFullPath(Path.Combine(Root, name));
        if (!SceneFile.IsInside(path, Root)) throw new ArgumentException($"'{name}' is outside of the allowed folder.");
        if (!path.EndsWith(".scene.json", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"The name of a scene has to end with .scene.json, not '{name}'.");
        return path;
    }

    public string ListScenes()
    {
        string[] scenes = Files(".scene.json").ToArray();
        return scenes.Length == 0 ? "There are no scenes yet." : $"Scenes: {string.Join(", ", scenes)}";
    }

    // Files with one of these endings, relative to the folder
    public IEnumerable<string> Files(params string[] endings) =>
        Directory.EnumerateFiles(Root, "*", new EnumerationOptions { RecurseSubdirectories = true })
            .Where(file => endings.Any(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))
            .Order();
}
