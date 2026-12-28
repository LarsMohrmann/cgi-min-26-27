using Engine.Geometry;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Landscape;

// Tufts of grass and flowers. The whole valley would need millions of them, but one only sees them nearby: there are
// square patches around the camera, new ones are made in front of it and old ones are removed behind it.
internal sealed class Grass : IDisposable
{
    public const float Radius = 72;             // the shader lets the tufts become smaller towards this distance
    private const float PatchSize = 16;
    private const int TuftsPerPatch = 2800, FlowersPerPatch = 50;

    private readonly Scene _scene;
    private readonly GrassMaterial _material;
    private readonly MeshData[] _tufts = [Tuft(1), Tuft(2), Tuft(3)];
    private readonly MeshData _flower = Flower();
    private readonly Dictionary<Vector2i, List<SceneNode>> _patches = new();

    public Grass(Scene scene, GrassMaterial material)
    {
        _scene = scene;
        _material = material;
    }

    // maxNew: how many patches may be made in this frame, so that no frame takes noticeably longer
    public void Update(Vector3 camera, int maxNew = 6)
    {
        Vector2 Middle(Vector2i patch) => new((patch.X + 0.5f) * PatchSize, (patch.Y + 0.5f) * PatchSize);

        foreach (Vector2i old in _patches.Keys.Where(patch => (Middle(patch) - camera.Xz).Length > Radius + 2 * PatchSize).ToArray())
        {
            foreach (SceneNode node in _patches[old]) Remove(node);
            _patches.Remove(old);
        }

        int reach = (int)(Radius / PatchSize) + 1;
        Vector2i center = new((int)MathF.Floor(camera.X / PatchSize), (int)MathF.Floor(camera.Z / PatchSize));
        // the nearest patches first
        var missing = from x in Enumerable.Range(-reach, 2 * reach + 1)
                      from z in Enumerable.Range(-reach, 2 * reach + 1)
                      let patch = center + new Vector2i(x, z)
                      let distance = (Middle(patch) - camera.Xz).Length
                      where distance < Radius + PatchSize * 0.7f && !_patches.ContainsKey(patch)
                      orderby distance
                      select patch;
        foreach (Vector2i patch in missing.Take(maxNew).ToArray()) _patches[patch] = CreatePatch(patch);
    }

    private List<SceneNode> CreatePatch(Vector2i patch)
    {
        var random = new Random(patch.X * 7919 + patch.Y);      // the same patch always looks the same
        Vector2 corner = new(patch.X * PatchSize, patch.Y * PatchSize);
        Vector3 origin = new(corner.X, Terrain.Height(corner.X, corner.Y), corner.Y);
        Func<float, float, float> ground = Terrain.GroundOfPatch(corner, PatchSize);

        List<Vector4> Places(int count, float smallest, float largest)
        {
            var places = new List<Vector4>();
            for (int i = 0; i < count; i++)
            {
                Vector2 p = corner + new Vector2(random.NextSingle(), random.NextSingle()) * PatchSize;
                float size = MathHelper.Lerp(smallest, largest, random.NextSingle()), y = ground(p.X, p.Y);
                // not in the lake and not in the fire; the shader leaves out gravel and rock
                if (y < 0.4f || y > 160 || (p - People.Center).Length < 0.95f || Huts.Covers(p, 0.1f)) continue;
                places.Add(new Vector4(p.X - origin.X, y - origin.Y, p.Y - origin.Z, size));
            }
            return places;
        }

        var nodes = new List<SceneNode>();
        void Add(MeshData shape, List<Vector4> places)
        {
            if (places.Count == 0) return;
            nodes.Add(_scene.Add(new SceneNode("Grass", new Mesh(shape, places.ToArray()) { Name = "grass" }, _material) { Position = origin, CastShadows = false }));
        }
        Add(_tufts[random.Next(_tufts.Length)], Places(TuftsPerPatch, 0.6f, 1.25f));
        Add(_flower, Places(random.Next(FlowersPerPatch), 0.8f, 1.3f));
        return nodes;
    }

    // Texture coordinate: x = 0 at the ground .. 1 at the tip, y = 0 grass, 1 flower (see grass.vert.glsl)
    private static MeshData Tuft(int seed)
    {
        var random = new Random(seed);
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        for (int i = 0; i < 9; i++)
        {
            float angle = random.NextSingle() * MathF.Tau, place = random.NextSingle() * 0.14f, height = 0.15f + 0.17f * random.NextSingle();
            Vector3 lean = new(MathF.Sin(angle), 0, MathF.Cos(angle));
            Blade(vertices, indices, lean * place, lean * height * (0.25f + 0.4f * random.NextSingle()), height, 0.011f);
        }
        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    private static void Blade(List<Vertex> vertices, List<uint> indices, Vector3 foot, Vector3 lean, float height, float halfWidth)
    {
        Vector3 side = Vector3.Cross(lean, Vector3.UnitY).Normalized() * halfWidth, up = Vector3.UnitY * height;
        uint first = (uint)vertices.Count;
        // two at the ground, two in the middle, one at the tip
        vertices.Add(new Vertex(foot - side, Vector3.UnitY, new Vector2(0, 0)));
        vertices.Add(new Vertex(foot + side, Vector3.UnitY, new Vector2(0, 0)));
        vertices.Add(new Vertex(foot - side * 0.8f + up * 0.6f + lean * 0.35f, Vector3.UnitY, new Vector2(0.6f, 0)));
        vertices.Add(new Vertex(foot + side * 0.8f + up * 0.6f + lean * 0.35f, Vector3.UnitY, new Vector2(0.6f, 0)));
        vertices.Add(new Vertex(foot + up + lean, Vector3.UnitY, new Vector2(1, 0)));
        // each triangle twice, in both orders: a blade is visible from both sides
        foreach ((uint a, uint b, uint c) in new (uint, uint, uint)[] { (0, 1, 3), (0, 3, 2), (2, 3, 4) })
            indices.AddRange([first + a, first + b, first + c, first + a, first + c, first + b]);
    }

    private static MeshData Flower()
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        var random = new Random(5);
        for (int i = 0; i < 4; i++)
        {
            Vector3 foot = new(random.NextSingle() * 0.5f - 0.25f, 0, random.NextSingle() * 0.5f - 0.25f);
            Vector3 lean = new(random.NextSingle() * 0.1f - 0.05f, 0, 0.03f);
            float height = 0.24f + 0.12f * random.NextSingle();
            Blade(vertices, indices, foot, lean, height, 0.005f);
            // the blossom: a small flat double cone
            uint first = (uint)vertices.Count;
            Vector3 middle = foot + lean + Vector3.UnitY * height;
            vertices.Add(new Vertex(middle + new Vector3(0, 0.012f, 0), Vector3.UnitY, new Vector2(1, 1)));
            vertices.Add(new Vertex(middle - new Vector3(0, 0.018f, 0), Vector3.UnitY, new Vector2(1, 1)));
            for (int k = 0; k < 6; k++)
            {
                (float sin, float cos) = MathF.SinCos(k * MathF.Tau / 6);
                vertices.Add(new Vertex(middle + new Vector3(sin, 0.3f, cos) * 0.032f, Vector3.UnitY, new Vector2(1, 1)));
            }
            for (uint k = 0; k < 6; k++)
            {
                uint a = first + 2 + k, b = first + 2 + (k + 1) % 6;
                indices.AddRange([first, a, b, first + 1, b, a]);
            }
        }
        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    private void Remove(SceneNode node)
    {
        _scene.Root.RemoveChild(node);
        node.Mesh!.Dispose();
    }

    public void Dispose()
    {
        foreach (SceneNode node in _patches.Values.SelectMany(nodes => nodes)) Remove(node);
        _patches.Clear();
    }
}
