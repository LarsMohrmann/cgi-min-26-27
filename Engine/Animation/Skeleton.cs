using OpenTK.Mathematics;

namespace Engine.Animation;

// Which bones move a vertex, and how much: the skin at the elbow follows the upper arm and the forearm.
// Bones = numbers in the skeleton, Weights = together 1
public readonly record struct BoneWeights(Vector4i Bones, Vector4 Weights);

// Place of a bone relative to its parent (the hand relative to the forearm)
public readonly record struct BonePose(Vector3 Position, Quaternion Rotation, Vector3 Scale)
{
    public Matrix4 Matrix => Matrix4.CreateScale(Scale) * Matrix4.CreateFromQuaternion(Rotation) * Matrix4.CreateTranslation(Position);

    public static BonePose Mix(BonePose a, BonePose b, float amount) => new(
        Vector3.Lerp(a.Position, b.Position, amount), Quaternion.Slerp(a.Rotation, b.Rotation, amount), Vector3.Lerp(a.Scale, b.Scale, amount));
}

// Parent: number of the parent bone, -1 = none. Rest: the pose without any animation.
// ToBone: from the coordinates of the mesh to those of the bone, for the pose in which the mesh was modelled ("inverse bind matrix").
public sealed record Bone(string Name, int Parent, BonePose Rest, Matrix4 ToBone);

// The bones of a figure. They are a tree, like the nodes of the scene graph: if the upper arm turns, the hand moves with it.
public sealed class Skeleton
{
    public const int MaxBones = 70;             // as in gbuffer.vert.glsl and shadow_caster.vert.glsl

    private readonly int[] _order;              // parents before their children

    public Bone[] Bones { get; }

    public Skeleton(Bone[] bones)
    {
        ArgumentNullException.ThrowIfNull(bones);
        if (bones.Length > MaxBones) throw new ArgumentException($"A skeleton can have {MaxBones} bones, not {bones.Length}.", nameof(bones));
        Bones = bones;
        int Depth(int bone) => bones[bone].Parent < 0 ? 0 : 1 + Depth(bones[bone].Parent);
        _order = Enumerable.Range(0, bones.Length).OrderBy(Depth).ToArray();
    }

    public BonePose[] RestPose() => Bones.Select(bone => bone.Rest).ToArray();

    // For every bone the matrix that moves the vertices: first into the coordinates of the bone, then to where the bone is now.
    // turns: see Animator.Turns
    public void Calculate(BonePose[] pose, Matrix4[] result, IReadOnlyDictionary<int, Quaternion>? turns = null)
    {
        foreach (int i in _order)
        {
            result[i] = Bones[i].Parent < 0 ? pose[i].Matrix : pose[i].Matrix * result[Bones[i].Parent];
            if (turns is null || !turns.TryGetValue(i, out Quaternion turn)) continue;
            Vector3 joint = result[i].Row3.Xyz;
            result[i] *= Matrix4.CreateTranslation(-joint) * Matrix4.CreateFromQuaternion(turn) * Matrix4.CreateTranslation(joint);
        }
        for (int i = 0; i < Bones.Length; i++) result[i] = Bones[i].ToBone * result[i];
    }
}
