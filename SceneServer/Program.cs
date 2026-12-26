using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SceneServer;

// An MCP server (Model Context Protocol): AI assistants start this program and call its tools
// (SceneTools) to open, change and look at scene files.
//   SceneServer FOLDER      the tools can only reach scenes and assets inside this folder
// The messages go over the standard input and output, so nothing else may be written there.
internal static class Program
{
    private const string Instructions = """
        Builds and changes 3D scenes for a small OpenGL engine. A scene is a JSON file; every change is checked and saved.
        Work in a loop: open_scene, change something (set_scene, set_material, set_node), then look at it with screenshot.
        Do not assume that a change looks right: check it in the image, also from other camera positions.
        Objects can move (spin, move) and take part in the physics (body): check that with simulate and with
        screenshot at a later time.
        dump_scene tells which pixel of the screenshot belongs to which node. list_assets shows the usable files,
        get_format all properties. Units are meters, y is up, the ground is usually at y = 0.
        To put a mesh on a surface, use its size and lowest point from list_assets and check worldBounds in dump_scene.
        """;

    private static int Main(string[] args)
    {
        if (args.Length != 1 || !Directory.Exists(args[0]))
        {
            Console.Error.WriteLine("SceneServer FOLDER   (the folder with the scenes and assets)");
            return 2;
        }

        // OpenGL and the window system belong to the main thread, the server runs on other threads.
        using var renderThread = new RenderThread();

        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddSingleton(renderThread);
        builder.Services.AddSingleton(new SceneFolder(Path.GetFullPath(args[0])));
        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new() { Name = "cgi-min-scenes", Version = "1.0" };
                options.ServerInstructions = Instructions;
            })
            .WithStdioServerTransport()
            .WithTools<SceneTools>();

        Task server = builder.Build().RunAsync();
        server.ContinueWith(_ => renderThread.Stop());      // the assistant has closed the connection
        renderThread.Run();
        server.GetAwaiter().GetResult();
        return 0;
    }
}
