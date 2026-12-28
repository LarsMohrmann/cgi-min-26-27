using Engine.Geometry;
using Engine.Lighting;
using Engine.Materials;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Landscape;

// A group of medieval travelers around a campfire at the southern shore.
internal sealed class People : IDisposable
{
    public static readonly Vector2 Center = new(-14, 183);

    private readonly List<(SceneNode Node, Mesh WithFace, Mesh WithoutFace)> _people = new();
    private readonly List<Mesh> _meshes = new();
    private readonly SceneNode _flames;
    private bool _faces = true;

    // where the sitting man sits
    private static Vector2 Seat => Center + Direction(1.62f) * 1.60f;

    public PointLight FireLight { get; }

    // The people, the fire, and the log with three circles
    public IEnumerable<Obstacle> Obstacles =>
    [
        .. _people.Select(person => new Obstacle(person.Node.Position.Xz, 0.3f)),
        new(Center, 0.65f), .. new[] { -0.55f, 0, 0.55f }.Select(z => new Obstacle(Seat + new Vector2(0, z), 0.22f))
    ];

    // For comparison: from which distance does one notice that the faces are missing?
    public bool Faces
    {
        get => _faces;
        set
        {
            _faces = value;
            foreach (var person in _people) person.Node.Mesh = value ? person.WithFace : person.WithoutFace;
        }
    }

    public People(Scene scene)
    {
        Vector3 warming = new(0.13f, 1.12f, 0.36f), holding = new(0.27f, 1.12f, 0.27f), folded = new(0.03f, 1.06f, 0.20f);

        // angle around the fire (0 = north, the face to the south), distance, colors: skin, hair, cloth, second cloth
        Add(scene, -0.62f, 1.75f, new() { Height = 1.80f, Helmet = true, Beard = true, Cloak = true, Sword = true, Spear = true, Width = 1.08f, RightHand = holding, Look = new(0.25f, 0.05f) },
            "c99272", "4a3020", "7d8288", "8e2a22");
        Add(scene, -0.12f, 1.95f, new() { Height = 1.66f, Hem = 0.05f, HemWidth = 0.31f, Width = 0.88f, LongHair = true, LeftHand = warming, RightHand = warming, Look = new(-0.2f, 0.12f) },
            "e0ae8c", "9a4a1c", "2f5f86", "d8c79a");
        Add(scene, 0.36f, 1.85f, new() { Height = 1.72f, Hem = 0.06f, HemWidth = 0.29f, Hood = true, LeftHand = folded, RightHand = folded, Look = new(0.1f, 0.18f) },
            "d3a07e", "6b5a48", "5d4632", "5d4632");
        Add(scene, 0.92f, 1.80f, new() { Height = 1.76f, StrawHat = true, Beard = true, Staff = true, RightHand = holding, Look = new(-0.15f, 0.08f) },
            "b97f5c", "8b7a66", "71804a", "c9a75c");
        Add(scene, -1.45f, 1.65f, new() { Height = 1.60f, Hem = 0.05f, HemWidth = 0.33f, Headscarf = true, LeftHand = warming, RightHand = folded, Look = new(0.3f, 0.1f) },
            "dba98a", "5a4030", "8a3f4c", "c8b48c");
        Add(scene, 1.62f, 1.55f, new() { Height = 1.74f, Sits = true, LeftHand = warming, RightHand = warming, Look = new(-0.3f, 0.05f) },
            "c08a66", "2a211c", "a8662c", "4a4a50");
        Add(scene, -1.05f, 1.35f, new() { Height = 1.12f, HeadSize = 1.32f, Hem = 0.58f, HemWidth = 0.22f, LeftHand = warming, Look = new(0.1f, 0.05f) },
            "e6b795", "c08a3e", "5d8a5a", "6b5038");

        Vector3 center = new(Center.X, Terrain.Height(Center.X, Center.Y), Center.Y);
        AddMesh(scene, "Campfire", CampWood(), new FigureMaterial(Colors("6e6a66", "000000", "000000", "000000", "3f2a1b", "000000")), center);
        AddMesh(scene, "Log", Log(), new FigureMaterial(Colors("000000", "000000", "000000", "000000", "5a4330", "000000")), new Vector3(Seat.X, Terrain.Height(Seat.X, Seat.Y), Seat.Y));
        _flames = AddMesh(scene, "Flames", Flames(), new FigureMaterial(Colors("ff5a12", "ffb030", "000000", "000000", "000000", "000000")) { Glow = 4 }, center);
        _flames.CastShadows = false;
        FireLight = new PointLight { Position = center + new Vector3(0, 0.75f, 0), Radius = 9 };
    }

    // The fire flickers: several waves that never repeat together
    public void Update(float time)
    {
        float flicker = 0.85f + 0.10f * MathF.Sin(time * 11) + 0.08f * MathF.Sin(time * 17.3f + 1) + 0.05f * MathF.Sin(time * 29.1f + 2);
        FireLight.DiffuseColor = FireLight.SpecularColor = new Vector3(5.5f, 2.3f, 0.75f) * flicker;
        _flames.Scale = new Vector3(1.05f - 0.1f * flicker, 0.75f + 0.35f * flicker, 1.05f - 0.1f * flicker);
        _flames.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, time * 0.8f);
    }

    private static Vector2 Direction(float angle) => new(MathF.Sin(angle), -MathF.Cos(angle));

    private void Add(Scene scene, float angle, float distance, PersonShape shape, params string[] colors)
    {
        Vector2 place = Center + Direction(angle) * distance;
        var withFace = new Mesh(FigureShapes.Person(shape, true)) { Name = $"person {_people.Count}" };
        var withoutFace = new Mesh(FigureShapes.Person(shape, false)) { Name = $"person {_people.Count} without face" };
        _meshes.AddRange([withFace, withoutFace]);
        var node = scene.Add(new SceneNode($"Person {_people.Count}", withFace, new FigureMaterial(Colors([.. colors, "4b3322", "b9bcc2"])))
        {
            Position = new Vector3(place.X, Terrain.Height(place.X, place.Y), place.Y),
            Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, -angle)      // looks to the fire
        });
        _people.Add((node, withFace, withoutFace));
    }

    private SceneNode AddMesh(Scene scene, string name, MeshData data, Material material, Vector3 position)
    {
        var mesh = new Mesh(data) { Name = name };
        _meshes.Add(mesh);
        return scene.Add(new SceneNode(name, mesh, material) { Position = position });
    }

    private static MeshData CampWood()
    {
        var shape = new FigureShapes();
        for (int i = 0; i < 6; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / 6);
            shape.Tube([(new(sin * 0.34f, 0.03f, cos * 0.34f), new(0.045f), 0), (new(-sin * 0.05f, 0.36f, -cos * 0.05f), new(0.035f), 0)], Part.Leather, 8);
        }
        for (int i = 0; i < 11; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / 11);
            shape.Ball(new(sin * 0.52f, 0.04f, cos * 0.52f), new(0.10f + 0.03f * (i % 3), 0.09f + 0.02f * (i % 2), 0.10f), Part.Skin);
        }
        return shape.Finish();
    }

    private static MeshData Log()
    {
        var shape = new FigureShapes();
        shape.Tube([(new(-0.05f, 0.21f, -0.7f), new(0.20f), 0.03f), (new(0.05f, 0.21f, 0.7f), new(0.21f), 0.03f)], Part.Leather, 24);
        return shape.Finish();
    }

    public static MeshData Flames()
    {
        var shape = new FigureShapes();
        for (int i = 0; i < 7; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * 2.4f);
            float r = i == 0 ? 0 : 0.13f, h = i == 0 ? 0.85f : 0.42f + 0.07f * (i % 4);
            shape.Tube([(new(sin * r, 0.08f, cos * r), new(0.04f), 0), (new(sin * r * 1.1f, 0.08f + h * 0.3f, cos * r * 1.1f), new(0.085f), 0),
                (new(sin * r * 0.7f, 0.08f + h * 0.65f, cos * r * 0.7f), new(0.045f), 0), (new(sin * r * 0.9f, 0.08f + h, cos * r * 0.9f), new(0.003f), 0)], i % 2 == 0 ? Part.Hair : Part.Skin, 10);
        }
        return shape.Finish();
    }

    // Colors as in HTML; the last two parts are the same for everyone: white of the eyes and dark
    public static Vector3[] Colors(params string[] colors) => [.. colors.Append("e9e4da").Append("2a1a16").Select(c =>
    {
        int v = Convert.ToInt32(c, 16);
        return new Vector3(v >> 16, (v >> 8) & 255, v & 255) / 255;
    })];

    public void Dispose()
    {
        foreach (Mesh mesh in _meshes) mesh.Dispose();
    }
}
