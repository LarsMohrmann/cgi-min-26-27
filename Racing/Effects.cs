using System.Text.Json;
using Engine;
using Engine.Geometry;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Racing;

// Everything that flies around. Grass and sparks are single colored triangles that tumble through the air; smoke
// and dust are transparent low-poly clouds. Also the black marks on the road. Everything is calculated on the
// CPU and drawn with one draw call per material.
internal sealed class Effects : IDisposable
{
    private const int MaxParticles = 2400;
    private const int MaxMarks = 2500;      // pieces of tire marks; the oldest ones disappear

    private struct Particle
    {
        public Vector3 Position, Velocity, Axis;
        public Vector2 Color;
        public float Age, Life, Size, Gravity, Drag, Spin, Ground;
        public bool Glows;
    }

    // Smoke and dust: a rough low-poly ball, transparent
    private struct Cloud
    {
        public Vector3 Position, Velocity, Color;
        public float Age, Life, Size, Alpha, Ground, Turn, Spin;
        public int Shape;
    }

    private const int MaxClouds = 420;
    private static readonly Vector3[][] Shapes = Enumerable.Range(0, 5).Select(CreateShape).ToArray();
    private readonly Cloud[] _clouds = new Cloud[MaxClouds];
    private int _nextCloud;
    private readonly List<(float Distance, int Index)> _order = new();
    private readonly Vertex[] _cloudVertices = new Vertex[MaxClouds * 60 + MaxParticles * 6];
    private readonly Mesh _cloudMesh = Mesh.CreateDynamic(MaxClouds * 60 + MaxParticles * 6);
    private readonly SmokeMaterial _smoke = new();

    private readonly Particle[] _particles = new Particle[MaxParticles];
    private int _next;

    private readonly Vertex[] _marks = new Vertex[MaxMarks * 6];
    private int _markCount, _nextMark;
    private bool _marksChanged;
    private readonly Dictionary<(Car, int), Vector3> _lastMark = new();

    private readonly Vertex[] _vertices = new Vertex[MaxParticles * 6];
    private readonly Mesh _solidMesh = Mesh.CreateDynamic(MaxParticles * 6);
    private readonly Mesh _glowingMesh = Mesh.CreateDynamic(MaxParticles * 6);
    private readonly Mesh _markMesh = Mesh.CreateDynamic(MaxMarks * 6);
    private readonly GBufferMaterial _solid, _glowing;

    private readonly Dictionary<string, float[]> _palette;
    private readonly Random _random = new(1);

    // palette: the material of the landscape, its image contains all colors
    public Effects(GBufferMaterial palette, string paletteFile)
    {
        _palette = JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(paletteFile))!;
        _solid = new GBufferMaterial(palette.ColorTexture, palette.NormalMap) { Roughness = 0.9f };
        _glowing = new GBufferMaterial(palette.ColorTexture, palette.NormalMap)
        {
            EmissionColor = Vector3.One, EmissionStrength = 9, EmissionMap = palette.ColorTexture
        };
    }

    private float Next(float min, float max) => min + (float)_random.NextDouble() * (max - min);
    private Vector3 Anywhere(float size) => new(Next(-size, size), Next(-size, size), Next(-size, size));
    private Vector2 Color(params string[] names)
    {
        float[] uv = _palette[names[_random.Next(names.Length)]];
        return new Vector2(uv[0], uv[1]);
    }

    // How many particles of 'perSecond' come in this frame; the fraction decides by chance
    private int Count(float perSecond, float deltaTime)
    {
        float count = perSecond * deltaTime;
        return (int)count + (_random.NextDouble() < count % 1 ? 1 : 0);
    }

    private void Add(Particle particle)
    {
        particle.Axis = Anywhere(1).Normalized();
        _particles[_next] = particle;
        _next = (_next + 1) % MaxParticles;
    }

    public void Clear()
    {
        Array.Clear(_particles);
        Array.Clear(_clouds);
        _markCount = _nextMark = 0;
        _marksChanged = true;
        _lastMark.Clear();
    }

    // What the wheels throw up beside the road: stones and sand instead of grass
    public bool Gravel { get; set; }

    // ----- what a car leaves behind -------------------------------------------------------------------------

    public void Emit(Car car, float deltaTime)
    {
        float speed = car.Velocity.Length;
        for (int wheel = 0; wheel < 4; wheel++)
        {
            Vector3 contact = car.WheelPosition(wheel);
            bool isBack = wheel >= 2;
            if (car.WheelGrounds[wheel] == Ground.Grass && speed > 3)
            {
                float strength = 0.35f + 0.65f * MathF.Min(1, speed / 30);
                // the wheels throw the grass backwards and up; it keeps a part of the speed of the car
                for (int i = Count((isBack ? 190 : 80) * strength, deltaTime); i > 0; i--)
                    Add(new Particle
                    {
                        Position = contact + Anywhere(0.12f), Color = Gravel ? Color("dune", "dune2", "cliff", "cliff3") : Color("grass1", "grass2", "grass3", "grass4", "grass4", "trunk"),
                        Velocity = car.Velocity * Next(0.55f, 0.98f) + new Vector3(0, Next(0.6f, 3.4f) * strength, 0) + Anywhere(1.3f),
                        Life = Next(0.35f, 0.7f), Size = Next(0.03f, 0.09f), Gravity = 24, Drag = 0.3f, Spin = Next(4, 12), Ground = contact.Y
                    });
                for (int i = Count(isBack ? 13 * strength : 0, deltaTime); i > 0; i--)
                    AddCloud(contact, car.Velocity * Next(0.25f, 0.5f), new Vector3(0.78f, 0.68f, 0.48f), 0.3f, Next(0.7f, 1.3f), Next(0.7f, 1.2f));
            }

            bool isMarking = car.IsSkidding && isBack && car.WheelGrounds[wheel] != Ground.Grass && speed > 8;
            if (isMarking)
                for (int i = Count(24, deltaTime); i > 0; i--)
                    AddCloud(contact, car.Velocity * Next(0.2f, 0.5f), new Vector3(Next(0.9f, 0.98f)), 0.34f, Next(0.9f, 1.8f), Next(0.8f, 1.5f));
            Mark(car, wheel, contact, isMarking);
        }

        // sparks where the car scrapes along the guard rail or hits another car
        if (car.Impact > 0.12f)
        {
            Vector3 side = car.Right * MathF.Sign(car.Place.Offset) * 0.95f;
            for (int i = Count(260 * car.Impact, deltaTime); i > 0; i--)
                Add(new Particle
                {
                    Position = car.Position + side + car.Forward * Next(-1.8f, 1.8f) + Vector3.UnitY * Next(0.35f, 0.7f),
                    Color = Color("yellow", "orange", "headlight"), Glows = true,
                    Velocity = car.Velocity * Next(0.3f, 0.8f) - side * Next(0.5f, 4) + new Vector3(0, Next(1, 5), 0) + Anywhere(1.5f),
                    Life = Next(0.25f, 0.7f), Size = Next(0.025f, 0.06f), Gravity = 14, Drag = 0.3f, Spin = 20, Ground = car.Position.Y
                });
        }
    }

    // A cloud of smoke or dust: grows, rises, becomes slower and fades out.
    private void AddCloud(Vector3 contact, Vector3 velocity, Vector3 color, float alpha, float size, float life)
    {
        _clouds[_nextCloud] = new Cloud
        {
            Position = contact + Anywhere(0.12f) + Vector3.UnitY * 0.15f, Velocity = velocity + new Vector3(0, Next(0.3f, 0.9f), 0) + Anywhere(0.5f),
            Color = color, Alpha = alpha, Size = size, Life = life, Ground = contact.Y, Shape = _random.Next(Shapes.Length), Turn = Next(0, 6), Spin = Next(-0.9f, 0.9f)
        };
        _nextCloud = (_nextCloud + 1) % MaxClouds;
    }

    // Thin white stripes that rush past at high speed, only at the edge of the screen
    public void EmitWind(Car car, Camera camera, float deltaTime)
    {
        float strength = Math.Clamp((car.Speed - 44) / 20, 0, 1);
        Vector3 forward = (camera.Target - camera.Position).Normalized();
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY).Normalized();
        for (int i = Count(75 * strength, deltaTime); i > 0; i--)
        {
            float angle = Next(-0.1f, MathF.PI + 0.1f);     // left, above and right, in a wide circle around the view
            Add(new Particle
            {
                Position = camera.Position + forward * Next(30, 48) + (right * MathF.Cos(angle) + Vector3.UnitY * MathF.Sin(angle) * 0.75f) * Next(8.5f, 14),
                Color = Color("snow"), Velocity = car.Velocity * -0.15f, Life = 0.8f, Size = 0.02f, Spin = -1, Ground = float.MinValue
            });
        }
    }

    private void Mark(Car car, int wheel, Vector3 position, bool isMarking)
    {
        if (!isMarking)
        {
            _lastMark.Remove((car, wheel));
            return;
        }
        if (!_lastMark.TryGetValue((car, wheel), out Vector3 last))
        {
            _lastMark[(car, wheel)] = position;
            return;
        }
        Vector3 way = position - last;
        if (way.Length < 0.5f) return;
        _lastMark[(car, wheel)] = position;
        if (way.Length > 6) return;

        Vector3 half = Vector3.Cross(way, Vector3.UnitY).Normalized() * 0.12f, up = Vector3.UnitY * 0.02f;
        Vector2 color = Color("black");
        int i = _nextMark * 6;
        foreach (Vector3 corner in new[] { last - half, last + half, position + half, last - half, position + half, position - half })
            _marks[i++] = new Vertex(corner + up, Vector3.UnitY, color, Vector3.UnitX, -Vector3.UnitZ);
        _nextMark = (_nextMark + 1) % MaxMarks;
        _markCount = Math.Min(_markCount + 1, MaxMarks);
        _marksChanged = true;
    }

    // ----- movement and drawing ------------------------------------------------------------------------------

    public void Update(float deltaTime)
    {
        foreach (ref Cloud cloud in _clouds.AsSpan())
        {
            if (cloud.Life <= 0) continue;
            cloud.Age += deltaTime;
            if (cloud.Age >= cloud.Life) { cloud.Life = 0; continue; }
            cloud.Velocity *= MathF.Exp(-2.4f * deltaTime);
            cloud.Position += (cloud.Velocity + Vector3.UnitY * 0.45f) * deltaTime;
            cloud.Turn += cloud.Spin * deltaTime;
        }
        for (int i = 0; i < MaxParticles; i++)
        {
            ref Particle p = ref _particles[i];
            if (p.Life <= 0) continue;
            p.Age += deltaTime;
            if (p.Age >= p.Life) { p.Life = 0; continue; }
            p.Velocity.Y -= p.Gravity * deltaTime;
            p.Velocity *= MathF.Exp(-p.Drag * deltaTime);
            p.Position += p.Velocity * deltaTime;
            if (p.Position.Y < p.Ground)
            {
                p.Position.Y = p.Ground;
                p.Velocity = new Vector3(p.Velocity.X * 0.4f, -p.Velocity.Y * 0.35f, p.Velocity.Z * 0.4f);
            }
        }
    }

    // Writes all triangles into the meshes. Call once per frame before Draw.
    public void Build(Car player, Camera camera)
    {
        BuildTransparent(player, camera);
        _solidMesh.SetTriangles(_vertices, Collect(glows: false));
        _glowingMesh.SetTriangles(_vertices, Collect(glows: true));
        if (_marksChanged) _markMesh.SetTriangles(_marks, _markCount * 6);
        _marksChanged = false;
    }

    private int Collect(bool glows)
    {
        int n = 0;
        foreach (ref Particle p in _particles.AsSpan())
        {
            if (p.Life <= 0 || p.Glows != glows || p.Spin < 0) continue;
            float age = p.Age / p.Life;
            // shrinks to nothing at the end
            float size = p.Size * MathF.Min(1, (1 - age) * 3);

            Quaternion turn = Quaternion.FromAxisAngle(p.Axis, p.Age * p.Spin);
            Vector3 a = Vector3.Transform(new Vector3(-0.87f, -0.5f, 0) * size, turn);
            Vector3 b = Vector3.Transform(new Vector3(0.87f, -0.5f, 0) * size, turn);
            Vector3 c = Vector3.Transform(new Vector3(0, 1, 0) * size, turn);
            // The normal points upwards instead of along the triangle, otherwise it would flicker while tumbling.
            Vector3 normal = (Vector3.UnitY + p.Axis * 0.4f).Normalized();
            foreach (Vector3 corner in new[] { a, b, c, c, b, a })      // front and back
                _vertices[n++] = new Vertex(p.Position + corner, normal, p.Color, Vector3.UnitX, Vector3.UnitZ);
        }
        return n;
    }

    // An icosahedron with corners pushed in and out: the rough shape of a cloud, as 20 separate triangles
    private static Vector3[] CreateShape(int seed)
    {
        var random = new Random(seed);
        float t = (1 + MathF.Sqrt(5)) / 2;
        Vector3[] corners = new Vector3[] { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) }
            .Select(c => c.Normalized() * (0.72f + (float)random.NextDouble() * 0.5f)).ToArray();
        int[] indices = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        return indices.Select(i => corners[i]).ToArray();
    }

    // Transparent things have to be drawn from back to front.
    private void BuildTransparent(Car player, Camera camera)
    {
        _order.Clear();
        for (int i = 0; i < MaxClouds; i++)
            if (_clouds[i].Life > 0) _order.Add((Vector3.DistanceSquared(_clouds[i].Position, camera.Position), i));
        _order.Sort((a, b) => b.Distance.CompareTo(a.Distance));

        int n = 0;
        foreach ((float distance, int index) in _order)
        {
            ref Cloud cloud = ref _clouds[index];
            float age = cloud.Age / cloud.Life;
            float size = cloud.Size * (0.22f + 0.78f * MathF.Sqrt(age));
            // appears quickly and fades out slowly; also fades close to the camera instead of filling the screen
            float alpha = cloud.Alpha * MathF.Min(1, age * 10) * (1 - age) * Math.Clamp((MathF.Sqrt(distance) - size - 1) / 3, 0, 1);
            float cos = MathF.Cos(cloud.Turn), sin = MathF.Sin(cloud.Turn);
            Vector3[] shape = Shapes[cloud.Shape];
            for (int k = 0; k < shape.Length; k += 3)
            {
                Vector3 Corner(Vector3 c) => new Vector3(c.X * cos + c.Z * sin, c.Y * 0.75f, c.Z * cos - c.X * sin) * size;
                Vector3 a = Corner(shape[k]), b = Corner(shape[k + 1]), c = Corner(shape[k + 2]);
                Vector3 normal = Vector3.Cross(b - a, c - a).Normalized();
                foreach (Vector3 corner in new[] { a, b, c })
                {
                    Vector3 position = cloud.Position + corner;
                    // softer towards the ground, so that the cloud has no hard edge there
                    float soft = Math.Clamp((position.Y - cloud.Ground + 0.05f) / 0.5f, 0, 1);
                    _cloudVertices[n++] = SmokeMaterial.Vertex(position, normal, cloud.Color, alpha * soft);
                }
            }
        }

        // the wind stripes: long in the direction of travel
        Vector3 along = player.Forward * 2.6f;
        foreach (ref Particle p in _particles.AsSpan())
        {
            if (p.Life <= 0 || p.Spin >= 0) continue;
            float alpha = 0.6f * MathF.Sin(MathF.PI * p.Age / p.Life);
            // turned towards the camera, so that it is always visible
            Vector3 thin = Vector3.Cross(p.Position - camera.Position, along).Normalized() * 0.035f;
            foreach (Vector3 corner in new[] { -along - thin, along, -along + thin, -along + thin, along, -along - thin })
                _cloudVertices[n++] = SmokeMaterial.Vertex(p.Position + corner, Vector3.UnitY, Vector3.One, alpha);
        }
        _cloudMesh.SetTriangles(_cloudVertices, n);
    }

    // After the opaque objects (DeferredRendering.BeginTransparentPass). light, shadow: colors of the lit and
    // of the dark side of the clouds, as they appear on the screen
    public void DrawTransparent(OpenGlRenderer renderer, Camera camera, Vector3 toSun, Vector3 light, Vector3 shadow)
    {
        if (_cloudMesh.IndexCount == 0) return;
        (_smoke.ToSun, _smoke.Light, _smoke.Shadow) = (toSun.Normalized(), light, shadow);
        renderer.Draw(_cloudMesh, _smoke, Matrix4.Identity, camera);
    }

    // Into the G-buffer, together with all other opaque objects
    public void Draw(OpenGlRenderer renderer, Camera camera)
    {
        if (_markMesh.IndexCount > 0) renderer.Draw(_markMesh, _solid, Matrix4.Identity, camera);
        if (_solidMesh.IndexCount > 0) renderer.Draw(_solidMesh, _solid, Matrix4.Identity, camera);
        if (_glowingMesh.IndexCount > 0) renderer.Draw(_glowingMesh, _glowing, Matrix4.Identity, camera);
    }

    public void Dispose()
    {
        _solidMesh.Dispose();
        _glowingMesh.Dispose();
        _markMesh.Dispose();
        _cloudMesh.Dispose();
    }
}
