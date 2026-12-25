using OpenTK.Mathematics;

namespace Engine.Physics;

// The shape of an object for the physics. It is usually simpler than the mesh that is drawn: a sphere or a
// box is tested much faster than thousands of triangles. All sizes already include the scale of the node.
public abstract record Collider
{
    private Collider() { }

    // Center of the shape relative to the origin of the node
    public Vector3 Offset { get; init; }

    public sealed record Sphere(float Radius) : Collider;

    // Edge lengths
    public sealed record Box(Vector3 Size) : Collider;

    // The smallest convex body around the points (like a rubber sheet around them): holes and dents are filled.
    public sealed record ConvexHull(Vector3[] Points) : Collider;

    // Exactly the triangles of a mesh, three points each, counter-clockwise seen from outside. Only for
    // objects that are not moved by the physics: triangles have no inside, so no mass can be calculated.
    public sealed record Triangles(Vector3[] Points) : Collider;
}
