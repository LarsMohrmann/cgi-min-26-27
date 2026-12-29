using Engine.Geometry;
using OpenTK.Mathematics;

namespace Village;

// The course of the river: cross sections every few meters, from the northern bank to the southern one. The surface is a long
// ribbon with its own coordinates: x = meters downstream, y = meters from the northern bank. In them the river is straight, so
// the water shader only has to move its pattern along x, and it follows every bend.
internal sealed class River
{
    private const float Step = 4;               // meters between two cross sections
    private const float Smoothing = 28;         // meters; larger = the southern bank has softer bends
    private const int Columns = 12;             // of the ribbon, from bank to bank
    private const float BelowBank = 3;          // the ribbon reaches below the ground, so there is no gap

    private readonly Vector2[] _north, _south, _downstream;
    private readonly Vector2[] _surface;        // both banks as one area

    public River()
    {
        _north = Resample(Curve(Layout.ToWorld(Layout.NorthBank)));
        int count = _north.Length;
        _downstream = new Vector2[count];
        _south = new Vector2[count];
        int reach = (int)(2 * Smoothing / Step);
        for (int i = 0; i < count; i++)
        {
            // the direction of the river, averaged over its neighborhood
            Vector2 sum = Vector2.Zero;
            for (int k = Math.Max(i - reach, 0); k <= Math.Min(i + reach, count - 2); k++)
                sum += (_north[k + 1] - _north[k]) * MathF.Exp(-MathF.Pow((k - i) * Step / Smoothing, 2));
            _downstream[i] = sum.Normalized();
            // downstream to the west: then the southern bank is on the left
            _south[i] = _north[i] + new Vector2(_downstream[i].Y, -_downstream[i].X) * Layout.RiverWidth;
        }
        _surface = [.. _north, .. _south.Reverse()];
    }

    public IReadOnlyList<Vector2> North => _north;
    public IReadOnlyList<Vector2> South => _south;

    // Distance to the nearest bank: positive in the water, negative on land. isSouth: on the other side of the river
    public float Depth(Vector2 p, out bool isSouth)
    {
        float north = Lines.Distance(p, _north), south = Lines.Distance(p, _south);
        isSouth = south < north;
        float distance = MathF.Min(north, south);
        return Lines.Contains(_surface, p) ? distance : -distance;
    }

    // Texture coordinate: x = meters downstream, y = meters from the northern bank. The surface is flat, so nobody needs its
    // normal: instead of it the vertices store the direction downstream.
    public MeshData CreateSurface()
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        float along = 0;
        for (int i = 0; i < _north.Length; i++)
        {
            if (i > 0) along += ((_north[i] + _south[i]) - (_north[i - 1] + _south[i - 1])).Length / 2;     // measured in the middle
            Vector2 across = (_south[i] - _north[i]).Normalized();
            for (int k = 0; k <= Columns; k++)
            {
                float meters = MathHelper.Lerp(-BelowBank, Layout.RiverWidth + BelowBank, k / (float)Columns);
                Vector2 p = _north[i] + across * meters;
                vertices.Add(new Vertex(new Vector3(p.X, 0, p.Y), new Vector3(_downstream[i].X, 0, _downstream[i].Y), new Vector2(along, meters)));
                if (i == 0 || k == 0) continue;
                uint c = (uint)vertices.Count - 1, b = c - 1, d = c - Columns - 1, a = d - 1;
                indices.AddRange([a, b, c, a, c, d]);
            }
        }
        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    // A smooth curve through all points ("Catmull-Rom")
    private static List<Vector2> Curve(Vector2[] points)
    {
        var curve = new List<Vector2>();
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Vector2 a = points[Math.Max(i - 1, 0)], b = points[i], c = points[i + 1], d = points[Math.Min(i + 2, points.Length - 1)];
            for (int k = 0; k < 16; k++)
            {
                float t = k / 16f;
                curve.Add(0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t));
            }
        }
        curve.Add(points[^1]);
        return curve;
    }

    // The same line with points at equal distances
    private static Vector2[] Resample(List<Vector2> line)
    {
        var points = new List<Vector2> { line[0] };
        float rest = Step;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector2 from = line[i];
            float length = (line[i + 1] - from).Length, at = rest;
            for (; at <= length; at += Step) points.Add(Vector2.Lerp(from, line[i + 1], at / length));
            rest = at - length;
        }
        return points.ToArray();
    }
}
