using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using Engine.Scenes;

namespace Engine.AI;

// Draws scene files with the deferred rendering of the engine: Update collects what is visible,
// Render draws it, as in the example.
public sealed class SceneRenderer : IDisposable
{
    // Names of the images Render can draw: the final image and the textures of the G-buffer
    public static readonly string[] Views = ["final", "color", "normal", "position", "material", "emission"];

    private readonly OpenGlRenderer _renderer = new();
    private readonly DeferredRendering _deferred;
    private readonly CascadedShadowMap _shadows = new([5.0f, 14.0f, 40.0f], 2048);
    private readonly RenderList _renderList = new();
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private readonly List<PointLight> _visibleLights = new();
    private readonly List<SpotLight> _visibleSpotLights = new();
    private int _width, _height;

    public SceneRenderer(int width, int height)
    {
        _deferred = new DeferredRendering(_renderer, width, height) { Fxaa = true };
        Resize(width, height);
    }

    // An effect on the finished image (optional), as in DeferredRendering
    public IImageEffect? ImageEffect { get => _deferred.ImageEffect; set => _deferred.ImageEffect = value; }

    // Needed to create an image effect
    public OpenGlRenderer Renderer => _renderer;

    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        _renderer.Resize(width, height);
        if ((width, height) != (_width, _height)) _deferred.Resize(width, height);
        (_width, _height) = (width, height);
    }

    public void Update(BuiltScene scene, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(camera);

        _renderer.DirectionalLight = scene.DirectionalLight;
        SceneBuilder.ApplyRendering(scene.File.Data.Rendering, _deferred);

        scene.Update();
        Frustum frustum = _renderer.GetFrustum(camera);
        scene.Scene.CollectVisible(frustum, camera.Position, _renderList);

        _shadows.Update(camera, scene.DirectionalLight.Direction, _renderer.AspectRatio);
        for (int i = 0; i < _shadows.CascadeCount; i++)
            scene.Scene.CollectVisible(_shadows.GetFrustum(i), camera.Position, _shadowCasters[i]);

        _visibleLights.Clear();
        foreach (PointLight light in scene.PointLights)
            if (frustum.SphereInFrustum(light.Position, light.Radius)) _visibleLights.Add(light);
        _visibleSpotLights.Clear();
        foreach (SpotLight light in scene.SpotLights)
            if (frustum.SphereInFrustum(light.BoundingSphere.Center, light.BoundingSphere.Radius)) _visibleSpotLights.Add(light);
    }

    // view: index into Views
    public void Render(BuiltScene scene, Camera camera, int view = 0)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(camera);

        if (scene.Shadows)
            for (int i = 0; i < _shadows.CascadeCount; i++)
                _deferred.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);

        _deferred.BeginGeometryPass();
        foreach (SceneNode node in _renderList.Opaque) _renderer.Draw(node, camera);

        if (view > 0)
        {
            GBuffer g = _deferred.GBuffer;
            Texture[] textures = [g.ColorTexture, g.NormalTexture, g.PositionTexture, g.MaterialTexture, g.EmissionTexture];
            _deferred.ShowGBufferTexture(textures[view - 1], camera);
            return;
        }

        if (scene.Environment is not null) _deferred.DrawEnvironmentLight(scene.Environment, camera);
        _deferred.DrawDirectionalLight(camera, scene.Shadows ? _shadows : null);
        foreach (PointLight light in _visibleLights) _deferred.DrawPointLight(light, camera);
        foreach (SpotLight light in _visibleSpotLights) _deferred.DrawSpotLight(light, camera);
        _deferred.ToneMapToScreen();
        _deferred.EndFrame();
    }

    // Describes the scene of the last Update.
    public SceneDump Dump(BuiltScene scene, Camera camera, double time = 0, bool withMaterials = true) => new()
    {
        Scene = scene.Scene,
        Camera = camera,
        RenderList = _renderList,
        Width = _width,
        Height = _height,
        Time = time,
        Environment = scene.File.Data.Environment,
        DirectionalLight = scene.DirectionalLight,
        PointLights = scene.PointLights,
        SpotLights = scene.SpotLights,
        Rendering = _deferred,
        WithMaterials = withMaterials,
        IsPart = node => !scene.Nodes.ContainsKey(node)
    };

    public void Dispose()
    {
        _shadows.Dispose();
        _deferred.Dispose();
        _renderer.Dispose();
    }
}
