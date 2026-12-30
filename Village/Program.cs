using System.Globalization;
using Engine.AI;
using Landscape;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using Painting;

namespace Village;

//   Village                                        window, begins on the jetty
//   Village --style finebrushstrokes               looks painted (also oil, watercolor, brushstrokes)
//   Village --spacing 0.8                          the whole village closer together
//   Village --screenshot out.png --place 2         one image, without a visible window
//   Village --screenshot out.png --frames 8        several consecutive frames: out-0.png, out-1.png, ...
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
            float Number(string name, float normal) => TakeValue(rest, name) is string text ? float.Parse(text, CultureInfo.InvariantCulture) : normal;

            // before anything asks for a place
            Layout.Spacing = Number("--spacing", Layout.Spacing);
            if (Layout.Spacing is not (>= 0.5f and <= 2)) throw new ArgumentException("--spacing needs a number from 0.5 to 2.");
            Layout.FlowSpeed = Number("--flow", Layout.FlowSpeed);

            float[]? Numbers(string name) => TakeValue(rest, name)?.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            float[]? look = Numbers("--look");
            if (look is not null && look.Length != 6) throw new ArgumentException("--look needs six numbers: x,y,z,x,y,z");
            float[] drift = Numbers("--drift") ?? [0, 0, 0];
            if (drift.Length != 3) throw new ArgumentException("--drift needs three numbers: x,y,z");
            int place = (int)Number("--place", 1);
            if (place < 0 || place > Layout.Places.Length) throw new ArgumentException($"--place needs a number from 0 to {Layout.Places.Length}.");
            TimeOfDay time = Enum.Parse<TimeOfDay>(TakeValue(rest, "--time-of-day") ?? "day", ignoreCase: true);
            start = new StartOptions(PaintingEffect.ParseStyle(TakeValue(rest, "--style")), time, place, look, drift, !rest.Remove("--no-vignette"),
                Math.Max((int)Number("--frames", 1), 1), (int)Number("--benchmark", 0), rest.Remove("--open-doors"));
            options = AgentOptions.Parse(rest.ToArray(), Views);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("  --style NAME         oil, watercolor, brushstrokes or finebrushstrokes\n  --time-of-day NAME   day, afternoon, evening, night or storm\n  --place NUMBER       1 to 6, as the keys; 0 = from above\n  --spacing FACTOR     distances in the village, 1 = as in the plan\n  --flow SPEED         of the river in meters per second, negative = the other way\n  --no-vignette        the corners of a painting are not darker\n  --look X,Y,Z,X,Y,Z   camera position and target\n  --drift X,Y,Z        moves the --look camera from one screenshot to the next, to see whether something flickers\n  --frames COUNT       consecutive screenshots\n  --open-doors         all doors one can open are open\n  --benchmark FRAMES   measures the time per frame");
            Console.Error.WriteLine(AgentOptions.Usage(Views));
            return 2;
        }

        bool isHidden = options.HasCapture || start.Benchmark > 0;
        var settings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            StartVisible = !isHidden,
            WindowBorder = isHidden ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = "Village",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };
        using var window = new VillageWindow(settings, options, start);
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
