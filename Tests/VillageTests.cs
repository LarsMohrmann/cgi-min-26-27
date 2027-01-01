using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;
using Village;
using Buildings = Village.Buildings;
using Part = Village.Part;
using Terrain = Village.Terrain;
using Walker = Village.Walker;

namespace Tests;

public class VillageTests
{
    private const float Frame = 1 / 60f;
    private static readonly (Terrain Terrain, List<Obstacle> Obstacles) Village = Create();

    private static (Terrain, List<Obstacle>) Create()
    {
        var terrain = new Terrain(new River());
        return (terrain, [.. new Buildings(terrain).Obstacles, .. new Forest(terrain).Obstacles()]);
    }

    private static Walker At(Vector2 plan, (Terrain Terrain, List<Obstacle> Obstacles)? village = null)
    {
        (Terrain terrain, List<Obstacle> obstacles) = village ?? Village;
        var walker = new Walker(terrain, new ObstacleGrid(obstacles));
        walker.Place(Layout.ToWorld(plan), -Vector3.UnitZ);
        return walker;
    }

    // Walks straight to the place; returns the seconds it took
    private static float WalkTo(Walker walker, Vector2 plan, float maxSeconds = 60)
    {
        Vector2 target = Layout.ToWorld(plan);
        float time = 0;
        for (; time < maxSeconds && (target - walker.Position).Length > 0.3f; time += Frame)
        {
            Vector2 d = target - walker.Position;
            walker.Look(MathF.Atan2(d.X, -d.Y) - walker.Yaw, 0);
            walker.Walk(0, 1, false, Frame);
        }
        return time;
    }

    [Fact]
    public void TheRiverIsBetween50And60MetersWide()
    {
        var river = new River();
        for (int i = 0; i < river.North.Count; i++)
        {
            Assert.InRange(river.South.Min(p => (p - river.North[i]).Length), 48, 60);
            // the cross sections never cross each other
            if (i > 0) Assert.True(Vector2.Dot(river.South[i] - river.South[i - 1], river.North[i] - river.North[i - 1]) > 0, $"section {i} at {river.North[i]}");
        }
    }

    // from the jetty through the gate to the places of the keys 2 to 6
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryPlaceCanBeReachedFromTheJetty(int place)
    {
        Walker walker = At(Layout.Places[0].Position);
        Assert.Equal(Layout.JettyHeight + Walker.EyeHeight, walker.Eye.Y, 0.01f);
        Vector2[] way = place == 5 ? [new(57.2f, 31), new(54, 21), new(8, -6), new(-6.5f, -25), new(-18.5f, -38.9f)] : [new(57.2f, 31), new(54, 21)];
        foreach (Vector2 target in way.Append(Layout.Places[place].Position))
        {
            WalkTo(walker, target);
            Assert.True((walker.Position - Layout.ToWorld(target)).Length < 0.5f, $"stopped at {Layout.ToPlan(walker.Position)}, wanted {target}");
        }
    }

    // With a closed gate nobody gets from the river into the village
    [Fact]
    public void OnlyTheGateLeadsThroughTheWall()
    {
        Vector2 left = Layout.GateToWorld(Layout.Walls[0][^1]), right = Layout.GateToWorld(Layout.Walls[1][0]);
        var gate = new Obstacle((left + right) / 2, 0.3f, new((right - left).Length / 2, 0), MathF.Atan2(left.Y - right.Y, right.X - left.X));
        Assert.True(CanReach(Layout.Places[0].Position, Layout.Places[1].Position, []));
        Assert.False(CanReach(Layout.Places[0].Position, Layout.Places[1].Position, [gate]));
    }

    // Tries all places in steps of 0.4 meters, starting at 'from'
    private static bool CanReach(Vector2 from, Vector2 to, Obstacle[] more)
    {
        Walker walker = At(from, (Village.Terrain, [.. Village.Obstacles, .. more]));
        (from, to) = (Layout.ToWorld(from), Layout.ToWorld(to));
        var seen = new HashSet<Vector2i> { Vector2i.Zero };
        var next = new Queue<Vector2i>(seen);
        while (next.TryDequeue(out Vector2i cell))
        {
            if ((from + (Vector2)cell * 0.4f - to).Length < 1) return true;
            foreach (Vector2i side in new Vector2i[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
                if (walker.IsFree(from + (Vector2)(cell + side) * 0.4f) && seen.Add(cell + side)) next.Enqueue(cell + side);
        }
        return false;
    }

    // A few steps before the border of the plan, then on along the way
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TheWaysOutOfTheVillageEndWithAThought(int exit)
    {
        Vector2 end = Layout.Exits[exit];
        Vector2[] line = Layout.Ways[exit];
        int outside = Array.FindIndex(line, p => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y)) < Layout.HalfSize);
        Walker walker = At(line[outside + 1]);
        WalkTo(walker, line[outside], 20);
        Assert.Null(walker.Exit);
        WalkTo(walker, line[outside - 1], 4);
        Assert.Equal(exit, walker.Exit);
        Assert.True((walker.Position - Layout.ToWorld(end)).Length < 6, $"stopped at {walker.Position}, the exit is at {end}");
    }

    [Fact]
    public void WaterWallsAndHousesStop()
    {
        Walker walker = At(Layout.Places[0].Position);
        WalkTo(walker, new Vector2(58, 80), 5);
        Assert.True(Layout.ToPlan(walker.Position).Y < 50.5f, $"in the river at {walker.Position}");
        List<OpenHouse> houses = new Buildings(Village.Terrain).Houses;
        foreach (Building building in Layout.Buildings.Where(b => b.Kind != BuildingKind.OpenBarn))
        {
            // all doors are closed
            walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), houses);
            walker.Place(Layout.ToWorld(building.Position + new Vector2(20, 12)), -Vector3.UnitZ);
            WalkTo(walker, building.Position, 15);
            Vector2 local = Obstacle.Turn(walker.Position - building.WorldPosition, -building.Radians);
            // one can go below the roof of a stall, but not through its table
            Vector2 size = building.Kind == BuildingKind.Stall ? building.Size - new Vector2(0.6f, 1.6f) : building.Size;
            Assert.True(MathF.Abs(local.X) > size.X / 2 || MathF.Abs(local.Y) > size.Y / 2, $"inside of {building.Name}");
        }
    }

    // Everybody can walk below oaks and lindens, and no tree is too heavy for the graphics card
    [Fact]
    public void TreesHaveNoLeavesAtTheHeightOfTheEyes()
    {
        for (int i = 0; i < Layout.Trees.Length; i++)
        {
            Tree tree = Layout.Trees[i];
            MeshData mesh = TreeShape.Create(tree.Species, i);
            Assert.Equal(1, mesh.Bounds.Max.Y, 0.001f);
            Assert.InRange(mesh.Indices.Length / 3, 5000, 150000);
            if (tree.Species == Species.Oak || tree.Species == Species.Linden)
                Assert.True(mesh.Vertices.Where(v => v.TexCoord.X >= 1).Min(v => v.Position.Y) * tree.Height > Walker.EyeHeight + 0.2f, $"tree {i}");
        }
    }

    // Level of detail: far away a tree is much simpler, but it still has about the same size
    [Fact]
    public void FarTreesAreSimplerButNotSmaller()
    {
        foreach ((Species species, int seed) in Forest.Shapes)
        {
            MeshData near = TreeShape.Create(species, seed), middle = TreeShape.Create(species, seed, Detail.Middle), far = TreeShape.Create(species, seed, Detail.Far);
            Assert.True(near.Indices.Length > 2 * middle.Indices.Length && middle.Indices.Length > 2 * far.Indices.Length);
            Assert.InRange(far.Indices.Length / 3, 50, 700);
            Assert.InRange(far.Bounds.Size.X / near.Bounds.Size.X, 0.7f, 1.3f);
            Assert.InRange(far.Bounds.Size.Z / near.Bounds.Size.Z, 0.7f, 1.3f);
        }
    }

    // The market square rises a little to its middle, but nobody notices it as a hill
    [Fact]
    public void TheMarketSquareIsSlightlyCurved()
    {
        float middle = Village.Terrain.Height(Layout.ToWorld(Layout.MarketCenter));
        float border = Layout.MarketSquare.Average(p => Village.Terrain.Height(Layout.ToWorld(p)));
        Assert.InRange(middle - border, 0.3f, 0.9f);
    }

    // The stripes of the trim sheet lie below each other without gaps, and no triangle reaches into another stripe
    [Fact]
    public void EveryTriangleOfAHouseStaysInOneStripeOfTheTrimSheet()
    {
        Trim[] stripes = [Trim.Plaster, Trim.Stone, Trim.Tiles, Trim.Thatch, Trim.Beam, Trim.Plank, Trim.Glass];
        int top = 0;
        foreach (Trim stripe in stripes)
        {
            Assert.Equal(top, stripe.Top);
            top += stripe.Height;
        }
        Assert.Equal(1024, top);

        foreach (Building building in Layout.Buildings.Where(b => b.Kind is BuildingKind.House or BuildingKind.Church))
        {
            MeshData mesh = TimberHouse.Create(building);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                float[] pixels = [.. mesh.Indices.Skip(i).Take(3).Select(index => (1 - mesh.Vertices[index].TexCoord.Y) * 1024)];
                Assert.Contains(stripes, stripe => pixels.All(y => y > stripe.Top && y < stripe.Top + stripe.Height));
            }
        }
    }

    [Fact]
    public void OnlySomeWindowsHaveLight()
    {
        // glass is the lowest stripe of the trim sheet; a window with light has its texture moved by whole widths
        static bool[] Lights(Building building)
        {
            MeshData mesh = TimberHouse.Create(building);
            return mesh.Vertices.Where(v => v.TexCoord.Y is > 0 and < 0.0625f).Select(v => v.TexCoord.X > 0.75f).ToArray();
        }
        Building inn = Layout.Buildings.Single(b => b.Name == "Inn"), church = Layout.Buildings.Single(b => b.Name == "Church");
        Assert.Contains(true, Lights(inn));
        Assert.Contains(false, Lights(inn));
        Assert.Equal(Lights(inn), Lights(inn));             // the same at every start
        Assert.DoesNotContain(true, Lights(church));
        // in the whole village there are dark houses and houses with light
        bool[] houses = Layout.Buildings.Where(b => b.Kind == BuildingKind.House).Select(b => Lights(b).Contains(true)).ToArray();
        Assert.Contains(true, houses);
        Assert.Contains(false, houses);
    }

    // The river pushes the lowest boards of the wheel, so they move as it flows: from east to west
    [Fact]
    public void TheMillWheelTurnsWithTheRiver()
    {
        Vector3 lowest = new(0, -MillWheel.Radius, 0), later = Vector3.Transform(lowest, Quaternion.FromAxisAngle(Vector3.UnitZ, MillWheel.Angle(0.1f)));
        Assert.True(later.X * Layout.FlowSpeed < 0);
        Vector3 position = MillWheel.Position;
        Assert.InRange(position.Y - MillWheel.Radius, -1, -0.3f);       // in the water, but only a little
        Assert.True(Village.Terrain.Height(position.Xz) < 0.3f);
    }

    // Up both steps to the side entrance of the church. There the closed door stops; the open one leads to the altar
    [Fact]
    public void TheAltarOfTheChurchCanBeReached()
    {
        OpenHouse church = HouseOf(Inside.Church);
        var walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), [church]);
        float half = church.Building.Size.X / 2, door = TimberHouse.SideDoorAt * church.Building.Size.Y;
        walker.Place(Vector3.TransformPosition(new(-half - 4, 0, door), church.ToWorld).Xz, Vector3.UnitX);
        float start = walker.Eye.Y;
        WalkIn(church, walker, (-5.5f, door));
        Assert.Equal(OpenHouse.ChurchFloor + Walker.EyeHeight, Local(church, walker).Y, 0.02f);
        Assert.InRange(walker.Eye.Y - start, 0.2f, 0.5f);
        Assert.InRange(-half - Local(church, walker).X, 0.2f, 0.5f);

        Assert.Equal(2, church.Entrance.Hinges.Length);
        Open(church.Entrance, walker);
        WalkIn(church, walker, (-5.5f, door), (0, door), (0, -5), (0, -9.5f), (0, -14));
        // on the third step, in front of the altar
        Vector3 p = Local(church, walker);
        Assert.True(MathF.Abs(p.X) < 0.3f && p.Z is > -11.6f and < -10.9f, $"at {p}");
        Assert.Equal(OpenHouse.ChurchFloor + 0.45f + Walker.EyeHeight, p.Y, 0.02f);

        foreach ((float, float) place in new[] { (0f, -5f), (0, door), (0, 20), (0, door), (20, door), (0, door), (-5.5f, door) })
        {
            WalkIn(church, walker, place);
            Assert.True(church.Contains(walker.Eye), $"left the church at {Local(church, walker)}");
        }
        WalkIn(church, walker, (-half - 4, door));
        Assert.Equal(start, walker.Eye.Y, 0.02f);
    }

    // From the way into the meadow of the farm: only through the gate at its back
    [Fact]
    public void TheMeadowIsEnteredFromBehind()
    {
        Vector2 way = new(-47, -67), meadow = new(-24, -73);
        Vector2 left = Layout.ToWorld(Layout.Fences[0][^1]), right = Layout.ToWorld(Layout.Fences[1][0]);
        var closed = new Obstacle((left + right) / 2, 0.1f, new((right - left).Length / 2, 0), MathF.Atan2(left.Y - right.Y, right.X - left.X));
        Assert.True(CanReach(way, meadow, []));
        Assert.False(CanReach(way, meadow, [closed]));
    }

    // One can walk from the gate of the graveyard along the path to the large cross
    [Fact]
    public void TheGraveyardHasRoomForTheWholeVillage()
    {
        Assert.InRange(new Buildings(Village.Terrain).Graveyard.Graves, 35, 90);
        Walker walker = At(new(-30.5f, -11.5f));
        WalkTo(walker, new(-37, -20), 10);
        WalkTo(walker, new(-58.5f, -44.5f), 30);
        Assert.True((walker.Position - Layout.ToWorld(new Vector2(-58.5f, -44.5f))).Length < 2, $"stopped at {Layout.ToPlan(walker.Position)}");
    }

    [Fact]
    public void GoodsAreOnlyThereByDay()
    {
        List<Part> parts = new Buildings(Village.Terrain).Parts;
        int Triangles(TimeOfDay time) => parts.Where(p => p.Goods > 0 && p.Goods <= VillageMoods.Goods[(int)time]).Sum(p => p.Mesh.Indices.Length / 3);
        Assert.Equal(0, Triangles(TimeOfDay.Night));
        Assert.InRange(Triangles(TimeOfDay.Evening), 1, Triangles(TimeOfDay.Day) / 3);
    }

    private static OpenHouse HouseOf(Inside inside) => new Buildings(Village.Terrain).Houses.Single(house => house.Building.Inside == inside);

    // Walks to places in the coordinates of the house
    private static void WalkIn(OpenHouse house, Walker walker, params (float X, float Z)[] places)
    {
        foreach ((float x, float z) in places) WalkTo(walker, Layout.ToPlan(Vector3.TransformPosition(new(x, 0, z), house.ToWorld).Xz), 8);
    }

    private static void Open(Door door, Walker walker)
    {
        door.Toggle(walker.Position);
        for (int i = 0; i < 90; i++) door.Update(Frame);
        Assert.True(door.IsOpen);
    }

    private static Vector3 Local(OpenHouse house, Walker walker) => Vector3.TransformPosition(walker.Eye, house.ToHouse);

    // A closed door stops, an open one does not. Inside one can walk around, but not through the walls
    [Fact]
    public void TheTavernCanBeEntered()
    {
        OpenHouse house = HouseOf(Inside.Tavern);
        float door = house.Openings.Single(o => o.IsDoor).X, front = house.Building.Size.Y / 2;
        var walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), [house]);
        walker.Place(Vector3.TransformPosition(new(door, 0, front + 3), house.ToWorld).Xz, -Vector3.UnitZ);
        WalkIn(house, walker, (door, 0));
        Assert.False(house.Contains(walker.Eye));

        Open(house.Entrance, walker);
        WalkIn(house, walker, (door, 0));
        Assert.True(house.Contains(walker.Eye), $"stopped at {Local(house, walker)}");
        Assert.Equal(OpenHouse.Floor + Walker.EyeHeight, Local(house, walker).Y, 0.02f);
        foreach ((float, float) place in new[] { (12f, 0f), (-12, 0), (0, -12) })
        {
            WalkIn(house, walker, place);
            Assert.True(house.Contains(walker.Eye), $"left the room at {Local(house, walker)}");
        }
    }

    // In through the door, up the stairs, along the corridor into the guest room, and all the way back
    [Fact]
    public void TheGuestRoomOfTheInnCanBeReached()
    {
        const float up = 2.95f;
        OpenHouse house = HouseOf(Inside.Inn);
        float door = -house.Openings.Single(o => o.IsDoor).X, front = house.Building.Size.X / 2;
        var walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), [house]);
        walker.Place(Vector3.TransformPosition(new(front + 3, 0, door), house.ToWorld).Xz, -Vector3.UnitX);
        void IsAt(float x, float z, float floor)
        {
            Vector3 p = Local(house, walker);
            Assert.True((p - new Vector3(x, floor + Walker.EyeHeight, z)).Length < 0.4f, $"at {p} instead of {x}, {z} on {floor}");
        }

        WalkIn(house, walker, (7, door));
        Assert.False(house.Contains(walker.Eye));
        Open(house.Entrance, walker);
        // below the guest room one stays on the ground floor
        WalkIn(house, walker, (7, door), (7, 2.4f));
        IsAt(7, 2.4f, OpenHouse.Floor);
        WalkIn(house, walker, (6.5f, -2), (6.5f, -4.8f), (0.2f, -4.8f));
        IsAt(0.2f, -4.8f, up);
        WalkIn(house, walker, (0.2f, -1), (6.5f, -1), (6.5f, 1.5f));
        Assert.True(Local(house, walker).Z < 0, "walked through the closed door");

        Open(house.Doors.Single(d => d != house.Entrance), walker);
        WalkIn(house, walker, (6.5f, 1.5f), (8.8f, 2.4f));
        IsAt(8.8f, 2.4f, up);
        foreach ((float, float) place in new[] { (20f, 2.4f), (8.8f, 20), (8.8f, 2.4f) })
        {
            WalkIn(house, walker, place);
            Assert.True(house.Rooms[^1].Contains(Local(house, walker)), $"left the guest room at {Local(house, walker)}");
        }
        WalkIn(house, walker, (6.5f, 1.5f), (6.5f, -1), (0.2f, -1), (0.2f, -4.8f), (6.5f, -4.8f));
        IsAt(6.5f, -4.8f, OpenHouse.Floor);
        WalkIn(house, walker, (6.5f, -2), (7, door), (front + 2, door));
        Assert.False(house.Contains(walker.Eye));
    }

    // Past the counter to the left, along the corridor, and at its end is the room of the daughter
    [Fact]
    public void TheRoomOfTheDaughterCanBeReached()
    {
        OpenHouse house = HouseOf(Inside.Bakery);
        var walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), [house]);
        walker.Place(Vector3.TransformPosition(new(0, 0, 13), house.ToWorld).Xz, Vector3.UnitZ);
        WalkIn(house, walker, (0, 7));
        Assert.False(house.Contains(walker.Eye));
        Open(house.Entrance, walker);
        WalkIn(house, walker, (0, 7), (0.5f, 2));
        Assert.True(Local(house, walker).Z > 5.6f, "walked through the counter");
        WalkIn(house, walker, (-3.4f, 6.8f), (-4.95f, 4), (-4.95f, -3.3f), (-4.95f, -6));
        Assert.True(Local(house, walker).Z > -4.1f, "walked through the closed door");

        Open(house.Doors.Single(d => d != house.Entrance), walker);
        foreach ((float, float) place in new[] { (-4.95f, -5f), (-3.4f, -6), (10, -6), (-3.4f, -6), (-3.4f, -20), (-20, -6) })
        {
            WalkIn(house, walker, place);
            Assert.True(house.Rooms[^1].Contains(Local(house, walker)), $"not in her room but at {Local(house, walker)}");
        }
        WalkIn(house, walker, (-4.95f, -5), (-4.95f, 4), (-3.4f, 6.8f), (0, 7), (0, 12));
        Assert.False(house.Contains(walker.Eye));
    }

    [Fact]
    public void NobodyFallsIntoTheStairs()
    {
        OpenHouse house = HouseOf(Inside.Inn);
        var walker = new Walker(Village.Terrain, new ObstacleGrid(Village.Obstacles), [house]);
        foreach ((float x, float z) in new[] { (2.5f, -3f), (4.6f, -5) })
        {
            walker.Place(Vector3.TransformPosition(new(x, 0, z), house.ToWorld).Xz, Vector3.UnitX, Buildings.GroundHeight + 2.95f);
            WalkIn(house, walker, (2.5f, -5));
            Assert.Equal(2.95f + Walker.EyeHeight, Local(house, walker).Y, 0.05f);
        }
    }

    [Fact]
    public void NobodyIsCaughtInAClosingDoor()
    {
        Door door = HouseOf(Inside.Tavern).Entrance;
        door.OpenAtOnce();
        door.Toggle(door.Middle);
        Assert.True(door.IsOpen);
        door.Toggle(door.Middle + new Vector2(2, 2));
        Assert.False(door.IsOpen);
        Assert.NotNull(door.Blocking);
    }

    // The glass has one side: from outside one sees it, from inside one looks through the wall
    [Fact]
    public void WindowsAreOnlyTransparentFromInside()
    {
        foreach (Building building in Layout.Buildings.Where(b => b.Inside != Inside.None))
        {
            (MeshData house, MeshData glass, var openings) = TimberHouse.CreateOpen(building, out _);
            Assert.True(openings.Length > 5);
            foreach (var window in openings.Where(o => !o.IsDoor))
            {
                // next to the beam in the middle
                float x = window.X + 0.25f, y = window.Middle.Y;
                Vector3 inside = window.Side.At(x, y, -1), outside = window.Side.At(x, y, 0.5f);
                // only behind the altar there are colored panes one cannot look through
                bool isColored = building.Inside == Inside.Church && window.Side.Normal.Z < 0;
                Assert.False(HitsFront(house, inside, outside));
                Assert.Equal(isColored, HitsFront(glass, inside, outside));
                Assert.True(HitsFront(glass, outside, inside));
            }
        }
    }

    // The shader has space for a limited number, and every opening must belong to a room
    [Fact]
    public void EveryOpeningShinesIntoARoom()
    {
        foreach (OpenHouse house in new Buildings(Village.Terrain).Houses)
        {
            Assert.InRange(house.Openings.Length, 1, 40);
            Assert.InRange(house.Rooms.Length, 1, 4);
            foreach (var opening in house.Openings) Assert.Contains(house.Rooms, room => room.Light == house.LightOf(opening));
        }
        Assert.Contains(HouseOf(Inside.Inn).Openings, o => o.Side.Normal.X > 0 && HouseOf(Inside.Inn).LightOf(o) == 2);      // towards the market square
    }

    // Does somebody at 'from' who looks to 'to' see the front of a triangle in between?
    private static bool HitsFront(MeshData mesh, Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 a = mesh.Vertices[mesh.Indices[i]].Position, b = mesh.Vertices[mesh.Indices[i + 1]].Position, c = mesh.Vertices[mesh.Indices[i + 2]].Position;
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float facing = Vector3.Dot(way, normal);
            if (facing >= 0) continue;
            float t = Vector3.Dot(a - from, normal) / facing;
            Vector3 p = from + way * t;
            if (t is > 0 and < 1 && Vector3.Dot(Vector3.Cross(b - a, p - a), normal) >= 0 && Vector3.Dot(Vector3.Cross(c - b, p - b), normal) >= 0 && Vector3.Dot(Vector3.Cross(a - c, p - c), normal) >= 0) return true;
        }
        return false;
    }

    // A division by zero somewhere (e.g. in the middle of a lid) makes a surface invisible
    [Fact]
    public void NoSurfaceIsMissing()
    {
        foreach (var part in new Buildings(Village.Terrain).Parts)
        {
            int broken = part.Mesh.Vertices.Count(v => !float.IsFinite((v.Position + v.Normal).LengthSquared) || !float.IsFinite(v.TexCoord.LengthSquared));
            Assert.True(broken == 0, $"{part.Name}: {broken} of {part.Mesh.Vertices.Length} vertices");
        }
    }

    // The light of a candle becomes a little brighter and darker, but never jumps
    [Fact]
    public void LightFlickersOnlyALittle()
    {
        float[] values = Enumerable.Range(0, 3600).Select(i => FireLights.Flicker(i * Frame)).ToArray();
        Assert.InRange(values.Min(), -1, -0.5f);
        Assert.InRange(values.Max(), 0.5f, 1);
        Assert.True(values.Zip(values.Skip(1), (a, b) => MathF.Abs(a - b)).Max() < 0.2f);
    }

    [Fact]
    public void ThingsAndShrubsDoNotStandInTheWay()
    {
        var buildings = new Buildings(Village.Terrain);
        Assert.True(buildings.Fires.Count(f => f.HasFlames && f.House is null) == 4, "two torches at the gate and two baskets");
        Assert.True(buildings.Greenery.Shrubs.Count > 30);
        // Every door can be reached; only the farm stands half a meter in front of its shed since the village was moved together
        foreach (Building house in Layout.Buildings.Where(b => b.Kind == BuildingKind.House && b.Name != "Farm shed"))
        {
            Side front = TimberHouse.Sides(house.Size).First(side => TimberHouse.IsFront(house, side));
            Vector2 door = house.WorldPosition + Obstacle.Turn(front.At(TimberHouse.DoorAt(front), 0, 0.6f).Xz, house.Radians);
            Assert.True(At(Layout.ToPlan(door)).IsFree(door), $"{house.Name} at {house.Position}");
        }
    }

    // Beams and doors stand out a little, but nobody who walks along a wall may see them from inside
    [Fact]
    public void NothingAtTheHeightOfTheEyesStandsFarOutOfAHouse()
    {
        foreach (Building building in Layout.Buildings.Where(b => b.Kind == BuildingKind.House))
            foreach (Vertex vertex in TimberHouse.Create(building).Vertices.Where(v => v.Position.Y is > 0.3f and < 2))
                Assert.True(MathF.Abs(vertex.Position.X) < building.Size.X / 2 + 0.2f && MathF.Abs(vertex.Position.Z) < building.Size.Y / 2 + 0.2f, $"{building.Name}: {vertex.Position}");
    }

    // The whole village closer together: still possible to get through the gate to the market square
    [Fact]
    public void TheVillageCanBeMovedTogether()
    {
        float normal = Layout.Spacing;
        Layout.Spacing = 0.8f;
        try
        {
            Walker walker = At(Layout.Places[0].Position, Create());
            foreach (Vector2 target in new[] { new Vector2(57.2f, 31), new(54, 21), Layout.Places[1].Position }) WalkTo(walker, target);
            Assert.True((walker.Position - Layout.ToWorld(Layout.Places[1].Position)).Length < 0.5f, $"stopped at {Layout.ToPlan(walker.Position)}");
        }
        finally { Layout.Spacing = normal; }
    }
}
