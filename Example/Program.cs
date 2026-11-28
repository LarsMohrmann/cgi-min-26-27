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
            Title = "OpenTK — physically based rendering",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };

        using var window = new ExampleWindow(GameWindowSettings.Default, windowSettings);
        window.Run();
    }
}

// Physically based rendering (PBR) with image based lighting (IBL) and deferred rendering:
//  - three rows of spheres above a floor, the roughness grows from left (0) to right (1):
//    top = gold (metal), middle = red plastic (non-metal), bottom = blue marble with a normal map (non-metal),
//  - the environment (an HDR panorama) lights the scene and is drawn as sky,
//  - one directional light and four colored point lights that circle in front of the spheres.
// Keys: right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster,
// 1 = final image, 2/3/4/5 = color/normal/position/material G-buffer, I = environment light on/off,
// T = tone mapping on/off, G = gamma correction on/off, Page up/down = exposure, Escape = quit.
internal sealed class ExampleWindow : Application
{
    private const int Columns = 7;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private MouseCamera? _mouseCamera;
    private EnvironmentMap? _environment;
    private bool _environmentLight = true;

    // meshes
    private Mesh? _wall;
    private Mesh? _sphere;

    // textures
    private Texture? _goldTexture;
    private Texture? _redTexture;
    private Texture? _flatNormalMap;
    private Texture? _marbleTexture;
    private Texture? _checkerTexture;
    private Texture? _stoneNormalMap;
    private Texture? _brickNormalMap;

    // the scene graph and the visible nodes of the current frame
    private readonly Scene _scene = new();
    private readonly RenderList _renderList = new();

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
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y);
        _mouseCamera = new MouseCamera(new Vector3(0, 0.5f, 7.5f));
        _mouseCamera.Camera.FieldOfViewDegrees = 60.0f;

        // the environment: an HDR panorama (polyhaven.com, CC0); the maps for IBL are calculated on the GPU
        _environment = EnvironmentMap.FromHdrFile(Asset("venice_sunset_2k.hdr"));

        // with PBR the light color is the "radiance": values greater than 1 are fine (HDR),
        // the tone mapping brings the result into the range of the screen.
        // The environment replaces the ambient light, so AmbientColor is 0.
        _renderer.DirectionalLight = new DirectionalLight
        {
            Direction = new Vector3(-0.6f, 0.7f, 0.9f),
            AmbientColor = Vector3.Zero,
            DiffuseColor = new Vector3(1.5f, 1.3f, 1.1f)
        };

        // meshes
        _wall = new Mesh(ObjLoader.Load(Asset("thin_wall.obj")));
        _sphere = new Mesh(Primitives.CreateSphere(1.0f, 32, 64));

        // textures: plain colors are textures with a single pixel
        _goldTexture = Texture.FromColor(255, 195, 85);
        _redTexture = Texture.FromColor(200, 25, 25);
        _flatNormalMap = Texture.FromColor(128, 128, 255);      // normal (0, 0, 1) in tangent space
        _marbleTexture = Texture.FromFile(Asset("marble_blue.png"));
        _checkerTexture = Texture.FromFile(Asset("b_checker.png"));
        _stoneNormalMap = Texture.FromFile(Asset("stone_normal.png"));
        _brickNormalMap = Texture.FromFile(Asset("brick_normal.png"));

        // the floor below the spheres (the wall model, turned by 90 degrees)
        var floorMaterial = new GBufferMaterial(_checkerTexture, _brickNormalMap) { Roughness = 0.7f };
        _scene.Add(new SceneNode("Floor", _wall, floorMaterial)
        {
            Position = new Vector3(0, -2.2f, 0),
            Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
            Scale = new Vector3(12.0f)
        });

        // three rows of spheres; every sphere has its own material with a different roughness
        SceneNode spheres = _scene.Add(new SceneNode("Spheres") { Position = new Vector3(0, 0, 1.5f) });
        for (int column = 0; column < Columns; column++)
        {
            float roughness = column / (Columns - 1.0f);    // 0 ... 1
            float x = (column - (Columns - 1) / 2.0f) * 1.1f;

            var gold = new GBufferMaterial(_goldTexture, _flatNormalMap) { Metalness = 1.0f, Roughness = roughness };
            var redPlastic = new GBufferMaterial(_redTexture, _flatNormalMap) { Metalness = 0.0f, Roughness = roughness };
            var marble = new GBufferMaterial(_marbleTexture, _stoneNormalMap) { Metalness = 0.0f, Roughness = roughness };

            spheres.AddChild(new SceneNode("Gold", _sphere, gold) { Position = new Vector3(x, 1.2f, 0), Scale = new Vector3(0.45f) });
            spheres.AddChild(new SceneNode("Plastic", _sphere, redPlastic) { Position = new Vector3(x, 0, 0), Scale = new Vector3(0.45f) });
            spheres.AddChild(new SceneNode("Marble", _sphere, marble) { Position = new Vector3(x, -1.2f, 0), Scale = new Vector3(0.45f) });
        }

        // four colored point lights
        Vector3[] lightColors = [new(1.0f, 0.3f, 0.2f), new(0.2f, 1.0f, 0.3f), new(0.3f, 0.4f, 1.0f), new(1.0f, 0.9f, 0.4f)];
        foreach (Vector3 color in lightColors)
            _pointLights.Add(new PointLight { DiffuseColor = color * 10.0f, Radius = 5.0f });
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

        if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
        if (KeyboardState.IsKeyPressed(Keys.D1)) _displayMode = 0;
        if (KeyboardState.IsKeyPressed(Keys.D2)) _displayMode = 1;
        if (KeyboardState.IsKeyPressed(Keys.D3)) _displayMode = 2;
        if (KeyboardState.IsKeyPressed(Keys.D4)) _displayMode = 3;
        if (KeyboardState.IsKeyPressed(Keys.D5)) _displayMode = 4;
        if (KeyboardState.IsKeyPressed(Keys.I)) _environmentLight = !_environmentLight;
        if (KeyboardState.IsKeyPressed(Keys.T)) _deferred!.ToneMapping = !_deferred.ToneMapping;
        if (KeyboardState.IsKeyPressed(Keys.G)) _deferred!.GammaCorrection = !_deferred.GammaCorrection;
        if (KeyboardState.IsKeyDown(Keys.PageUp)) _deferred!.Exposure *= 1.0f + deltaTime;
        if (KeyboardState.IsKeyDown(Keys.PageDown)) _deferred!.Exposure /= 1.0f + deltaTime;

        // right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster
        _mouseCamera!.Update(KeyboardState, MouseState, deltaTime);
        Camera camera = _mouseCamera.Camera;

        // world matrices and visible nodes
        _scene.Update();
        Frustum frustum = _renderer!.GetFrustum(camera);
        _scene.CollectVisible(frustum, camera.Position, _renderList);

        // the point lights circle in front of the spheres
        _visibleLights.Clear();
        for (int i = 0; i < _pointLights.Count; i++)
        {
            float angle = _elapsedTime * 0.6f + i * MathF.PI / 2;
            PointLight light = _pointLights[i];
            light.Position = new Vector3(MathF.Cos(angle) * 4.0f, MathF.Sin(angle * 1.3f) * 1.6f, 2.8f);
            if (frustum.SphereInFrustum(light.Position, light.Radius))
                _visibleLights.Add(light);
        }

        string[] modes = ["final image", "color buffer", "normal buffer", "position buffer", "material buffer"];
        Title = $"PBR + IBL — {modes[_displayMode]} (keys 1-5) — " +
                $"environment light {(_environmentLight ? "on" : "off")} (I), " +
                $"tone mapping {(_deferred!.ToneMapping ? "on" : "off")} (T), " +
                $"gamma {(_deferred.GammaCorrection ? "on" : "off")} (G), " +
                $"exposure {_deferred.Exposure:0.00} (Page up/down)";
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
                    _deferred.DrawEnvironmentLight(_environment!, camera);
                _deferred.DrawDirectionalLight(camera);
                foreach (PointLight light in _visibleLights)
                    _deferred.DrawPointLight(light, camera);

                // 3. tone mapping and gamma correction onto the screen
                _deferred.ToneMapToScreen();

                // 4. transparent objects: forward, sorted from back to front (none in this scene)
                _deferred.BeginTransparentPass();
                foreach (SceneNode node in _renderList.Transparent)
                    _renderer!.Draw(node, camera);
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
        _environment?.Dispose();
        _wall?.Dispose();
        _sphere?.Dispose();
        _goldTexture?.Dispose();
        _redTexture?.Dispose();
        _flatNormalMap?.Dispose();
        _marbleTexture?.Dispose();
        _checkerTexture?.Dispose();
        _stoneNormalMap?.Dispose();
        _brickNormalMap?.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
