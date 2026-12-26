using System.Runtime.CompilerServices;

namespace Tests;

// Where the files of the repository are, independent of the folder the tests are started in
internal static class Repository
{
    public static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, ".."));
    public static string Asset(string name) => Path.Combine(Root, "Example", "Assets", name);
    private static string ThisFile([CallerFilePath] string path = "") => path;
}
