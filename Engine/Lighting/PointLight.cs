using OpenTK.Mathematics;

namespace Engine.Lighting;

// A local light that shines in all directions from one position. Its influence ends at Radius;
// in deferred rendering it is drawn as a sphere with this radius (the "light volume").
// The deferred light pass (PBR) uses DiffuseColor as the color of the light (may be greater than 1, it gets
// weaker with 1 / distance^2) and AmbientColor; SpecularColor is not used there.
public sealed class PointLight
{
    private float _radius = 3.0f;

    public Vector3 Position { get; set; }

    public Vector3 AmbientColor { get; set; } = new(0.0f, 0.0f, 0.0f);
    public Vector3 DiffuseColor { get; set; } = new(1.0f, 1.0f, 1.0f);
    public Vector3 SpecularColor { get; set; } = new(1.0f, 1.0f, 1.0f);

    // Optional: the light only shines inside of this box, e.g. a room, because a point light has no shadows and would shine through
    // the walls. The matrix brings a world position into the box: there all coordinates are between -1 and 1.
    public Matrix4? Box { get; set; }

    // Distance at which the light has faded out completely.
    public float Radius
    {
        get => _radius;
        set => _radius = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
}
