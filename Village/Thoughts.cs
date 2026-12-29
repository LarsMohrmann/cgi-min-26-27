namespace Village;

// What the hero thinks where the ways leave the village. The sentences belong to the story and are not part of this repository:
// they are read from the briefing in the documents folder, the lines that look like this: - „...“
internal static class Thoughts
{
    private const string Fallback = "I should not go any further.";

    public static string[] Load()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "bodenheuer", "dorf.md");
        if (!File.Exists(path)) return [Fallback];
        // the quotation marks are left out: the font of the engine only has Latin-1
        string[] found = File.ReadLines(path).Where(line => line.StartsWith("- „")).Select(line => line[3..].TrimEnd('“', ' ')).ToArray();
        return found.Length > 0 ? found : [Fallback];
    }
}
