using System.Text.Json;
using Engine;
using Engine.Geometry;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Racing;

// Everything that flies around: bits of grass, dust, smoke of the tires, sparks - and the black marks on the
// road. Every particle is a single colored triangle that tumbles through the air. They are calculated on the CPU
// and drawn with one draw call per material.
internal sealed class Effects : IDisposable
{
    private const int MaxParticles = 2400;
    private const int MaxMarks = 2500;      // pieces of tire marks; the oldest ones disappear

    private struct Particle
    {
        public Vector3 Position, Velocity, Axis;
        public Vector2 Color;
        public float Age, Life, Size, Growth, Gravity, Drag, Spin, Ground;
        public bool Glows;
    }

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
        _markCount = _nextMark = 0;
        _marksChanged = true;
        _lastMark.Clear();
    }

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
                        Position = contact + Anywhere(0.12f), Color = Color("grass1", "grass2", "grass3", "grass4", "grass4", "trunk"),
                        Velocity = car.Velocity * Next(0.55f, 0.98f) + new Vector3(0, Next(1.5f, 6.5f) * strength, 0) + Anywhere(2.2f),
                        Life = Next(0.5f, 1.2f), Size = Next(0.05f, 0.15f), Gravity = 11, Drag = 0.5f, Spin = Next(6, 18), Ground = contact.Y
                    });
                for (int i = Count(isBack ? 34 * strength : 0, deltaTime); i > 0; i--)
                    Add(new Particle
                    {
                        Position = contact + Anywhere(0.2f), Color = Color("sand", "sand2", "wall2"),
                        Velocity = car.Velocity * Next(0.3f, 0.6f) + new Vector3(0, Next(0.5f, 1.6f), 0) + Anywhere(0.8f),
                        Life = Next(0.6f, 1.2f), Size = 0.16f, Growth = Next(0.5f, 0.9f), Gravity = -0.4f, Drag = 2.2f, Spin = Next(1, 3), Ground = contact.Y
                    });
            }

            bool isMarking = car.IsSkidding && isBack && car.WheelGrounds[wheel] != Ground.Grass && speed > 8;
            if (isMarking)
                for (int i = Count(75, deltaTime); i > 0; i--)
                    Add(new Particle
                    {
                        Position = contact + Anywhere(0.15f), Color = Color("white", "snow", "concrete"),
                        Velocity = car.Velocity * Next(0.3f, 0.65f) + new Vector3(0, Next(0.6f, 1.5f), 0) + Anywhere(0.7f),
                        Life = Next(0.6f, 1.2f), Size = 0.14f, Growth = Next(0.9f, 1.7f), Gravity = -0.8f, Drag = 2.5f, Spin = Next(1, 4), Ground = contact.Y
                    });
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

    // Thin white stripes that rush past at high speed
    public void EmitWind(Car car, Camera camera, float deltaTime)
    {
        float strength = Math.Clamp((car.Speed - 44) / 20, 0, 1);
        Vector3 forward = (camera.Target - camera.Position).Normalized();
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY).Normalized();
        for (int i = Count(26 * strength, deltaTime); i > 0; i--)
        {
            float angle = Next(-0.4f, MathF.PI + 0.4f);     // left, above and right of the car, never in front of it
            Add(new Particle
            {
                Position = camera.Position + forward * Next(22, 34) + right * MathF.Cos(angle) * Next(4, 7) + Vector3.UnitY * MathF.Sin(angle) * Next(2, 4),
                Color = Color("snow"), Velocity = car.Velocity * -0.15f, Life = 0.5f, Size = 0.022f, Spin = -1, Ground = float.MinValue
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
    public void Build(Car player)
    {
        _solidMesh.SetTriangles(_vertices, Collect(glows: false, player));
        _glowingMesh.SetTriangles(_vertices, Collect(glows: true, player));
        if (_marksChanged) _markMesh.SetTriangles(_marks, _markCount * 6);
        _marksChanged = false;
    }

    private int Collect(bool glows, Car player)
    {
        int n = 0;
        foreach (ref Particle p in _particles.AsSpan())
        {
            if (p.Life <= 0 || p.Glows != glows) continue;
            float age = p.Age / p.Life;
            // grows if it is smoke, and always shrinks to nothing at the end: no transparency needed
            float size = (p.Size + p.Growth * MathF.Sqrt(age) * 0.35f) * MathF.Min(1, (1 - age) * 3);

            Vector3 a, b, c;
            if (p.Spin < 0)
            {
                // a wind stripe: long in the direction of travel
                Vector3 along = player.Forward * 2.4f, thick = Vector3.UnitY * size;
                (a, b, c) = (-along - thick, along, -along + thick);
            }
            else
            {
                Quaternion turn = Quaternion.FromAxisAngle(p.Axis, p.Age * p.Spin);
                a = Vector3.Transform(new Vector3(-0.87f, -0.5f, 0) * size, turn);
                b = Vector3.Transform(new Vector3(0.87f, -0.5f, 0) * size, turn);
                c = Vector3.Transform(new Vector3(0, 1, 0) * size, turn);
            }
            // The normal points upwards instead of along the triangle, otherwise it would flicker while tumbling.
            Vector3 normal = (Vector3.UnitY + p.Axis * 0.4f).Normalized();
            foreach (Vector3 corner in new[] { a, b, c, c, b, a })      // front and back
                _vertices[n++] = new Vertex(p.Position + corner, normal, p.Color, Vector3.UnitX, Vector3.UnitZ);
        }
        return n;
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
    }
}
