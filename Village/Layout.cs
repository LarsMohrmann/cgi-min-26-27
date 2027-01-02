using Landscape;
using OpenTK.Mathematics;

namespace Village;

internal enum BuildingKind { House, Church, Stall, OpenBarn }

// Size: x = width, y = depth, seen from above. Angle: degrees, clockwise on the map. WallHeight: up to the roof.
internal sealed record Building(string Name, Vector2 Position, Vector2 Size, float Angle, Vector3 PlasterColor, float WallHeight = 3.2f, BuildingKind Kind = BuildingKind.House)
{
    public Trim Roof { get; init; } = Trim.Tiles;
    public bool StoneGroundFloor { get; init; }
    public bool HasSign { get; init; }
    public bool HasTurret { get; init; }
    public Inside Inside { get; init; }         // one can go in, see OpenHouse.cs

    public Vector2 WorldPosition => Layout.ToWorld(Position);
    public float Radians => -MathHelper.DegreesToRadians(Angle);        // as in Matrix4.CreateRotationY
}

// What stands around, see Things.cs
internal enum Thing { Barrels, Crates, Firewood, Bench, Cart, FireBasket, FlourSacks, Rock, Haystack }

internal sealed record Tree(Species Species, Vector2 Position, float Height);

// A place to jump to with a number key: where one stands and where one looks
internal sealed record Place(string Name, Vector2 Position, Vector2 Target);

// The plan of the village: every place is here and nowhere else. 1 unit = 1 meter, x = east, y = south (the z axis of the world),
// (0, 0) = middle of the plan. All other classes ask for places with ToWorld, which also moves the village together.
internal static class Layout
{
    // ---- to play with ----

    // Distances to the middle of the market square: 1 = as in the plan, 0.8 = everything a fifth closer.
    // Buildings keep their size, walls, ways and the bank of the river move with them. Also: --spacing 0.8
    public static float Spacing { get; set; } = 0.95f;

    // Meters per second; negative = the river flows the other way, from west to east. Also: --flow 1.5
    public static float FlowSpeed { get; set; } = 0.9f;

    public const float RiverWidth = 55;

    // -----------------------

    public static readonly Vector2 MarketCenter = new(35, 6);

    public static Vector2 ToWorld(Vector2 plan) => MarketCenter + (plan - MarketCenter) * Spacing;
    public static Vector2 ToPlan(Vector2 world) => MarketCenter + (world - MarketCenter) / Spacing;
    public static Vector2[] ToWorld(Vector2[] plan) => plan.Select(ToWorld).ToArray();

    // The keys 1 to 6. The game begins at the first one.
    public static readonly Place[] Places =
    [
        new("Jetty", new(58.2f, 48.6f), new(57.2f, 29)),
        new("Market square", new(46, 13), new(5, -8)),
        new("Inn", new(2, 21), new(-25, 24.5f)),
        new("Church", new(11, 11), new(-15.2f, -13.7f)),
        new("Mill", new(-6, 31), new(8.2f, 41.5f)),
        new("Farm", new(-27, -44), new(-10.1f, -44.1f))
    ];

    // Colors of the plaster (of the cloth for stalls), multiplied with the trim sheet. They remind of the legend of the plan.
    private static readonly Vector3 HouseColor = new(0.98f, 0.97f, 0.95f), InnColor = new(0.99f, 0.90f, 0.70f), ChurchColor = new(1, 1, 1),
        TavernColor = new(0.95f, 0.78f, 0.67f), TownHallColor = new(1.04f, 1.04f, 1.05f), FarmColor = new(1.00f, 0.95f, 0.80f),
        StallColor = new(0.72f, 0.30f, 0.26f), BakerColor = new(0.89f, 0.93f, 0.82f), MillColor = new(1.00f, 0.90f, 0.86f);

    public static readonly Building[] Buildings =
    [
        new("Inn", new(-25.0f, 24.5f), new(21.2f, 11.5f), -5, InnColor, 5.8f) { HasSign = true, Inside = Inside.Inn },
        new("Church", new(-15.2f, -13.7f), new(15.2f, 27.9f), -44, ChurchColor, 9, BuildingKind.Church) { Inside = Inside.Church },
        new("Tavern", new(25.1f, -32.9f), new(14.5f, 16.8f), -21, TavernColor, 5.4f) { HasSign = true, Inside = Inside.Tavern },
        new("Town hall", new(47.0f, -36.0f), new(16.0f, 16.3f), 0, TownHallColor, 7) { StoneGroundFloor = true, HasTurret = true },
        new("Baker", new(4.3f, -27.0f), new(12.4f, 18.0f), -41, BakerColor, 5.2f) { Inside = Inside.Bakery },
        new("Farm", new(-10.1f, -44.1f), new(13.0f, 18.5f), -41, FarmColor, 4) { Roof = Trim.Thatch },
        new("Farm shed", new(-17.2f, -59.6f), new(6.6f, 11.5f), -41, FarmColor, 2.8f) { Roof = Trim.Thatch },
        new("Mill", new(8.2f, 41.5f), new(14.2f, 9.3f), 0, MillColor, 5.5f) { StoneGroundFloor = true },
        new("Barn of the mill", new(-5.8f, 46.2f), new(11.5f, 6.2f), 1, MillColor, 3.2f, BuildingKind.OpenBarn) { Roof = Trim.Thatch },
        new("Stall", new(64.6f, -13.5f), new(9.5f, 4.3f), 42, StallColor, 2.5f, BuildingKind.Stall),
        new("Stall", new(72.8f, -5.4f), new(9.5f, 4.3f), 42, StallColor, 2.5f, BuildingKind.Stall),

        // in the north
        new("House", new(25.1f, -86.1f), new(6.5f, 10.8f), -14, HouseColor) { Roof = Trim.Thatch },
        new("House", new(16.3f, -82.8f), new(6.5f, 10.8f), -19, HouseColor) { Roof = Trim.Thatch },
        new("House", new(64.6f, -78.6f), new(11.1f, 17.2f), 27, HouseColor, 4),
        new("House", new(35.6f, -73.3f), new(8.4f, 14.0f), 0, HouseColor) { Roof = Trim.Thatch },
        new("House", new(77.9f, -61.7f), new(14.0f, 12.7f), 37, HouseColor, 4),
        new("House", new(50.1f, -58.0f), new(9.8f, 20.5f), 0, HouseColor, 4),
        new("House", new(39.8f, -55.9f), new(9.8f, 16.3f), 0, HouseColor) { Roof = Trim.Thatch },
        // in the east
        new("House", new(68.5f, -49.5f), new(14.1f, 14.4f), 38, HouseColor, 4),
        new("House", new(83.7f, -39.3f), new(14.1f, 14.4f), 38, HouseColor, 4),
        new("House", new(75.3f, -20.7f), new(29.9f, 13.8f), 42, HouseColor, 5),
        // in the west
        new("House", new(-81.3f, -35.8f), new(11.5f, 6.3f), 9, HouseColor) { Roof = Trim.Thatch },
        new("House", new(-81.3f, -27.0f), new(11.5f, 6.3f), 9, HouseColor) { Roof = Trim.Thatch },
        // around the inn
        new("House", new(-49.7f, 9.1f), new(14.0f, 8.9f), 1, HouseColor) { Roof = Trim.Thatch },
        new("House", new(-33.3f, 10.4f), new(11.5f, 6.2f), 1, HouseColor) { Roof = Trim.Thatch },
        new("House", new(-19.5f, 10.4f), new(11.5f, 6.2f), 1, HouseColor) { Roof = Trim.Thatch },
        new("House", new(-48.1f, 24.4f), new(17.2f, 11.1f), 1, HouseColor, 4)
    ];

    public static readonly Building Barn = Buildings.Single(b => b.Kind == BuildingKind.OpenBarn);

    // The small part of the church at its northern corner: here it is the tower
    public static readonly Building ChurchTower = new("Church tower", new(-15.0f, -28.5f), new(6.6f, 5.8f), -44, ChurchColor, 17);

    public static readonly Building Jetty = new("Jetty", new(58.2f, 46.2f), new(2.7f, 6.5f), 0, Vector3.One);
    public const float JettyHeight = 1.2f;                  // above the water

    public static readonly Vector2 Well = MarketCenter;

    public static readonly Villager[] Villagers =
    [
        new("Farmer", "farmer.glb", "Idle_Loop", new(37.6f, 8.0f), 120),
        new("Maid 1", "maid.glb", "Idle_Loop", new(38.3f, 6.8f), 120),
        new("Farmer 2", "farmer2.glb", "Idle_Loop", new(39.0f, 5.6f), 120) { Times = [TimeOfDay.Day, TimeOfDay.Afternoon, TimeOfDay.Storm] },
        new("Baker", "baker.glb", "Idle_Loop", new(39.7f, 4.4f), 120),
        new("Priest", "priest.glb", "Idle_Loop", new(40.4f, 3.2f), 120),
        // at the mill he gives the hero his first work: to carry the sacks of flour
        new("Baxmann", "baxmann.glb", "Idle_Loop", new(-3.0f, 37.6f), -20) { LooksAtHero = true },
        // on the bench in front of the inn, and at a table in the tavern
        new("Agnes", "agnes_sitting.glb", "Sitting_Idle_Loop", new(-13.71f, 19.44f), 85) { LooksAtHero = true },
        new("Agnes in the tavern", "agnes_sitting.glb", "Sitting_Idle_Loop", new(21.87f, -26.64f), 159) { LooksAtHero = true },
        // blind: he never turns his head to the hero
        new("Man with the blindfold", "blindman_sitting.glb", "Sitting_Idle_Loop", new(62.99f, 30.88f), 188),
        // the first one whom the hero meets, between the jetty and the crates
        new("Guard", "guard.glb", "Idle_Loop", new(56.1f, 42.2f), 160) { LooksAtHero = true },
        // in front of his stall: his left arm lies on the heap of cloth, see Goods.FoldedCloth
        new("Merchant", "merchant.glb", "Idle_Loop", new(69.66f, -5.88f), 162) { LooksAtHero = true, Times = [TimeOfDay.Day, TimeOfDay.Afternoon, TimeOfDay.Evening] },
        // the daughter of the baker: her right arm lies on the end of the counter, see Bakery.Shop
        new("Elsbeth", "elsbeth.glb", "Idle_Loop", new(10.68f, -24.73f), 139) { LooksAtHero = true },
        // the farmer leans on his hoe, between his meadow and the way
        new("Heinrich", "heinrich.glb", "Idle_Loop", new(-34.6f, -60.6f), 185) { LooksAtHero = true, Times = [TimeOfDay.Day, TimeOfDay.Afternoon, TimeOfDay.Evening] },
        // his wife, a few steps away from him: her arms are crossed, and she is in a bad mood
        new("Farmer's wife", "farmwife.glb", "Idle_Loop", new(-37.3f, -63.9f), 165) { LooksAtHero = true, Times = [TimeOfDay.Day, TimeOfDay.Afternoon] },
        // bored, on the uppermost step in front of the main portal of the church, see TimberHouse.PortalSteps
        new("Boy", "boy_sitting.glb", "Sitting_Idle_Loop", new(-3.576f, -2.800f), 136) { LooksAtHero = true, Times = [TimeOfDay.Day, TimeOfDay.Afternoon] },
        // the keys of the rooms in one hand, the other one on the free end of his counter, see Inn.Taproom
        new("Innkeeper", "innkeeper.glb", "Idle_Loop", new(-20.704f, 25.53f), 103) { LooksAtHero = true },
        // at the free end of her counter, she comes out of the kitchen with a jug, see Tavern
        new("Barmaid", "barmaid.glb", "Idle_Loop", new(25.782f, -35.53f), 159) { LooksAtHero = true },
        // in the evening he is a guest of the tavern
        new("Farmer 2 in the tavern", "farmer2.glb", "Sitting_Idle_Loop", new(31.02f, -29.82f), 159) { Times = [TimeOfDay.Evening, TimeOfDay.Night] },
        // once around the middle of the market square
        new("Maid", "maid2.glb", "Idle_Loop", new(43, 12), 0) { Way = [new(43, 12), new(33, 14.5f), new(24, 9), new(25, -2), new(34, -7), new(45, -3), new(48, 5)] }
    ];

    // from the mill to the gate, and from the gate into the forest
    public static readonly Vector2[][] Walls =
    [
        [new(15.0f, 38.8f), new(18.1f, 35.2f), new(21.1f, 33.3f), new(25.3f, 31.6f), new(29.0f, 30.8f), new(35.4f, 30.0f), new(40.9f, 30.0f), new(45.5f, 29.1f), new(49.2f, 28.0f), new(50.3f, 26.9f)],
        [new(59.8f, 24.1f), new(63.5f, 22.4f), new(69.3f, 20.6f), new(76.7f, 19.1f), new(81.5f, 18.4f), new(84.7f, 17.4f), new(88.4f, 15.3f), new(91.0f, 13.4f), new(92.1f, 11.0f), new(93.5f, 7.8f), new(94.6f, 5.4f), new(98.0f, 1.5f), new(104.0f, -2.0f)]
    ];

    // the two open wings: hinge and end
    public static readonly Vector2[][] GateWings = [[new(51.08f, 27.3f), new(55.9f, 29.4f)], [new(59.4f, 24.88f), new(58.4f, 29.6f)]];

    // Like a building, the gate keeps its size when the village is moved together
    public static Vector2 GateToWorld(Vector2 plan)
    {
        Vector2 middle = (Walls[0][^1] + Walls[1][0]) / 2;
        return ToWorld(middle) + plan - middle;
    }

    public static readonly Vector2[] Graveyard = [new(-17.8f, -31.2f), new(-46.2f, -62.4f), new(-70.3f, -42.0f), new(-40.0f, -10.6f), new(-36.9f, -13.5f), new(-34.5f, -12.7f)];

    // the open wing in the fence: hinge and end
    public static readonly Vector2[] MeadowGate = [new(-33.3f, -77.3f), new(-31.3f, -75.1f)];

    public static readonly Vector2[][] Fences =
    [
        // meadow of the farm, with an open gate at its back
        [new(-21.4f, -47.7f), new(-42.0f, -70.5f), MeadowGate[0]],
        [new(-30.8f, -79.3f), new(-18.9f, -88.6f), new(11.8f, -51.7f), new(0.7f, -41.8f)],
        // graveyard with its open gate
        Graveyard,
        [new(-31.1f, -17.1f), new(-31.3f, -14.1f)]
    ];

    // The small black rectangle at the church, around (-18.6, -2.4), are the steps to its side entrance: see TimberHouse.SideSteps

    public const float WayWidth = 4.6f;
    public static readonly Vector2[][] Ways =
    [
        // from the northwest to the market square
        [new(-110, -135), new(-95, -118), new(-83.1f, -101.9f), new(-77.0f, -94.9f), new(-70.3f, -87.9f), new(-64.5f, -80.9f), new(-56.5f, -73.9f), new(-47.0f, -66.9f), new(-38.1f, -59.9f),
            new(-31.2f, -52.9f), new(-25.2f, -45.9f), new(-18.5f, -38.9f), new(-10.5f, -31.9f), new(-6.5f, -25), new(-1, -14), new(6, -4)],
        // from the northeast to the houses
        [new(108, -135), new(97, -118), new(87, -101.9f), new(81, -94), new(77.5f, -87), new(76.4f, -81.9f), new(75.2f, -76.9f), new(72.0f, -71.9f), new(67.5f, -66.9f), new(63, -61.9f), new(60, -56)],
        // from the west along the river to the market square
        [new(-140, -18), new(-118, -8), new(-101.9f, 0.5f), new(-93.9f, 4.0f), new(-85.9f, 10.0f), new(-77.9f, 17.7f), new(-69.9f, 26.0f), new(-61.9f, 32.9f), new(-53.9f, 38.1f),
            new(-45.9f, 41.1f), new(-37.9f, 42.9f), new(-29.9f, 43.0f), new(-21.9f, 41.5f), new(-13.9f, 38.0f), new(-4, 33.0f), new(6, 28)],
        // from the market square through the gate to the jetty
        [new(54.4f, 18), new(55.4f, 24), new(56.8f, 29.6f), new(57.4f, 35.6f), new(58.2f, 43)],
        // to the tavern and to the town hall
        [new(24.5f, -22), new(26.5f, -10)],
        [new(46.5f, -26), new(46.5f, -14)]
    ];

    public static readonly Vector2[] MarketSquare =
    [
        new(-0.6f, -10.2f), new(10.0f, -4.9f), new(19.5f, -6.5f), new(28.0f, -14.4f), new(46.0f, -16.5f), new(56.6f, -12.3f), new(66.1f, -4.9f), new(71.4f, 3.6f), new(70.4f, 10.0f),
        new(64.0f, 15.3f), new(54.5f, 22.7f), new(43.9f, 23.2f), new(29.0f, 25.9f), new(16.3f, 30.1f), new(4.7f, 32.8f), new(-0.6f, 29.0f), new(-10.2f, 26.4f), new(-10.2f, 23.2f),
        new(-1.7f, 19.5f), new(2.0f, 14.2f), new(1.5f, 6.8f), new(-2.8f, -0.6f)
    ];

    // the yellow place behind the tavern
    public static readonly Vector2[] Yard = [new(11.6f, -72.7f), new(22.7f, -73.2f), new(26.4f, -62.1f), new(26.4f, -52.6f), new(21.6f, -52.0f), new(15.3f, -60.0f), new(11.0f, -67.4f)];

    // The northern bank of the river, downstream: from east to west. The first and the last points are outside of the plan.
    public static readonly Vector2[] NorthBank =
    [
        new(560, -40), new(430, -50), new(320, -72), new(235, -72), new(185, -62), new(150, -44), new(128, -24), new(112, -4),
        new(101.6f, 6.4f), new(95.6f, 11.7f), new(91.6f, 20.6f), new(89.6f, 27.5f), new(83.6f, 39.7f), new(77.6f, 43.7f), new(71.6f, 45.9f), new(65.6f, 47.0f), new(59.6f, 47.8f), new(53.6f, 47.5f),
        new(41.6f, 46.1f), new(29.6f, 44.4f), new(23.6f, 43.9f), new(17.6f, 44.1f), new(11.6f, 45.0f), new(5.6f, 46.2f), new(-0.4f, 48.9f), new(-6.4f, 51.9f), new(-12.4f, 55.6f), new(-18.4f, 57.4f),
        new(-30.4f, 58.0f), new(-42.4f, 56.4f), new(-54.4f, 51.3f), new(-60.4f, 47.8f), new(-66.4f, 41.9f), new(-72.4f, 33.6f), new(-78.4f, 26.3f), new(-84.4f, 18.7f), new(-90.4f, 12.1f),
        new(-96.4f, 8.7f), new(-102.4f, 6.1f), new(-130, -4), new(-165, -13), new(-215, -12), new(-290, 5), new(-400, 30), new(-560, 20)
    ];

    // The village without the forest around it. In the south the river is the border.
    public static readonly Vector2[] Clearing =
    [
        new(-108.8f, -3.3f), new(-99.2f, -5.4f), new(-94.4f, -7.0f), new(-93.4f, -17.6f), new(-94.4f, -28.2f), new(-93.9f, -38.8f), new(-90.7f, -45.2f), new(-81.2f, -49.9f), new(-72.7f, -52.6f),
        new(-67.4f, -60.0f), new(-65.8f, -73.8f), new(-63.2f, -77.5f), new(-56.8f, -79.6f), new(-56.8f, -88.6f), new(-53.6f, -93.4f), new(-43.0f, -95.0f), new(-34.6f, -96.6f), new(-21.8f, -95.5f),
        new(-12.3f, -93.4f), new(-7.0f, -96.6f), new(14.2f, -97.1f), new(28.0f, -96.0f), new(34.3f, -95.5f), new(36.5f, -91.8f), new(42.8f, -88.1f), new(49.2f, -91.8f), new(56.6f, -93.9f),
        new(63.0f, -92.9f), new(69.3f, -91.3f), new(76.7f, -90.7f), new(80.5f, -83.3f), new(77.3f, -78.0f), new(83.1f, -71.7f), new(88.4f, -68.5f), new(90.0f, -60.0f), new(92.6f, -55.8f),
        new(93.2f, -38.8f), new(90.0f, -29.3f), new(93.7f, -24.0f), new(93.7f, -14.4f), new(86.8f, -10.2f), new(86.3f, 2.5f), new(87.9f, 8.9f), new(93.7f, 8.4f), new(102.4f, 6.8f),
        new(105.4f, 77.8f), new(-108.8f, 77.8f)
    ];

    // Grass in the market square, around the oak and the linden. Their number is also in ground.frag.glsl
    public static readonly (Vector2 Center, float Radius)[] Beds = [(new(22.1f, 15.8f), 3.9f), (new(49.5f, -3.2f), 2.8f)];

    // Things that do not stand at a house (there they are placed by themselves, see Things.cs). Angle in degrees
    public static readonly (Thing Thing, Vector2 Position, float Angle)[] Things =
    [
        (Thing.FireBasket, new(27, -6), 0), (Thing.FireBasket, new(53, 9), 0),
        (Thing.Cart, new(63, 6.5f), 35), (Thing.Cart, new(-25.5f, -76.5f), 120), (Thing.Barrels, new(61.8f, 41.5f), 20), (Thing.Crates, new(54.3f, 41.6f), -15),
        (Thing.Barrels, new(-10.2f, 46.6f), 180), (Thing.Crates, new(-8.0f, 46.6f), 180), (Thing.FlourSacks, new(-2.3f, 47.4f), 180),
        (Thing.Haystack, new(-20.5f, -81.5f), 0),
        // a stone to sit on: in front of the town wall, or behind the gate
        (Thing.Rock, new(63.0f, 30.6f), -20)
        // (Thing.Rock, new(62.0f, 20.6f), 160)
    ];

    // Single trees in the village. Height in meters; every tree has its own shape
    public static readonly Tree[] Trees =
    [
        // market square: the old oak and a linden
        new(Species.Oak, new(22.1f, 15.8f), 14.5f), new(Species.Linden, new(49.5f, -3.2f), 10.5f),
        // meadow
        new(Species.Apple, new(-37.2f, -88.5f), 5.6f), new(Species.Apple, new(-19.9f, -76.9f), 6.2f), new(Species.Apple, new(-29.6f, -67.8f), 5.2f), new(Species.Apple, new(-9.6f, -69.5f), 6),
        // graveyard
        new(Species.Linden, new(-45.9f, -46.3f), 11.5f), new(Species.Oak, new(-47.3f, -30.4f), 11),
        // at the river
        new(Species.Birch, new(-66.8f, 11.6f), 11), new(Species.Birch, new(-70.8f, 16.4f), 9.5f), new(Species.Birch, new(-64.5f, 21.4f), 12),
        // Willows between the wall and the river, close together: one can hide below them
        new(Species.Willow, new(22.5f, 38.5f), 6.6f), new(Species.Willow, new(25.5f, 40.8f), 5.8f), new(Species.Willow, new(26.6f, 37.4f), 6.9f),
        new(Species.Willow, new(29.4f, 39.8f), 6.1f), new(Species.Willow, new(31.0f, 36.8f), 6.4f)
    ];

    // One can walk this far from the middle of the plan, and where the ways leave it the hero has a thought (see Thoughts.cs)
    public const float HalfSize = 100;
    public static readonly Vector2[] Exits = [new(-81.5f, -100), new(85.6f, -100), new(-100, 1.3f)];
}
