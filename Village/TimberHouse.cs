using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// One side of a floor. x = to the right, y = up from the ground, both along the wall
internal readonly record struct Side(Vector3 Middle, Vector3 Right, Vector3 Normal, float Length)
{
    public Vector3 At(float x, float y, float outside = 0) => Middle + Right * x + Vector3.UnitY * y + Normal * outside;
}

// Half-timbered houses, and the church out of stone. Everything here is in the coordinates of the building: x and z from its middle,
// y = 0 at the ground. Beams, windows and doors are real geometry, only the material comes from the trim sheet. They are larger than
// in reality: thin things disappear below brush strokes, or flicker.
internal sealed class TimberHouse
{
    private const float BeamWidth = 0.26f, BeamDepth = 0.07f;
    private const float BayWidth = 1.9f;                    // about this far from one post to the next
    private const float PlinthHeight = 0.45f;
    public const float Overhang = 0.22f;                   // every floor is a little larger than the one below
    private const float WindowWidth = 0.8f, WindowHeight = 1.05f, ShutterWidth = 0.36f;
    private const float LargeWindowWidth = 1.35f, LargeWindowHeight = 1.35f;       // of a house one can enter: there one looks out
    private const float DoorHeight = 2.15f;

    private readonly Building _building;
    private readonly Shapes _shapes = new();

    // Who is still awake? Inn and tavern are full, every fourth house is dark, and nobody lives in church, barns and sheds.
    private readonly Random _random;        // the same windows at every start
    private readonly float _awake;          // part of the windows with light
    private readonly List<Vector3> _lanterns = new();

    // Only for a house one can enter
    private readonly Room[] _rooms;
    private readonly Shapes _glass = new();
    private readonly List<Opening> _openings = new();

    private TimberHouse(Building building)
    {
        _building = building;
        _rooms = OpenHouse.RoomsOf(building);
        _random = new Random((int)(building.Position.X * 10) * 1000 + (int)(building.Position.Y * 10));
        bool isDark = building.Kind != BuildingKind.House || building.WallHeight < 3 || _random.NextSingle() < 0.25f;
        _awake = building.HasSign ? 0.75f : isDark ? 0 : 0.45f;
    }

    public static MeshData Create(Building building) => Create(building, out _);

    // The glass is a mesh of its own, because it must not cast a shadow: the sun shines through it
    public static (MeshData House, MeshData Glass, Opening[] Openings) CreateOpen(Building building, out List<Vector3> lanterns)
    {
        var house = new TimberHouse(building);
        if (building.Kind == BuildingKind.Church) house.BuildChurch();
        else house.BuildHouse();
        lanterns = house._lanterns;
        return (house._shapes.Finish(), house._glass.Finish(), house._openings.ToArray());
    }

    private static int Floors(Building building) => Math.Max((int)(building.WallHeight / 2.4f), 1);

    // lanterns: where their light is
    public static MeshData Create(Building building, out List<Vector3> lanterns)
    {
        var house = new TimberHouse(building);
        if (building.Kind == BuildingKind.Church) house.BuildChurch();
        else house.BuildHouse();
        lanterns = house._lanterns;
        return house._shapes.Finish();
    }

    public static Side[] Sides(Vector2 size) => new Vector3[] { new(0, 0, 1), new(0, 0, -1), new(1, 0, 0), new(-1, 0, 0) }.Select(normal =>
        new Side(normal * new Vector3(size.X / 2, 0, size.Y / 2), Vector3.Cross(Vector3.UnitY, normal), normal, normal.X == 0 ? size.X : size.Y)).ToArray();

    // The doors of all houses look towards the market square
    private bool IsFront(Side side) => IsFront(_building, side);

    public static bool IsFront(Building building, Side side)
    {
        Vector2 toMarket = Obstacle.Turn(Layout.MarketCenter - building.WorldPosition, -building.Radians);
        return Vector3.Dot(side.Normal, new(toMarket.X, 0, toMarket.Y)) >= Sides(building.Size).Max(other => Vector3.Dot(other.Normal, new(toMarket.X, 0, toMarket.Y))) - 0.01f;
    }

    private void BuildHouse()
    {
        Vector2 size = _building.Size;
        int floors = Floors(_building);
        if (_rooms.Length == 0) Block(Trim.Stone, size + new Vector2(0.1f), -Buildings.BelowGround, PlinthHeight);

        float bottom = PlinthHeight;
        for (int floor = 0; floor < floors; floor++)
        {
            float top = _building.WallHeight * (floor + 1) / floors;
            bool isStone = floor == 0 && _building.StoneGroundFloor;
            if (floor > 0) size += new Vector2(2 * Overhang);
            bool isHollow = _rooms.Any(room => room.Low.Y < (bottom + top) / 2 && room.High.Y > (bottom + top) / 2);
            if (!isHollow) Block(isStone ? Trim.Stone : Trim.Plaster, size, bottom, top);
            foreach (Side side in Sides(size))
            {
                Front(side, bottom, top, floor == 0 && IsFront(side), isStone);
                // the ends of the joists that carry the next floor
                if (floor + 1 < floors)
                    for (float x = -side.Length / 2 + 0.5f; x < side.Length / 2; x += 0.95f) Timber(side, new(x, top - 0.1f), new(x, top + 0.1f), 0.2f, Overhang + BeamDepth);
            }
            if (isHollow) Walls(isStone ? Trim.Stone : Trim.Plaster, size, OpenHouse.TimberWall, bottom, top);
            if (isHollow && floor == 0)
            {
                Walls(Trim.Stone, size + new Vector2(0.1f), OpenHouse.TimberWall + 0.05f, -Buildings.BelowGround, PlinthHeight);
                Block(Trim.Plank, size - new Vector2(2 * OpenHouse.TimberWall), -Buildings.BelowGround, OpenHouse.Floor);
            }
            bottom = top;
        }

        float height = MathF.Min(size.X, size.Y) * 0.5f;
        _shapes.GableRoof(size, bottom, height, 0.45f, _building.Roof, Trim.Plaster);
        foreach (Side side in Sides(size).Where(side => side.Length <= MathF.Min(size.X, size.Y) && (side.Normal.X != 0) == size.X > size.Y)) Gable(side, bottom, height);

        OnTheRoof(size, bottom, height);
        if (_building.HasSign) Sign(Sides(_building.Size).First(IsFront));
    }

    private void Block(Trim material, Vector2 size, float bottom, float top)
    {
        _shapes.Material = material;
        _shapes.Box(new(0, (bottom + top) / 2, 0), new(size.X, top - bottom, size.Y));
    }

    // Four walls with the openings that Front has found, instead of a block
    private void Walls(Trim material, Vector2 size, float thickness, float bottom, float top)
    {
        foreach (Side side in Sides(size))
        {
            void Piece(float left, float right, float low, float high)
            {
                if (right - left < 0.001f || high - low < 0.001f) return;
                Vector3 along = side.Right * (right - left), outside = side.Normal * thickness;
                _shapes.Material = material;
                _shapes.Box(side.At((left + right) / 2, (low + high) / 2, -thickness / 2), new(MathF.Abs(along.X + outside.X), high - low, MathF.Abs(along.Z + outside.Z)));
            }

            float end = side.Length / 2 - (side.Normal.X == 0 ? 0 : thickness), from = -end;      // no wall twice at the corners
            foreach (Opening opening in _openings.Where(o => o.Side.Normal == side.Normal && o.Top > bottom && o.Bottom < top).OrderBy(o => o.X))
            {
                float left = opening.X - opening.Half, right = opening.X + opening.Half;
                Piece(from, left, bottom, top);
                Piece(left, right, bottom, MathF.Min(top, opening.Bottom));
                Piece(left, right, MathF.Max(bottom, opening.Top), top);
                if (opening.Arch > 0 && top >= opening.Top) PointedCorners(opening, side, material, thickness);
                from = right;
            }
            Piece(from, end, bottom, top);
        }
    }

    // The hole is a rectangle: these two triangles make its upper end pointed
    private void PointedCorners(Opening opening, Side side, Trim material, float thickness)
    {
        foreach (float end in new[] { -1f, 1f })
        {
            float x = opening.X + end * opening.Half;
            Vector3 Low(float outside) => side.At(x, opening.Top - opening.Arch, outside);
            Vector3 High(float outside) => side.At(x, opening.Top, outside);
            Vector3 Tip(float outside) => side.At(opening.X, opening.Top, outside);
            _shapes.Material = material;
            _shapes.Quad(Tip(0), High(0), Low(0), Low(0), side.Normal);
            _shapes.Quad(Tip(-thickness), High(-thickness), Low(-thickness), Low(-thickness), -side.Normal);
            _shapes.Quad(Low(0), Low(-thickness), Tip(-thickness), Tip(0), -end * side.Right - Vector3.UnitY);
        }
    }

    private void Timber(Side side, Vector2 from, Vector2 to, float width = BeamWidth, float depth = BeamDepth)
    {
        _shapes.Material = Trim.Beam;
        _shapes.Beam(side.At(from.X, from.Y), side.At(to.X, to.Y), side.Normal, width, depth);
    }

    private static int Bays(Side side) => Math.Max((int)MathF.Round(side.Length / BayWidth), 2);

    // The door is in the middle, or next to it
    public static float DoorAt(Side side) => (Bays(side) / 2 + 0.5f) * side.Length / Bays(side) - side.Length / 2;

    // Between the bays
    public static IEnumerable<float> PostsAt(Side side) => Enumerable.Range(1, Bays(side) - 1).Select(i => i * side.Length / Bays(side) - side.Length / 2);

    // One floor of a wall: posts, and between them windows, braces and perhaps a door
    private void Front(Side side, float bottom, float top, bool hasDoor, bool isStone)
    {
        int bays = Bays(side);
        bool isLarge = _rooms.Length > 0;
        float bay = side.Length / bays, sill = bottom + (!isLarge ? 0.95f : bottom < 1 ? 0.55f : 0.85f);
        float lintel = MathF.Min(sill + (isLarge ? LargeWindowHeight : WindowHeight), top - 0.35f);
        int door = hasDoor ? bays / 2 : -1;
        for (int i = 0; i < bays; i++)
        {
            float left = -side.Length / 2 + i * bay, right = left + bay, middle = left + bay / 2;
            bool isCorner = i == 0 || i == bays - 1;
            if (i == door)
            {
                Door(side, middle);
                if (_awake > 0) Lantern(side, middle + 1);
                if (_building.HasSign || _building.HasTurret) Lantern(side, middle - 1);
            }
            else
            {
                // in the middle of the wall every second bay has a window
                if (!isCorner && (i - door) % 2 == 0 || bays == 3 && i == 1) Window(side, middle, sill, lintel, isLarge);
                if (isStone) continue;
                Timber(side, new(left, sill - 0.1f), new(right, sill - 0.1f), 0.2f);
                // against the wind: from the foot of the inner post to the top of the corner post
                if (isCorner) Timber(side, new(i == 0 ? right : left, bottom), new(i == 0 ? left : right, top - 0.2f), 0.22f, BeamDepth - 0.015f);
                Timber(side, new(left, bottom + 0.1f), new(right, bottom + 0.1f));
            }
            if (isStone) continue;
            if (!isCorner || i == door) Timber(side, new(left, MathF.Max(lintel, i == door ? DoorHeight : 0) + 0.1f), new(right, MathF.Max(lintel, i == door ? DoorHeight : 0) + 0.1f), 0.2f);
            if (i > 0) Timber(side, new(left, bottom), new(left, top), depth: BeamDepth + 0.01f);
        }
        if (isStone) return;
        foreach (float end in new[] { -1f, 1f }) Timber(side, new(end * (side.Length - BeamWidth) / 2, bottom), new(end * (side.Length - BeamWidth) / 2, top), BeamWidth + 0.04f, BeamDepth + 0.01f);
        Timber(side, new(-side.Length / 2, top - 0.13f), new(side.Length / 2, top - 0.13f), depth: BeamDepth + 0.02f);
    }

    // If there is a room behind the glass, the wall has a hole. A large window has no shutters, there is no space for them
    private void Window(Side side, float x, float bottom, float top, bool isLarge = false)
    {
        const float frame = 0.1f;
        float half = (isLarge ? LargeWindowWidth : WindowWidth) / 2;
        bool isOpen = isLarge && _rooms.Any(room => room.Contains(side.At(x, (bottom + top) / 2, -OpenHouse.TimberWall / 2)));
        Shapes glass = isOpen ? _glass : _shapes;
        glass.Material = Trim.Glass;
        glass.WindowLight = _random.NextSingle() < _awake ? _random.Next(1, 9) : 0;
        glass.Quad(side.At(x - half, bottom, 0.02f), side.At(x + half, bottom, 0.02f), side.At(x + half, top, 0.02f), side.At(x - half, top, 0.02f), side.Normal);
        if (isOpen)
        {
            _openings.Add(new(side, x, half - frame / 2, bottom + frame / 2, top - frame / 2, false));
            // the frame in the middle as one sees it from inside
            _shapes.Material = Trim.Beam;
            _shapes.Beam(side.At(x, bottom), side.At(x, top), -side.Normal, 0.08f, 0.06f);
        }
        foreach (float at in new[] { x - half, x, x + half }) Timber(side, new(at, bottom), new(at, top), frame, 0.09f);
        foreach (float at in new[] { bottom, top }) Timber(side, new(x - half - 0.05f, at), new(x + half + 0.05f, at), frame, 0.1f);
        if (isLarge) return;
        // the open shutters
        _shapes.Material = Trim.Plank;
        foreach (float at in new[] { -1f, 1f })
        {
            float shutter = x + at * (half + ShutterWidth / 2 + 0.04f);
            _shapes.Beam(side.At(shutter, bottom), side.At(shutter, top), side.Normal, ShutterWidth, 0.1f);
        }
    }

    // In a house one can enter only its frame, the door itself can move (see DoorLeaf)
    private void Door(Side side, float x)
    {
        const float half = 0.62f;
        bool isOpen = _rooms.Length > 0;
        _shapes.Material = Trim.Plank;
        if (isOpen) _openings.Add(new(side, x, half - 0.1f, OpenHouse.Floor, DoorHeight - 0.11f, true));
        else _shapes.Beam(side.At(x, 0), side.At(x, DoorHeight), side.Normal, 2 * half, 0.09f);
        foreach (float at in new[] { x - half, x + half }) Timber(side, new(at, 0), new(at, DoorHeight), 0.2f, 0.14f);
        Timber(side, new(x - half - 0.1f, DoorHeight), new(x + half + 0.1f, DoorHeight), 0.22f, 0.15f);
        if (!isOpen) foreach (float y in new[] { 0.45f, 1.6f }) Timber(side, new(x - half, y), new(x + half, y), 0.12f, 0.11f);
    }

    // The part of a door that turns around its hinge at (0, 0, 0)
    public static MeshData DoorLeaf(Door door, int leaf)
    {
        const float thickness = 0.08f;
        var shapes = new Shapes { Material = Trim.Plank };
        Vector2 size = door.Size;
        float end = -door.Ends[leaf], near = end * 0.01f, far = end * (size.X - 0.01f), low = size.Y - door.Arch - 0.03f, high = size.Y - 0.03f;
        // the planks are upright
        foreach (float z in new[] { 0, thickness }) shapes.Quad(new(near, 0, z), new(near, low, z), new(far, high, z), new(far, 0, z), new(0, 0, z - thickness / 2));
        shapes.Quad(new(far, 0, 0), new(far, high, 0), new(far, high, thickness), new(far, 0, thickness), new(end, 0, 0));
        shapes.Quad(new(near, 0, 0), new(near, low, 0), new(near, low, thickness), new(near, 0, thickness), new(-end, 0, 0));
        shapes.Quad(new(near, low, 0), new(far, high, 0), new(far, high, thickness), new(near, low, thickness), Vector3.UnitY);
        shapes.Material = Trim.Beam;
        foreach (float y in new[] { 0.35f, 1.5f }) shapes.Box(new(end * size.X / 2, y, thickness / 2), new(size.X - 0.06f, 0.13f, thickness + 0.05f));
        shapes.Box(new(end * (size.X - 0.14f), 0.95f, thickness / 2), new(0.06f, 0.2f, thickness + 0.14f));       // the handle
        return shapes.Finish();
    }

    // On an arm next to the door, higher than a head
    private void Lantern(Side side, float x)
    {
        const float height = 2.24f, outside = 0.5f;
        Timber(side, new(x, height + 0.36f), new(x, height + 0.46f), 0.1f, outside + 0.12f);
        Things.Lantern(_shapes, side.At(x, height, outside));
        _lanterns.Add(side.At(x, height, outside));
    }

    // The triangle below the roof
    private void Gable(Side side, float bottom, float height)
    {
        float half = side.Length / 2;
        float HeightAt(float x) => bottom + height * (1 - MathF.Abs(x) / half) - 0.12f;
        foreach (float end in new[] { -1f, 1f }) Timber(side, new(end * half, bottom - 0.05f), new(0, bottom + height - 0.05f), depth: BeamDepth + 0.01f);
        int posts = (int)(half / BayWidth);
        for (int i = -posts; i <= posts; i++)
            if (HeightAt(i * BayWidth) - bottom > 0.5f) Timber(side, new(i * BayWidth, bottom), new(i * BayWidth, HeightAt(i * BayWidth)));
        for (float y = 1.9f; y < height - 0.8f; y += 1.9f)
        {
            float wide = half * (1 - y / height);
            Timber(side, new(-wide, bottom + y), new(wide, bottom + y), depth: BeamDepth + 0.02f);
        }
        if (height > 4) foreach (float x in new[] { -0.5f, 0.5f }) Window(side, x * BayWidth, bottom + 0.5f, bottom + 1.5f);
    }

    // Chimney, windows in the roof, and a small tower for the town hall
    private void OnTheRoof(Vector2 size, float bottom, float height)
    {
        bool alongX = size.X > size.Y;
        float length = MathF.Max(size.X, size.Y), half = MathF.Min(size.X, size.Y) / 2;
        // now z goes along the ridge and x across
        Matrix4 turn = alongX ? Matrix4.CreateRotationY(MathF.PI / 2) : Matrix4.Identity;
        _shapes.Place = turn;
        if (length > 9)
        {
            _shapes.Material = Trim.Stone;
            _shapes.Box(new(half * 0.25f, bottom + height * 0.95f, length * 0.27f), new(0.9f, height * 0.4f + 1.6f, 0.9f));
        }
        if (length > 14 && _building.Roof == Trim.Tiles)
            foreach (float side in new[] { 0, MathF.PI })
                for (float z = -length / 2 + 3.5f; z <= length / 2 - 3.4f; z += (length - 7) / MathF.Max(MathF.Floor((length - 7) / 4.2f), 1))
                {
                    // its front stands on the roof, a third of the way up; behind it runs into the roof
                    var window = new Vector2(1.7f, 2.6f);
                    _shapes.Place = Matrix4.CreateRotationY(MathF.PI / 2) * Matrix4.CreateTranslation(half * 0.62f - window.Y / 2, bottom + height * 0.38f, z) * Matrix4.CreateRotationY(side) * turn;
                    Block(Trim.Plaster, window, -0.6f, 1.45f);
                    Side front = Sides(window)[0];
                    Window(front, 0, 0.3f, 1.25f);
                    foreach (float x in new[] { -0.76f, 0.76f }) Timber(front, new(x, -0.4f), new(x, 1.45f), 0.18f);
                    _shapes.GableRoof(window, 1.45f, 0.85f, 0.22f, Trim.Tiles, Trim.Plaster);
                }
        _shapes.Place = Matrix4.CreateTranslation(0, bottom + height, 0);
        if (_building.HasTurret)
        {
            var tower = new Vector2(2.2f);
            Block(Trim.Plank, tower, -1.2f, 2.2f);
            foreach (Side side in Sides(tower))
            {
                foreach (float x in new[] { -1f, 0, 1f }) Timber(side, new(x, -1), new(x, 2.2f), 0.2f);
                Timber(side, new(-1.1f, 1), new(1.1f, 1), 0.2f);
            }
            _shapes.Material = Trim.Tiles;
            _shapes.PointedRoof(tower, 2.2f, 3.4f, 0.3f);
        }
        _shapes.Place = Matrix4.Identity;
    }

    // A board on a beam next to the door: here one can get in
    private void Sign(Side side)
    {
        float x = DoorAt(side) + 2.1f, y = 2.9f;
        Timber(side, new(x, y), new(x, y + 0.14f), 0.14f, 1.35f);
        _shapes.Material = Trim.Plank;
        _shapes.Beam(side.At(x - 0.04f, y - 0.42f, 0.8f), side.At(x + 0.04f, y - 0.42f, 0.8f), side.Normal, 0.8f, 0.45f);
    }

    // ---- church ----

    public static readonly Building Church = Layout.Buildings.Single(b => b.Kind == BuildingKind.Church);

    // The side entrance is in the western long wall, in the bay between two buttresses where the plan has its small rectangle
    public const float SideDoorAt = 0.25f;          // of the length of the wall, measured from its middle
    private const float StepHeight = 0.2f, PortalStepHeight = 0.18f;

    // Two steps, the lower one first: center and size in the coordinates of the church. One can walk on them (Buildings.FloorAt).
    public static readonly (Vector3 Center, Vector3 Size)[] SideSteps = new[] { (Out: 2.2f, Wide: 3.5f), (Out: 1.3f, Wide: 2.7f) }.Select((step, i) =>
    {
        float top = (i + 1) * StepHeight, bottom = -0.6f;
        return (new Vector3(-(Church.Size.X + step.Out) / 2, (top + bottom) / 2, SideDoorAt * Church.Size.Y), new Vector3(step.Out, top - bottom, step.Wide));
    }).ToArray();

    // Three steps in front of the main portal, the lower one first. The uppermost one is deep: there the boy sits at its edge
    public static readonly (Vector3 Center, Vector3 Size)[] PortalSteps = new[] { (Out: 1.7f, Wide: 4.6f), (Out: 1.45f, Wide: 4.1f), (Out: 1.2f, Wide: 3.6f) }.Select((step, i) =>
    {
        float top = (i + 1) * PortalStepHeight, bottom = -0.6f;
        return (new Vector3(0, (top + bottom) / 2, (Church.Size.Y + step.Out) / 2), new Vector3(step.Wide, top - bottom, step.Out));
    }).ToArray();

    private void BuildChurch()
    {
        Vector2 size = _building.Size;
        float wall = _building.WallHeight;
        foreach (Side side in Sides(size))
        {
            int bays = Math.Max((int)MathF.Round(side.Length / 4.6f), 1);
            float bay = side.Length / bays;
            for (int i = 0; i < bays; i++)
            {
                float x = -side.Length / 2 + (i + 0.5f) * bay;
                if (IsFront(side) && i == bays / 2) PointedWindow(side, x, 0, 2.9f, 2.6f, Trim.Plank);
                else if (side.Normal.X < 0 && MathF.Abs(x - SideDoorAt * side.Length) < 0.1f) PointedWindow(side, x, 2 * StepHeight, 2.5f, 1.7f, Trim.Plank);
                else if (IsAtTower(side.At(x, 0))) continue;
                else PointedWindow(side, x, 2.6f, wall - 2.6f, 1.3f, Trim.Glass);
            }
        }
        // white inside
        const float plaster = 0.06f;
        Walls(Trim.Stone, size, OpenHouse.StoneWall - plaster, -Buildings.BelowGround, wall);
        Walls(Trim.Plaster, size - new Vector2(2 * (OpenHouse.StoneWall - plaster)), plaster, 0, wall);
        Walls(Trim.Stone, size + new Vector2(0.3f), 0.15f, -Buildings.BelowGround, 0.7f);
        Block(Trim.Stone, size - new Vector2(2 * OpenHouse.StoneWall), -Buildings.BelowGround, OpenHouse.ChurchFloor);

        foreach ((Vector3 center, Vector3 buttress) in Buttresses(_building))
        {
            _shapes.Material = Trim.Stone;
            _shapes.Box(center, buttress);
        }
        _shapes.Material = Trim.Stone;
        foreach ((Vector3 center, Vector3 step) in SideSteps.Concat(PortalSteps)) _shapes.Box(center, step);
        float height = MathF.Min(size.X, size.Y) * 0.6f;
        _shapes.GableRoof(size, wall, height, 0.4f, _building.Roof, Trim.Stone);
    }

    // There the tower covers the wall
    private bool IsAtTower(Vector3 p)
    {
        Vector2 local = Obstacle.Turn(Layout.ChurchTower.WorldPosition - _building.WorldPosition, -_building.Radians);
        return MathF.Abs(p.X - local.X) < Layout.ChurchTower.Size.X / 2 && MathF.Abs(p.Z - local.Y) < Layout.ChurchTower.Size.Y / 2;
    }

    // Pillars against the long walls, between the windows
    public static IEnumerable<(Vector3 Center, Vector3 Size)> Buttresses(Building church)
    {
        const float depth = 0.7f;
        int bays = (int)MathF.Round(church.Size.Y / 4.6f);
        foreach (float side in new[] { -1f, 1f })
            for (int i = 1; i < bays; i++)
                yield return (new(side * (church.Size.X + depth) / 2, church.WallHeight * 0.4f - 1, (i / (float)bays - 0.5f) * church.Size.Y), new(depth, church.WallHeight * 0.8f + 2, 0.9f));
    }

    // In a church one can enter, windows and side entrance are holes in the wall. Those behind the altar have colored panes: from there
    // one does not look out.
    private void PointedWindow(Side side, float x, float bottom, float top, float width, Trim filling)
    {
        float half = width / 2;
        bool isGlass = filling == Trim.Glass, isOpen = _rooms.Length > 0 && (isGlass || !IsFront(side)), isDoor = isOpen && !isGlass;
        void Pane(Shapes shapes, int light, float outside, Vector3 normal)
        {
            (shapes.Material, shapes.WindowLight) = (filling, light);
            shapes.Quad(side.At(x - half, bottom, outside), side.At(x + half, bottom, outside), side.At(x + half, top, outside), side.At(x - half, top, outside), normal);
            shapes.Quad(side.At(x - half, top, outside), side.At(x + half, top, outside), side.At(x, top + width, outside), side.At(x, top + width, outside), normal);
        }
        if (isOpen)
        {
            float hole = half - 0.1f;
            _openings.Add(new(side, x, hole, isDoor ? bottom : bottom + 0.1f, top + 2 * hole, isDoor, 2 * hole));
            if (!isDoor)
            {
                _shapes.Material = Trim.Stone;
                _shapes.Beam(side.At(x, bottom), side.At(x, top + width), -side.Normal, 0.12f, 0.08f);
            }
        }
        // the candles always burn
        if (!isDoor) Pane(isOpen ? _glass : _shapes, isOpen ? 3 : 0, 0.02f, side.Normal);
        if (isOpen && isGlass && side.Normal.Z < 0) Pane(_glass, Shapes.StainedGlass, -0.2f, -side.Normal);
        Vector2 left = new(x - half, bottom), right = new(x + half, bottom), leftTop = new(x - half, top), rightTop = new(x + half, top), tip = new(x, top + width);
        _shapes.Material = Trim.Stone;
        (Vector2, Vector2)[] frame = [(left, leftTop), (right, rightTop), (leftTop, tip), (rightTop, tip), (left, right), (new(x, bottom), tip)];
        foreach ((Vector2 from, Vector2 to) in isDoor ? frame[..4] : frame)
            _shapes.Beam(side.At(from.X, from.Y), side.At(to.X, to.Y), side.Normal, from.X == x ? 0.14f : 0.3f, 0.14f);
    }

    public static MeshData CreateTower(Building building)
    {
        var tower = new TimberHouse(building);
        float wall = building.WallHeight;
        tower.Block(Trim.Stone, building.Size, -Buildings.BelowGround, wall);
        foreach (float y in new[] { 0.7f, wall * 0.45f, wall - 5 }) tower.Block(Trim.Stone, building.Size + new Vector2(0.3f), y - 0.3f, y);
        // openings for the sound of the bell
        foreach (Side side in Sides(building.Size)) tower.PointedWindow(side, 0, wall - 4, wall - 2.2f, 1.5f, Trim.Plank);
        tower._shapes.Material = Trim.Tiles;
        tower._shapes.PointedRoof(building.Size, wall, 8, 0.35f);
        return tower._shapes.Finish();
    }
}
