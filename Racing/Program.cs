using System.Globalization;
using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using Painting;

namespace Racing;

//   Racing                                         play
//   Racing --track city --difficulty hard          starts this race without the menu
//   Racing --evening, Racing --night               start in the evening or at night
//   Racing --screenshot out.png --time 20          image after the test driver has driven for 20 seconds
//   Racing --look 0,50,0,10,0,10 --screenshot ...  image from another position
//   Racing --style oil          looks painted, also watercolor, brushstrokes, finebrushstrokes
//   Racing --screenshot out.png --frames 8         several consecutive frames: out-0.png, out-1.png, ...
//   Racing --benchmark 500                         measures the time of this many frames, without a visible window
//   Racing --menu --screenshot ...                  image of the menu
//   Racing --clumsy ...                            the test driver leaves the road (to look at the effects)
//   Racing --report-race                           all six test drivers drive a race without graphics
//   Racing --report 3                              the test driver drives 3 laps without graphics and reports
internal static class Program
{
    private static readonly string[] TrackNames = ["coast", "city", "canyon"];

    private static int Main(string[] args)
    {
        var tracks = TrackNames.Select(name => (name, new Track(Path.Combine(AppContext.BaseDirectory, "Assets", $"{name}.points.json")))).ToArray();
        AgentOptions options;
        StartOptions start;
        float[]? look;
        try
        {
            // our own options are taken out of the list, the rest is for AgentOptions
            var rest = new List<string>(args);
            string? trackName = TakeValue(rest, "--track"), difficultyName = TakeValue(rest, "--difficulty");
            int track = trackName is null ? 0 : Find(TrackNames, trackName);
            int difficulty = difficultyName is null ? 0 : Find(Difficulty.All.Select(d => d.Name).ToArray(), difficultyName);

            if (TakeValue(rest, "--report") is string laps) return Report(tracks[track].Item2, int.Parse(laps, CultureInfo.InvariantCulture));
            if (rest.Remove("--report-race")) return ReportRace(tracks[track].Item2, Difficulty.All[difficulty]);

            // --look x,y,z,x,y,z: camera position and target
            look = TakeValue(rest, "--look")?.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            PaintingStyle style = PaintingEffect.ParseStyle(TakeValue(rest, "--style"));
            int frames = int.Parse(TakeValue(rest, "--frames") ?? "1", CultureInfo.InvariantCulture);
            int benchmark = int.Parse(TakeValue(rest, "--benchmark") ?? "0", CultureInfo.InvariantCulture);
            bool menu = rest.Remove("--menu");
            start = new StartOptions(track, difficulty, rest.Remove("--night") ? 2 : rest.Remove("--evening") ? 1 : 0, menu, rest.Remove("--clumsy"), style, frames, benchmark);
            options = AgentOptions.Parse(rest.ToArray(), ["final"]);
            // with a track on the command line or for a screenshot the race starts at once
            if (trackName is null && !options.HasCapture && benchmark == 0) start = start with { Menu = true };
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("  --track NAME         coast, city or canyon: starts without the menu\n  --difficulty NAME    easy, medium or hard\n  --evening            evening instead of day, also --night\n  --style NAME         oil, watercolor, brushstrokes or finebrushstrokes\n  --frames COUNT       consecutive screenshots\n  --benchmark FRAMES   measures the time per frame\n  --report LAPS        test drive without graphics\n  --report-race        a whole race without graphics");
            Console.Error.WriteLine(AgentOptions.Usage(["final"]));
            return 2;
        }

        var settings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            StartVisible = !start.IsHidden(options),
            WindowBorder = start.IsHidden(options) ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = "Racing",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };
        using var game = new RacingGame(settings, options, tracks, start)
        {
            LookFrom = look is null ? null : new Vector3(look[0], look[1], look[2]),
            LookAt = look is null ? default : new Vector3(look[3], look[4], look[5])
        };
        game.Run();
        return 0;
    }

    // Removes an option and its value from the list; null = the option is not there
    private static string? TakeValue(List<string> args, string name)
    {
        int at = args.IndexOf(name);
        if (at < 0) return null;
        if (at + 1 >= args.Count) throw new ArgumentException($"{name} needs a value.");
        string value = args[at + 1];
        args.RemoveRange(at, 2);
        return value;
    }

    private static int Find(string[] names, string name)
    {
        int index = Array.FindIndex(names, n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : throw new ArgumentException($"'{name}' is unknown: {string.Join(", ", names)}");
    }

    // A whole race of the test drivers, without graphics
    private static int ReportRace(Track track, Difficulty difficulty)
    {
        var race = new Race(track, new RacingLine(track), difficulty);
        var before = race.Racers.ToDictionary(r => r, race.PositionOf);
        int overtakes = 0;
        double beside = 0;      // seconds in which an opponent is beside the road, all together
        while (race.Racers.Any(r => r.FinishTime is null) && race.Time < 400)
        {
            race.Update(null, 1 / 60f);
            foreach (Racer racer in race.Racers)
            {
                int position = race.PositionOf(racer);
                if (position < before[racer]) overtakes += before[racer] - position;
                before[racer] = position;
                TrackPosition place = racer.Car.Place;
                if (MathF.Abs(place.Offset) > track.RoadHalfWidth(place.Index) + track.KerbWidth) beside += 1 / 60.0;
            }
        }
        foreach (Racer racer in race.Standings)
            Console.WriteLine($"{racer.Name,-8} {LapTimer.Format(racer.FinishTime)}   laps {string.Join(", ", racer.Timer.Laps.Select(l => LapTimer.Format(l)))}");
        Console.WriteLine($"{overtakes} times overtaken, {race.Contacts} contacts, {beside.ToString("0.0", CultureInfo.InvariantCulture)} s beside the road");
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
