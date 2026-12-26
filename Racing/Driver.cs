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
    public RacingLine(Track track, float sideAcceleration = 19, float braking = 15)
    {
        _track = track;
        int n = track.PointCount;

        // Like a rubber band that is pulled tight between the edges of the road: every point is moved towards the
        // middle of its neighbors again and again, but stays on the road.
        _offsets = new float[n];
        float room = track.RoadHalfWidth - 1.5f;
        const int Reach = 6;
        for (int round = 0; round < 1500; round++)
            for (int i = 0; i < n; i++)
            {
                Vector3 middle = (Position(i - Reach) + Position(i + Reach)) / 2;
                Vector3 center = track.Point(i), right = (track.At(i, 1) - center) with { Y = 0 };
                float target = Vector3.Dot(middle - center, right);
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

    public Vector3 Position(int index) => _track.At(index, _offsets[_track.Wrap(index)]);
    public float Speed(int index) => _speeds[_track.Wrap(index)];
}

// Drives a car along the racing line: the test driver of the game, later also the opponents.
internal sealed class Driver(Track track, RacingLine line, float skill = 1)
{
    public Controls Drive(Car car)
    {
        // aims at a point ahead, further away the faster it goes
        int ahead = car.Place.Index + (int)((6 + car.Speed * 0.38f) / track.Spacing);
        Vector3 toTarget = line.Position(ahead) - car.Position;
        float angle = MathF.Atan2(Vector3.Dot(toTarget, car.Right), Vector3.Dot(toTarget, car.Forward));
        float steering = Math.Clamp(angle * 3.2f - car.Slide * 0.02f, -1, 1);

        // looks a little ahead, because braking takes a moment
        float wanted = line.Speed(car.Place.Index + (int)(car.Speed * 0.08f / track.Spacing)) * skill;
        float difference = wanted - car.Speed;
        return new Controls(Math.Clamp(difference * 0.6f + 0.3f, 0, 1), Math.Clamp(-difference * 0.35f - 0.2f, 0, 1), steering);
    }
}
