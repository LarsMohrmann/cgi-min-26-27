using OpenTK.Mathematics;

namespace Engine.Animation;

// Moves the skeleton of one figure. Several figures can share a skeleton and its animations, but each needs its own animator.
//   animator.Play(walk);  ...  animator.Update(deltaTime);
public sealed class Animator
{
    private readonly Skeleton _skeleton;
    private readonly BonePose[] _pose, _from;       // now, and when the last change began
    private AnimationClip? _clip;
    private bool _isLoop;
    private float _fadeSeconds, _sinceChange;

    // One matrix for every bone, for SceneNode.Bones
    public Matrix4[] Matrices { get; }

    // Bones that turn in addition to the animation, e.g. the head to somebody. The number of the bone, and the rotation in the
    // coordinates of the figure. All bones that hang on it turn too.
    public Dictionary<int, Quaternion> Turns { get; } = new();

    // Where in the animation we are, in seconds. People who stand next to each other should begin at different times.
    public float Time { get; set; }

    public Animator(Skeleton skeleton)
    {
        _skeleton = skeleton ?? throw new ArgumentNullException(nameof(skeleton));
        _pose = skeleton.RestPose();
        _from = skeleton.RestPose();
        Matrices = new Matrix4[skeleton.Bones.Length];
        skeleton.Calculate(_pose, Matrices);
    }

    // The old movement changes into the new one within fadeSeconds.
    public void Play(AnimationClip clip, bool loop = true, float fadeSeconds = 0.3f)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (clip == _clip) return;
        _pose.CopyTo(_from, 0);
        _fadeSeconds = _clip is null ? 0 : fadeSeconds;
        (_clip, _isLoop, Time, _sinceChange) = (clip, loop, 0, 0);
    }

    public void Update(float deltaTime)
    {
        if (_clip is null) return;
        Time += deltaTime;
        _sinceChange += deltaTime;
        for (int i = 0; i < _pose.Length; i++) _pose[i] = _skeleton.Bones[i].Rest;
        _clip.Sample(_isLoop && _clip.Duration > 0 ? Time % _clip.Duration : Time, _pose);
        if (_sinceChange < _fadeSeconds)
        {
            float t = _sinceChange / _fadeSeconds, amount = t * t * (3 - 2 * t);       // begins and ends softly
            for (int i = 0; i < _pose.Length; i++) _pose[i] = BonePose.Mix(_from[i], _pose[i], amount);
        }
        _skeleton.Calculate(_pose, Matrices, Turns);
    }
}
