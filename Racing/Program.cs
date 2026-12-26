using System.Globalization;
using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;

namespace Racing;

//   Racing                                         play
//   Racing --evening                               start in the evening
//   Racing --screenshot out.png --time 20          image after the test driver has driven for 20 seconds
//   Racing --report 3                              the test driver drives 3 laps without graphics and reports
internal static class Program
{
    private static int Main(string[] args)
    {
        var track = new Track(Path.Combine(AppContext.BaseDirectory, "Assets", "coast.points.json"));
        if (args is ["--report", string laps]) return Report(track, int.Parse(laps, CultureInfo.InvariantCulture));

        AgentOptions options;
        try
        {
            options = AgentOptions.Parse(args.Where(a => a != "--evening").ToArray(), ["final"]);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("  --evening            evening instead of day\n  --report LAPS        test drive without graphics");
            Console.Error.WriteLine(AgentOptions.Usage(["final"]));
            return 2;
        }

        var settings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            StartVisible = !options.HasCapture,
            WindowBorder = options.HasCapture ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = "Racing",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };
        using var game = new RacingGame(settings, options, track, args.Contains("--evening"));
        game.Run();
        return 0;
    }

    // How does the track drive? Without graphics, a lap takes a fraction of a second.
    private static int Report(Track track, int laps)
    {
        var car = new Car(track, track.Length - 12);
        var driver = new Driver(track, new RacingLine(track));
        var timer = new LapTimer(track);
        const float Step = 1 / 60f;
        double time = 0, onGrass = 0, sum = 0;
        int hits = 0;
        float fastest = 0, slowest = float.MaxValue;
        bool wasHit = false;
        while (timer.Laps.Count < laps && time < 300 * laps)
        {
            car.Update(driver.Drive(car), Step);
            timer.Update(car, time += Step);
            sum += car.Speed * Step;
            if (car.WheelsOnGrass > 0) onGrass += Step;
            if (car.Impact > 0 && !wasHit) { hits++; Console.WriteLine(FormattableString.Invariant($"hit the guard rail at {car.Place.Distance:0} m")); }
            wasHit = car.Impact > 0;
            fastest = MathF.Max(fastest, car.Speed);
            if (time > 8) slowest = MathF.Min(slowest, car.Speed);
        }
        Console.WriteLine($"laps: {string.Join(", ", timer.Laps.Select(l => LapTimer.Format(l)))}");
        Console.WriteLine(FormattableString.Invariant(
            $"speed: {slowest * 3.6f:0} to {fastest * 3.6f:0} km/h, average {sum / time * 3.6:0}; wheels on grass {onGrass:0.0} s; guard rail {hits} times"));
        return timer.Laps.Count == laps ? 0 : 1;
    }
}
