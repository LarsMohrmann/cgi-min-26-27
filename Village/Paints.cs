using Engine.Geometry;
using OpenTK.Mathematics;

namespace Village;

// Shapes in any color: every color is one mesh, because "plaster" is the only material of the trim sheet that can be painted.
// goods: 0 = always there, 1 = goods that also lie there when there are only few of them, 2 = only when there are many
internal sealed class Paints
{
    private readonly Dictionary<(Vector3 Color, int Goods), Shapes> _shapes = new();

    public Shapes Get(Vector3 color, Matrix4 place, int goods = 0)
    {
        if (!_shapes.TryGetValue((color, goods), out Shapes? shapes)) _shapes[(color, goods)] = shapes = new Shapes();
        (shapes.Material, shapes.Place) = (Trim.Plaster, place);
        return shapes;
    }

    public IEnumerable<Part> Finish(string name) =>
        _shapes.Select(entry => new Part(name, Smooth(entry.Value.Finish()), entry.Key.Color, Vector3.Zero) { Goods = entry.Key.Goods });

    // Round things look round: triangles that meet in a point share their normal there, but not across a sharp edge
    private static MeshData Smooth(MeshData mesh)
    {
        var points = mesh.Vertices.ToLookup(v => (Vector3i)(v.Position * 1000));
        Vertex[] vertices = mesh.Vertices.Select(v =>
        {
            Vector3 sum = points[(Vector3i)(v.Position * 1000)].Where(other => Vector3.Dot(other.Normal, v.Normal) > 0.6f).Aggregate(Vector3.Zero, (n, other) => n + other.Normal);
            return new Vertex(v.Position, sum.Normalized(), v.TexCoord);
        }).ToArray();
        return new MeshData(vertices, mesh.Indices);
    }
}
