using Engine.Animation;
using Engine.Gltf;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Somebody who lives in the village. The figure comes from a .glb file, see Assets/people.py. Angle: where they look, in degrees on
// the plan, 0 = north, clockwise. Who sits: the position is the middle of the seat
internal sealed record Villager(string Name, string Model, string Animation, Vector2 Position, float Angle)
{
    public bool Sits => Animation.StartsWith("Sitting");
    public Vector2[]? Way { get; init; }    // places on the plan where they walk again and again, in a circle
}

// Where somebody is who walks a closed way. The corners are round, because the way is a curve (Catmull-Rom spline). No OpenGL here.
internal sealed class Stroll
{
    // How fast the feet of "Walk_Loop" go over the ground: 1.3 meters in 1.33 seconds. With another speed they would slide,
    // so the animation is slowed down by the same Pace.
    public const float Pace = 0.85f, Speed = 0.975f * Pace;
    private const float Politeness = 1.3f;  // meters to somebody who stands in the way

    private readonly Vector2[] _points;     // on the curve, close to each other
    private float _walked, _speed;

    public Vector2 Position { get; private set; }
    public Vector2 Direction { get; private set; }
    public bool IsWaiting { get; private set; }

    public Stroll(Vector2[] corners)
    {
        var points = new List<Vector2>();
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 Corner(int k) => corners[(i + k + corners.Length) % corners.Length];
            for (float t = 0; t < 0.999f; t += 0.02f)
                points.Add(0.5f * (2 * Corner(0) + (Corner(1) - Corner(-1)) * t + (2 * Corner(-1) - 5 * Corner(0) + 4 * Corner(1) - Corner(2)) * t * t
                    + (3 * Corner(0) - Corner(-1) - 3 * Corner(1) + Corner(2)) * t * t * t));
        }
        points.Add(points[0]);
        _points = points.ToArray();
        Update(0, new Vector2(float.MaxValue));
    }

    public void Update(float deltaTime, Vector2 hero)
    {
        Vector2 toHero = hero - Position;
        // waits a little longer than necessary, so that nobody starts and stops all the time
        IsWaiting = toHero.Length < (IsWaiting ? Politeness + 0.3f : Politeness) && Vector2.Dot(toHero, Direction) > 0;
        _speed = MathHelper.Lerp(_speed, IsWaiting ? 0 : Speed, 1 - MathF.Exp(-8 * deltaTime));
        _walked += _speed * deltaTime;
        Position = At(_walked);
        Direction = (At(_walked + 0.5f) - Position).Normalized();
    }

    private Vector2 At(float distance)
    {
        distance %= Length;
        for (int i = 1; i < _points.Length; i++)
        {
            float piece = (_points[i] - _points[i - 1]).Length;
            if (distance <= piece) return Vector2.Lerp(_points[i - 1], _points[i], distance / piece);
            distance -= piece;
        }
        return _points[0];
    }

    public float Length => _points.Zip(_points.Skip(1), (a, b) => (b - a).Length).Sum();
}

// All people of the village: loads their figures and moves them.
internal sealed class Villagers : IDisposable
{
    private const float BodyRadius = 0.3f;
    private const float StandingPace = 0.5f;    // the animations are made for a game with fights, here nobody is in a hurry

    private sealed record Person(GltfResources Model, string Animation, Animator Animator, SceneNode Node, Stroll? Stroll);

    // In a room most of the light of the sky is missing: occlusion in the green channel, see GBufferMaterial.MaskMap
    private readonly Texture _roomLight = Texture.FromColor(0, 40, 0, 40);
    private readonly Dictionary<(string Name, bool IsInside), GltfResources> _models = new();
    private readonly List<Person> _people = new();
    private readonly Terrain _terrain;

    // Nobody can walk through them
    public IEnumerable<Obstacle> Obstacles => _people.Select(person => new Obstacle(person.Node.Position.Xz, BodyRadius));

    public Villagers(Scene scene, Terrain terrain)
    {
        _terrain = terrain;
        foreach (Villager villager in Layout.Villagers)
        {
            Vector2 place = Layout.ToWorld(villager.Position);
            bool isInside = Buildings.FloorAt(place) is not null;
            if (!_models.TryGetValue((villager.Model, isInside), out GltfResources? model))
            {
                _models[(villager.Model, isInside)] = model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", villager.Model)).Upload();
                if (isInside)
                    foreach (GBufferMaterial material in model.Materials.Values) material.MaskMap = _roomLight;
            }

            var animator = new Animator(model.Skeleton!);
            animator.Play(model.Animations[villager.Animation]);
            animator.Time = 0.9f * _people.Count;       // not all in step
            SceneNode node = scene.Add(model.CreateNode(villager.Name, animator));
            float angle = MathHelper.DegreesToRadians(villager.Angle);
            Stand(node, place, new Vector2(MathF.Sin(angle), -MathF.Cos(angle)));
            _people.Add(new Person(model, villager.Animation, animator, node, villager.Way is null ? null : new Stroll(Layout.ToWorld(villager.Way))));
        }
    }

    private void Stand(SceneNode node, Vector2 place, Vector2 direction)
    {
        node.Position = new Vector3(place.X, MathF.Max(_terrain.Height(place), Buildings.FloorAt(place) ?? 0), place.Y);
        node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Y));     // figures look along +z
    }

    public void Update(float deltaTime, Vector2 hero)
    {
        foreach (Person person in _people)
        {
            if (person.Stroll is Stroll stroll)
            {
                stroll.Update(deltaTime, hero);
                Stand(person.Node, stroll.Position, stroll.Direction);
            }
            bool isWalking = person.Stroll is { IsWaiting: false };
            person.Animator.Play(person.Model.Animations[isWalking ? "Walk_Loop" : person.Animation]);
            person.Animator.Update(deltaTime * (isWalking ? Stroll.Pace : StandingPace));
        }
    }

    // Those who walk take their brush strokes with them. Like MovingDoors: place, middle and half of the size
    public IEnumerable<(Matrix4 Place, Vector3 Middle, Vector3 Half)> Walking() =>
        _people.Where(person => person.Stroll is not null).Select(person => (person.Node.LocalMatrix, new Vector3(0, 0.95f, 0), new Vector3(0.45f, 1, 0.6f)));

    public void Dispose()
    {
        foreach (GltfResources model in _models.Values) model.Dispose();
        _roomLight.Dispose();
    }
}
