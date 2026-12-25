using System.Globalization;

namespace Engine.AI;

// Command line options with which an AI agent (or a script) looks at a program without using its window:
//   Example --screenshot out.png --view normal --dump scene.json
// If there is something to capture, the program runs without a visible window and ends by itself.
public sealed class AgentOptions
{
    private const int MaxTime = 3600;

    public string? ScreenshotPath { get; private set; }

    // File for the scene as JSON; "-" writes it to the console.
    public string? DumpPath { get; private set; }

    // Index into the view names passed to Parse.
    public int View { get; private set; }

    // The moment that is captured, in seconds after the start (0 = the initial state).
    public double Time { get; private set; }

    public int Width { get; private set; } = 1280;
    public int Height { get; private set; } = 720;

    public bool ShowUi { get; private set; } = true;

    public bool HasCapture => ScreenshotPath is not null || DumpPath is not null;

    // Throws an ArgumentException that says what is wrong and what is allowed.
    public static AgentOptions Parse(string[] args, string[] viewNames)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(viewNames);

        var options = new AgentOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i];
            switch (option)
            {
                case "--screenshot": options.ScreenshotPath = Value(); break;
                case "--dump": options.DumpPath = Value(); break;
                case "--no-ui": options.ShowUi = false; break;
                case "--view":
                    string view = Value();
                    options.View = Array.IndexOf(viewNames, view);
                    if (options.View < 0)
                        throw new ArgumentException($"Unknown view '{view}'. Allowed: {string.Join(", ", viewNames)}.");
                    break;
                case "--time":
                    string time = Value();
                    // always with a decimal point, whatever the language of the computer is
                    if (!double.TryParse(time, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                        || !(seconds >= 0 && seconds <= MaxTime))
                        throw new ArgumentException($"--time: '{time}' is not a time from 0 to {MaxTime} seconds. Example: --time 2.5.");
                    options.Time = seconds;
                    break;
                case "--size":
                    string size = Value();
                    string[] parts = size.Split('x');
                    if (parts.Length != 2) throw new ArgumentException($"'{size}' is not a size. Example: --size 1280x720.");
                    options.Width = PositiveNumber(parts[0]);
                    options.Height = PositiveNumber(parts[1]);
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{option}'.");
            }

            string Value()
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"The option {option} needs a value.");
                return args[++i];
            }

            int PositiveNumber(string text) =>
                int.TryParse(text, out int number) && number > 0
                    ? number
                    : throw new ArgumentException($"{option}: '{text}' is not a whole number greater than 0.");
        }
        return options;
    }

    public static string Usage(string[] viewNames) => $"""
        Without options the program opens its window. Options:
          --size 1280x720      size of the image or window
          --view NAME          {string.Join(", ", viewNames)}
          --no-ui              without the user interface
        Capture (no visible window, the program ends by itself):
          --screenshot FILE    save the image as PNG
          --dump FILE          save the scene as JSON ("-" = write it to the console)
          --time SECONDS       capture this moment, e.g. 2.5 (default 0 = the initial state)
        """;
}
