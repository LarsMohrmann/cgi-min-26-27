using Engine;
using Engine.Deferred;
using Engine.Geometry;
using Engine.Geometry.Loaders;
using Engine.Lighting;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Example;

internal static class Program
{
    private static void Main()
    {
        var windowSettings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(1280, 720),
            Title = "OpenTK — image based lighting, bloom and FXAA",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };

        using var window = new ExampleWindow(GameWindowSettings.Default, windowSettings);
        window.Run();
    }
}

// Physically based rendering with image based lighting, HDR, bloom, tone mapping and FXAA:
//  - a steampunk gun and five spheres with different materials on a stone floor; the gun, the rusted metal,
//    the sci-fi panels and the floor use mask maps (metalness, ambient occlusion, smoothness from a texture),
//  - the environment (an HDR panorama) lights the scene and is drawn as sky; two environments: a sunset in
//    Venice, Shanghai at night and a photo studio (key N),
//  - a directional light from the direction of the sun in the panorama (only by day) and three colored point lights.
// Keys: right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster,
// 1 = final image, 2/3/4/5 = color/normal/position/material G-buffer, N = next environment, I = environment light on/off,
// B = bloom on/off, M = tone mapping operator, T = tone mapping on/off, G = gamma correction on/off,
// F = FXAA on/off, Page up/down = exposure, Escape = quit.
internal sealed class ExampleWindow : Application
{
    private const float BloomIntensity = 0.06f;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private MouseCamera? _mouseCamera;
    private bool _environmentLight = true;

    // an environment with the matching settings: the color of the sun (zero = no directional light)
    // and the exposure (a night is much darker than a sunset)
    private sealed record EnvironmentSetup(string Name, EnvironmentMap Map, Vector3 SunColor, float Exposure);

    private readonly List<EnvironmentSetup> _environments = new();
    private int _currentEnvironment;
    private EnvironmentSetup Environment => _environments[_currentEnvironment];

    // meshes
    private Mesh? _floor;
    private Mesh? _sphere;
    private Mesh? _gun;

    // all textures, so that they can be disposed at the end
    private readonly List<Texture> _textures = new();

    // the scene graph and the visible nodes of the current frame
    private readonly Scene _scene = new();
    private readonly RenderList _renderList = new();
    private SceneNode? _gunNode;

    // point lights (not part of the scene graph)
    private readonly List<PointLight> _pointLights = new();
    private readonly List<PointLight> _visibleLights = new();

    // 0 = final image, 1 = color buffer, 2 = normal buffer, 3 = position buffer, 4 = material buffer
    private int _displayMode;
    private float _elapsedTime;

    public ExampleWindow(GameWindowSettings gameSettings, NativeWindowSettings windowSettings)
        : base(gameSettings, windowSettings) { }

    protected override void Initialize()
    {
        VSync = VSyncMode.On;
        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces,
            BloomIntensity = BloomIntensity,
            Fxaa = true
        };
        _mouseCamera = new MouseCamera(new Vector3(0, 1.8f, 7.0f), 0.0f, -0.12f);
        _mouseCamera.Camera.FieldOfViewDegrees = 55.0f;

        // the environments: HDR panoramas (polyhaven.com, CC0); the maps for IBL are calculated on the GPU
        _environments.Add(new EnvironmentSetup("Venice sunset",
            EnvironmentMap.FromHdrFile(Asset("venice_sunset_2k.hdr")), new Vector3(2.0f, 1.6f, 1.2f), 1.0f));
        _environments.Add(new EnvironmentSetup("Shanghai at night",
            EnvironmentMap.FromHdrFile(Asset("shanghai_bund_2k.hdr")), Vector3.Zero, 0.8f));
        _environments.Add(new EnvironmentSetup("Studio",
            EnvironmentMap.FromHdrFile(Asset("studio_small_09_2k.hdr")), Vector3.Zero, 1.0f));
        ApplyEnvironment();

        // meshes
        _floor = new Mesh(Primitives.CreatePlane(80.0f, 26.0f));
        _sphere = new Mesh(Primitives.CreateSphere(1.0f, 48, 96));
        _gun = new Mesh(ObjLoader.Load(Asset("steampunk_gun.obj")));

        // materials with mask maps (red = metalness, green = ambient occlusion, alpha = smoothness)
        var stoneworks = new GBufferMaterial(LoadTexture("stoneworks_albedo.png"), LoadTexture("stoneworks_normal.png"))
            { MaskMap = LoadTexture("stoneworks_mask.png"), OcclusionStrength = 0.0f };   // no occlusion in the mask
        var gunMaterial = new GBufferMaterial(LoadTexture("gun_albedo.png"), LoadTexture("gun_normal.png"))
            { MaskMap = LoadTexture("gun_mask.png") };
        var rusted = new GBufferMaterial(LoadTexture("rusted_albedo.png"), LoadTexture("rusted_normal.png"))
            { MaskMap = LoadTexture("rusted_mask.png") };
        var scifi = new GBufferMaterial(LoadTexture("scifi_albedo.png"), LoadTexture("scifi_normal.png"))
            { MaskMap = LoadTexture("scifi_mask.png"), OcclusionStrength = 0.0f };

        // materials with constant values: plain colors are textures with a single pixel
        Texture flatNormalMap = Track(Texture.FromColor(128, 128, 255));
        var gold = new GBufferMaterial(Track(Texture.FromColor(255, 195, 85)), flatNormalMap) { Metalness = 1.0f, Roughness = 0.2f };
        var chrome = new GBufferMaterial(Track(Texture.FromColor(230, 230, 235)), flatNormalMap) { Metalness = 1.0f, Roughness = 0.03f };
        var redPlastic = new GBufferMaterial(Track(Texture.FromColor(180, 20, 20)), flatNormalMap) { Metalness = 0.0f, Roughness = 0.35f };

        // the scene
        _scene.Add(new SceneNode("Floor", _floor, stoneworks));
        _gunNode = _scene.Add(new SceneNode("Gun", _gun, gunMaterial) { Position = new Vector3(0, 1.7f, 0.8f), Scale = new Vector3(3.0f) });

        (string Name, GBufferMaterial Material, float X, float Z)[] spheres =
        [
            ("Gold", gold, -4.2f, -1.0f), ("Rusted", rusted, -2.4f, 0.6f), ("Chrome", chrome, 2.4f, 0.6f),
            ("Sci-fi", scifi, 4.2f, -1.0f), ("Plastic", redPlastic, 1.2f, -3.5f)
        ];
        foreach ((string name, GBufferMaterial material, float x, float z) in spheres)
            _scene.Add(new SceneNode(name, _sphere, material) { Position = new Vector3(x, 0.7f, z), Scale = new Vector3(0.7f) });

        // three colored point lights circle low above the floor
        Vector3[] lightColors = [new(1.0f, 0.35f, 0.15f), new(0.2f, 0.5f, 1.0f), new(0.4f, 1.0f, 0.4f)];
        foreach (Vector3 color in lightColors)
            _pointLights.Add(new PointLight { DiffuseColor = color * 12.0f, Radius = 4.0f });
    }

    // The directional light comes from the sun of the panorama, so that the highlights fit the sky.
    // The environment replaces the ambient light, so AmbientColor is 0.
    private void ApplyEnvironment()
    {
        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = Environment.Map.SunDirection,
            AmbientColor = Vector3.Zero,
            DiffuseColor = Environment.SunColor
        };
        _deferred!.Exposure = Environment.Exposure;
    }

    private Texture LoadTexture(string fileName) => Track(Texture.FromFile(Asset(fileName)));

    private Texture Track(Texture texture)
    {
        _textures.Add(texture);
        return texture;
    }

    private static string Asset(string fileName) => Path.Combine(AppContext.BaseDirectory, "Assets", fileName);

    protected override void FramebufferResized(int width, int height)
    {
        _renderer!.Resize(width, height);
        _deferred!.Resize(width, height);
    }

    // Animation, scene update and visibility test change the state; Render only draws.
    protected override void Update(float deltaTime)
    {
        _elapsedTime += deltaTime;
        DeferredRendering deferred = _deferred!;

        if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
        if (KeyboardState.IsKeyPressed(Keys.D1)) _displayMode = 0;
        if (KeyboardState.IsKeyPressed(Keys.D2)) _displayMode = 1;
        if (KeyboardState.IsKeyPressed(Keys.D3)) _displayMode = 2;
        if (KeyboardState.IsKeyPressed(Keys.D4)) _displayMode = 3;
        if (KeyboardState.IsKeyPressed(Keys.D5)) _displayMode = 4;
        if (KeyboardState.IsKeyPressed(Keys.N))
        {
            _currentEnvironment = (_currentEnvironment + 1) % _environments.Count;
            ApplyEnvironment();
        }
        if (KeyboardState.IsKeyPressed(Keys.I)) _environmentLight = !_environmentLight;
        if (KeyboardState.IsKeyPressed(Keys.B)) deferred.BloomIntensity = deferred.BloomIntensity > 0 ? 0 : BloomIntensity;
        if (KeyboardState.IsKeyPressed(Keys.M)) deferred.ToneMappingOperator = (ToneMappingOperator)(((int)deferred.ToneMappingOperator + 1) % 3);
        if (KeyboardState.IsKeyPressed(Keys.T)) deferred.ToneMapping = !deferred.ToneMapping;
        if (KeyboardState.IsKeyPressed(Keys.G)) deferred.GammaCorrection = !deferred.GammaCorrection;
        if (KeyboardState.IsKeyPressed(Keys.F)) deferred.Fxaa = !deferred.Fxaa;
        if (KeyboardState.IsKeyDown(Keys.PageUp)) deferred.Exposure *= 1.0f + deltaTime;
        if (KeyboardState.IsKeyDown(Keys.PageDown)) deferred.Exposure /= 1.0f + deltaTime;

        // right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster
        _mouseCamera!.Update(KeyboardState, MouseState, deltaTime);
        Camera camera = _mouseCamera.Camera;

        // the gun turns slowly
        _gunNode!.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, _elapsedTime * 0.3f);

        // world matrices and visible nodes
        _scene.Update();
        Frustum frustum = _renderer!.GetFrustum(camera);
        _scene.CollectVisible(frustum, camera.Position, _renderList);

        // the point lights circle around the gun
        _visibleLights.Clear();
        for (int i = 0; i < _pointLights.Count; i++)
        {
            float angle = _elapsedTime * 0.5f + i * 2.0f * MathF.PI / _pointLights.Count;
            PointLight light = _pointLights[i];
            light.Position = new Vector3(MathF.Cos(angle) * 3.2f, 0.5f, MathF.Sin(angle) * 3.2f);
            if (frustum.SphereInFrustum(light.Position, light.Radius))
                _visibleLights.Add(light);
        }

        string[] modes = ["final image", "color", "normal", "position", "material"];
        Title = $"IBL, bloom, FXAA — {modes[_displayMode]} (1-5) — " +
                $"{Environment.Name} (N) {(_environmentLight ? "on" : "off")} (I), " +
                $"bloom {(deferred.BloomIntensity > 0 ? "on" : "off")} (B), " +
                $"tone mapping {(deferred.ToneMapping ? deferred.ToneMappingOperator.ToString() : "off")} (M/T), " +
                $"gamma {(deferred.GammaCorrection ? "on" : "off")} (G), " +
                $"FXAA {(deferred.Fxaa ? "on" : "off")} (F), " +
                $"exposure {deferred.Exposure:0.00} (Page up/down)";
    }

    protected override void Render()
    {
        Camera camera = _mouseCamera!.Camera;

        // 1. geometry pass: all opaque objects into the G-buffer
        _deferred!.BeginGeometryPass();
        foreach (SceneNode node in _renderList.Opaque)
            _renderer!.Draw(node, camera);

        // 2. light pass (into the HDR light buffer), or one of the G-buffer textures as debug view
        switch (_displayMode)
        {
            case 0:
                if (_environmentLight)
                    _deferred.DrawEnvironmentLight(Environment.Map, camera);
                _deferred.DrawDirectionalLight(camera);
                foreach (PointLight light in _visibleLights)
                    _deferred.DrawPointLight(light, camera);

                // 3. bloom, tone mapping and gamma correction
                _deferred.ToneMapToScreen();

                // 4. transparent objects: forward, sorted from back to front (none in this scene)
                _deferred.BeginTransparentPass();
                foreach (SceneNode node in _renderList.Transparent)
                    _renderer!.Draw(node, camera);

                // 5. anti-aliasing (FXAA) onto the screen
                _deferred.EndFrame();
                break;
            case 1:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.ColorTexture, camera);
                break;
            case 2:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.NormalTexture, camera);
                break;
            case 3:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.PositionTexture, camera);
                break;
            default:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.MaterialTexture, camera);
                break;
        }
    }

    protected override void Shutdown()
    {
        foreach (EnvironmentSetup environment in _environments)
            environment.Map.Dispose();
        _floor?.Dispose();
        _sphere?.Dispose();
        _gun?.Dispose();
        foreach (Texture texture in _textures)
            texture.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
