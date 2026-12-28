using Engine;
using Engine.AI;
using Engine.Deferred;
using Engine.Geometry;
using Engine.Geometry.Loaders;
using Engine.Lighting;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using Engine.UI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Painting;

namespace Example;

internal static class Program
{
    // Names for --view, in the order of the keys 1 to 6
    private static readonly string[] Views = ["final", "color", "normal", "position", "material", "emission"];

    private static int Main(string[] args)
    {
        AgentOptions options;
        PaintingStyle style = PaintingStyle.None;
        try
        {
            // our own option is taken out of the list, the rest is for AgentOptions
            int at = Array.IndexOf(args, "--style");
            if (at >= 0)
            {
                style = PaintingEffect.ParseStyle(at + 1 < args.Length ? args[at + 1] : "");
                args = [.. args[..at], .. args[(at + 2)..]];
            }
            options = AgentOptions.Parse(args, Views);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine("  --style NAME         oil, watercolor, brushstrokes or finebrushstrokes");
            Console.Error.WriteLine(AgentOptions.Usage(Views));
            return 2;
        }

        var windowSettings = new NativeWindowSettings
        {
            ClientSize = new Vector2i(options.Width, options.Height),
            // a capture needs no visible window; without a border it can be larger than the monitor
            StartVisible = !options.HasCapture,
            WindowBorder = options.HasCapture ? WindowBorder.Hidden : WindowBorder.Resizable,
            Title = "OpenTK — text and UI",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        };

        using var window = new ExampleWindow(GameWindowSettings.Default, windowSettings, options, style);
        if (options.HasCapture && window.FramebufferSize != windowSettings.ClientSize)
        {
            Console.Error.WriteLine($"The image size {options.Width}x{options.Height} is not possible here " +
                                    $"(the window became {window.FramebufferSize.X}x{window.FramebufferSize.Y}).");
            return 1;
        }
        window.Run();
        return 0;
    }
}

// Physically based rendering with image based lighting, shadows, emission, HDR, bloom, tone mapping and FXAA:
//  - a steampunk gun and five spheres with different materials on a stone floor; the gun, the rusted metal,
//    the sci-fi panels and the floor use mask maps (metalness, ambient occlusion, smoothness from a texture),
//    the sci-fi panels have glowing lines (emission map),
//  - the environment (an HDR panorama) lights the scene and is drawn as sky; three environments: a sunset in
//    Venice, Shanghai at night and a photo studio (key N),
//  - a directional light with cascaded shadow maps (not at night) and three colored point lights with
//    glowing bulbs (emission; they neither cast nor receive shadows).
// Keys: right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster,
// 1 = final image, 2-6 = color/normal/position/material/emission G-buffer, N = next environment, I = environment light on/off,
// B = bloom on/off, M = tone mapping operator, T = tone mapping on/off, G = gamma correction on/off,
// F = FXAA on/off, H = shadows on/off, V = normal / oil / watercolor / brushstrokes / finebrushstrokes (project Painting), Page up/down = exposure, Tab = UI on/off,
// P = pause, . = one time step, Escape = quit.
// UI (lecture 12): a settings panel at the right edge, a title, the frame rate and the names of the
// spheres, in canvas units: the layout stays the same at every resolution and aspect ratio.
// Command line (see Engine.AI): --screenshot out.png --view normal --dump scene.json captures a frame
// without a visible window, so that an AI agent can look at the scene.
internal sealed class ExampleWindow : Application
{
    private const float BloomIntensity = 0.06f;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private PaintingEffect? _painting;      // makes the final image look painted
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

    // shadows of the directional light: three cascades, and the shadow casters of each cascade
    private CascadedShadowMap? _shadows;
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private bool _shadowsEnabled = true;

    // point lights (not part of the scene graph)
    private readonly List<PointLight> _pointLights = new();
    private readonly List<SceneNode> _bulbs = new();
    private readonly List<PointLight> _visibleLights = new();

    // 0 = final image, 1 = color buffer, 2 = normal buffer, 3 = position buffer, 4 = material buffer
    private int _displayMode;
    private float _elapsedTime;

    // UI: 1080 canvas units high, whatever the window size (see Canvas)
    private readonly Canvas _canvas = new(1920, 1080);
    private SpriteBatch? _spriteBatch;
    private Font? _font;
    private Ui? _ui;
    private bool _showUi = true;
    private float _framesPerSecond;
    private readonly List<SceneNode> _sphereNodes = new();

    // what an AI agent wants to see (command line)
    private readonly AgentOptions _options;
    private readonly PaintingStyle _startStyle;

    public ExampleWindow(GameWindowSettings gameSettings, NativeWindowSettings windowSettings, AgentOptions options, PaintingStyle style)
        : base(gameSettings, windowSettings)
    {
        _options = options;
        _startStyle = style;
        _displayMode = options.View;
        _showUi = options.ShowUi;
    }

    protected override void Initialize()
    {
        // Capture: no waiting for the monitor, and the time is moved to the requested moment in fixed steps,
        // so that the same command always leads to the same image.
        VSync = _options.HasCapture ? VSyncMode.Off : VSyncMode.On;
        if (_options.HasCapture) Step((int)Math.Round(_options.Time / FixedDeltaTime));

        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces,
            BloomIntensity = BloomIntensity,
            Fxaa = true
        };
        _mouseCamera = new MouseCamera(new Vector3(0, 1.8f, 7.0f), 0.0f, -0.12f);
        _mouseCamera.Camera.FieldOfViewDegrees = 55.0f;
        _painting = new PaintingEffect(_renderer) { Style = _startStyle, Camera = _mouseCamera.Camera };

        // the environments: HDR panoramas (polyhaven.com, CC0); the maps for IBL are calculated on the GPU
        _environments.Add(new EnvironmentSetup("Venice sunset",
            EnvironmentMap.FromHdrFile(Asset("venice_sunset_2k.hdr")), new Vector3(2.0f, 1.6f, 1.2f), 1.0f));
        _environments.Add(new EnvironmentSetup("Shanghai at night",
            EnvironmentMap.FromHdrFile(Asset("shanghai_bund_2k.hdr")), Vector3.Zero, 0.8f));
        _environments.Add(new EnvironmentSetup("Studio",
            EnvironmentMap.FromHdrFile(Asset("studio_small_09_2k.hdr")), new Vector3(1.2f, 1.2f, 1.2f), 1.0f));
        ApplyEnvironment();

        // meshes
        _floor = new Mesh(Primitives.CreatePlane(80.0f, 26.0f)) { Name = "plane" };
        _sphere = new Mesh(Primitives.CreateSphere(1.0f, 48, 96)) { Name = "sphere" };
        _gun = new Mesh(ObjLoader.Load(Asset("steampunk_gun.obj"))) { Name = "steampunk_gun.obj" };

        // materials with mask maps (red = metalness, green = ambient occlusion, alpha = smoothness)
        var stoneworks = new GBufferMaterial(LoadTexture("stoneworks_albedo.png"), LoadTexture("stoneworks_normal.png"))
            { MaskMap = LoadTexture("stoneworks_mask.png"), OcclusionStrength = 0.0f };   // no occlusion in the mask
        var gunMaterial = new GBufferMaterial(LoadTexture("gun_albedo.png"), LoadTexture("gun_normal.png"))
            { MaskMap = LoadTexture("gun_mask.png") };
        var rusted = new GBufferMaterial(LoadTexture("rusted_albedo.png"), LoadTexture("rusted_normal.png"))
            { MaskMap = LoadTexture("rusted_mask.png") };
        var scifi = new GBufferMaterial(LoadTexture("scifi_albedo.png"), LoadTexture("scifi_normal.png"))
            { MaskMap = LoadTexture("scifi_mask.png"), OcclusionStrength = 0.0f,
              EmissionMap = LoadTexture("scifi_emission.png"), EmissionColor = new Vector3(0.2f, 0.7f, 1.0f), EmissionStrength = 12.0f };

        // materials with constant values: plain colors are textures with a single pixel
        Texture flatNormalMap = Track(Texture.FromColor(128, 128, 255));
        var gold = new GBufferMaterial(Track(Texture.FromColor(255, 195, 85)), flatNormalMap) { Metalness = 1.0f, Roughness = 0.2f };
        var chrome = new GBufferMaterial(Track(Texture.FromColor(230, 230, 235)), flatNormalMap) { Metalness = 1.0f, Roughness = 0.03f };
        var redPlastic = new GBufferMaterial(Track(Texture.FromColor(180, 20, 20)), flatNormalMap) { Metalness = 0.0f, Roughness = 0.35f };

        // the scene
        // the floor receives shadows, but does not cast any (nothing is below it)
        _scene.Add(new SceneNode("Floor", _floor, stoneworks) { CastShadows = false });

        // cascades end at 5, 14 and 40 units in front of the camera
        _shadows = new CascadedShadowMap([5.0f, 14.0f, 40.0f], 2048);
        _gunNode = _scene.Add(new SceneNode("Gun", _gun, gunMaterial) { Position = new Vector3(0, 1.7f, 0.8f), Scale = new Vector3(3.0f) });

        (string Name, GBufferMaterial Material, float X, float Z)[] spheres =
        [
            ("Gold", gold, -4.2f, -1.0f), ("Rusted", rusted, -2.4f, 0.6f), ("Chrome", chrome, 2.4f, 0.6f),
            ("Sci-fi", scifi, 4.2f, -1.0f), ("Plastic", redPlastic, 1.2f, -3.5f)
        ];
        foreach ((string name, GBufferMaterial material, float x, float z) in spheres)
            _sphereNodes.Add(_scene.Add(new SceneNode(name, _sphere, material) { Position = new Vector3(x, 0.7f, z), Scale = new Vector3(0.7f) }));

        // three colored point lights circle low above the floor
        Vector3[] lightColors = [new(1.0f, 0.35f, 0.15f), new(0.2f, 0.5f, 1.0f), new(0.4f, 1.0f, 0.4f)];
        foreach (Vector3 color in lightColors)
        {
            _pointLights.Add(new PointLight { DiffuseColor = color * 12.0f, Radius = 4.0f });

            // a small glowing bulb where the light is: it emits light (bloom), but is no light source itself.
            // A bulb neither casts nor receives shadows - it would only throw a shadow of itself.
            var bulbMaterial = new GBufferMaterial(Track(Texture.FromColor(40, 40, 40)), flatNormalMap)
                { EmissionColor = color, EmissionStrength = 15.0f };
            _bulbs.Add(_scene.Add(new SceneNode("Bulb", _sphere, bulbMaterial)
                { Scale = new Vector3(0.08f), CastShadows = false, ReceiveShadows = false }));
        }

        InitializeUi();
    }

    // The UI: a font (distance field atlas from a TrueType file) and two 9-slice graphics.
    private void InitializeUi()
    {
        _spriteBatch = new SpriteBatch();
        _font = Font.FromFile(Asset("fonts/Roboto-Regular.ttf"));
        Texture panel = LoadTexture("ui_panel.png");
        Texture button = LoadTexture("ui_button.png");
        panel.SetClampToEdge();
        button.SetClampToEdge();
        _ui = new Ui(_font, new UiSkin
        {
            Panel = new NineSlice(panel, 16),       // 16 pixels: the rounded corners and the border
            Button = new NineSlice(button, 12)
        }) { IgnoreMouse = _options.HasCapture };
    }

    // The directional light comes from the sun of the panorama, so that the highlights fit the sky.
    // The environment replaces the ambient light, so AmbientColor is 0.
    private void ApplyEnvironment()
    {
        // The sun of the sunset is almost at the horizon: its shadows would be very long and faint.
        // For clearly visible shadows the direction of the sun is kept, but it is raised to at least ~40 degrees.
        Vector3 sun = Environment.Map.SunDirection;
        var horizontal = new Vector3(sun.X, 0, sun.Z).Normalized();
        Vector3 direction = sun.Y < 0.65f ? (horizontal * 0.76f + Vector3.UnitY * 0.65f) : sun;

        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = direction,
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
        _canvas.Resize(width, height);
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
        if (KeyboardState.IsKeyPressed(Keys.D6)) _displayMode = 5;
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
        if (KeyboardState.IsKeyPressed(Keys.H)) _shadowsEnabled = !_shadowsEnabled;
        if (KeyboardState.IsKeyPressed(Keys.V)) _painting!.NextStyle();
        if (KeyboardState.IsKeyDown(Keys.PageUp)) deferred.Exposure *= 1.0f + UnscaledDeltaTime;
        if (KeyboardState.IsKeyDown(Keys.PageDown)) deferred.Exposure /= 1.0f + UnscaledDeltaTime;
        if (KeyboardState.IsKeyPressed(Keys.Tab)) _showUi = !_showUi;
        if (KeyboardState.IsKeyPressed(Keys.P)) Paused = !Paused;
        if (KeyboardState.IsKeyPressed(Keys.Period)) Step();

        // right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster
        // (with the real time, so that it also works while the animation is paused)
        _mouseCamera!.Update(KeyboardState, MouseState, UnscaledDeltaTime);
        Camera camera = _mouseCamera.Camera;

        // the gun turns slowly
        _gunNode!.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, _elapsedTime * 0.3f);

        // the point lights and their bulbs circle around the gun
        for (int i = 0; i < _pointLights.Count; i++)
        {
            float angle = _elapsedTime * 0.5f + i * 2.0f * MathF.PI / _pointLights.Count;
            _pointLights[i].Position = new Vector3(MathF.Cos(angle) * 3.2f, 0.5f, MathF.Sin(angle) * 3.2f);
            _bulbs[i].Position = _pointLights[i].Position;
        }

        // world matrices and visible nodes; all nodes have to be moved before
        _scene.Update();
        Frustum frustum = _renderer!.GetFrustum(camera);
        _scene.CollectVisible(frustum, camera.Position, _renderList);

        // shadows: the light view of every cascade, then the objects inside it (they may be outside the camera view)
        _shadows!.Update(camera, _renderer.DirectionalLight.Direction, _renderer.AspectRatio);
        for (int i = 0; i < _shadows.CascadeCount; i++)
            _scene.CollectVisible(_shadows.GetFrustum(i), camera.Position, _shadowCasters[i]);

        // only the lights whose volume is in view
        _visibleLights.Clear();
        foreach (PointLight light in _pointLights)
        {
            if (frustum.SphereInFrustum(light.Position, light.Radius))
                _visibleLights.Add(light);
        }

        // the UI is built in Update (it handles the mouse); Render only draws what was collected
        if (UnscaledDeltaTime > 0) _framesPerSecond = MathHelper.Lerp(_framesPerSecond, 1.0f / UnscaledDeltaTime, 0.05f);
        if (_showUi) UpdateUi(camera, frustum);
    }

    // Immediate mode UI: every frame the whole UI is described again. All rectangles are in canvas
    // units (1080 high) and anchored at the edges of the canvas or of their panel.
    private void UpdateUi(Camera camera, Frustum frustum)
    {
        Ui ui = _ui!;
        DeferredRendering deferred = _deferred!;
        var shadowed = new TextStyle { OutlineWidth = 0.12f, ShadowOffset = new Vector2(3, 4) };

        ui.Begin(_canvas, MouseState, ClientSize);

        // title at the top center, frame rate at the top left
        ui.Label(UiRect.At(Anchor.Top, new Vector2(900, 80), new Vector2(0, 20)), "Text and UI",
            TextAlign.Center, 64, style: shadowed);
        string status = Paused ? FormattableString.Invariant($"paused at {_elapsedTime:0.00} s") : $"{_framesPerSecond:0} fps";
        ui.Label(UiRect.At(Anchor.TopLeft, new Vector2(400, 40), new Vector2(24, 20)),
            $"{status}, {_spriteBatch!.DrawCalls} UI draw calls", style: shadowed);

        // the names of the spheres follow them: 3D position -> canvas position, text centered above
        foreach (SceneNode sphere in _sphereNodes)
        {
            Vector3 top = sphere.Position + new Vector3(0, 0.95f, 0);
            if (!frustum.SphereInFrustum(sphere.Position, 0.7f)) continue;
            if (_canvas.WorldToCanvas(top, camera) is not Vector2 position) continue;
            ui.Label(UiRect.AtPosition(position, new Vector2(300, 36), new Vector2(0.5f, 1.0f)), sphere.Name,
                TextAlign.Center, 30, style: new TextStyle { OutlineWidth = 0.2f });
        }

        // the settings panel at the right edge; its rows are placed relative to the panel
        const float rowHeight = 46, rowStep = 56, side = 22;
        float y = 18;
        ui.BeginPanel(UiRect.At(Anchor.TopRight, new Vector2(440, 766), new Vector2(24, 24)));
        ui.Label(UiRect.Row(y, rowHeight, side), "Rendering", TextAlign.Center, 34);
        y += rowStep + 6;

        if (ui.Button(UiRect.Row(y, rowHeight, side), Environment.Name))
        {
            _currentEnvironment = (_currentEnvironment + 1) % _environments.Count;
            ApplyEnvironment();
        }
        y += rowStep;
        ui.Toggle(UiRect.Row(y, rowHeight, side), "Environment light", ref _environmentLight);
        y += rowStep;

        // properties cannot be passed with ref: copy, change, write back
        float exposure = deferred.Exposure;
        if (ui.Slider(UiRect.Row(y, rowHeight, side), "Exposure", ref exposure, 0.1f, 3.0f)) deferred.Exposure = exposure;
        y += rowStep;
        float bloom = deferred.BloomIntensity;
        if (ui.Slider(UiRect.Row(y, rowHeight, side), "Bloom", ref bloom, 0.0f, 0.2f, "0.000")) deferred.BloomIntensity = bloom;
        y += rowStep;

        if (ui.Button(UiRect.Row(y, rowHeight, side), $"Tone mapping: {deferred.ToneMappingOperator}"))
            deferred.ToneMappingOperator = (ToneMappingOperator)(((int)deferred.ToneMappingOperator + 1) % 3);
        y += rowStep;
        bool toneMapping = deferred.ToneMapping;
        if (ui.Toggle(UiRect.Row(y, rowHeight, side), "Tone mapping", ref toneMapping)) deferred.ToneMapping = toneMapping;
        y += rowStep;
        bool gamma = deferred.GammaCorrection;
        if (ui.Toggle(UiRect.Row(y, rowHeight, side), "Gamma correction", ref gamma)) deferred.GammaCorrection = gamma;
        y += rowStep;
        bool fxaa = deferred.Fxaa;
        if (ui.Toggle(UiRect.Row(y, rowHeight, side), "FXAA", ref fxaa)) deferred.Fxaa = fxaa;
        y += rowStep;
        ui.Toggle(UiRect.Row(y, rowHeight, side), "Shadows", ref _shadowsEnabled);
        y += rowStep;
        string look = _painting!.Style == PaintingStyle.None ? "Normal" : _painting.Style.ToString();
        if (ui.Button(UiRect.Row(y, rowHeight, side), $"Look (V): {look}")) _painting.NextStyle();
        y += rowStep;

        // buttons with relative anchors: three per row, each takes a third of the width
        string[] views = ["Final", "Color", "Normal", "Position", "Material", "Emission"];
        for (int i = 0; i < views.Length; i++)
        {
            int column = i % 3;
            float top = y + i / 3 * rowStep;
            var rect = new UiRect(new Vector2(column / 3.0f, 0), new Vector2((column + 1) / 3.0f, 0),
                new Vector2(column == 0 ? side : 4, top), new Vector2(column == 2 ? -side : -4, top + rowHeight));
            if (ui.Button(rect, views[i])) _displayMode = i;
        }
        ui.EndPanel();

        // a hint at the bottom center
        ui.Label(UiRect.At(Anchor.Bottom, new Vector2(1400, 40), new Vector2(0, 20)),
            "Right mouse button: look around   ·   WASD, Q/E: move   ·   V: painted look   ·   Tab: hide UI",
            TextAlign.Center, 24, new Vector4(1, 1, 1, 0.8f), shadowed);

        ui.End();
    }

    protected override void Render()
    {
        Camera camera = _mouseCamera!.Camera;

        // 1. geometry pass: all opaque objects into the G-buffer
        // 0. shadow maps: the shadow casters of each cascade, seen from the light
        bool shadows = _shadowsEnabled && Environment.SunColor != Vector3.Zero;
        if (shadows)
        {
            for (int i = 0; i < _shadows!.CascadeCount; i++)
                _deferred!.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);
        }

        _deferred!.BeginGeometryPass();
        foreach (SceneNode node in _renderList.Opaque)
            _renderer!.Draw(node, camera);

        // 2. light pass (into the HDR light buffer), or one of the G-buffer textures as debug view
        switch (_displayMode)
        {
            case 0:
                if (_environmentLight)
                    _deferred.DrawEnvironmentLight(Environment.Map, camera);
                _deferred.DrawDirectionalLight(camera, shadows ? _shadows : null);
                foreach (PointLight light in _visibleLights)
                    _deferred.DrawPointLight(light, camera);

                // 3. bloom, tone mapping and gamma correction
                _deferred.ToneMapToScreen();

                // 4. transparent objects: forward, sorted from back to front (none in this scene)
                _deferred.BeginTransparentPass();
                foreach (SceneNode node in _renderList.Transparent)
                    _renderer!.Draw(node, camera);

                // 5. anti-aliasing (FXAA) and the painted look onto the screen;
                // the gun turns, and the pattern of the paint has to turn with it
                _painting!.MovingObjects.Clear();
                Box3 box = _gun!.Bounds;
                Matrix4 gun = Matrix4.CreateFromQuaternion(_gunNode!.Rotation) * Matrix4.CreateTranslation(_gunNode.Position);
                // the box in meters (the gun is scaled), a little larger so that the surface is surely inside
                _painting.MovingObjects.Add(new MovingObject(gun, box.Center * _gunNode.Scale, box.HalfSize * _gunNode.Scale * 1.02f));
                _deferred.ImageEffect = _painting.Style == PaintingStyle.None ? null : _painting;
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
            case 4:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.MaterialTexture, camera);
                break;
            default:
                _deferred.ShowGBufferTexture(_deferred.GBuffer.EmissionTexture, camera);
                break;
        }

        // 6. UI on top of the finished image (after FXAA: not tone mapped, not blurred)
        if (_showUi)
        {
            _spriteBatch!.Begin(_canvas);
            _ui!.Draw(_spriteBatch);
            _spriteBatch.End();
        }

        if (_options.HasCapture && StepsRemaining == 0)
        {
            Capture(camera);
            Close();
        }
    }

    // Saves the finished image and the scene description for an AI agent.
    private void Capture(Camera camera)
    {
        if (_options.ScreenshotPath is not null)
            Screenshot.SavePng(_options.ScreenshotPath, FramebufferSize.X, FramebufferSize.Y);
        if (_options.DumpPath is null) return;

        new SceneDump
        {
            Scene = _scene,
            Camera = camera,
            RenderList = _renderList,
            Width = FramebufferSize.X,
            Height = FramebufferSize.Y,
            Time = _elapsedTime,
            Environment = Environment.Name,
            DirectionalLight = _renderer!.DirectionalLight,
            PointLights = _pointLights,
            Rendering = _deferred
        }.Write(_options.DumpPath);
    }

    protected override void Shutdown()
    {
        _spriteBatch?.Dispose();
        _font?.Dispose();
        _shadows?.Dispose();
        foreach (EnvironmentSetup environment in _environments)
            environment.Map.Dispose();
        _floor?.Dispose();
        _sphere?.Dispose();
        _gun?.Dispose();
        foreach (Texture texture in _textures)
            texture.Dispose();
        _painting?.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
