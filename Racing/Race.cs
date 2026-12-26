namespace Racing;

internal enum RacePhase { Countdown, Running, Finished }

// A participant: the player or an opponent
internal sealed class Racer(string name, Car car, LapTimer timer, Driver driver)
{
    public string Name { get; } = name;
    public Car Car { get; } = car;
    public LapTimer Timer { get; } = timer;
    public Driver Driver { get; } = driver;     // the player has one too, for test drives
    public double? FinishTime { get; set; }
    public bool IsPlayer => Name == Race.PlayerName;
}

// How hard it is to win. ExtraSkill: how much faster the opponents drive through the curves. Power, Grip:
// strength of their engines and tires, 1 = like the player. Waiting: how much slower they get when they are far ahead of the player.
internal sealed record Difficulty(string Name, float ExtraSkill, float Power, float Grip, float Waiting)
{
    public static readonly Difficulty[] All =
        [new("Easy", 0, 1, 1, 0.05f), new("Medium", 0.065f, 1.12f, 1.04f, 0.015f), new("Hard", 0.13f, 1.25f, 1.2f, 0)];
}

// One race: grid, countdown, driving, collisions, positions. It knows nothing about graphics, so the test
// drivers can drive a whole race in less than a second.
internal sealed class Race
{
    public const string PlayerName = "You";
    private const float CountdownLength = 3.5f;
    private const float MostSkill = 1.06f;      // with more, the tires could not hold the car in the curves

    // Name and skill of the opponents, from the first to the last place on the grid
    private static readonly (string Name, float Skill)[] Opponents =
        [("Marlin", 0.995f), ("Sorrel", 0.975f), ("Juno", 0.955f), ("Tarek", 0.935f), ("Wilma", 0.915f)];

    private readonly Track _track;
    private readonly List<Car> _cars;
    private readonly Difficulty _difficulty;

    public Race(Track track, RacingLine line, Difficulty? difficulty = null, int laps = 3)
    {
        _track = track;
        _difficulty = difficulty ?? Difficulty.All[0];
        Laps = laps;
        // two rows on the grid, everybody 8 meters behind the one before; the player starts last
        Racer Create(string name, float skill, float power, float grip, int place) => new(name,
            new Car(track, track.Length - 9 - place * 8, place % 2 == 0 ? -3.2f : 3.2f) { Power = power, Grip = grip }, new LapTimer(track), new Driver(track, line, skill));
        Racers = [Create(PlayerName, 1, 1, 1, Opponents.Length), .. Opponents.Select((o, i) => Create(o.Name, o.Skill, _difficulty.Power, _difficulty.Grip, i))];
        _cars = Racers.Select(r => r.Car).ToList();
    }

    public int Laps { get; }
    public IReadOnlyList<Racer> Racers { get; }     // the player is the first
    public Racer Player => Racers[0];
    public double Time { get; private set; } = -CountdownLength;       // 0 = start
    public int Contacts { get; private set; }

    public RacePhase Phase => Time < 0 ? RacePhase.Countdown : Player.FinishTime is null ? RacePhase.Running : RacePhase.Finished;

    // Who has finished comes first, in the order of arrival; all others by the distance they have driven
    public IReadOnlyList<Racer> Standings =>
        Racers.OrderBy(r => r.FinishTime ?? double.MaxValue).ThenByDescending(r => r.Car.TotalDistance).ToList();

    public int PositionOf(Racer racer) => Standings.TakeWhile(r => r != racer).Count() + 1;

    // player: what the player does; null = the test driver drives
    public void Update(Controls? player, float deltaTime)
    {
        if (deltaTime <= 0) return;
        Time += deltaTime;

        // first everybody decides, then everybody drives: nobody has an advantage from the order
        Controls[] controls = Racers.Select(racer =>
        {
            if (Phase == RacePhase.Countdown) return default;
            KeepTogether(racer);
            // after the finish the test driver takes the car home
            return racer.IsPlayer && player is Controls own && racer.FinishTime is null ? own : racer.Driver.Drive(racer.Car, _cars);
        }).ToArray();

        for (int i = 0; i < Racers.Count; i++)
        {
            Racer racer = Racers[i];
            racer.Car.Update(controls[i], deltaTime);
            if (racer.FinishTime is not null) continue;
            racer.Timer.Update(racer.Car, Time);
            if (racer.Timer.Laps.Count >= Laps) racer.FinishTime = Time;
        }

        for (int a = 0; a < _cars.Count; a++)
            for (int b = a + 1; b < _cars.Count; b++)
                if (MathF.Abs(_track.Difference(_cars[a].Place.Distance, _cars[b].Place.Distance)) < 6 && Car.Collide(_cars[a], _cars[b]))
                    Contacts++;
    }

    // A race is more fun if the field stays together: who is far ahead of the player drives a little slower,
    // who is far behind a little faster (5 %).
    private void KeepTogether(Racer racer)
    {
        if (racer.IsPlayer) return;
        float skill = Opponents.First(o => o.Name == racer.Name).Skill + _difficulty.ExtraSkill;
        double ahead = racer.Car.TotalDistance - Player.Car.TotalDistance;
        float part = (float)Math.Clamp(ahead / 150, -1, 1);
        racer.Driver.Skill = MathF.Min(MostSkill * MathF.Sqrt(_difficulty.Grip), skill * (1 - part * (part > 0 ? _difficulty.Waiting : 0.05f)));
    }
}
