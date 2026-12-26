using System.Globalization;
using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;

namespace Racing;

//   Racing                                         play
//   Racing --evening                               start in the evening
//   Racing --screenshot out.png --time 20          image after the test driver has driven for 20 seconds
//   Racing --look 0,50,0,10,0,10 --screenshot ...  image from another position
//   Racing --clumsy ...                            the test driver leaves the road (to look at the effects)
//   Racing --report-race                           all six test drivers drive a race without graphics
//   Racing --report 3                              the test driver drives 3 laps without graphics and reports
internal static class Program
{
    private static int Main(string[] args)
    {
        var track = new Track(Path.Combine(AppContext.BaseDirectory, "Assets", "coast.points.json"));
        if (args is ["--report", string laps]) return Report(track, int.Parse(laps, CultureInfo.InvariantCulture));

        if (args is ["--report-race"]) return ReportRace(track);

        // --look x,y,z,x,y,z: camera position and target
        string[] rest = args;
        float[]? look = null;
        if (Array.IndexOf(args, "--look") is >= 0 and int at && at + 1 < args.Length)
        {
            look = args[at + 1].Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            rest = [.. args[..at], .. args[(at + 2)..]];
        }

        AgentOptions options;
        try
        {
            options = AgentOptions.Parse(rest.Except(["--evening", "--clumsy"]).ToArray(), ["final"]);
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
        using var game = new RacingGame(settings, options, track, args.Contains("--evening"), args.Contains("--clumsy"))
        {
            LookFrom = look is null ? null : new Vector3(look[0], look[1], look[2]),
            LookAt = look is null ? default : new Vector3(look[3], look[4], look[5])
        };
        game.Run();
        return 0;
    }

    // A whole race of the test drivers, without graphics
    private static int ReportRace(Track track)
    {
        var race = new Race(track, new RacingLine(track));
        var before = race.Racers.ToDictionary(r => r, race.PositionOf);
        int overtakes = 0;
        while (race.Racers.Any(r => r.FinishTime is null) && race.Time < 400)
        {
            race.Update(null, 1 / 60f);
            foreach (Racer racer in race.Racers)
            {
                int position = race.PositionOf(racer);
                if (position < before[racer]) overtakes += before[racer] - position;
                before[racer] = position;
            }
        }
        foreach (Racer racer in race.Standings)
            Console.WriteLine($"{racer.Name,-8} {LapTimer.Format(racer.FinishTime)}   laps {string.Join(", ", racer.Timer.Laps.Select(l => LapTimer.Format(l)))}");
        Console.WriteLine($"{overtakes} times overtaken, {race.Contacts} contacts");
        return race.Racers.All(r => r.FinishTime is not null) ? 0 : 1;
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
