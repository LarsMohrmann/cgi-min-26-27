using Landscape;
using OpenTK.Mathematics;

namespace Village;

// How a house looks inside; None = one cannot go in
internal enum Inside { None, Tavern, Inn, Church, Bakery }

// A hole in the wall of a house: a window or a door. X: along the wall, Half: half of its width, Arch: the height of its pointed part, below Top
internal readonly record struct Opening(Side Side, float X, float Half, float Bottom, float Top, bool IsDoor, float Arch = 0)
{
    public Vector3 Middle => Side.At(X, (Bottom + Top) / 2, -OpenHouse.TimberWall / 2);
    public float Area => 2 * Half * (Top - Bottom - Arch / 2);
}

// Two corners in the coordinates of the house, with the walls around. Rooms with the same number share the light of their windows and
// lamps: together they are one room that is not a simple box.
internal readonly record struct Room(Vector3 Low, Vector3 High, int Light)
{
    public bool Contains(Vector3 p) => p.X > Low.X && p.Y > Low.Y && p.Z > Low.Z && p.X < High.X && p.Y < High.Y && p.Z < High.Z;
}

// They go up along the x axis, from FootX to TopX. Above them the upper floor has a hole that reaches from TopX to HoleX.
internal sealed record Stairs(float FootX, float TopX, float HoleX, float LowZ, float HighZ, float UpperFloor)
{
    public float HeightAt(float x) => MathHelper.Lerp(OpenHouse.Floor, UpperFloor, Math.Clamp((x - FootX) / (TopX - FootX), 0, 1));
    public bool Contains(Vector2 p) => p.X > TopX && p.X < FootX && p.Y > LowZ && p.Y < HighZ;
    public bool IsHole(Vector2 p) => Contains(p) && p.X < HoleX;
}

// A house one can enter. Its walls have real holes. The glass in them has only one side: from outside one sees the panes, from inside
// back-face culling removes them, and one looks through the hole at the village.
internal sealed class OpenHouse
{
    public const float TimberWall = 0.3f, StoneWall = 0.7f;
    public const float Floor = 0.12f, ChurchFloor = 0.4f;       // above GroundHeight
    private const float Upstairs = 1.5f;                        // half way up the stairs

    public Building Building { get; }
    public float WallThickness => ThicknessOf(Building);
    public float GroundFloor => FloorOf(Building);
    public Room[] Rooms { get; }
    public Opening[] Openings { get; }
    public Door Entrance { get; }
    public List<Door> Doors { get; } = new();                   // with the entrance
    public Stairs? Stairs { get; init; }
    public List<(Vector2 Low, Vector2 High, float Height)> Steps { get; } = new();     // to an altar
    public List<Obstacle> UpstairsObstacles { get; } = new();
    public Matrix4 ToWorld { get; }
    public Matrix4 ToHouse { get; }

    public OpenHouse(Building building, IEnumerable<Opening> openings)
    {
        (Building, Rooms, Openings) = (building, RoomsOf(building), openings.ToArray());
        Vector2 p = building.WorldPosition;
        ToWorld = Matrix4.CreateRotationY(building.Radians) * Matrix4.CreateTranslation(p.X, Buildings.GroundHeight, p.Y);
        ToHouse = ToWorld.Inverted();
        Doors.Add(Entrance = new Door(building, Openings.Single(o => o.IsDoor), WallThickness, building.Inside == Inside.Church ? [-1, 1] : [-1]));
    }

    public static float ThicknessOf(Building building) => building.Kind == BuildingKind.Church ? StoneWall : TimberWall;
    public static float FloorOf(Building building) => building.Kind == BuildingKind.Church ? ChurchFloor : Floor;

    public static Room[] RoomsOf(Building building) => building.Inside switch
    {
        Inside.Tavern => Tavern.Rooms(building),
        Inside.Inn => Inn.Rooms(building),
        Inside.Church => Nave.Rooms(building),
        Inside.Bakery => Bakery.Rooms(building),
        _ => []
    };

    // Of the room or rooms with this number
    public int LightOf(Opening opening) => Rooms.First(room => room.Contains(opening.Middle)).Light;

    // World -> a box from -1 to 1 around these rooms: their lamps do not shine through the walls
    public Matrix4 LightBox(int light)
    {
        Room[] rooms = Rooms.Where(room => room.Light == light).ToArray();
        Vector3 low = rooms.Select(room => room.Low).Aggregate(Vector3.ComponentMin), high = rooms.Select(room => room.High).Aggregate(Vector3.ComponentMax);
        return ToHouse * Matrix4.CreateTranslation(-(low + high) / 2) * Matrix4.CreateScale(2 / (high.X - low.X), 2 / (high.Y - low.Y), 2 / (high.Z - low.Z));
    }

    public bool Contains(Vector3 world)
    {
        Vector3 p = Vector3.TransformPosition(world, ToHouse);
        return Rooms.Any(room => room.Contains(p));
    }

    private Vector2 Local(Vector2 world) => Obstacle.Turn(world - Building.WorldPosition, -Building.Radians);
    private bool IsInside(Vector2 p) => MathF.Abs(p.X) < Building.Size.X / 2 && MathF.Abs(p.Y) < Building.Size.Y / 2;

    // The highest floor somebody can step on whose feet are at this height: there can be two floors above each other
    public float? FloorAt(Vector2 world, float feet)
    {
        Vector2 p = Local(world);
        if (!IsInside(p)) return null;
        float reach = feet - Buildings.GroundHeight + Walker.HighestStep, floor = GroundFloor;
        foreach ((Vector2 low, Vector2 high, float height) in Steps)
            if (p.X > low.X && p.X < high.X && p.Y > low.Y && p.Y < high.Y && height <= reach) floor = MathF.Max(floor, height);
        if (Stairs is not null)
        {
            float step = Stairs.HeightAt(p.X);
            if (Stairs.Contains(p) && step <= reach) floor = step;
            if (!Stairs.IsHole(p) && Stairs.UpperFloor <= reach) floor = Stairs.UpperFloor;
        }
        return Buildings.GroundHeight + floor;
    }

    public bool IsUpstairs(Vector2 world, float feet) => Stairs is not null && feet > Buildings.GroundHeight + Upstairs && IsInside(Local(world));
}
