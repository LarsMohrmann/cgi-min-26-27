using OpenTK.Mathematics;

namespace Engine.Lighting;

// A local light that shines in one direction, like a flashlight or the headlights of a car.
// In deferred rendering it is drawn as a cone (the "light volume"): the tip is the light, the length is the Range.
// DiffuseColor is used as for the point light: may be greater than 1, it gets weaker with 1 / distance^2.
public sealed class SpotLight
{
    private Vector3 _direction = -Vector3.UnitY;
    private float _range = 10.0f;
    private float _angle = 30.0f;
    private float _innerAngle = 20.0f;

    public Vector3 Position { get; set; }

    // Where the light shines to; it is normalized.
    public Vector3 Direction
    {
        get => _direction;
        set => _direction = value.LengthSquared > 0 ? value.Normalized() : throw new ArgumentOutOfRangeException(nameof(value));
    }

    public Vector3 DiffuseColor { get; set; } = new(1.0f, 1.0f, 1.0f);

    // Distance at which the light has faded out completely.
    public float Range
    {
        get => _range;
        set => _range = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    // The angle between the middle of the light and its edge (half of the opening), in degrees.
    // With more than 80 degrees the cone would become endlessly wide: use a point light instead.
    public float AngleDegrees
    {
        get => _angle;
        set => _angle = value is > 0 and <= 80 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    // Up to this angle the light has its full brightness, from there it fades to the edge.
    // The same as AngleDegrees = a hard edge.
    public float InnerAngleDegrees
    {
        get => _innerAngle;
        set => _innerAngle = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    // A sphere around everything the light can reach, e.g. for Frustum.SphereInFrustum
    public (Vector3 Center, float Radius) BoundingSphere
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(MathHelper.DegreesToRadians(_angle));
            // narrow: the sphere through the tip and the edge; wide: the edge is its largest circle
            return _angle < 45
                ? (Position + _direction * (_range / (2 * cos)), _range / (2 * cos))
                : (Position + _direction * (_range * cos), _range * sin);
        }
    }
}
