using Engine.Geometry;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// One mesh at a place in the world, with the color of its plaster
internal sealed record Part(string Name, MeshData Mesh, Vector3 PlasterColor, Vector3 Position, float Angle = 0)
{
    public int Goods { get; init; }         // see Paints
    public OpenHouse? House { get; init; }  // its light depends on the rooms of this house
    public bool IsInside { get; init; }     // only drawn when one can see it
    public bool CastShadows { get; init; } = true;
}

// Everything that was built by people, and what of it stops somebody who walks. Houses: see TimberHouse. No OpenGL here.
internal sealed class Buildings
{
    public const float BelowGround = 3;            // walls reach into the ground, because it is not flat everywhere
    public const float GroundHeight = 2;
    public const float BarnFloor = 0.12f;          // of the open barn, above GroundHeight: outside the bank goes down to the river

    private readonly Terrain _terrain;

    public List<Part> Parts { get; } = new();
    public List<Obstacle> Obstacles { get; } = new();
    public Greenery Greenery { get; }
    public Graveyard Graveyard { get; }
    public List<OpenHouse> Houses { get; } = new();     // those one can enter
    public List<Fire> Fires { get; } = new();       // lanterns, torches and fire baskets

    public Buildings(Terrain terrain)
    {
        _terrain = terrain;
        foreach (Building building in Layout.Buildings) Add(building);
        AddObstacle(Layout.ChurchTower, Vector2.Zero, Layout.ChurchTower.Size);
        AddPart(Layout.ChurchTower, TimberHouse.CreateTower(Layout.ChurchTower));
        TownWall();
        Fences();
        Well();
        Jetty();
        var paints = new Paints();
        var things = new Things(terrain, Obstacles, paints);
        Parts.Add(things.Finish());
        Graveyard = new Graveyard(terrain, Obstacles, paints);
        _ = new Goods(paints);
        Parts.AddRange(paints.Finish("Painted things"));
        Fires.AddRange(things.Fires);
        Obstacles.Add(MillWheel.Obstacle);
        Parts.Add(new("Frame of the mill wheel", MillWheel.CreateFrame(), Vector3.One, MillWheel.Position));
        Greenery = new Greenery(terrain, Obstacles);
    }

    // Height of a floor one can stand on, if there is one
    public static float? FloorAt(Vector2 p)
    {
        if (IsInside(Layout.Jetty, Vector2.Zero, Layout.Jetty.Size, p)) return Layout.JettyHeight;
        if (IsInside(Layout.Barn, Vector2.Zero, Layout.Barn.Size, p)) return GroundHeight + BarnFloor;
        foreach (Building building in Layout.Buildings)
            if (building.Inside != Inside.None && IsInside(building, Vector2.Zero, building.Size, p)) return GroundHeight + OpenHouse.FloorOf(building);
        return StepAt(p);
    }

    // The steps in front of both entrances of the church: the highest one below the feet
    public static float? StepAt(Vector2 p)
    {
        foreach ((Vector3 center, Vector3 size) in TimberHouse.SideSteps.Concat(TimberHouse.PortalSteps).Reverse())
            if (IsInside(TimberHouse.Church, center.Xz, size.Xz, p)) return GroundHeight + center.Y + size.Y / 2;
        return null;
    }

    private static bool IsInside(Building building, Vector2 center, Vector2 size, Vector2 p)
    {
        Vector2 local = Obstacle.Turn(p - building.WorldPosition, -building.Radians) - center;
        return MathF.Abs(local.X) < size.X / 2 && MathF.Abs(local.Y) < size.Y / 2;
    }

    private void Add(Building building)
    {
        Vector2 size = building.Size;
        float wall = building.WallHeight, thickness = 0.3f;
        var shapes = new Shapes();
        switch (building.Kind)
        {
            case BuildingKind.Stall:
                // a table with a cloth on four posts
                shapes.Material = Trim.Plank;
                shapes.Box(new(0, 0.5f, 0), new(size.X - 0.6f, 1, size.Y - 1.6f));
                shapes.Material = Trim.Beam;
                foreach (float x in new[] { -1f, 1f })
                    foreach (float z in new[] { -1f, 1f })
                    {
                        var post = new Vector2(x * (size.X / 2 - 0.2f), z * (size.Y / 2 - 0.2f));
                        shapes.Box(new(post.X, wall / 2 - 0.5f, post.Y), new(0.16f, wall + 1, 0.16f));
                        AddObstacle(building, post, new(0.16f));
                    }
                shapes.GableRoof(size, wall, 0.9f, 0.2f, Trim.Plaster, null);
                AddObstacle(building, Vector2.Zero, size - new Vector2(0.6f, 1.6f));
                AddPart(building, shapes.Finish());
                break;

            case BuildingKind.OpenBarn:
                // three walls, open to the north
                float halfX = size.X / 2 - thickness / 2, halfZ = size.Y / 2 - thickness / 2;
                shapes.Material = Trim.Plank;
                foreach ((Vector2 at, Vector2 wallSize) in new[] { (new Vector2(0, halfZ), new Vector2(size.X, thickness)), (new(-halfX, 0), new(thickness, size.Y)), (new(halfX, 0), new(thickness, size.Y)) })
                {
                    shapes.Box(new(at.X, (wall - BelowGround) / 2, at.Y), new(wallSize.X, wall + BelowGround, wallSize.Y));
                    AddObstacle(building, at, wallSize);
                }
                shapes.Box(new(0, (BarnFloor - BelowGround) / 2, 0), new(size.X - 0.1f, BarnFloor + BelowGround, size.Y - 0.1f));
                shapes.GableRoof(size, wall, 2, 0.4f, building.Roof, Trim.Plank);
                AddPart(building, shapes.Finish());
                break;

            case BuildingKind.House or BuildingKind.Church when building.Inside != Inside.None:
                AddOpenHouse(building);
                break;

            default:
                AddObstacle(building, Vector2.Zero, size);
                AddPart(building, TimberHouse.Create(building, out List<Vector3> lanterns));
                AddLanterns(building, lanterns);
                break;
        }
    }

    private void AddLanterns(Building building, List<Vector3> lanterns)
    {
        foreach (Vector3 lantern in lanterns)
        {
            Vector2 p = building.WorldPosition + Obstacle.Turn(lantern.Xz, building.Radians);
            Fires.Add(new(new(p.X, GroundHeight + lantern.Y, p.Y), 1, false));
        }
    }

    // A house one can enter: only its walls stop somebody, and the door while it is closed
    private void AddOpenHouse(Building building)
    {
        (MeshData walls, MeshData glass, Opening[] openings) = TimberHouse.CreateOpen(building, out List<Vector3> lanterns);
        var house = new OpenHouse(building, openings) { Stairs = building.Inside == Inside.Inn ? Inn.TheStairs : null };
        Houses.Add(house);
        AddPart(building, walls);
        Parts[^1] = Parts[^1] with { House = house };
        AddPart(building, glass);
        Parts[^1] = Parts[^1] with { Name = building.Name + ", glass", CastShadows = false };
        AddLanterns(building, lanterns);

        if (building.Kind == BuildingKind.Church)
            foreach ((Vector3 center, Vector3 buttress) in TimberHouse.Buttresses(building)) AddObstacle(building, center.Xz, buttress.Xz);
        float thickness = house.WallThickness;
        Opening door = openings.Single(o => o.IsDoor);
        foreach (Side side in TimberHouse.Sides(building.Size))
        {
            void Wall(float left, float right)
            {
                Vector3 middle = side.At((left + right) / 2, 0, -thickness / 2), along = side.Right * (right - left) + side.Normal * thickness;
                AddObstacle(building, middle.Xz, new(MathF.Abs(along.X), MathF.Abs(along.Z)));
            }
            float half = side.Length / 2;
            if (side.Normal != door.Side.Normal) Wall(-half, half);
            else
            {
                Wall(-half, door.X - door.Half);
                Wall(door.X + door.Half, half);
            }
        }
        Interior interior = building.Inside switch
        {
            Inside.Inn => new Inn(house, Obstacles),
            Inside.Church => new Nave(house, Obstacles),
            Inside.Bakery => new Bakery(house, Obstacles),
            _ => new Tavern(house, Obstacles)
        };
        Parts.AddRange(interior.Finish().Select(part => part with { House = house, IsInside = true }));
        Fires.AddRange(interior.Fires);
        if (interior is Bakery bakery) Parts.AddRange(bakery.Front());
    }

    private void AddPart(Building building, MeshData mesh)
    {
        Vector2 p = building.WorldPosition;
        Parts.Add(new(building.Name, mesh, building.PlasterColor, new Vector3(p.X, GroundHeight, p.Y), building.Radians));
    }

    // A rectangle in the coordinates of the building
    private void AddObstacle(Building building, Vector2 center, Vector2 size) =>
        Obstacles.Add(new(building.WorldPosition + Obstacle.Turn(center, building.Radians), 0, size / 2, building.Radians));

    // Pieces between the points of a line, each as high above the ground as the others
    private void Line(Shapes shapes, Vector2[] line, float bottom, float height, float thickness)
    {
        for (int i = 0; i + 1 < line.Length; i++)
        {
            // a little longer, so that there is no gap at the corners
            Vector2 along = (line[i + 1] - line[i]).Normalized() * thickness * 0.4f;
            float ground = MathF.Max(_terrain.Height(line[i]), _terrain.Height(line[i + 1]));
            shapes.Wall(line[i] - along, line[i + 1] + along, ground + bottom, ground + height, thickness);
        }
    }

    private void LineObstacles(Vector2[] line, float thickness)
    {
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector2 way = line[i + 1] - line[i];
            Obstacles.Add(new((line[i] + line[i + 1]) / 2, thickness / 2, new(way.Length / 2, 0), MathF.Atan2(-way.Y, way.X)));
        }
    }

    private void TownWall()
    {
        const float height = 3.1f, thickness = 0.8f;
        var stone = new Shapes { Material = Trim.Stone };
        Vector2[] left = Layout.ToWorld(Layout.Walls[0]), right = Layout.ToWorld(Layout.Walls[1]);
        left[^1] = Layout.GateToWorld(Layout.Walls[0][^1]);
        right[0] = Layout.GateToWorld(Layout.Walls[1][0]);
        foreach (Vector2[] line in new[] { left, right })
        {
            Line(stone, line, -BelowGround, height, thickness);
            LineObstacles(line, thickness);
        }

        // the gate: a pillar on both sides and two open wings
        var wood = new Shapes { Material = Trim.Plank };
        var iron = new Shapes { Material = Trim.Plaster };
        foreach ((Vector2 pillar, Vector2[] wing) in new[] { (left[^1], Layout.GateWings[0]), (right[0], Layout.GateWings[1]) })
        {
            Vector2 hinge = Layout.GateToWorld(wing[0]), end = Layout.GateToWorld(wing[1]);
            float ground = _terrain.Height(pillar);
            stone.Box(new(pillar.X, ground + 0.7f, pillar.Y), new(1.3f, 7, 1.3f));
            Obstacles.Add(new(pillar, 0, new(0.65f)));
            wood.Wall(hinge, end, ground + 0.05f, ground + 2.9f, 0.18f);
            LineObstacles([hinge, end], 0.18f);
            // the wing turns around a round post next to the pillar, which is held by three iron hinges
            var foot = new Vector3(hinge.X, ground, hinge.Y);
            wood.Rings(foot, [(0, 3.0f), (0.12f, 3.0f), (0.12f, -0.1f)], 12);
            Vector2 along = (end - hinge).Normalized(), inPillar = Vector2.Clamp(hinge, pillar - new Vector2(0.6f), pillar + new Vector2(0.6f));
            foreach (float middle in new[] { 0.45f, 1.5f, 2.55f })
            {
                iron.Rings(foot, [(0.12f, middle + 0.11f), (0.15f, middle + 0.11f), (0.15f, middle - 0.11f), (0.12f, middle - 0.11f)], 12);
                iron.Wall(inPillar, hinge, ground + middle - 0.05f, ground + middle + 0.05f, 0.10f);
                // bands on both sides of the wing, narrower at the end, with nails
                iron.Wall(hinge + along * 0.1f, hinge + along * 1.1f, ground + middle - 0.06f, ground + middle + 0.06f, 0.21f);
                iron.Wall(hinge + along * 1.1f, hinge + along * 1.6f, ground + middle - 0.03f, ground + middle + 0.03f, 0.21f);
                foreach (float nail in new[] { 0.35f, 0.65f, 0.95f, 1.35f })
                    iron.Wall(hinge + along * (nail - 0.02f), hinge + along * (nail + 0.02f), ground + middle - 0.02f, ground + middle + 0.02f, 0.24f);
            }
        }
        Parts.Add(new("Town wall", stone.Finish(), Vector3.One, Vector3.Zero));
        Parts.Add(new("Gate", wood.Finish(), Vector3.One, Vector3.Zero));
        Parts.Add(new("Gate, iron", iron.Finish(), new(0.09f, 0.085f, 0.08f), Vector3.Zero));
    }

    private void Fences()
    {
        const float height = 1.15f;
        var wood = new Shapes { Material = Trim.Beam };
        foreach (Vector2[] line in Layout.Fences.Select(Layout.ToWorld))
        {
            LineObstacles(line, 0.16f);
            for (int i = 0; i + 1 < line.Length; i++)
            {
                int count = (int)MathF.Ceiling((line[i + 1] - line[i]).Length / 2.5f);
                Vector2[] posts = Enumerable.Range(0, count + 1).Select(k => Vector2.Lerp(line[i], line[i + 1], k / (float)count)).ToArray();
                foreach (Vector2 p in posts) wood.Box(new(p.X, _terrain.Height(p) + height / 2 - 0.2f, p.Y), new(0.16f, height + 0.4f, 0.16f));
                foreach (float rail in new[] { 0.45f, 0.9f }) Line(wood, posts, rail, rail + 0.14f, 0.07f);
            }
        }
        // an open wing with a slanted board, between two higher posts
        Vector2 hinge = Layout.ToWorld(Layout.MeadowGate[0]), end = Layout.ToWorld(Layout.MeadowGate[1]);
        foreach (Vector2 p in new[] { hinge, Layout.ToWorld(Layout.Fences[1][0]) }) wood.Box(new(p.X, _terrain.Height(p) + 0.7f, p.Y), new(0.24f, 1.9f, 0.24f));
        foreach (float rail in new[] { 0.25f, 0.65f, 1.05f }) Line(wood, [hinge, end], rail, rail + 0.14f, 0.07f);
        Line(wood, [Vector2.Lerp(hinge, end, 0.95f), end], 0.15f, 1.3f, 0.12f);
        Vector3 low = new(hinge.X, _terrain.Height(hinge) + 0.3f, hinge.Y), high = new(end.X, _terrain.Height(end) + 1.1f, end.Y);
        Vector3 aside = Vector3.Cross(high - low, Vector3.UnitY).Normalized();
        foreach (float side in new[] { -1f, 1f }) wood.Beam(low, high, aside * side, 0.12f, 0.06f);
        LineObstacles([hinge, end], 0.12f);
        Parts.Add(new("Fences", wood.Finish(), Vector3.One, Vector3.Zero));
    }

    private void Well()
    {
        Vector2 p = Layout.ToWorld(Layout.Well);
        var position = new Vector3(p.X, _terrain.Height(p), p.Y);
        var stone = new Shapes { Material = Trim.Stone };
        stone.Rings(Vector3.Zero, [(0.85f, 0.3f), (0.85f, 0.95f), (1.2f, 0.95f), (1.2f, -0.5f)], 14);
        // dark water: "plaster" can have any color
        var water = new Shapes { Material = Trim.Plaster };
        water.Rings(Vector3.Zero, [(0, 0.32f), (0.87f, 0.32f)], 14);
        // two posts up to the ridge of the roof, beams below its edges, and the axle for the rope
        const float edge = 2.3f, height = 0.8f;
        var wood = new Shapes { Material = Trim.Beam };
        foreach (float side in new[] { -1f, 1f })
        {
            wood.Box(new(side * 1.05f, (0.5f + edge + height) / 2, 0), new(0.18f, edge + height - 0.5f, 0.18f));
            wood.Box(new(side * 1.05f, edge + 0.02f, 0), new(0.15f, 0.15f, 1.7f));
        }
        wood.Box(new(0, 1.75f, 0), new(2.3f, 0.2f, 0.2f));
        wood.GableRoof(new(2.5f, 1.8f), edge, height, 0.15f, Trim.Plank, null);
        Parts.Add(new("Well, water", water.Finish(), new(0.05f, 0.08f, 0.10f), position));
        Parts.Add(new("Well", stone.Finish(), Vector3.One, position));
        Parts.Add(new("Well, roof", wood.Finish(), Vector3.One, position));
        Obstacles.Add(new(p, 1.2f));
    }

    private void Jetty()
    {
        Building jetty = Layout.Jetty;
        Vector2 half = jetty.Size / 2;
        var wood = new Shapes { Material = Trim.Plank };
        wood.Box(new(0, Layout.JettyHeight - 0.1f, 0), new(jetty.Size.X, 0.2f, jetty.Size.Y));
        foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { 0.35f, 1f }) wood.Box(new(x * (half.X - 0.12f), 0, z * (half.Y - 0.12f)), new(0.24f, 3.6f, 0.24f));
        Parts.Add(new("Jetty", wood.Finish(), Vector3.One, new(jetty.WorldPosition.X, 0, jetty.WorldPosition.Y), jetty.Radians));
        // the posts at the end are higher than the floor
        foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { 0.35f, 1f }) Obstacles.Add(new(jetty.WorldPosition + Obstacle.Turn(new Vector2(x, z) * (half - new Vector2(0.12f)), jetty.Radians), 0.12f));
    }
}
