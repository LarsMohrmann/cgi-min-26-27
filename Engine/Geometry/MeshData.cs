using OpenTK.Mathematics;

namespace Engine.Geometry;

// Indexed triangle geometry in main memory, without OpenGL state.
// Primitives and model loaders create MeshData; only Mesh uploads it to the GPU.
// The tangents and bitangents of all vertices are calculated here from the positions and UVs.
public sealed class MeshData
{
    public Vertex[] Vertices { get; }
    public uint[] Indices { get; }

    // Radius of a sphere around the local origin that contains all vertices (for frustum culling).
    public float BoundingRadius { get; }

    // The smallest box that contains all vertices.
    public Box3 Bounds { get; }

    public MeshData(Vertex[] vertices, uint[] indices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        if (vertices.Length == 0)
            throw new ArgumentException("At least one vertex is required.", nameof(vertices));
        if (indices.Length == 0 || indices.Length % 3 != 0)
            throw new ArgumentException("Each triangle requires three indices.", nameof(indices));
        foreach (uint index in indices)
        {
            if (index >= vertices.Length)
                throw new ArgumentOutOfRangeException(nameof(indices), $"Index {index} does not refer to any of the {vertices.Length} vertices.");
        }

        Vertices = WithTangents(vertices, indices);
        Indices = indices;

        // the largest distance of a vertex to the origin is the radius
        float maxSquaredRadius = 0.0f;
        foreach (Vertex v in vertices)
            maxSquaredRadius = MathF.Max(maxSquaredRadius, v.Position.LengthSquared);
        BoundingRadius = MathF.Sqrt(maxSquaredRadius);

        Vector3 min = vertices[0].Position, max = min;
        foreach (Vertex v in vertices)
        {
            min = Vector3.ComponentMin(min, v.Position);
            max = Vector3.ComponentMax(max, v.Position);
        }
        Bounds = new Box3(min, max);
    }

    // Calculates tangent and bitangent for each triangle from its edges and UV differences:
    //   deltaPos1 = deltaUV1.x * T + deltaUV1.y * B
    //   deltaPos2 = deltaUV2.x * T + deltaUV2.y * B   (solved for T and B)
    // A vertex that is shared by several triangles gets the sum of their tangents, i.e. the
    // tangents are averaged ("average tangents"). Vertices are only shared if position, normal
    // and UV are equal (see ObjLoader), so hard edges and UV seams keep separate tangents.
    private static Vertex[] WithTangents(Vertex[] vertices, uint[] indices)
    {
        var tangents = new Vector3[vertices.Length];
        var bitangents = new Vector3[vertices.Length];

        for (int i = 0; i < indices.Length; i += 3)
        {
            uint i1 = indices[i], i2 = indices[i + 1], i3 = indices[i + 2];
            Vertex v1 = vertices[i1], v2 = vertices[i2], v3 = vertices[i3];

            Vector3 deltaPos1 = v2.Position - v1.Position;
            Vector3 deltaPos2 = v3.Position - v1.Position;
            Vector2 deltaUV1 = v2.TexCoord - v1.TexCoord;
            Vector2 deltaUV2 = v3.TexCoord - v1.TexCoord;

            // Solving the equations means dividing by the determinant. The vectors are normalized anyway, so
            // only its sign matters (negative = mirrored UVs); this also works for tiny triangles, where
            // the determinant is almost 0.
            float determinant = deltaUV1.X * deltaUV2.Y - deltaUV2.X * deltaUV1.Y;
            float f = determinant < 0.0f ? -1.0f : 1.0f;

            Vector3 tangent = SafeNormalize(f * (deltaUV2.Y * deltaPos1 - deltaUV1.Y * deltaPos2));
            Vector3 bitangent = SafeNormalize(f * (-deltaUV2.X * deltaPos1 + deltaUV1.X * deltaPos2));

            foreach (uint index in new[] { i1, i2, i3 })
            {
                tangents[index] += tangent;
                bitangents[index] += bitangent;
            }
        }

        var result = new Vertex[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vertex v = vertices[i];
            Vector3 tangent = SafeNormalize(tangents[i]), bitangent = SafeNormalize(bitangents[i]);
            // Without usable UVs any two directions along the surface will do: the shaders need a direction,
            // normalizing a zero vector there gives NaN (black pixels).
            if (tangent == Vector3.Zero) tangent = SafeNormalize(Vector3.Cross(bitangent != Vector3.Zero ? bitangent : AnyOther(v.Normal), v.Normal));
            if (bitangent == Vector3.Zero) bitangent = SafeNormalize(Vector3.Cross(v.Normal, tangent));
            result[i] = new Vertex(v.Position, v.Normal, v.TexCoord, tangent, bitangent);
        }
        return result;
    }

    // An axis that does not point in the same direction as the normal.
    private static Vector3 AnyOther(Vector3 normal) => MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;

    // A zero vector (no usable UVs) has no direction and stays zero instead of NaN.
    private static Vector3 SafeNormalize(Vector3 v) =>
        v.LengthSquared > 0 ? v.Normalized() : Vector3.Zero;
}
