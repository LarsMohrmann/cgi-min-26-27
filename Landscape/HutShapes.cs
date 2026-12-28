using Engine.Geometry;
using OpenTK.Mathematics;

namespace Landscape;

// The colors of a hut; the order is the same as in hut.frag.glsl
internal enum HutPart { Plaster, Timber, Planks, Thatch, Stone, Cloth, Clay, Flame }

// A hole in a wall: door or window. The size is half of the width and height; along the wall's normal it does not matter.
internal readonly record struct Opening(Vector3 Center, Vector3 HalfSize);

// The room is a box around (0, 0, 0) on the floor; the door is in the front wall (+z), the ridge goes from front to back.
internal sealed record HutShape
{
    public const float WallThickness = 0.2f;

    public float HalfWidth { get; init; } = 2.0f;
    public float HalfLength { get; init; } = 2.6f;
    public float WallHeight { get; init; } = 2.15f;
    public float RidgeHeight { get; init; } = 4.3f;
    public bool PlankWalls { get; init; }

    public Opening Door => new(new(-0.35f, 1.0f, HalfLength), new(0.62f, 1.0f, 0.3f));

    public Opening[] Openings =>
    [
        Door,
        new(new(HalfWidth - 0.65f, 1.35f, HalfLength), new(0.33f, 0.36f, 0.3f)),
        new(new(-HalfWidth, 1.35f, 0.3f), new(0.3f, 0.36f, 0.42f)),
        new(new(HalfWidth, 1.35f, 0.5f), new(0.3f, 0.36f, 0.42f))
    ];

    // What one cannot walk through, in the coordinates of the hut (x and z). It has to fit to the shapes below.
    public IEnumerable<Obstacle> Obstacles()
    {
        const float T = WallThickness, frame = 0.07f, shutter = 0.12f;
        float x = HalfWidth, z = HalfLength, left = Door.Center.X - Door.HalfSize.X, right = Door.Center.X + Door.HalfSize.X;
        static Obstacle Box(float fromX, float toX, float fromZ, float toZ) =>
            new(new((fromX + toX) / 2, (fromZ + toZ) / 2), 0, new((toX - fromX) / 2, (toZ - fromZ) / 2));

        yield return Box(-x - T, x + T, -z - T, -z);                            // walls
        yield return Box(-x - T - shutter, -x, -z, z);
        yield return Box(x, x + T + shutter, -z, z);
        yield return Box(-x - T, left + frame, z, z + T);                       // beside the door
        yield return Box(right - frame, x + T, z, z + T + shutter);

        yield return Box(-0.85f, 0.85f, -z, -z + 1);                            // chimney
        yield return Box(-x + 0.24f, -x + 1.66f, -1, 0.5f);                     // table and benches
        yield return Box(x - 1, x, -z + 0.77f, -z + 2.73f);                     // bed
        yield return new(new(x - 0.35f, z + T + 0.45f), 0.33f);                 // barrel
        foreach (float side in new[] { -1f, 1f }) yield return new(new(side * (x + T + 0.38f), -1.3f), 0, new(0.25f, 0.7f));     // logs

        // the open door
        Vector2 along = Obstacle.Turn(Vector2.UnitX, DoorAngle);
        yield return new(new Vector2(left, z + T) + along * Door.HalfSize.X, 0.05f, new(Door.HalfSize.X, 0), DoorAngle);
    }

    public static readonly float DoorAngle = -MathHelper.DegreesToRadians(112);

    // Where the fire burns, and where its light comes from: in front of the chimney, otherwise the chimney would stay dark
    public Vector3 Fire => new(0, 0.12f, -HalfLength + 0.36f);
    public Vector3 Light => new(0, 0.95f, -HalfLength + 1.05f);
}

// Builds a hut from boxes and cylinders: walls with holes, timber, a thatched roof, and what stands inside.
// Texture coordinate: x = which color (HutPart), y = how much light of the sky arrives here (1 = outside).
internal sealed class HutShapes
{
    private const float T = HutShape.WallThickness;

    private readonly HutShape _hut;
    private readonly List<Vertex> _vertices = new();
    private readonly List<uint> _indices = new();

    private HutShapes(HutShape hut) => _hut = hut;

    public static MeshData Create(HutShape hut)
    {
        var shape = new HutShapes(hut);
        shape.Walls();
        shape.Timber();
        shape.Roof();
        shape.DoorAndShutters();
        shape.Chimney();
        shape.Furniture();
        shape.Outside();
        return new MeshData(shape._vertices.ToArray(), shape._indices.ToArray());
    }

    private void Walls()
    {
        float x = _hut.HalfWidth, z = _hut.HalfLength, h = _hut.WallHeight;
        // the base reaches into the ground, because the ground is not flat
        Box(new(0, -0.5f, 0), new(2 * (x + T) + 0.16f, 0.96f, 2 * (z + T) + 0.16f), HutPart.Stone);
        Box(new(0, -0.02f, 0), new(2 * x, 0.04f, 2 * z), HutPart.Planks);
        Box(new(_hut.Door.Center.X, -0.42f, z + T + 0.35f), new(1.6f, 0.62f, 0.6f), HutPart.Stone);        // step

        HutPart part = _hut.PlankWalls ? HutPart.Planks : HutPart.Plaster;
        Wall(true, z + T / 2, x + T, part);
        Wall(true, -z - T / 2, x + T, part);
        Wall(false, x + T / 2, z, part);
        Wall(false, -x - T / 2, z, part);

        // the triangles above the front and the back wall
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 left = new(-x - T, h, side * z), right = new(x + T, h, side * z), top = new(0, _hut.RidgeHeight, side * z), depth = new(0, 0, side * T);
            Triangle(left, right, top, -depth, part);
            Triangle(left + depth, right + depth, top + depth, depth, part);
        }
    }

    // A wall with the holes that lie in it: full height beside them, and what remains below and above.
    // alongX: front or back wall at this z; otherwise a side wall at this x
    private void Wall(bool alongX, float position, float halfLength, HutPart part)
    {
        void Piece(float from, float to, float bottom, float top)
        {
            if (to - from < 0.001f || top - bottom < 0.001f) return;
            float middle = (from + to) / 2, y = (bottom + top) / 2;
            Box(alongX ? new(middle, y, position) : new(position, y, middle), alongX ? new(to - from, top - bottom, T) : new(T, top - bottom, to - from), part);
        }

        float at = -halfLength;
        var holes = _hut.Openings.Where(o => MathF.Abs((alongX ? o.Center.Z : o.Center.X) - position) < 0.3f).OrderBy(o => alongX ? o.Center.X : o.Center.Z);
        foreach (Opening hole in holes)
        {
            float center = alongX ? hole.Center.X : hole.Center.Z, half = alongX ? hole.HalfSize.X : hole.HalfSize.Z;
            Piece(at, center - half, 0, _hut.WallHeight);
            Piece(center - half, center + half, 0, hole.Center.Y - hole.HalfSize.Y);
            Piece(center - half, center + half, hole.Center.Y + hole.HalfSize.Y, _hut.WallHeight);
            at = center + half;
        }
        Piece(at, halfLength, 0, _hut.WallHeight);
    }

    private void Timber()
    {
        float x = _hut.HalfWidth + T / 2, z = _hut.HalfLength + T / 2, h = _hut.WallHeight, ridge = _hut.RidgeHeight;
        const float w = 0.18f, d = T + 0.08f;      // a little thicker than the wall
        foreach (float sx in new[] { -1f, 1f })
        {
            foreach (float sz in new[] { -1f, 1f }) Beam(new(sx * x, 0, sz * z), new(sx * x, h, sz * z), 0.26f, 0.26f);
            Beam(new(sx * x, h, -z), new(sx * x, h, z), d, w);
            Beam(new(sx * (x - 0.06f), h + 0.17f, -z), new(sx * (x - 0.06f), h + 0.17f, z), 0.12f, w);    // closes the gap below the roof
            Beam(new(sx * x, 0.08f, -z), new(sx * x, 0.08f, z), d, w);
            Beam(new(sx * x, 0.15f, -z + 0.1f), new(sx * x, h, -z + 1.3f), d - 0.02f, 0.14f);       // brace
        }
        foreach (float sz in new[] { -1f, 1f })
        {
            Beam(new(-x - 0.13f, h + 0.05f, sz * z), new(x + 0.13f, h + 0.05f, sz * z), 0.28f, d);
            Beam(new(0, h, sz * z), new(0, ridge - 0.1f, sz * z), w, d - 0.02f);
            foreach (float sx in new[] { -1f, 1f })
            {
                Beam(new(sx * x, h, sz * z), new(0, ridge, sz * z), 0.16f, d);                      // rafter
                Beam(new(sx * x * 0.62f, h, sz * z), new(0, h + (ridge - h) * 0.55f, sz * z), 0.13f, d - 0.03f);
            }
        }
        // tie beams inside, below the roof
        foreach (float at in new[] { -0.35f, 0.35f }) Beam(new(-x, h, at * 2 * z * 0.6f), new(x, h, at * 2 * z * 0.6f), 0.16f, 0.16f);

        // frames of door and windows
        foreach (Opening o in _hut.Openings)
        {
            bool front = MathF.Abs(o.Center.Z) >= _hut.HalfLength;
            Vector3 across = front ? Vector3.UnitX * o.HalfSize.X : Vector3.UnitZ * o.HalfSize.Z, up = Vector3.UnitY * o.HalfSize.Y;
            Vector3 middle = o.Center + (front ? new Vector3(0, 0, T / 2) : new Vector3(MathF.Sign(o.Center.X) * T / 2, 0, 0));
            Beam(middle - across - up, middle - across + up, front ? 0.13f : d + 0.03f, front ? d + 0.03f : 0.13f);
            Beam(middle + across - up, middle + across + up, front ? 0.13f : d + 0.03f, front ? d + 0.03f : 0.13f);
            Beam(middle - across * 1.15f + up, middle + across * 1.15f + up, front ? 0.15f : d + 0.05f, front ? d + 0.05f : 0.15f);
            if (o != _hut.Door) Beam(middle - across * 1.15f - up, middle + across * 1.15f - up, front ? 0.12f : d + 0.1f, front ? d + 0.1f : 0.12f);
        }
    }

    // Straw in four layers that overlap: each is thicker at its lower end
    private void Roof()
    {
        const int layers = 4, strips = 9;
        float slope = (_hut.RidgeHeight - _hut.WallHeight) / (_hut.HalfWidth + T), end = _hut.HalfWidth + T + 0.5f, front = _hut.HalfLength + T + 0.5f;
        var random = new Random(5);
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 outward = new Vector3(side * slope, 1, 0).Normalized();
            Vector3 At(float x, float z, float thickness) => new Vector3(side * x, _hut.RidgeHeight + 0.06f - slope * x, z) + outward * thickness;

            float[] upper = new float[strips + 1], lower = new float[strips + 1];
            for (int layer = 0; layer < layers; layer++)
            {
                float from = end * layer / layers, to = end * (layer + 1) / layers;
                for (int i = 0; i <= strips; i++) (upper[i], lower[i]) = (0.23f + 0.02f * random.NextSingle(), 0.29f + 0.04f * random.NextSingle());
                for (int i = 0; i < strips; i++)
                {
                    float a = MathHelper.Lerp(-front, front, i / (float)strips), b = MathHelper.Lerp(-front, front, (i + 1f) / strips);
                    Quad(At(from, a, upper[i]), At(from, b, upper[i + 1]), At(to, b, lower[i + 1]), At(to, a, lower[i]), outward, HutPart.Thatch);
                    // the cut end of the straw; at the last layer down to the inner side
                    float bottom = layer == layers - 1 ? 0 : 0.2f;
                    Quad(At(to, a, lower[i]), At(to, b, lower[i + 1]), At(to, b, bottom), At(to, a, bottom), new(side, -slope, 0), HutPart.Thatch);
                }
                foreach (int i in new[] { 0, strips })
                {
                    float z = i == 0 ? -front : front;
                    Quad(At(from, z, upper[i]), At(to, z, lower[i]), At(to, z, 0), At(from, z, 0), new(0, 0, z), HutPart.Thatch);
                }
            }
            // the inner side: over the room and outside of the walls, because there the light is different
            foreach ((float from, float to) in new[] { (0, _hut.HalfWidth), (_hut.HalfWidth, end) })
                foreach ((float a, float b) in new[] { (-front, -_hut.HalfLength), (-_hut.HalfLength, _hut.HalfLength), (_hut.HalfLength, front) })
                    Quad(At(from, a, 0), At(from, b, 0), At(to, b, 0), At(to, a, 0), -outward, HutPart.Thatch);
        }
        Cylinder(new(0, _hut.RidgeHeight + 0.22f, -front - 0.05f), new(0, _hut.RidgeHeight + 0.22f, front + 0.05f), 0.21f, 0.21f, HutPart.Thatch);
    }

    private void DoorAndShutters()
    {
        // the door stands open to the outside, the hinge is on the left
        Opening door = _hut.Door;
        Vector3 hinge = new(door.Center.X - door.HalfSize.X, door.Center.Y, _hut.HalfLength + T);
        Quaternion turn = Quaternion.FromAxisAngle(Vector3.UnitY, HutShape.DoorAngle);
        Vector3 Leaf(float x, float y, float z) => hinge + Vector3.Transform(new Vector3(x, y, z), turn);
        float width = 2 * door.HalfSize.X;
        for (int i = 0; i < 5; i++) Box(Leaf((i + 0.5f) * width / 5, 0, 0.03f), new(width / 5 - 0.015f, 2 * door.HalfSize.Y - 0.04f, 0.055f), HutPart.Planks, turn);
        foreach (float y in new[] { -0.65f, 0.65f }) Box(Leaf(width / 2, y, -0.02f), new(width * 0.92f, 0.13f, 0.05f), HutPart.Timber, turn);

        // shutters: one on each side of the window
        foreach (Opening o in _hut.Openings.Skip(1))
        {
            bool front = o.Center.Z >= _hut.HalfLength;
            float half = front ? o.HalfSize.X : o.HalfSize.Z, sign = front ? 1 : MathF.Sign(o.Center.X);
            foreach (float side in new[] { -1f, 1f })
            {
                float along = side * half * 1.55f, outside = T + 0.09f;
                Vector3 center = o.Center + (front ? new Vector3(along, 0, outside) : new Vector3(sign * outside, 0, along));
                if (front && MathF.Abs(center.X) > _hut.HalfWidth + T) continue;
                Box(center, front ? new(half * 0.92f, 2 * o.HalfSize.Y, 0.045f) : new(0.045f, 2 * o.HalfSize.Y, half * 0.92f), HutPart.Planks);
            }
        }
    }

    private void Chimney()
    {
        float back = -_hut.HalfLength;
        Box(new(0, 0.04f, back + 0.5f), new(1.7f, 0.10f, 1.0f), HutPart.Stone);
        foreach (float side in new[] { -1f, 1f }) Box(new(side * 0.62f, 0.55f, back + 0.32f), new(0.30f, 1.1f, 0.64f), HutPart.Stone);
        Box(new(0, 1.22f, back + 0.33f), new(1.66f, 0.26f, 0.70f), HutPart.Timber);
        Box(new(0, 1.62f, back + 0.28f), new(1.40f, 0.56f, 0.56f), HutPart.Stone);
        Box(new(0, (1.9f + _hut.RidgeHeight) / 2, back + 0.22f), new(0.95f, _hut.RidgeHeight - 1.9f, 0.44f), HutPart.Stone);
        Box(new(0, _hut.RidgeHeight + 0.35f, back + 0.22f), new(0.72f, 1.5f, 0.60f), HutPart.Stone);
        Box(new(0, _hut.RidgeHeight + 1.10f, back + 0.22f), new(0.86f, 0.14f, 0.74f), HutPart.Stone);
        // a kettle over the fire
        Cylinder(new(0, 0.62f, back + 0.36f), new(0, 0.86f, back + 0.36f), 0.13f, 0.17f, HutPart.Timber);
        Cylinder(new(0, 0.86f, back + 0.36f), new(0, 1.12f, back + 0.36f), 0.01f, 0.01f, HutPart.Timber);
        // firewood
        for (int i = 0; i < 3; i++) Cylinder(new(-0.3f, 0.13f, back + 0.25f + 0.11f * i), new(0.3f, 0.13f, back + 0.31f + 0.06f * i), 0.045f, 0.05f, HutPart.Timber);
    }

    private void Furniture()
    {
        float x = _hut.HalfWidth, z = _hut.HalfLength;

        // table with candle, jug and bowls; benches on both sides
        Vector3 table = new(-x + 0.95f, 0, -0.25f);
        Box(table + new Vector3(0, 0.74f, 0), new(0.75f, 0.06f, 1.5f), HutPart.Planks);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(table + new Vector3(0, 0.36f, side * 0.6f), new(0.55f, 0.72f, 0.08f), HutPart.Timber);
            Box(table + new Vector3(side * 0.58f, 0.43f, 0), new(0.26f, 0.05f, 1.3f), HutPart.Planks);
            foreach (float end in new[] { -0.5f, 0.5f }) Box(table + new Vector3(side * 0.58f, 0.2f, end), new(0.22f, 0.4f, 0.06f), HutPart.Timber);
        }
        Jug(table + new Vector3(0.12f, 0.77f, 0.25f), 1);
        Cylinder(table + new Vector3(-0.12f, 0.77f, 0.02f), table + new Vector3(-0.12f, 0.83f, 0.02f), 0.05f, 0.10f, HutPart.Clay);
        Cylinder(table + new Vector3(0.15f, 0.77f, -0.4f), table + new Vector3(0.15f, 0.83f, -0.4f), 0.05f, 0.10f, HutPart.Clay);
        Vector3 candle = table + new Vector3(0, 0.77f, -0.12f);
        Cylinder(candle, candle + new Vector3(0, 0.02f, 0), 0.07f, 0.07f, HutPart.Clay);
        Cylinder(candle, candle + new Vector3(0, 0.16f, 0), 0.025f, 0.022f, HutPart.Plaster);
        Cylinder(candle + new Vector3(0, 0.17f, 0), candle + new Vector3(0, 0.25f, 0), 0.016f, 0.002f, HutPart.Flame);

        // bed with straw, blanket and pillow
        Vector3 bed = new(x - 0.52f, 0, -z + 1.75f);
        Box(bed + new Vector3(0, 0.28f, 0), new(0.92f, 0.22f, 1.9f), HutPart.Timber);
        Box(bed + new Vector3(0, 0.44f, 0), new(0.84f, 0.14f, 1.82f), HutPart.Thatch);
        Box(bed + new Vector3(0, 0.49f, 0.28f), new(0.90f, 0.13f, 1.30f), HutPart.Cloth);
        Box(bed + new Vector3(0, 0.55f, -0.68f), new(0.60f, 0.13f, 0.34f), HutPart.Plaster);
        foreach (float end in new[] { -0.95f, 0.95f }) Box(bed + new Vector3(0, 0.42f, end), new(0.96f, 0.84f, 0.07f), HutPart.Planks);

        // shelves with jugs on the back wall, a rug in front of the fire
        foreach (float side in new[] { -1f, 1f })
            for (int row = 0; row < 2; row++)
            {
                Vector3 shelf = new(side * (x - 0.55f), 1.35f + 0.42f * row, -z + 0.13f);
                Box(shelf, new(0.8f, 0.04f, 0.24f), HutPart.Planks);
                for (int i = 0; i < 3; i++) Jug(shelf + new Vector3((i - 1) * 0.24f, 0.02f, 0), 0.55f + 0.15f * ((i + row) % 3));
            }
        Box(new(0.1f, 0.008f, 0.15f), new(1.1f, 0.016f, 1.7f), HutPart.Cloth);
    }

    // barrel beside the door, logs along the wall
    private void Outside()
    {
        Vector3 barrel = new(_hut.HalfWidth - 0.35f, -0.35f, _hut.HalfLength + T + 0.45f);
        Cylinder(barrel, barrel + new Vector3(0, 0.5f, 0), 0.27f, 0.33f, HutPart.Planks);
        Cylinder(barrel + new Vector3(0, 0.5f, 0), barrel + new Vector3(0, 1.0f, 0), 0.33f, 0.27f, HutPart.Planks);
        foreach (float y in new[] { 0.18f, 0.76f }) Cylinder(barrel + new Vector3(0, y, 0), barrel + new Vector3(0, y + 0.05f, 0), 0.325f, 0.325f, HutPart.Timber);

        var random = new Random(3);
        float wall = _hut.HalfWidth + T + 0.38f;
        foreach (float side in new[] { -1f, 1f })
            for (int row = 0; row < 5; row++)
                for (int i = 0; i < 8 - row % 2; i++)
                {
                    float r = 0.075f + 0.015f * random.NextSingle(), z = -1.9f + 0.165f * (i + 0.5f * (row % 2));
                    Cylinder(new(side * (wall - 0.24f), -0.25f + row * 0.145f, z), new(side * (wall + 0.24f), -0.25f + row * 0.145f, z), r, r, HutPart.Timber, 8);
                }
    }

    private void Jug(Vector3 foot, float size)
    {
        Vector3 up = Vector3.UnitY * size;
        Cylinder(foot, foot + up * 0.10f, 0.055f * size, 0.095f * size, HutPart.Clay);
        Cylinder(foot + up * 0.10f, foot + up * 0.20f, 0.095f * size, 0.045f * size, HutPart.Clay);
        Cylinder(foot + up * 0.20f, foot + up * 0.26f, 0.045f * size, 0.06f * size, HutPart.Clay);
    }

    // A box from one point to the other. width: along x (for beams along x: along y), depth: along z (for beams along z: along y)
    private void Beam(Vector3 from, Vector3 to, float width, float depth)
    {
        Vector3 along = to - from, direction = along.Normalized();
        if (MathF.Abs(direction.X) > 0.999f) Box((from + to) / 2, new(along.Length, width, depth), HutPart.Timber);
        else if (MathF.Abs(direction.Z) > 0.999f) Box((from + to) / 2, new(width, depth, along.Length), HutPart.Timber);
        else
        {
            // leaning in the plane of the wall: turned from upright into its direction
            Vector3 axis = Vector3.Cross(Vector3.UnitY, direction);
            Quaternion turn = axis.Length < 0.001f ? Quaternion.Identity : Quaternion.FromAxisAngle(axis.Normalized(), MathF.Acos(direction.Y));
            Box((from + to) / 2, new(width, along.Length, depth), HutPart.Timber, turn);
        }
    }

    private void Box(Vector3 center, Vector3 size, HutPart part, Quaternion? rotation = null)
    {
        Quaternion turn = rotation ?? Quaternion.Identity;
        for (int axis = 0; axis < 3; axis++)
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 normal = Vector3.Zero, a = Vector3.Zero, b = Vector3.Zero;
                (normal[axis], a[(axis + 1) % 3], b[(axis + 2) % 3]) = (side, 0.5f, 0.5f);
                Vector3 Corner(Vector3 p) => center + Vector3.Transform(p * size, turn);
                Quad(Corner(normal / 2 - a - b), Corner(normal / 2 + a - b), Corner(normal / 2 + a + b), Corner(normal / 2 - a + b), Vector3.Transform(normal, turn), part);
            }
    }

    private void Cylinder(Vector3 from, Vector3 to, float startRadius, float endRadius, HutPart part, int segments = 14)
    {
        Vector3 along = (to - from).Normalized(), helper = MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 side = Vector3.Cross(helper, along).Normalized(), front = Vector3.Cross(along, side);
        Vector3 Around(int s) => side * MathF.Cos(s * MathF.Tau / segments) + front * MathF.Sin(s * MathF.Tau / segments);
        for (int s = 0; s < segments; s++)
        {
            Vector3 a = Around(s), b = Around(s + 1);
            uint first = (uint)_vertices.Count;
            Add(from + a * startRadius, a, part);
            Add(from + b * startRadius, b, part);
            Add(to + b * endRadius, b, part);
            Add(to + a * endRadius, a, part);
            _indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            Triangle(from, from + a * startRadius, from + b * startRadius, -along, part);
            Triangle(to, to + a * endRadius, to + b * endRadius, along, part);
        }
    }

    // outward: roughly the direction of the normal; it decides about the order of the corners
    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, HutPart part)
    {
        Triangle(a, b, c, outward, part);
        Triangle(a, c, d, outward, part);
    }

    private void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, HutPart part)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).Normalized();
        if (Vector3.Dot(normal, outward) < 0) (b, c, normal) = (c, b, -normal);
        foreach (Vector3 p in new[] { a, b, c })
        {
            _indices.Add((uint)_vertices.Count);
            Add(p, normal, part, (a + b + c) / 3);
        }
    }

    // middle: of the triangle, it says whether the triangle is inside
    private void Add(Vector3 position, Vector3 normal, HutPart part, Vector3? middle = null) =>
        _vertices.Add(new Vertex(position, normal, new Vector2((float)part, SkyLight(position, (middle ?? position) + normal * 0.03f))));

    // In the room there is only a little light of the sky, more of it near the door
    private float SkyLight(Vector3 position, Vector3 inFront)
    {
        bool isInside = MathF.Abs(inFront.X) < _hut.HalfWidth && MathF.Abs(inFront.Z) < _hut.HalfLength && inFront.Y > 0
            && inFront.Y < _hut.RidgeHeight + 0.06f - (_hut.RidgeHeight - _hut.WallHeight) / (_hut.HalfWidth + T) * MathF.Abs(inFront.X);
        return isInside ? MathHelper.Lerp(0.06f, 0.30f, Math.Clamp(position.Z / _hut.HalfLength * 0.5f + 0.5f, 0, 1)) : 1;
    }
}
