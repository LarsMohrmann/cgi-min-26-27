using Engine;
using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using Engine.Scenes;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The light of lanterns, torches and fire baskets on walls and ground, and their flames
internal sealed class FireLights : IDisposable
{
    private const float Far = 130;          // meters: further away nobody sees the light on the ground

    private readonly Mesh _flames = new(People.Flames()) { Name = "flames" };
    private readonly List<(Fire Fire, PointLight Light, SceneNode? Flames)> _fires = new();

    public Vector3 Color { get; set; }      // of a lantern, linear HDR; black = nothing burns

    public FireLights(Scene scene, IEnumerable<Fire> fires)
    {
        var material = new FigureMaterial(People.Colors("ff4a0c", "ff8a1c", "000000", "000000", "000000", "000000")) { Glow = 1.3f };
        // the light is above the flames: inside, it would make them white
        foreach (Fire fire in fires)
        {
            SceneNode? flames = fire.HasFlames ? scene.Add(new SceneNode("Flames", null, material) { Position = fire.Position, CastShadows = false }) : null;
            var light = new PointLight { Position = fire.Position + new Vector3(0, fire.HasFlames ? 1.15f * fire.Size : 0, 0), Radius = fire.HasFlames ? 6 + 7 * fire.Size : 7 * fire.Size };
            _fires.Add((fire, light, flames));
        }
    }

    // Flames flicker, every one in its own time. A lantern protects its candle: calm.
    public void Update(float time)
    {
        for (int i = 0; i < _fires.Count; i++)
        {
            (Fire fire, PointLight light, SceneNode? flames) = _fires[i];
            float t = time + i * 7.3f, flicker = 0.88f + 0.08f * MathF.Sin(t * 9) + 0.06f * MathF.Sin(t * 14.3f + 1);
            light.DiffuseColor = Color * fire.Size * (flames is null ? 1 : 3.5f * flicker);
            if (flames is null) continue;
            flames.Mesh = Color == Vector3.Zero ? null : _flames;
            flames.Scale = new Vector3(1.05f - 0.1f * flicker, 0.75f + 0.35f * flicker, 1.05f - 0.1f * flicker) * fire.Size;
            flames.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, t * 0.8f);
        }
    }

    public void Draw(DeferredRendering deferred, Camera camera, Frustum frustum)
    {
        if (Color == Vector3.Zero) return;
        foreach ((_, PointLight light, _) in _fires)
            if ((light.Position - camera.Position).Length < Far && frustum.SphereInFrustum(light.Position, light.Radius)) deferred.DrawPointLight(light, camera);
    }

    public void Dispose() => _flames.Dispose();
}
