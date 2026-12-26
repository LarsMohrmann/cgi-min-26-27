using OpenTK.Mathematics;
using Racing;

namespace Tests;

// The driving of the racing game, without graphics
public class RacingTests
{
    private const float Step = 1 / 60f;
    private readonly Track _track = new(Path.Combine(Repository.Root, "Racing", "Assets", "coast.points.json"));

    private static void Drive(Car car, Controls controls, float seconds)
    {
        for (float t = 0; t < seconds; t += Step) car.Update(controls, Step);
    }

    [Fact]
    public void TestDriverCompletesCleanLaps()
    {
        var car = new Car(_track, _track.Length - 12);
        var driver = new Driver(_track, new RacingLine(_track));
        var timer = new LapTimer(_track);
        for (double time = 0; time < 130 && timer.Laps.Count < 2; time += Step)
        {
            car.Update(driver.Drive(car), Step);
            timer.Update(car, time);
            Assert.Equal(0, car.WheelsOnGrass);
            Assert.Equal(0, car.Impact);
        }
        Assert.Equal(2, timer.Laps.Count);
        Assert.All(timer.Laps, lap => Assert.InRange(lap, 40, 60));
    }

    [Fact]
    public void TheMoreWheelsOnGrassTheSlower()
    {
        // on the long straight: in the middle of the road, with two wheels on the grass, completely beside the road
        float[] speeds = new[] { 0, _track.RoadHalfWidth(2), _track.RoadHalfWidth(2) + 3 }.Select(offset =>
        {
            var car = new Car(_track, 5, offset);
            Drive(car, new Controls(1, 0, 0), 2.5f);
            return car.Speed;
        }).ToArray();
        Assert.True(speeds[0] > speeds[1] + 3 && speeds[1] > speeds[2] + 3, string.Join(", ", speeds));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void NobodyGetsThroughTheGuardRail(float steering)
    {
        var car = new Car(_track, 20);
        for (int i = 0; i < 60 * 30; i++)
        {
            car.Update(new Controls(1, 0, i % 240 < 200 ? steering * 0.15f : steering), Step);
            Assert.True(MathF.Abs(car.Place.Offset) <= _track.Limit(car.Place.Index), $"{car.Place.Offset}");
            Assert.True(float.IsFinite(car.Position.X + car.Position.Y + car.Speed + car.Heading));
        }
    }

    [Fact]
    public void DrivingDoesNotDependOnTheFrameRate()
    {
        Vector3 At(int framesPerSecond)
        {
            var car = new Car(_track, 5);
            for (int i = 0; i < framesPerSecond * 3; i++) car.Update(new Controls(1, 0, 0.05f), 1f / framesPerSecond);
            return car.Position;
        }
        Assert.True(Vector3.Distance(At(30), At(144)) < 1.5f, $"{At(30)} {At(144)}");
    }

    [Fact]
    public void WholeFieldFinishesTheRace()
    {
        var race = new Race(_track, new RacingLine(_track));
        while (race.Time < 0)
        {
            race.Update(new Controls(1, 0, 0), Step);
            if (race.Time < 0) Assert.All(race.Racers, r => Assert.Equal(0, r.Car.Speed, 0.01f));      // nobody starts early
        }
        while (race.Time < 240 && race.Racers.Any(r => r.FinishTime is null)) race.Update(null, Step);

        Assert.All(race.Racers, r => Assert.NotNull(r.FinishTime));
        Assert.Equal(race.Standings.Select(r => r.FinishTime), race.Racers.Select(r => r.FinishTime).Order());
        Assert.True(race.Player.FinishTime - race.Standings[0].FinishTime < 15);
        Assert.InRange(race.Contacts, 0, 40);
    }

    [Fact]
    public void StandingPlayerIsPassedByTheOthers()
    {
        // a player who does not drive must not block the field
        var race = new Race(_track, new RacingLine(_track));
        while (race.Time < 70) race.Update(default(Controls), Step);
        Assert.Equal(6, race.PositionOf(race.Player));
        Assert.All(race.Racers.Skip(1), r => Assert.True(r.Car.TotalDistance > _track.Length + 200, $"{r.Name} {r.Car.TotalDistance}"));
    }

    [Fact]
    public void DrivingBackwardsIsNoLap()
    {
        var car = new Car(_track, 5);
        var timer = new LapTimer(_track);
        for (int i = 0; i < 60 * 20; i++)
        {
            car.Update(new Controls(0, 1, 0), Step);
            timer.Update(car, i * Step);
        }
        Assert.True(car.TotalDistance < 0);
        Assert.Empty(timer.Laps);
    }
}
