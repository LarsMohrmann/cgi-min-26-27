using Engine;
using Engine.Deferred;
using Engine.Geometry;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Landscape;

// Two medieval huts near the campfire. A fire burns inside, its light falls through doors and windows (hutlight.frag.glsl).
internal sealed class Huts : IDisposable
{
    // place, angle (0 = the door looks to the south) and shape
    private static readonly (Vector2 Place, float Angle, HutShape Shape)[] All =
    [
        (new(-22.0f, 173.5f), 0.50f, new HutShape()),
        (new(-6.0f, 171.5f), -0.42f, new HutShape { HalfWidth = 1.7f, HalfLength = 2.1f, WallHeight = 2.1f, RidgeHeight = 3.8f, PlankWalls = true })
    ];

    private readonly List<Mesh> _meshes = new();
    private readonly List<(HutShape Shape, Matrix4 World, SceneNode Flames)> _huts = new();
    private readonly HutLightMaterial _light = new();
    private float _flicker = 1;

    public Huts(Scene scene)
    {
        var flames = new Mesh(People.Flames()) { Name = "flames in a hut" };
        _meshes.Add(flames);
        var flameMaterial = new FigureMaterial(People.Colors("ff5a12", "ffb030", "000000", "000000", "000000", "000000")) { Glow = 3 };
        foreach ((Vector2 place, float angle, HutShape shape) in All)
        {
            var mesh = new Mesh(HutShapes.Create(shape)) { Name = $"hut {_huts.Count}" };
            _meshes.Add(mesh);
            Matrix4 world = Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(place.X, Floor(place, angle, shape), place.Y);
            Quaternion rotation = Quaternion.FromAxisAngle(Vector3.UnitY, angle);
            scene.Add(new SceneNode(mesh.Name, mesh, new HutMaterial()) { Position = world.ExtractTranslation(), Rotation = rotation, IsStatic = true });
            SceneNode fire = scene.Add(new SceneNode($"Fire in {mesh.Name}", flames, flameMaterial)
            {
                Position = Vector3.TransformPosition(shape.Fire, world), Rotation = rotation, CastShadows = false
            });
            _huts.Add((shape, world, fire));
        }
    }

    // The floor lies a little above the highest corner of the ground
    private static float Floor(Vector2 place, float angle, HutShape shape)
    {
        Matrix4 world = Matrix4.CreateRotationY(angle) * Matrix4.CreateTranslation(place.X, 0, place.Y);
        return new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }.Max(corner =>
        {
            Vector3 p = Vector3.TransformPosition(new(corner.Item1 * shape.HalfWidth, 0, corner.Item2 * shape.HalfLength), world);
            return Terrain.Height(p.X, p.Z);
        }) + 0.12f;
    }

    // From the coordinates of the huts into the world
    public static IEnumerable<Obstacle> Obstacles() => All.SelectMany(hut => hut.Shape.Obstacles().Select(o =>
        o with { Center = hut.Place + Obstacle.Turn(o.Center, hut.Angle), Angle = o.Angle + hut.Angle }));

    // The height of the floor at this place, or of the step in front of the door; null outside of the huts
    public static float? FloorAt(Vector2 p)
    {
        foreach ((Vector2 place, float angle, HutShape shape) in All)
        {
            Vector2 local = Obstacle.Turn(p - place, -angle);
            float front = shape.HalfLength + HutShape.WallThickness;
            if (MathF.Abs(local.X) < shape.HalfWidth + HutShape.WallThickness && MathF.Abs(local.Y) < front) return Floor(place, angle, shape);
            if (MathF.Abs(local.X - shape.Door.Center.X) < 0.8f && local.Y > 0 && local.Y < front + 0.65f) return Floor(place, angle, shape) - 0.11f;
        }
        return null;
    }

    // Is this place inside of a hut or closer to one than 'distance'? Nothing grows there.
    public static bool Covers(Vector2 p, float distance) => All.Any(hut =>
    {
        (float sin, float cos) = MathF.SinCos(hut.Angle);
        Vector2 d = p - hut.Place;
        return MathF.Abs(d.X * cos - d.Y * sin) < hut.Shape.HalfWidth + HutShape.WallThickness + distance
            && MathF.Abs(d.X * sin + d.Y * cos) < hut.Shape.HalfLength + HutShape.WallThickness + distance;
    });

    // From the coordinates of the first hut into the world, for the camera
    public Vector3 ToWorld(Vector3 position) => Vector3.TransformPosition(position, _huts[0].World);

    public void Update(float time)
    {
        _flicker = 0.92f + 0.05f * MathF.Sin(time * 9) + 0.04f * MathF.Sin(time * 15.7f + 1);
        foreach (var hut in _huts) hut.Flames.Scale = new Vector3(0.95f, 0.45f + 0.25f * _flicker, 0.7f);
    }

    // For the light pass of a deferred renderer
    public void DrawLights(DeferredRendering deferred, Camera camera)
    {
        foreach (var hut in _huts)
        {
            _light.GBuffer = deferred.GBuffer;
            _light.Hut = hut.Shape;
            _light.WorldToHut = hut.World.Inverted();
            _light.Color = new Vector3(15, 7.2f, 2.7f) * _flicker;
            deferred.DrawFullscreen(_light, camera, additive: true);
        }
    }

    public void Dispose()
    {
        foreach (Mesh mesh in _meshes) mesh.Dispose();
    }
}
