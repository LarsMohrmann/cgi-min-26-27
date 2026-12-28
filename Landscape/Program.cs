using System.Globalization;
using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using Painting;

namespace Landscape;

//   Landscape                                      window, begins with a ride around the lake
//   Landscape --walk --style finebrushstrokes      walk around yourself
//   Landscape --style watercolor --evening         looks painted (also oil, brushstrokes, finebrushstrokes), in the evening
//   Landscape --screenshot out.png                 one image, without a visible window
//   Landscape --look x,y,z,x,y,z                   camera position and target
//   Landscape --benchmark 300                      measures the time per frame
internal static class Program
{
    private static readonly string[] Views = ["final"];

    private static int Main(string[] args)
    {
        AgentOptions options;
        StartOptions start;
        try
        {
            // our own options are taken out of the list, the rest is for AgentOptions
            var rest = new List<string>(args);
            float[]? look = TakeValue(rest, "--look")?.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            if (look is not null && look.Length != 6) throw new ArgumentException("--look needs six numbers: x,y,z,x,y,z");
            start = new StartOptions(PaintingEffect.ParseStyle(TakeValue(rest, "--style")), rest.Remove("--evening") ? TimeOfDay.Evening : Enum.Parse<TimeOfDay>(TakeValue(rest, "--time-of-day") ?? "day", ignoreCase: true), look, rest.Remove("--no-faces"), rest.Remove("--hut") ? Place.Hut : rest.Remove("--group") ? Place.Group : Place.Lake, rest.Remove("--walk"),
                rest.Remove("--volumetric-clouds"), !rest.Remove("--no-vignette"),
                int.Parse(TakeValue(rest, "--benchmark") ?? "0", CultureInfo.InvariantCulture));
            options = AgentOptions.Parse(rest.ToArray(), Views);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("  --style NAME         oil, watercolor, brushstrokes or finebrushstrokes\n  --time-of-day NAME   day, afternoon, evening, night or storm\n  --evening            the same as --time-of-day evening\n  --group              begins at the people around the fire\n  --hut                begins at the door of a hut\n  --walk               begins with walking, also together with --group or --hut\n  --no-vignette        the corners of a painting are not darker\n  --volumetric-clouds  clouds with real thickness, slower\n  --no-faces           people without faces\n  --look X,Y,Z,X,Y,Z   camera position and target\n  --benchmark FRAMES   measures the time per frame");
            Console.Error.WriteLine(AgentOptions.Usage(Views));
            return 2;
        }

        bool isHidden = options.HasCapture || start.Benchmark > 0;
        var settings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            StartVisible = !isHidden,
            WindowBorder = isHidden ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = "Landscape",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };
        using var window = new LandscapeWindow(settings, options, start);
        window.Run();
        return 0;
    }

    private static string? TakeValue(List<string> args, string name)
    {
        int at = args.IndexOf(name);
        if (at < 0) return null;
        if (at + 1 >= args.Count) throw new ArgumentException($"{name} needs a value.");
        string value = args[at + 1];
        args.RemoveRange(at, 2);
        return value;
    }
}
