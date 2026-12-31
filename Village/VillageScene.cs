using Engine.Geometry;
using Engine.Materials;
using Engine.OpenGL;
using Engine.Scenes;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Puts everything into the scene: from here on it lies on the graphics card.
internal sealed class VillageScene : IDisposable
{
    private readonly Scene _scene;
    private readonly List<Mesh> _meshes = new();
    private readonly List<PlantGroup> _groups = new();
    private readonly List<(SceneNode Node, Mesh Mesh, int Goods)> _goods = new();
    private readonly Texture _color = Load("trimsheet_color"), _surface = Load("trimsheet_surface");
    private readonly Texture _pavingColor = Load("paving_color"), _pavingSurface = Load("paving_surface");

    private readonly List<(SceneNode Node, Mesh Mesh, OpenHouse House)> _inside = new();
    private readonly List<(Door Door, int Leaf, OpenHouse House, SceneNode Node, HouseMaterial Material)> _doorLeaves = new();

    public OpenHouse[] Houses { get; }
    public IEnumerable<Door> Doors => _doorLeaves.Select(leaf => leaf.Door).Distinct();
    public Terrain Terrain { get; }
    public Walker Walker { get; }
    public GroundMaterial GroundMaterial { get; }
    public RiverMaterial RiverMaterial { get; } = new();
    public Dictionary<Species, TreeMaterial> TreeMaterials { get; } = new();
    public List<HouseMaterial> HouseMaterials { get; } = new();
    public SceneNode RiverSurface { get; }
    public SceneNode MillWheel { get; }
    public FireLights Fires { get; }
    public Villagers Villagers { get; }

    public VillageScene(Scene scene)
    {
        _scene = scene;
        GroundMaterial = new GroundMaterial(_pavingColor, _pavingSurface);
        var river = new River();
        Terrain = new Terrain(river);
        var buildings = new Buildings(Terrain);
        var forest = new Forest(Terrain);
        Houses = buildings.Houses.ToArray();
        Walker = new Walker(Terrain, new ObstacleGrid(buildings.Obstacles.Concat(forest.Obstacles())), Houses);

        for (int tile = 0; tile < Terrain.Tiles * Terrain.Tiles; tile++)
        {
            Vector2 center = Terrain.TileCenter(tile);
            Add($"Tile {tile}", new Mesh(Terrain.CreateTile(tile)), GroundMaterial, new Vector3(center.X, 0, center.Y));
        }
        foreach (Part part in buildings.Parts) AddPart(part);
        foreach (OpenHouse house in Houses)
            foreach (Door door in house.Doors)
                for (int i = 0; i < door.Hinges.Length; i++)
                {
                    SceneNode leaf = AddPart(new Part("Door", TimberHouse.DoorLeaf(door, i), Vector3.One, door.Hinges[i]) { House = house });
                    leaf.IsStatic = false;
                    _doorLeaves.Add((door, i, house, leaf, (HouseMaterial)leaf.Material!));
                }
        AddPlants([.. forest.Plants, .. buildings.Greenery.Shrubs]);
        foreach ((Vector3 position, MeshData ivy) in buildings.Greenery.Ivy()) Add("Ivy", new Mesh(ivy, [new Vector4(0, 0, 0, 1)]), GetMaterial(Species.Ivy), position);
        MillWheel = AddPart(new Part("Mill wheel", Village.MillWheel.CreateWheel(), Vector3.One, Village.MillWheel.Position));
        MillWheel.IsStatic = false;
        Fires = new FireLights(scene, buildings.Fires);
        Villagers = new Villagers(scene, Terrain);
        Walker.Moving = () => Villagers.Obstacles;
        AddTrees();
        RiverSurface = Add("River", new Mesh(river.CreateSurface()), RiverMaterial, Vector3.Zero);
        RiverSurface.CastShadows = false;
    }

    private static Texture Load(string name) => Texture.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", $"{name}.png"));

    private SceneNode Add(string name, Mesh mesh, Material material, Vector3 position)
    {
        mesh.Name = name;
        _meshes.Add(mesh);
        return _scene.Add(new SceneNode(name, mesh, material) { Position = position, IsStatic = true });
    }

    private SceneNode AddPart(Part part)
    {
        var material = new HouseMaterial(_color, _surface, part.PlasterColor) { House = part.House, IsInside = part.IsInside };
        HouseMaterials.Add(material);
        SceneNode node = Add(part.Name, new Mesh(part.Mesh), material, part.Position);
        node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, part.Angle);
        node.CastShadows = part.CastShadows;
        if (part.IsInside) _inside.Add((node, node.Mesh!, part.House!));
        if (part.Goods > 0) _goods.Add((node, node.Mesh!, part.Goods));
        return node;
    }

    // Trees in the village: every one is different
    private void AddTrees()
    {
        for (int i = 0; i < Layout.Trees.Length; i++)
        {
            Tree tree = Layout.Trees[i];
            Vector2 p = Layout.ToWorld(tree.Position);
            Add($"Tree {i}", new Mesh(TreeShape.Create(tree.Species, i), [new Vector4(0, 0, 0, tree.Height)]), GetMaterial(tree.Species), new Vector3(p.X, Terrain.Height(p), p.Y));
        }
    }

    // Trees of the same kind have the same material
    private TreeMaterial GetMaterial(Species species)
    {
        if (!TreeMaterials.TryGetValue(species, out TreeMaterial? material)) TreeMaterials[species] = material = new TreeMaterial(species);
        return material;
    }

    // The forest: the same trees again and again (instancing), in groups that are drawn with more or less detail. Where nobody can
    // walk the groups are larger and always simple.
    private void AddPlants(List<Plant> plants)
    {
        const float small = 32, large = 128, near = 192;
        var shapes = new Mesh[Forest.Shapes.Length, 3];
        for (int shape = 0; shape < Forest.Shapes.Length; shape++)
            for (int detail = 0; detail < 3; detail++)
            {
                (Species species, int seed) = Forest.Shapes[shape];
                _meshes.Add(shapes[shape, detail] = new Mesh(TreeShape.Create(species, seed, (Detail)detail)));
            }

        foreach (var group in plants.GroupBy(plant =>
        {
            bool isNear = MathF.Max(MathF.Abs(plant.Foot.X), MathF.Abs(plant.Foot.Z)) < near;
            float size = isNear ? small : large;
            return (plant.Shape, isNear, MathF.Floor(plant.Foot.X / size), MathF.Floor(plant.Foot.Z / size));
        }))
        {
            (int shape, bool isNear, _, _) = group.Key;
            // the node is in the middle of its plants, so that the bounding sphere is small
            var middle = new Vector3(group.Average(p => p.Foot.X), group.Average(p => p.Foot.Y), group.Average(p => p.Foot.Z));
            Vector4[] instances = group.Select(p => new Vector4(p.Foot - middle, p.Height)).ToArray();
            Mesh[] meshes = Enumerable.Range(isNear ? 0 : 2, isNear ? 3 : 1).Select(detail => new Mesh(shapes[shape, detail], instances)).ToArray();
            _meshes.AddRange(meshes[..^1]);     // the last one is added with the node
            SceneNode node = Add($"Forest {group.Key}", meshes[^1], GetMaterial(Forest.Shapes[shape].Species), middle);
            _groups.Add(new PlantGroup(node, meshes));
        }
    }

    // 2 = many goods on the market, 1 = few, 0 = nothing. A node without a mesh is not drawn.
    public void ShowGoods(int amount)
    {
        foreach ((SceneNode node, Mesh mesh, int goods) in _goods) node.Mesh = goods <= amount ? mesh : null;
    }

    public bool IsInside(Vector3 camera) => Houses.Any(house => house.Contains(camera));

    private void UpdateHouses(Vector3 camera)
    {
        // what is in a house is only drawn when one can see it: from inside, or through the open door
        Fires.VisibleHouses.Clear();
        Fires.VisibleHouses.AddRange(Houses.Where(house => house.Contains(camera) || house.Entrance.Amount > 0 && (house.Entrance.Hinges[0] - camera).Length < 60));
        foreach ((SceneNode node, Mesh mesh, OpenHouse house) in _inside) node.Mesh = Fires.VisibleHouses.Contains(house) ? mesh : null;
        foreach ((Door door, int leaf, OpenHouse house, SceneNode node, HouseMaterial material) in _doorLeaves)
        {
            node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, door.AngleOf(leaf));
            // a closed entrance has daylight on its outside and the light of the room on its inside
            material.House = door != house.Entrance || house.Contains(camera) || door.Amount > 0.5f ? house : null;
        }
        foreach (HouseMaterial material in HouseMaterials)
            if (material.House is OpenHouse house) material.DoorLight = house.Contains(camera) ? house.Entrance.Amount : 1;
    }

    // Where the leaves of the doors are now, for the brush strokes: middle and half of the size
    public IEnumerable<(Matrix4 Place, Vector3 Middle, Vector3 Half)> MovingDoors() =>
        _doorLeaves.Where(leaf => leaf.Door.IsMoving).Select(leaf =>
            (leaf.Node.LocalMatrix, new Vector3(leaf.Door.Size / 2) { X = -0.5f * leaf.Door.Ends[leaf.Leaf] * leaf.Door.Size.X, Z = 0.04f }, new Vector3(leaf.Door.Size / 2) { Z = 0.12f }));

    public void Update(Vector3 camera, float time)
    {
        MillWheel.Rotation = Quaternion.FromAxisAngle(Vector3.UnitZ, Village.MillWheel.Angle(time));
        UpdateHouses(camera);
        Fires.Update(time);
        foreach (PlantGroup group in _groups) group.Update(camera);
    }

    public void Dispose()
    {
        // the groups of trees before the trees whose triangles they use
        foreach (Mesh mesh in Enumerable.Reverse(_meshes)) mesh.Dispose();
        Fires.Dispose();
        Villagers.Dispose();
        _color.Dispose();
        _surface.Dispose();
        _pavingColor.Dispose();
        _pavingSurface.Dispose();
    }
}
