using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using Painting;

namespace SceneViewer;

// Shows a scene file (*.scene.json) and loads it again whenever it changes:
//   SceneViewer my.scene.json                              window with hot reload
//   SceneViewer my.scene.json --screenshot out.png         one image, without a visible window
//   SceneViewer my.scene.json --style oil                  looks painted, also watercolor, brushstrokes, finebrushstrokes
//   SceneViewer my.scene.json --check                      only checks the file, without graphics
//   SceneViewer --schema scene.schema.json                 writes the JSON schema of the format
// Exit code: 0 = ok, 1 = problem with the scene, 2 = wrong command line.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--schema", string schemaPath])
        {
            File.WriteAllText(schemaPath, SceneFile.Schema());
            return 0;
        }

        AgentOptions options;
        PaintingStyle style = PaintingStyle.None;
        try
        {
            if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException("The scene file is missing.");
            // our own option is taken out of the list, the rest is for AgentOptions
            int at = Array.IndexOf(args, "--style");
            if (at > 0)
            {
                style = PaintingEffect.ParseStyle(at + 1 < args.Length ? args[at + 1] : "");
                args = [.. args[..at], .. args[(at + 2)..]];
            }
            options = AgentOptions.Parse(args is [_, "--check"] ? [] : args[1..], SceneRenderer.Views);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("SceneViewer FILE.scene.json [options]   |   SceneViewer FILE.scene.json --check   |   SceneViewer --schema FILE");
            Console.Error.WriteLine("  --style NAME         oil, watercolor, brushstrokes or finebrushstrokes");
            Console.Error.WriteLine(AgentOptions.Usage(SceneRenderer.Views));
            return 2;
        }

        try
        {
            SceneFile file = SceneFile.Load(args[0]);
            if (args is [_, "--check"])
            {
                Console.WriteLine("ok");
                return 0;
            }
            return Show(file, options, style);
        }
        catch (SceneFileException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException or InvalidOperationException or ArgumentException)
        {
            // the scene file is fine, but one of its images or models cannot be read
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static int Show(SceneFile file, AgentOptions options, PaintingStyle style)
    {
        var windowSettings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            // a capture needs no visible window; without a border it can be larger than the monitor
            StartVisible = !options.HasCapture,
            WindowBorder = options.HasCapture ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = $"Scene viewer — {Path.GetFileName(file.Path)}",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };
        using var window = new ViewerWindow(windowSettings, file, options, style);
        if (options.HasCapture && window.FramebufferSize != windowSettings.ClientSize)
        {
            Console.Error.WriteLine($"The image size {options.Width}x{options.Height} is not possible here " +
                                    $"(the window became {window.FramebufferSize.X}x{window.FramebufferSize.Y}).");
            return 1;
        }
        window.Run();
        return 0;
    }
}
