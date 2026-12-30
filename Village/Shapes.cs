using Engine.Geometry;
using OpenTK.Mathematics;

namespace Village;

// Collects boxes, beams, roofs and cylinders into one mesh. y is up.
internal sealed class Shapes
{
    private readonly List<Vertex> _vertices = new();
    private readonly List<uint> _indices = new();
    private readonly Random _random = new(5);           // always the same houses

    // For everything that is added from now on: its stripe of the trim sheet (null = no texture), and where it is put
    public Trim? Material { get; set; }
    public Matrix4 Place { get; set; } = Matrix4.Identity;

    // Only for glass: 0 = dark, 1, 2, 3 ... = there is light behind this window. The texture is moved by so many whole widths: it looks
    // the same, but the shader can see it (house.frag.glsl).
    public int WindowLight { get; set; }
    public const int StainedGlass = 10;     // colored panes that one sees from inside
    public const int LanternLight = 9;      // brighter than all windows

    public MeshData Finish() => new(_vertices.ToArray(), _indices.ToArray());

    // angle: around the y axis, as in Matrix4.CreateRotationY
    public void Box(Vector3 center, Vector3 size, float angle = 0)
    {
        Quaternion turn = Quaternion.FromAxisAngle(Vector3.UnitY, angle);
        foreach (Vector3 axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            foreach (float side in new[] { -1f, 1f })
            {
                // the other two axes, v is up where that is possible
                (Vector3 u, Vector3 v) = axis == Vector3.UnitZ ? (Vector3.UnitX, Vector3.UnitY) : (axis.Yzx, axis.Zxy);
                if (Material is { IsWood: true } && Vector3.Dot(v, size) > Vector3.Dot(u, size)) (u, v) = (v, u);
                Vector3 At(float a, float b) => center + Vector3.Transform((axis * side + u * a + v * b) * size / 2, turn);
                Quad(At(-1, -1), At(1, -1), At(1, 1), At(-1, 1), Vector3.Transform(axis * side, turn));
            }
    }

    // An upright box from one point on the ground to another, e.g. a piece of a wall
    public void Wall(Vector2 from, Vector2 to, float bottom, float top, float thickness)
    {
        Vector2 way = to - from, middle = (from + to) / 2;
        Box(new Vector3(middle.X, (bottom + top) / 2, middle.Y), new Vector3(way.Length, top - bottom, thickness), MathF.Atan2(-way.Y, way.X));
    }

    // A piece of timber on a wall, from one point to another. normal: away from the wall, depth: how far it stands out.
    // Its back is never seen and left out.
    public void Beam(Vector3 from, Vector3 to, Vector3 normal, float width, float depth)
    {
        Vector3 along = (to - from).Normalized(), across = Vector3.Cross(normal, along) * width / 2, front = normal * depth;
        Quad(from - across + front, to - across + front, to + across + front, from + across + front, normal);
        Quad(from + across, to + across, to + across + front, from + across + front, across);
        Quad(from - across, to - across, to - across + front, from - across + front, -across);
        Quad(from - across, from + across, from + across + front, from - across + front, -along);
        Quad(to - across, to + across, to + across + front, to - across + front, along);
    }

    // A roof with two sides over a rectangle around (0, 0); the ridge goes along the longer side. bottom: height of the walls,
    // height: from there to the ridge. gable: material of the triangles below the roof, null = open
    public void GableRoof(Vector2 size, float bottom, float height, float overhang, Trim cover, Trim? gable)
    {
        const float thickness = 0.2f;
        bool alongX = size.X > size.Y;
        float length = (alongX ? size.X : size.Y) / 2, width = (alongX ? size.Y : size.X) / 2;
        Vector3 At(float along, float across, float y) => alongX ? new(along, y, across) : new(across, y, along);
        // the edge hangs down a little outside of the wall
        float low = bottom - height * overhang / width, top = bottom + height, wide = width + overhang, longer = length + overhang;
        Vector3 up = new(0, thickness * MathF.Sqrt(1 + height * height / (width * width)), 0);
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 a = At(-longer, side * wide, low), b = At(longer, side * wide, low), c = At(longer, 0, top), d = At(-longer, 0, top);
            Vector3 outside = At(0, side * height, width);
            Material = cover;
            Quad(a + up, b + up, c + up, d + up, outside);
            Material = Trim.Beam;
            Quad(a, b, b + up, a + up, At(0, side, 0));
            Quad(a, d, d + up, a + up, At(-1, 0, 0));
            Quad(b, c, c + up, b + up, At(1, 0, 0));
            Material = Trim.Plank;
            Quad(a, b, c, d, -outside);
            if (gable is null) continue;
            Material = gable;
            Quad(At(side * length, -width, bottom), At(side * length, width, bottom), At(side * length, 0, top), At(side * length, 0, top), At(side, 0, 0));
        }
    }

    // A pointed roof over a rectangle around (0, 0), e.g. of a tower
    public void PointedRoof(Vector2 size, float bottom, float height, float overhang)
    {
        float x = size.X / 2 + overhang, z = size.Y / 2 + overhang;
        Vector3 top = new(0, bottom + height, 0);
        foreach (float side in new[] { -1f, 1f })
        {
            Quad(new(-x, bottom, side * z), new(x, bottom, side * z), top, top, new(0, z, side * height));
            Quad(new(side * x, bottom, -z), new(side * x, bottom, z), top, top, new(side * height, x, 0));
        }
        Quad(new(-x, bottom, -z), new(x, bottom, -z), new(x, bottom, z), new(-x, bottom, z), -Vector3.UnitY);
    }

    // A surface around the y axis of 'center' through rings with these radii and heights. ragged: how much the last ring goes up and down
    public void Rings(Vector3 center, (float Radius, float Height)[] rings, int segments = 12, float ragged = 0, bool inside = false)
    {
        Vector3 At(int ring, int segment)
        {
            (float sin, float cos) = MathF.SinCos(segment * MathF.Tau / segments);
            float hanging = ring == rings.Length - 1 && segment % 2 == 1 ? ragged : 0;
            return center + new Vector3(sin * rings[ring].Radius, rings[ring].Height + hanging, cos * rings[ring].Radius);
        }
        for (int ring = 0; ring + 1 < rings.Length; ring++)
            for (int i = 0; i < segments; i++)
            {
                Vector3 a = At(ring, i), b = At(ring + 1, i), c = At(ring + 1, i + 1), d = At(ring, i + 1);
                Vector3 normal = Vector3.Cross(b - d, c - a);
                if (inside) normal = -normal;
                // in the middle of a lid all points of a ring are the same: a triangle, and its lower edge has to be the outer one
                if (rings[ring].Radius == 0) Quad(b, c, a, a, normal);
                else Quad(d, a, b, c, normal);
            }
    }

    // An egg that lies on nothing: radius in all three directions
    public void Ball(Vector3 center, Vector3 radius)
    {
        Matrix4 place = Place;
        Place = Matrix4.CreateScale(radius) * Matrix4.CreateTranslation(center) * place;
        Rings(Vector3.Zero, [(0, 1), (0.6f, 0.8f), (0.95f, 0.31f), (0.95f, -0.31f), (0.6f, -0.8f), (0, -1)], 8);
        Place = place;
    }

    // A full sack that stands, tied together at its top; about one meter high
    public void Sack(float size)
    {
        Matrix4 place = Place;
        Place = Matrix4.CreateScale(size, size, size * 0.74f) * place;
        Rings(Vector3.Zero, [(0, 0.93f), (0.13f, 0.97f), (0.06f, 0.83f), (0.20f, 0.76f), (0.31f, 0.60f), (0.35f, 0.32f), (0.32f, 0.08f), (0.22f, 0), (0, 0)], 10);
        Place = place;
    }

    // An upright board with any symmetric outline, e.g. a gravestone: half of its width at every height, from below to above
    public void Slab((float Half, float Height)[] outline, float depth)
    {
        for (int i = 0; i + 1 < outline.Length; i++)
        {
            (float half, float height) = outline[i];
            (float nextHalf, float nextHeight) = outline[i + 1];
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 At(float x, float y, float z) => new(x, y, z * side * depth / 2);
                Quad(At(-half, height, 1), At(half, height, 1), At(nextHalf, nextHeight, 1), At(-nextHalf, nextHeight, 1), new(0, 0, side));
                Vector3 outside = new((nextHeight - height) * side, half - nextHalf, 0);
                Quad(At(half * side, height, 1), At(half * side, height, -1), At(nextHalf * side, nextHeight, -1), At(nextHalf * side, nextHeight, 1), outside);
            }
        }
    }

    // The corners in any direction: the normal says which side is the front. a to b is the lower edge, c and d are above of it
    // (c = d: a triangle). High surfaces consist of several rows of the trim sheet.
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        if (Material is not Trim trim)
        {
            Triangle(a, b, c, normal, default, default, default);
            Triangle(a, c, d, normal, default, default, default);
            return;
        }
        Vector3 along = (b - a).Normalized(), up = d - a - along * Vector3.Dot(d - a, along);
        float height = up.Length, rowHeight = trim.Fit ? height : trim.Meters;
        int rows = Math.Max((int)MathF.Ceiling(height / rowHeight - 0.01f), 1);
        for (int row = 0; row < rows; row++)
        {
            float from = row * rowHeight / height, to = MathF.Min((row + 1) * rowHeight / height, 1);
            float start = trim.Shuffle ? _random.NextSingle() * 4 : 0, end = (to - from) * height / rowHeight;
            Vector3 p = Vector3.Lerp(a, d, from), q = Vector3.Lerp(b, c, from), r = Vector3.Lerp(b, c, to), s = Vector3.Lerp(a, d, to);
            Vector2 Uv(Vector3 at, float part) => new(Trim.U(start + Vector3.Dot(at - a, along)) + (trim == Trim.Glass ? WindowLight : 0), trim.V(part));
            Triangle(p, q, r, normal, Uv(p, 0), Uv(q, 0), Uv(r, end));
            Triangle(p, r, s, normal, Uv(p, 0), Uv(r, end), Uv(s, end));
        }
    }

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 uvA, Vector2 uvB, Vector2 uvC)
    {
        Vector3 cross = Vector3.Cross(b - a, c - a);
        if (cross.LengthSquared < 1e-10f) return;                       // the tip of a cone
        if (Vector3.Dot(cross, normal) < 0) (b, c, uvB, uvC, cross) = (c, b, uvC, uvB, -cross);
        uint first = (uint)_vertices.Count;
        Vector3 direction = Vector3.TransformNormal(cross, Place).Normalized();
        foreach ((Vector3 p, Vector2 uv) in new[] { (a, uvA), (b, uvB), (c, uvC) })
            _vertices.Add(new Vertex(Vector3.TransformPosition(p, Place), direction, uv));
        _indices.AddRange([first, first + 1, first + 2]);
    }
}
