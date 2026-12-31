using System.Runtime.InteropServices;
using Engine.Animation;
using Engine.Geometry;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Engine.OpenGL;

// GPU copy of a MeshData: vertex buffer, index buffer and the matching vertex array object.
// Attribute locations: 0 = position, 1 = normal, 2 = texture coordinate, 3 = tangent, 4 = bitangent,
// 5 = place of the instance (only with instances), 6 and 7 = bones and their weights (only with a skeleton).
public sealed class Mesh : IDisposable
{
    private int _vertexArray;
    private int _vertexBuffer;
    private int _indexBuffer;
    private int _instanceBuffer;        // 0 = no instances
    private int _boneBuffer;            // 0 = no skeleton
    private readonly bool _isShared;    // vertices and indices belong to another mesh

    internal int VertexArray => _vertexArray;
    public int IndexCount { get; private set; }

    // How often the mesh is drawn with one draw call, see the constructor.
    public int InstanceCount { get; } = 1;

    // Name for debug output, e.g. the file name; may be null.
    public string? Name { get; set; }

    // Radius of a sphere around the local origin that contains the whole mesh (see MeshData).
    public float BoundingRadius { get; }

    // The smallest box around the mesh, in its own coordinates.
    public Box3 Bounds { get; }

    public Mesh(MeshData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        IndexCount = data.Indices.Length;
        BoundingRadius = data.BoundingRadius;
        Bounds = data.Bounds;
        _vertexBuffer = GL.GenBuffer();
        _indexBuffer = GL.GenBuffer();
        _vertexArray = CreateVertexArray();

        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, data.Vertices.Length * Marshal.SizeOf<Vertex>(), data.Vertices, BufferUsageHint.StaticDraw);
        GL.BufferData(BufferTarget.ElementArrayBuffer, data.Indices.Length * sizeof(uint), data.Indices, BufferUsageHint.StaticDraw);
        // The index buffer is stored in the VAO and therefore must not be unbound before the VAO.
        GL.BindVertexArray(0);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
    }

    // A mesh that is bent by a skeleton ("skinning"): for every vertex the bones it follows. SceneNode.Bones says where they are.
    public Mesh(MeshData data, BoneWeights[] bones) : this(data)
    {
        ArgumentNullException.ThrowIfNull(bones);
        if (bones.Length != data.Vertices.Length) throw new ArgumentException("Every vertex needs its bones.", nameof(bones));

        int stride = Marshal.SizeOf<BoneWeights>();
        _boneBuffer = GL.GenBuffer();
        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _boneBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, bones.Length * stride, bones, BufferUsageHint.StaticDraw);
        GL.VertexAttribIPointer(6, 4, VertexAttribIntegerType.Int, stride, 0);     // integers stay integers
        GL.EnableVertexAttribArray(6);
        GL.VertexAttribPointer(7, 4, VertexAttribPointerType.Float, false, stride, Vector4i.SizeInBytes);
        GL.EnableVertexAttribArray(7);
        GL.BindVertexArray(0);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
    }

    // The vertex array remembers both buffers and where the attributes are in a vertex.
    private int CreateVertexArray()
    {
        int vertexArray = GL.GenVertexArray();
        GL.BindVertexArray(vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        GL.BindBuffer(BufferTarget.ElementArrayBuffer, _indexBuffer);

        SetAttribute(0, 3, nameof(Vertex.Position));
        SetAttribute(1, 3, nameof(Vertex.Normal));
        SetAttribute(2, 2, nameof(Vertex.TexCoord));
        SetAttribute(3, 3, nameof(Vertex.Tangent));
        SetAttribute(4, 3, nameof(Vertex.Bitangent));

        GL.BindVertexArray(0);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
        return vertexArray;
    }

    // The same geometry at many places, e.g. a forest ("instancing"): one draw call for all of them.
    // instances: x, y, z = position measured from the node, w = scale. All are drawn or none of them (frustum
    // culling), so a large forest should be divided into several meshes.
    // Works with GBufferMaterial and with shadows. An own vertex shader reads the place at location 5:
    //   layout(location = 5) in vec4 instance;  ...  vec3 position = localPosition * instance.w + instance.xyz;
    // Without instances OpenGL delivers (0, 0, 0, 1) there, which changes nothing.
    public Mesh(MeshData data, Vector4[] instances) : this(data)
    {
        InstanceCount = instances?.Length ?? 0;
        (BoundingRadius, Bounds) = SetInstances(instances, data.BoundingRadius, data.Bounds);
    }

    // The same, but with the triangles of a mesh that already lies on the graphics card: many groups of trees need the memory
    // for one tree only. 'shape' must not be disposed before this mesh.
    public Mesh(Mesh shape, Vector4[] instances)
    {
        ArgumentNullException.ThrowIfNull(shape);
        _isShared = true;
        (IndexCount, _vertexBuffer, _indexBuffer) = (shape.IndexCount, shape._vertexBuffer, shape._indexBuffer);
        _vertexArray = CreateVertexArray();
        InstanceCount = instances?.Length ?? 0;
        (BoundingRadius, Bounds) = SetInstances(instances, shape.BoundingRadius, shape.Bounds);
    }

    // Returns the bounds of all instances together
    private (float, Box3) SetInstances(Vector4[]? instances, float radius, Box3 bounds)
    {
        ArgumentNullException.ThrowIfNull(instances);
        if (instances.Length == 0) throw new ArgumentException("At least one instance is needed.", nameof(instances));

        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Vector4 i in instances)
        {
            min = Vector3.ComponentMin(min, bounds.Min * i.W + i.Xyz);
            max = Vector3.ComponentMax(max, bounds.Max * i.W + i.Xyz);
        }

        _instanceBuffer = GL.GenBuffer();
        GL.BindVertexArray(_vertexArray);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _instanceBuffer);
        GL.BufferData(BufferTarget.ArrayBuffer, instances.Length * Vector4.SizeInBytes, instances, BufferUsageHint.StaticDraw);
        GL.VertexAttribPointer(5, 4, VertexAttribPointerType.Float, false, 0, 0);
        GL.EnableVertexAttribArray(5);
        GL.VertexAttribDivisor(5, 1);       // the next value for every instance, not for every vertex
        GL.BindVertexArray(0);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
        return (instances.Max(i => i.Xyz.Length + radius * i.W), new Box3(min, max));
    }

    // An empty mesh whose triangles are replaced again and again, e.g. every frame for particles. Every three
    // vertices are a triangle. All particles together are one draw call.
    public static Mesh CreateDynamic(int maxVertices)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxVertices, 3);
        var vertices = new Vertex[maxVertices / 3 * 3];
        var mesh = new Mesh(new MeshData(vertices, Enumerable.Range(0, vertices.Length).Select(i => (uint)i).ToArray()));
        mesh.IndexCount = 0;
        mesh._maxVertices = vertices.Length;
        return mesh;
    }

    private int _maxVertices;       // only of a dynamic mesh

    // Replaces the triangles of a dynamic mesh by the first 'count' vertices.
    public void SetTriangles(Vertex[] vertices, int count)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        if (count > _maxVertices || count > vertices.Length || count % 3 != 0) throw new ArgumentOutOfRangeException(nameof(count));
        IndexCount = count;
        if (count == 0) return;
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vertexBuffer);
        // new memory instead of overwriting the old one, which the GPU may still be reading ("orphaning")
        int size = Marshal.SizeOf<Vertex>();
        GL.BufferData(BufferTarget.ArrayBuffer, _maxVertices * size, IntPtr.Zero, BufferUsageHint.StreamDraw);
        GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, count * size, vertices);
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
    }

    private static void SetAttribute(int location, int components, string field)
    {
        int stride = Marshal.SizeOf<Vertex>();
        int offset = (int)Marshal.OffsetOf<Vertex>(field);
        GL.VertexAttribPointer(location, components, VertexAttribPointerType.Float, false, stride, offset);
        GL.EnableVertexAttribArray(location);
    }

    public void Dispose()
    {
        if (_indexBuffer != 0 && !_isShared) GL.DeleteBuffer(_indexBuffer);
        if (_vertexBuffer != 0 && !_isShared) GL.DeleteBuffer(_vertexBuffer);
        if (_instanceBuffer != 0) GL.DeleteBuffer(_instanceBuffer);
        if (_boneBuffer != 0) GL.DeleteBuffer(_boneBuffer);
        if (_vertexArray != 0) GL.DeleteVertexArray(_vertexArray);
        _indexBuffer = 0;
        _vertexBuffer = 0;
        _instanceBuffer = 0;
        _boneBuffer = 0;
        _vertexArray = 0;
    }
}
