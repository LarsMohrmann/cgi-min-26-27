using Engine;
using Engine.Deferred;
using Engine.Geometry;
using Engine.Lighting;
using Engine.Materials;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Village;

// The light of lanterns, torches and fire baskets on walls and ground, and the particles of the flames
internal sealed class FireLights : IDisposable
{
    private const float Far = 130;          // meters: further away nobody sees the light on the ground
    private const int Particles = 90;       // of one fire

    private readonly Mesh _particles;
    private readonly List<(Fire Fire, PointLight Light, SceneNode? Flames, FireMaterial Material)> _fires = new();

    public Vector3 Color { get; set; }      // of a lantern, linear HDR; black = nothing burns
    public Vector3 RoomColor { get; set; }  // the same in a house
    public List<OpenHouse> VisibleHouses { get; } = new();     // only in them something burns

    private Vector3 ColorOf(Fire fire) => fire.House is null ? Color : VisibleHouses.Contains(fire.House) ? RoomColor : Vector3.Zero;

    public FireLights(Scene scene, IEnumerable<Fire> fires)
    {
        var random = new Random(1);
        _particles = new Mesh(Primitives.CreateFullscreenQuad(), Enumerable.Range(0, Particles).Select(_ => new Vector4(random.NextSingle(), random.NextSingle(), random.NextSingle(), 1)).ToArray()) { Name = "fire" };
        foreach (Fire fire in fires)
        {
            var material = new FireMaterial { Calm = fire.Size < 1 ? 0 : 1 };
            SceneNode? flames = fire.HasFlames ? scene.Add(new SceneNode("Flames", null, material) { Position = fire.Position, Scale = new Vector3(fire.Size), CastShadows = false }) : null;
            _fires.Add((fire, new PointLight { Box = fire.LightBox, Radius = fire.HasFlames ? 6 + 7 * fire.Size : 7 * fire.Size }, flames, material));
        }
    }

    public void Update(float time)
    {
        for (int i = 0; i < _fires.Count; i++)
        {
            (Fire fire, PointLight light, SceneNode? flames, FireMaterial material) = _fires[i];
            float t = time + i * 7.3f, flicker = Flicker(t);        // every one in its own time
            // Only the light around it flickers, not the glass of the lantern: a little for a candle, more for an open fire
            light.DiffuseColor = ColorOf(fire) * fire.Size * (fire.HasFlames ? 3.2f * (0.92f + 0.36f * flicker) : 1 + 0.26f * flicker);
            // a flame also moves, so its light wanders over the wall
            var moved = new Vector3(Flicker(t * 0.8f + 20), Flicker(t * 0.7f + 40), Flicker(t * 0.8f + 60));
            light.Position = fire.Position + (fire.HasFlames ? new Vector3(0, 0.6f * fire.Size, 0) + 0.06f * fire.Size * moved : 0.015f * moved);
            if (flames is null) continue;
            flames.Mesh = ColorOf(fire) == Vector3.Zero ? null : _particles;
            material.Time = t;
            material.Glow = MathF.Sqrt(ColorOf(fire).X) * 0.95f;
        }
    }

    // About -1..1. Several waves that never repeat together; slow enough that the brush strokes can follow
    internal static float Flicker(float time) => 0.45f * MathF.Sin(time * 5.3f) + 0.35f * MathF.Sin(time * 8.9f + 1.3f) + 0.2f * MathF.Sin(time * 15.7f + 4);

    public void Draw(DeferredRendering deferred, Camera camera, Frustum frustum)
    {
        foreach ((Fire fire, PointLight light, _, _) in _fires)
            if (ColorOf(fire) != Vector3.Zero && (light.Position - camera.Position).Length < Far && frustum.SphereInFrustum(light.Position, light.Radius)) deferred.DrawPointLight(light, camera);
    }

    public void Dispose() => _particles.Dispose();
}

internal sealed class FireMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(FireMaterial), "fire.vert.glsl", "fire.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    public float Time { get; set; }
    public float Glow { get; set; }
    public float Calm { get; init; }        // 1 = a basket: low flames, less red at the top; 0 = a torch

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetFloat("uTime", Time);
        shader.SetFloat("uGlow", Glow);
        shader.SetFloat("uCalm", Calm);
    }
}
