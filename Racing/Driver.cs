using OpenTK.Mathematics;

namespace Racing;

// The ideal line through the track: which way the curves are as wide as possible, and how fast each point can be
// driven. Calculated once at the start.
internal sealed class RacingLine
{
    private readonly Track _track;
    private readonly float[] _offsets;
    private readonly float[] _speeds;

    // sideAcceleration, braking: what the drivers dare, in m/s²
    public RacingLine(Track track, float sideAcceleration = 27, float braking = 18)
    {
        _track = track;
        int n = track.PointCount;

        // Like a rubber band that is pulled tight between the edges of the road: every point is moved towards the
        // middle of its neighbors again and again, but stays on the road.
        _offsets = new float[n];
        const int Reach = 6;
        for (int round = 0; round < 1500; round++)
            for (int i = 0; i < n; i++)
            {
                Vector3 middle = (Position(i - Reach) + Position(i + Reach)) / 2;
                Vector3 center = track.Point(i), right = (track.At(i, 1) - center) with { Y = 0 };
                float target = Vector3.Dot(middle - center, right);
                float room = track.RoadHalfWidth(i) - 1.9f;
                _offsets[i] = Math.Clamp(MathHelper.Lerp(_offsets[i], target, 0.5f), -room, room);
            }

        // speed in a curve: v² / radius = side acceleration
        _speeds = new float[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 a = Position(i - 5).Xz, b = Position(i).Xz, c = Position(i + 5).Xz;
            Vector2 ab = b - a, bc = c - b;
            float angle = MathF.Abs(MathF.Atan2(ab.X * bc.Y - ab.Y * bc.X, Vector2.Dot(ab, bc)));
            float radius = (ab.Length + bc.Length) / 2 / MathF.Max(angle, 0.0001f);
            _speeds[i] = MathF.Min(90, MathF.Sqrt(sideAcceleration * radius));
        }
        // backwards: slow enough to be able to brake for what comes next (twice, because the track is a circle)
        for (int i = 2 * n; i >= 0; i--)
        {
            float next = _speeds[(i + 1) % n];
            _speeds[i % n] = MathF.Min(_speeds[i % n], MathF.Sqrt(next * next + 2 * braking * track.Spacing));
        }
    }

    public float Offset(int index) => _offsets[_track.Wrap(index)];
    public Vector3 Position(int index) => _track.At(index, Offset(index));
    public float Speed(int index) => _speeds[_track.Wrap(index)];
}

// Drives a car along the racing line: the opponents and the test driver.
internal sealed class Driver(Track track, RacingLine line, float skill = 1)
{
    private const float CarWidth = 2.1f;

    private float _shift;       // how far beside the racing line, to overtake
    private float _side = 1;    // the side on which it is overtaking: 1 = right

    // skill: which part of the possible speed is used; can change during the race
    public float Skill { get; set; } = skill;

    // Drives this far beyond the right edge of the road, to look at the effects on the grass. 0 = normal
    public float BesideRoad { get; set; }

    public Controls Drive(Car car, IReadOnlyList<Car>? others = null)
    {
        (float wantedShift, float speedLimit) = Avoid(car, others ?? []);
        _shift += Math.Clamp(wantedShift - _shift, -0.12f, 0.12f);

        // aims at a point ahead, further away the faster it goes
        int ahead = car.Place.Index + (int)((6 + car.Speed * 0.34f) / track.Spacing);
        float room = track.RoadHalfWidth(ahead) - 1.2f;
        float offset = BesideRoad > 0 ? track.RoadHalfWidth(ahead) + BesideRoad : Math.Clamp(line.Offset(ahead) + _shift, -room, room);
        Vector3 toTarget = track.At(ahead, offset) - car.Position;
        float angle = MathF.Atan2(Vector3.Dot(toTarget, car.Right), Vector3.Dot(toTarget, car.Forward));
        float steering = Math.Clamp(angle * 2.6f - car.Slide * 0.02f, -1, 1);

        // looks a little ahead, because braking takes a moment
        float wanted = line.Speed(car.Place.Index + (int)(car.Speed * 0.08f / track.Spacing)) * Skill;
        // beside the racing line the curves are tighter
        wanted = MathF.Min(wanted * (1 - MathF.Abs(_shift) * 0.012f), speedLimit);
        float difference = wanted - car.Speed;
        return new Controls(Math.Clamp(difference * 0.6f + 0.3f, 0, 1), Math.Clamp(-difference * 0.35f - 0.2f, 0, 1), steering);
    }

    // Looks for a slower car ahead: drives past it if there is room, otherwise it stays behind.
    private (float Shift, float SpeedLimit) Avoid(Car car, IReadOnlyList<Car> others)
    {
        Car? next = null;
        float gap = 8 + MathF.Max(0, car.Speed) * 0.7f;     // how far ahead it looks
        foreach (Car other in others)
        {
            if (other == car) continue;
            float distance = track.Difference(car.Place.Distance, other.Place.Distance);
            // also cars directly beside it count, otherwise it would pull over into them
            if (distance > -4 && distance < gap && other.Speed < car.Speed + 3) (next, gap) = (other, distance);
        }
        if (next is null) return (0, float.MaxValue);

        // the side with more room between the other car and the edge of the road; the choice stays while passing
        float half = track.RoadHalfWidth(next.Place.Index);
        float free = half - next.Place.Offset, freeLeft = half + next.Place.Offset;
        if (MathF.Abs(free - freeLeft) > 3 && gap > 5) _side = free > freeLeft ? 1 : -1;
        float passing = next.Place.Offset + _side * (CarWidth + 0.7f);
        float shift = passing - line.Offset(next.Place.Index);

        bool isBeside = MathF.Abs(car.Place.Offset - next.Place.Offset) > CarWidth;
        // Only who is behind brakes. Two cars next to each other would otherwise wait for each other forever.
        float limit = isBeside || gap > 9 || gap < 1.5f ? float.MaxValue : MathF.Max(5, next.Speed + (gap - 5.5f) * 1.5f);
        return (shift, limit);
    }
}
