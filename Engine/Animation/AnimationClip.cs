using OpenTK.Mathematics;

namespace Engine.Animation;

// A value at some points in time ("keyframes"), in between it is mixed.
public sealed class Track<T>(float[] times, T[] values, Func<T, T, float, T> mix)
{
    public float End => times[^1];

    public T At(float time)
    {
        int next = Array.BinarySearch(times, time);
        if (next < 0) next = ~next;             // not found: the first key behind it
        if (next == 0) return values[0];
        if (next == times.Length) return values[^1];
        return mix(values[next - 1], values[next], (time - times[next - 1]) / (times[next] - times[next - 1]));
    }
}

// What one bone does; null = it stays as in the rest pose
public sealed record BoneTracks(int Bone, Track<Vector3>? Position, Track<Quaternion>? Rotation, Track<Vector3>? Scale);

// A movement, e.g. "walk": the poses of all bones over time
public sealed class AnimationClip(string name, BoneTracks[] bones)
{
    public string Name { get; } = name;

    // in seconds
    public float Duration { get; } = bones.Max(b => MathF.Max(b.Position?.End ?? 0, MathF.Max(b.Rotation?.End ?? 0, b.Scale?.End ?? 0)));

    public void Sample(float time, BonePose[] pose)
    {
        foreach (BoneTracks tracks in bones)
        {
            BonePose rest = pose[tracks.Bone];
            pose[tracks.Bone] = new BonePose(tracks.Position?.At(time) ?? rest.Position, tracks.Rotation?.At(time) ?? rest.Rotation, tracks.Scale?.At(time) ?? rest.Scale);
        }
    }
}
