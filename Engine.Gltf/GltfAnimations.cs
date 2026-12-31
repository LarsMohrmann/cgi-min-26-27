using Engine.Animation;
using OpenTK.Mathematics;
using SharpGLTF.Schema2;
using N = System.Numerics;

namespace Engine.Gltf;

// Translates the skeleton and the animations of a file for the engine.
internal static class GltfAnimations
{
    public static Skeleton ReadSkeleton(Skin skin)
    {
        Node[] nodes = Nodes(skin);
        var bones = new Bone[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            int parent = Array.IndexOf(nodes, nodes[i].VisualParent);
            // What is above the first bone belongs to its place. It is not animated.
            N.Matrix4x4 local = parent < 0 ? nodes[i].WorldMatrix : nodes[i].LocalMatrix;
            if (!N.Matrix4x4.Decompose(local, out N.Vector3 scale, out N.Quaternion rotation, out N.Vector3 position))
                throw new InvalidDataException($"The bone '{nodes[i].Name}' is distorted.");
            bones[i] = new Bone(nodes[i].Name ?? $"bone {i}", parent, new BonePose(ToOpenTk(position), ToOpenTk(rotation), ToOpenTk(scale)), ToOpenTk(skin.GetJoint(i).InverseBindMatrix));
        }
        return new Skeleton(bones);
    }

    public static AnimationClip? ReadClip(SharpGLTF.Schema2.Animation animation, Skin skin, List<string> warnings)
    {
        Node[] nodes = Nodes(skin);
        string name = animation.Name ?? $"animation {animation.LogicalIndex + 1}";
        var tracks = new Dictionary<int, BoneTracks>();
        foreach (AnimationChannel channel in animation.Channels)
        {
            int bone = Array.IndexOf(nodes, channel.TargetNode);
            if (bone < 0) continue;
            BoneTracks old = tracks.GetValueOrDefault(bone) ?? new BoneTracks(bone, null, null, null);
            tracks[bone] = channel.TargetNodePath switch
            {
                PropertyPath.translation => old with { Position = Vectors(channel.GetTranslationSampler()) },
                PropertyPath.scale => old with { Scale = Vectors(channel.GetScaleSampler()) },
                PropertyPath.rotation => old with { Rotation = Rotations(channel.GetRotationSampler()) },
                _ => old
            };
        }
        return tracks.Count == 0 ? null : new AnimationClip(name, tracks.Values.ToArray());

        Track<Vector3> Vectors(IAnimationSampler<N.Vector3> sampler) => Read(sampler, ToOpenTk, Vector3.Lerp);
        Track<Quaternion> Rotations(IAnimationSampler<N.Quaternion> sampler) => Read(sampler, ToOpenTk, Quaternion.Slerp);

        Track<To> Read<From, To>(IAnimationSampler<From> sampler, Func<From, To> translate, Func<To, To, float, To> mix)
        {
            bool isCurve = sampler.InterpolationMode == AnimationInterpolationMode.CUBICSPLINE;
            string warning = $"{name}: curves between the keys are not supported, they are replaced by lines.";
            if (isCurve && !warnings.Contains(warning)) warnings.Add(warning);
            (float Key, From Value)[] keys = isCurve ? sampler.GetCubicKeys().Select(k => (k.Key, k.Value.Value)).ToArray() : sampler.GetLinearKeys().ToArray();
            return new Track<To>(keys.Select(k => k.Key).ToArray(), keys.Select(k => translate(k.Value)).ToArray(), mix);
        }
    }

    private static Node[] Nodes(Skin skin) => Enumerable.Range(0, skin.JointsCount).Select(i => skin.GetJoint(i).Joint).ToArray();

    private static Vector3 ToOpenTk(N.Vector3 v) => new(v.X, v.Y, v.Z);
    private static Quaternion ToOpenTk(N.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    // both use row vectors
    private static Matrix4 ToOpenTk(N.Matrix4x4 m) => new(m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44);
}
