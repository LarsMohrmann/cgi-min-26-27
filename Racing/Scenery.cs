using Engine.Gltf;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Racing;

// Everything beside the track that moves: the crowd, wind turbines, Ferris wheel, balloons, seagulls and
// clouds. All movements are simple functions of the time.
internal sealed class Scenery
{
    private const int GullsPerFlock = 5;

    private readonly List<(SceneNode Node, float Speed)> _rotors = new();
    private readonly SceneNode? _ferrisWheel;
    private readonly List<(SceneNode Node, Vector3 Place, float Phase)> _balloons = new();
    private readonly List<(SceneNode Node, Vector3 Place, float Speed)> _clouds = new();
    private readonly List<(SceneNode Node, SceneNode Left, SceneNode Right)> _gulls = new();
    private readonly SceneNode[] _crowd;
    private readonly IReadOnlyList<Vector3> _flocks;
    private readonly SceneNode? _train;
    private readonly (Vector3 From, Vector3 To) _rails;
    private readonly GltfResources? _trainModel;

    public Scenery(Scene scene, string name, Track track, Func<string, GltfResources> load)
    {
        var random = new Random(5);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
        SceneNode Create(GltfResources model, string name, bool shadow = true)
        {
            SceneNode node = scene.Add(model.CreateNode(name));
            foreach (SceneNode part in node.Children.Prepend(node)) part.CastShadows = shadow;
            return node;
        }

        _crowd = [Create(load($"{name}_crowd0.glb"), "Crowd 0"), Create(load($"{name}_crowd1.glb"), "Crowd 1")];

        GltfResources rotor = load("rotor.glb");
        foreach (Vector3 place in track.Turbines)
        {
            SceneNode node = Create(rotor, "Rotor");
            node.Position = place;
            _rotors.Add((node, Next(0.8f, 1.3f)));
        }

        if (track.FerrisWheel is Vector3 center)
        {
            _ferrisWheel = Create(load("ferris.glb"), "Ferris wheel");
            _ferrisWheel.Position = center;
        }

        GltfResources[] balloons = [load("balloon0.glb"), load("balloon1.glb"), load("balloon2.glb")];
        for (int i = 0; i < track.Balloons.Count; i++)
            _balloons.Add((Create(balloons[i % 3], "Balloon", false), track.Balloons[i], Next(0, 6)));

        if (track.Train is (Vector3, Vector3) rails)
        {
            _rails = rails;
            _trainModel = load("train.glb");
            _train = Create(_trainModel, "Train");
            Vector3 way = rails.To - rails.From;
            _train.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, -MathF.Atan2(way.Z, way.X));
        }

        GltfResources[] clouds = [load("cloud0.glb"), load("cloud1.glb"), load("cloud2.glb")];
        for (int i = 0; i < 18; i++)
        {
            SceneNode node = Create(clouds[i % 3], "Cloud", false);
            node.Scale = new Vector3(Next(0.9f, 2.2f));
            node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, Next(0, 6));
            _clouds.Add((node, new Vector3(Next(-900, 900), Next(150, 230), Next(-900, 700)), Next(2.5f, 5)));
        }

        GltfResources body = load("gull.glb"), wing = load("gull_wing.glb");
        _flocks = track.Flocks;
        for (int i = 0; i < _flocks.Count * GullsPerFlock; i++)
        {
            SceneNode node = Create(body, "Gull", false);
            SceneNode right = node.AddChild(wing.CreateNode("Wing")), left = node.AddChild(wing.CreateNode("Wing"));
            right.CastShadows = left.CastShadows = false;
            _gulls.Add((node, left, right));
        }
    }

    public void SetLampStrength(float strength)
    {
        if (_trainModel is not null) _trainModel.Materials["glow"].EmissionStrength = strength;
    }

    // excitement: 0 = the crowd sits still, 1 = everybody jumps
    public void Update(float time, float excitement)
    {
        for (int i = 0; i < 2; i++)
            _crowd[i].Position = new Vector3(0, MathF.Abs(MathF.Sin(time * 5.5f + i * MathF.PI / 2)) * 0.38f * excitement, 0);

        foreach ((SceneNode node, float speed) in _rotors) node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, time * speed % MathF.Tau);
        if (_ferrisWheel is not null) _ferrisWheel.Rotation = Quaternion.FromAxisAngle(Vector3.UnitZ, time * 0.12f % MathF.Tau);

        foreach ((SceneNode node, Vector3 place, float phase) in _balloons)
            node.Position = place + new Vector3(MathF.Sin(time * 0.05f + phase) * 22, MathF.Sin(time * 0.21f + phase * 2) * 4, MathF.Cos(time * 0.04f + phase) * 16);

        if (_train is not null)
        {
            // back and forth between the two stations, with a break at both ends
            float part = Math.Clamp(MathF.Abs(time / 34 % 2 - 1) * 1.2f - 0.1f, 0, 1);
            part = part * part * (3 - 2 * part);        // starts and brakes gently
            _train.Position = Vector3.Lerp(_rails.From, _rails.To, part);
        }

        // clouds that leave the picture on one side come back on the other
        foreach ((SceneNode node, Vector3 place, float speed) in _clouds)
            node.Position = place with { X = (place.X + 900 + time * speed) % 1800 - 900 };

        for (int i = 0; i < _gulls.Count; i++)
        {
            (SceneNode node, SceneNode left, SceneNode right) = _gulls[i];
            int flock = i / GullsPerFlock;
            float number = i % GullsPerFlock;
            // each flock circles above a part of the coast, the birds one behind the other
            Vector3 center = _flocks[flock];
            float radius = 26 + number * 2.2f, angle = time * 0.42f + flock * 2 - number * 0.19f;
            node.Position = center + new Vector3(MathF.Cos(angle) * radius, MathF.Sin(time * 0.7f + number) * 1.8f, MathF.Sin(angle) * radius);
            // looks along the circle and leans into it
            node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, -angle - MathF.PI / 2) * Quaternion.FromAxisAngle(Vector3.UnitX, 0.35f);

            // a few beats, then gliding
            float beat = Math.Clamp(MathF.Sin(time * 0.9f + number * 1.7f) * 2 + 0.6f, 0, 1);
            float flap = MathF.Sin(time * 11 + number * 2) * 0.65f * beat + 0.12f;
            right.Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, -flap);
            left.Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, flap);
            left.Scale = new Vector3(1, 1, -1);     // mirrored
        }
    }
}
