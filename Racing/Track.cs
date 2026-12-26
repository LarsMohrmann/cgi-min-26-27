using System.Text.Json;
using OpenTK.Mathematics;

namespace Racing;

internal enum Ground { Road, Kerb, Grass }

// Where something is, seen from the track
internal readonly record struct TrackPosition(
    int Index,              // nearest point of the center line
    float Distance,         // meters from the start line along the center line
    float Offset,           // meters beside the center line, positive = right in the direction of travel
    Vector3 OnGround,       // the point on the surface of the track
    Vector3 Forward,        // direction of the track (with its slope)
    Vector3 Right);         // to the right (with the bank of the road)

// The race track as the game needs it: a closed line of points with equal distances, written by
// Racing/Blender/track.py together with the 3D model. It answers "where on the track is this point, how high is the
// road there, is it grass?" without looking at any triangle.
internal sealed class Track
{
    private sealed record Data(string Name, float Length, float KerbWidth, float GrassWidth,
        float[][] Points, int[] CurveKerbs, int[] Tunnel, float[][] Lamps, float[][] TunnelLamps, float[][] Turbines, float[]? Ferris);

    private readonly Vector3[] _points;
    private readonly float[] _bank;         // meters down per meter to the right
    private readonly float[] _halfWidth;    // the road is not equally wide everywhere
    private readonly bool[] _hasKerb;
    private readonly bool[] _isTunnel;

    public Track(string path)
    {
        using FileStream stream = File.OpenRead(path);
        Data data = JsonSerializer.Deserialize<Data>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException($"{path} is empty.");
        Name = data.Name;
        Length = data.Length;
        KerbWidth = data.KerbWidth;
        GrassWidth = data.GrassWidth;
        _points = data.Points.Select(p => new Vector3(p[0], p[1], p[2])).ToArray();
        _bank = data.Points.Select(p => p[3]).ToArray();
        _halfWidth = data.Points.Select(p => p[4]).ToArray();
        _hasKerb = new bool[_points.Length];
        foreach (int i in data.CurveKerbs) _hasKerb[i] = true;
        _isTunnel = new bool[_points.Length];
        foreach (int i in data.Tunnel) _isTunnel[i] = true;
        static Vector3 ToVector(float[] p) => new(p[0], p[1], p[2]);
        Lamps = data.Lamps.Select(ToVector).ToArray();
        TunnelLamps = data.TunnelLamps.Select(ToVector).ToArray();
        Turbines = data.Turbines.Select(ToVector).ToArray();
        FerrisWheel = data.Ferris is null ? null : ToVector(data.Ferris);
    }

    public string Name { get; }
    public float Length { get; }
    public float KerbWidth { get; }
    public float GrassWidth { get; }
    public float RoadHalfWidth(int index) => _halfWidth[Wrap(index)];
    public float Limit(int index) => RoadHalfWidth(index) + GrassWidth;     // here stands the guard rail
    public IReadOnlyList<Vector3> Lamps { get; }
    public IReadOnlyList<Vector3> TunnelLamps { get; }
    public IReadOnlyList<Vector3> Turbines { get; }        // the axes of the wind turbines
    public Vector3? FerrisWheel { get; }

    public int PointCount => _points.Length;
    public float Spacing => Length / _points.Length;
    public int Wrap(int index) => (index % _points.Length + _points.Length) % _points.Length;
    public Vector3 Point(int index) => _points[Wrap(index)];

    // Horizontal direction of the track at a point; the same calculation as in track.py
    private Vector3 Direction(int index)
    {
        Vector3 d = Point(index + 2) - Point(index - 2);
        return new Vector3(d.X, 0, d.Z).Normalized();
    }

    // A point on the surface of the track, 'offset' meters to the right of the center line
    public Vector3 At(int index, float offset)
    {
        Vector3 d = Direction(index);
        return Point(index) + new Vector3(-d.Z * offset, -_bank[Wrap(index)] * offset, d.X * offset);
    }

    // nearIndex: where the object was the last time; only the points around it are searched. That is fast and
    // cannot jump to another part of the track that is close by. -1 = search everywhere.
    public TrackPosition Locate(Vector3 position, int nearIndex)
    {
        int from = nearIndex < 0 ? 0 : nearIndex - 12, count = nearIndex < 0 ? _points.Length : 25;
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = from; i < from + count; i++)
        {
            float distance = (Point(i).Xz - position.Xz).LengthSquared;
            if (distance < bestDistance) (best, bestDistance) = (Wrap(i), distance);
        }

        Vector3 direction = Direction(best);
        var right = new Vector3(-direction.Z, 0, direction.X);
        Vector3 toObject = position - _points[best];
        float along = Vector3.Dot(toObject, direction), offset = Vector3.Dot(toObject, right);

        // height between this point and its neighbor
        int next = Wrap(best + (along >= 0 ? 1 : -1));
        float blend = Math.Clamp(MathF.Abs(along) / Spacing, 0, 1);
        float height = MathHelper.Lerp(_points[best].Y, _points[next].Y, blend);
        float bank = MathHelper.Lerp(_bank[best], _bank[next], blend);
        float slope = (Point(best + 2).Y - Point(best - 2).Y) / (4 * Spacing);

        float distanceOnTrack = best * Spacing + along;
        if (distanceOnTrack < 0) distanceOnTrack += Length;
        return new TrackPosition(best, distanceOnTrack % Length, offset,
            new Vector3(position.X, height - bank * offset, position.Z),
            new Vector3(direction.X, slope, direction.Z).Normalized(),
            new Vector3(right.X, -bank, right.Z).Normalized());
    }

    public Ground GroundAt(int index, float offset)
    {
        float beside = MathF.Abs(offset) - RoadHalfWidth(index);
        if (beside <= 0 || _isTunnel[Wrap(index)]) return Ground.Road;     // the tunnel is paved up to the wall
        return _hasKerb[Wrap(index)] && beside <= KerbWidth ? Ground.Kerb : Ground.Grass;
    }

    // The way from a to b along the track, at most half a lap in both directions
    public float Difference(float a, float b)
    {
        float d = (b - a) % Length;
        if (d > Length / 2) d -= Length;
        if (d < -Length / 2) d += Length;
        return d;
    }
}
