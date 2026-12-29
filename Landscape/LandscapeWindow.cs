using System.Diagnostics;
using Engine;
using Engine.AI;
using Engine.Deferred;
using Engine.Geometry;
using Engine.Lighting;
using Engine.OpenGL;
using Engine.Scenes;
using Engine.UI;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Painting;

namespace Landscape;

// What the command line says about the start; Look = camera position and target
internal sealed record StartOptions(PaintingStyle Style, TimeOfDay Time, float[]? Look, bool NoFaces, Place Place, bool Walk, bool VolumetricClouds, bool Vignette, int Benchmark);

// Afternoon: a bright day, but the light is already warm. Storm: at night, with lightning
internal enum TimeOfDay { Day, Afternoon, Evening, Night, Storm }

// Where the ride of the camera is
internal enum Place { Lake, Group, Hut }

// Who moves the camera: nobody, somebody who walks on the ground, or somebody who flies and passes through everything
internal enum Steering { Ride, Walk, Fly }

// A mountain lake. Keys: V = normal / oil / watercolor / brushstrokes / finebrushstrokes, N = day / afternoon / evening / night / storm, Tab = text, Escape = quit.
// C = ride / walk (mouse = look around, WASD = move, Shift = faster) / fly (also right mouse button, Q/E = down/up).
// R = vignette (darker corners) on/off.
// G = lake / people around the fire / door of a hut, F = people with or without faces.
internal sealed class LandscapeWindow : Application
{
    internal sealed record Mood(string Sky, Vector3 SunDirection, Vector3 SunColor, Vector3 HazeColor, float HazeDensity, float Exposure,
        Vector3 CloudLit, Vector3 CloudShadow)
    {
        public Vector4 Horizon { get; init; }           // color of the sky at the horizon, w = how much of it
        public float CloudCover { get; init; }
        public float Wind { get; init; } = 1;
        public float SkyLight { get; init; } = 1;       // brightness of the sky and its light
        public bool HasLightning { get; init; }
    }

    // in the order of TimeOfDay
    internal static readonly Mood[] Moods =
    [
        new("sky_day.hdr", new(0.80f, 0.45f, 0.30f), new(3.8f, 3.3f, 2.6f), new(0.50f, 0.68f, 0.88f), 0.00017f, 0.8f,
            new(1.55f, 1.48f, 1.36f), new(0.36f, 0.48f, 0.68f)),
        new("sky_day.hdr", new(0.80f, 0.30f, 0.34f), new(4.4f, 2.7f, 1.35f), new(0.84f, 0.65f, 0.55f), 0.00014f, 0.8f,
            new(1.75f, 1.15f, 0.72f), new(0.50f, 0.42f, 0.52f)) { Horizon = new(1.25f, 0.80f, 0.45f, 0.75f) },
        new("sky_dusk.hdr", new(0.75f, 0.30f, 0.5f), new(2.2f, 1.1f, 0.6f), new(0.34f, 0.20f, 0.24f), 0.00022f, 1.05f,
            new(0.85f, 0.30f, 0.17f), new(0.10f, 0.045f, 0.12f)),
        new("sky_night.hdr", new(0.45f, 0.50f, 0.55f), new(0.30f, 0.38f, 0.60f), new(0.012f, 0.020f, 0.045f), 0.00025f, 1.5f,
            new(0.075f, 0.095f, 0.15f), new(0.014f, 0.020f, 0.040f)) { SkyLight = 2 },
        new("sky_night.hdr", new(0.45f, 0.50f, 0.55f), new(0.14f, 0.17f, 0.25f), new(0.018f, 0.023f, 0.034f), 0.0005f, 1.6f,
            new(0.055f, 0.065f, 0.085f), new(0.014f, 0.018f, 0.026f)) { Horizon = new(0.035f, 0.042f, 0.058f, 1), CloudCover = 0.35f, Wind = 3, SkyLight = 2, HasLightning = true }
    ];

    private readonly AgentOptions _options;
    private readonly StartOptions _start;
    private readonly bool _isHidden;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private PaintingEffect? _painting;
    private CascadedShadowMap? _shadows;
    private readonly EnvironmentMap[] _skies = new EnvironmentMap[Moods.Length];
    private int _mood;

    private readonly Scene _scene = new();
    private readonly RenderList _renderList = new();
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private Terrain? _terrain;
    private Plants? _plants;
    private People? _people;
    private Huts? _huts;
    private Grass? _grass;
    private readonly GrassMaterial _grassMaterial = new();
    private Place _place;
    private readonly TerrainMaterial _terrainMaterial = new();
    private Mesh? _water;
    private SceneNode? _lake;
    private readonly WaterMaterial _waterMaterial = new();
    private readonly CloudMaterial _clouds;
    private readonly LightningMaterial _lightningMaterial = new();
    private Lightning _lightning;

    // the mirror image in the lake, in half the size
    private DeferredRendering? _mirror;
    private readonly Camera _mirrorCamera = new(Vector3.Zero, -Vector3.UnitZ);
    private readonly RenderList _mirrorList = new();

    private MouseCamera _mouseCamera = new(Vector3.Zero);
    private Walker? _walker;
    private const float MouseSensitivity = 0.0022f;     // radians per pixel
    private bool _ignoreMouse;                          // when the mouse is caught, its position jumps once
    private readonly Camera _camera = new(Vector3.Zero, -Vector3.UnitZ) { FieldOfViewDegrees = 50, NearPlane = 0.5f, FarPlane = 4000 };
    private Steering _steering;
    public const float RideDistance = 1.22f;        // from the center of the lake; 1 = at the shore
    private float _time;

    private readonly Canvas _canvas = new(1920, 1080);
    private SpriteBatch? _spriteBatch;
    private Font? _font;
    private bool _showText = true;
    private float _framesPerSecond;

    private const float Vignette = 0.55f;
    private const int WarmUpFrames = 60;
    private int _measured;
    private readonly Stopwatch _stopwatch = new();

    public LandscapeWindow(NativeWindowSettings settings, AgentOptions options, StartOptions start)
        : base(GameWindowSettings.Default, settings)
    {
        _options = options;
        _start = start;
        _isHidden = options.HasCapture || start.Benchmark > 0;
        _mood = (int)start.Time;
        _place = start.Place;
        _clouds = new CloudMaterial(start.VolumetricClouds);
        _showText = options.ShowUi;
    }

    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    protected override void Initialize()
    {
        VSync = _isHidden ? VSyncMode.Off : VSyncMode.On;
        if (_options.HasCapture) Step((int)Math.Round(_options.Time / FixedDeltaTime));

        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces, BloomIntensity = 0.04f, Fxaa = true
        };
        _mirror = new DeferredRendering(_renderer, FramebufferSize.X / 2, FramebufferSize.Y / 2);
        _painting = new PaintingEffect(_renderer) { Style = _start.Style, Vignette = _start.Vignette ? Vignette : 0, SpeedStrokes = false, Camera = _camera };
        // the shadow of a mountain is long: the last cascade reaches far, but is coarse
        _shadows = new CascadedShadowMap([60, 300, 1400], 2048) { CasterDistance = 900 };
        for (int i = 0; i < Moods.Length; i++) _skies[i] = EnvironmentMap.FromHdrFile(Asset(Moods[i].Sky));
        ApplyMood();

        _terrain = new Terrain(_scene, _terrainMaterial);
        _plants = new Plants(_scene);
        _grass = new Grass(_scene, _grassMaterial);
        _people = new People(_scene) { Faces = !_start.NoFaces };
        _huts = new Huts(_scene);
        _walker = new Walker(new Obstacles(_people.Obstacles));
        _water = new Mesh(Primitives.CreatePlane(3 * Terrain.LakeSize.Y)) { Name = "water" };
        _lake = _scene.Add(new SceneNode("Lake", _water, _waterMaterial)
        {
            Position = new Vector3(Terrain.LakeCenter.X, 0, Terrain.LakeCenter.Y), CastShadows = false
        });

        _spriteBatch = new SpriteBatch();
        _font = Font.FromFile(Asset("fonts/Roboto-Regular.ttf"));

        MoveCamera();
        if (_start.Walk) Steer(Steering.Walk);
    }

    private void ApplyMood()
    {
        _deferred!.Exposure = Moods[_mood].Exposure;
        (_clouds.SunDirection, _clouds.LitColor, _clouds.ShadowColor) = (Moods[_mood].SunDirection, Moods[_mood].CloudLit, Moods[_mood].CloudShadow);
        (_clouds.Cover, _clouds.Horizon) = (Moods[_mood].CloudCover, Moods[_mood].Horizon);
        ApplyLight();
    }

    // Sun or moon. For a moment lightning is the brightest light: then shadows fall away from it.
    private void ApplyLight()
    {
        Mood mood = Moods[_mood];
        _lightning = mood.HasLightning ? Lightning.At(_time) : default;
        _clouds.Lightning = _lightningMaterial.Lightning = _lightning;
        bool isFlash = _lightning.Strength > 0.08f;
        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = isFlash ? _lightning.Direction : mood.SunDirection, AmbientColor = Vector3.Zero,
            DiffuseColor = isFlash ? new Vector3(0.75f, 0.85f, 1.15f) * _lightning.Strength : mood.SunColor
        };
        _skies[_mood].Intensity = mood.SkyLight + 9 * _lightning.Strength;
    }

    protected override void FramebufferResized(int width, int height)
    {
        _renderer!.Resize(width, height);
        _deferred!.Resize(width, height);
        _mirror!.Resize(Math.Max(width / 2, 1), Math.Max(height / 2, 1));
        _canvas.Resize(width, height);
    }

    protected override void Update(float deltaTime)
    {
        _time += deltaTime;
        _waterMaterial.Time = _grassMaterial.Time = _time;
        _clouds.Time = _time * Moods[_mood].Wind;
        ApplyLight();
        if (!_isHidden) Keyboard();
        MoveCamera();
        _people!.Update(_time);
        _huts!.Update(_time);
        _grass!.Update(_camera.Position, _isHidden ? int.MaxValue : 6);

        _scene.Update();
        _scene.CollectVisible(_renderer!.GetFrustum(_camera), _camera.Position, _renderList);

        // the same camera on the other side of the water surface
        _mirrorCamera.LookAt(_camera.Position * new Vector3(1, -1, 1), _camera.Target * new Vector3(1, -1, 1));
        (_mirrorCamera.FieldOfViewDegrees, _mirrorCamera.NearPlane, _mirrorCamera.FarPlane) = (_camera.FieldOfViewDegrees, _camera.NearPlane, _camera.FarPlane);
        _scene.CollectVisible(_renderer.GetFrustum(_mirrorCamera), _mirrorCamera.Position, _mirrorList);

        _shadows!.Update(_camera, _renderer.DirectionalLight.Direction, _renderer.AspectRatio);
        for (int i = 0; i < _shadows.CascadeCount; i++)
            _scene.CollectVisible(_shadows.GetFrustum(i), _camera.Position, _shadowCasters[i]);

        if (UnscaledDeltaTime > 0) _framesPerSecond = MathHelper.Lerp(_framesPerSecond, 1 / UnscaledDeltaTime, 0.05f);
    }

    private void Keyboard()
    {
        if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
        if (KeyboardState.IsKeyPressed(Keys.V)) _painting!.NextStyle();
        if (KeyboardState.IsKeyPressed(Keys.R)) _painting!.Vignette = _painting.Vignette > 0 ? 0 : Vignette;
        if (KeyboardState.IsKeyPressed(Keys.C)) Steer((Steering)(((int)_steering + 1) % 3));
        if (KeyboardState.IsKeyPressed(Keys.F)) _people!.Faces = !_people.Faces;
        if (KeyboardState.IsKeyPressed(Keys.G))
        {
            _place = (Place)(((int)_place + 1) % 3);
            Steer(Steering.Ride);
        }
        if (KeyboardState.IsKeyPressed(Keys.Tab)) _showText = !_showText;
        if (KeyboardState.IsKeyPressed(Keys.N))
        {
            _mood = (_mood + 1) % Moods.Length;
            ApplyMood();
        }
        if (_steering == Steering.Fly) _mouseCamera.Update(KeyboardState, MouseState, UnscaledDeltaTime);
        if (_steering == Steering.Walk) Walk();
    }

    // Walking and flying begin where the camera is now
    private void Steer(Steering steering)
    {
        Vector3 direction = (_camera.Target - _camera.Position).Normalized();
        if (steering == Steering.Walk) _walker!.Place(_camera.Position.Xz, direction);
        if (steering == Steering.Fly) _mouseCamera = new MouseCamera(_camera.Position, _walker!.Yaw, _walker.Pitch) { MoveSpeed = 12 };
        _steering = steering;

        // The near plane has to be closer than the wall one stands at. In a small room a wider view is pleasant.
        (_camera.NearPlane, _camera.FieldOfViewDegrees) = steering == Steering.Walk ? (0.1f, 60) : (0.5f, 50);
        // while walking the mouse is invisible and cannot leave the window
        if (!_isHidden) CursorState = steering == Steering.Walk ? CursorState.Grabbed : CursorState.Normal;
        _ignoreMouse = true;
    }

    private void Walk()
    {
        if (!_ignoreMouse) _walker!.Look(MouseState.Delta.X * MouseSensitivity, -MouseState.Delta.Y * MouseSensitivity);
        _ignoreMouse = false;
        float Pressed(Keys key) => KeyboardState.IsKeyDown(key) ? 1 : 0;
        // after a long pause of the program not a jump over the whole meadow
        _walker!.Walk(Pressed(Keys.D) - Pressed(Keys.A), Pressed(Keys.W) - Pressed(Keys.S), KeyboardState.IsKeyDown(Keys.LeftShift), MathF.Min(UnscaledDeltaTime, 0.1f));
    }

    private void MoveCamera()
    {
        Vector3 position, target;
        if (_start.Look is float[] look)
        {
            position = new Vector3(look[0], look[1], look[2]);
            target = new Vector3(look[3], look[4], look[5]);
        }
        else if (_steering == Steering.Walk)
        {
            _camera.LookAt(_walker!.Eye, _walker.Eye + _walker.Forward);
            return;
        }
        else if (_steering == Steering.Ride && _place == Place.Hut)
        {
            // in front of the open door, nearer and further away
            position = _huts!.ToWorld(new Vector3(-0.2f + 1.1f * MathF.Sin(_time * 0.17f), 1.6f, 7.3f + 1.5f * MathF.Cos(_time * 0.11f)));
            target = _huts.ToWorld(new Vector3(-0.2f, 1.15f, -0.5f));
        }
        else if (_steering == Steering.Ride && _place == Place.Group)
        {
            // slowly around the open side of the group, at the height of the eyes, nearer and further away
            float angle = 0.6f * MathF.Sin(_time * 0.13f), distance = 5.5f + 2 * MathF.Sin(_time * 0.09f);
            Vector2 place = People.Center + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * distance;
            position = new Vector3(place.X, 0, place.Y);
            target = new Vector3(People.Center.X, Terrain.Height(People.Center.X, People.Center.Y) + 1.25f, People.Center.Y);
        }
        else if (_steering == Steering.Ride)
        {
            // slowly along the southern shore, back and forth, always looking over the lake to the mountains
            float angle = 0.75f * MathF.Sin(_time * 0.03f);
            Vector2 place = Terrain.LakeCenter + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * Terrain.LakeSize * RideDistance;
            position = new Vector3(place.X, 0, place.Y);
            target = new Vector3(-place.X * 0.5f, 45, -600);
        }
        else
        {
            position = _mouseCamera.Position;
            target = position + _mouseCamera.Forward;
        }
        // never below the ground or the water
        bool isRiding = _steering == Steering.Ride;
        float ground = MathF.Max(Terrain.Height(position.X, position.Z), 0) + (isRiding && _place == Place.Lake && _start.Look is null ? 13 : 1.7f);
        if (position.Y < ground) (position.Y, target.Y) = (ground, target.Y + (isRiding ? 0 : ground - position.Y));
        _camera.LookAt(position, target);
    }

    protected override void Render()
    {
        // for a screenshot at a later time only the last frames are drawn
        if (_options.HasCapture && StepsRemaining > 5) return;

        DeferredRendering deferred = _deferred!;
        for (int i = 0; i < _shadows!.CascadeCount; i++) deferred.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);

        // First the mirror image, without the lake. Only its light buffer is needed: it is not shown on the screen.
        _terrainMaterial.OnlyAboveWater = true;
        DrawScene(_mirror!, _mirrorCamera, _mirrorList.Opaque.Where(node => node != _lake && node.Material != _grassMaterial));
        _terrainMaterial.OnlyAboveWater = false;
        _waterMaterial.MirrorImage = _mirror!.LightBuffer.HdrTexture;
        _waterMaterial.MirrorViewProjection = _mirrorCamera.ViewMatrix * _mirrorCamera.GetProjectionMatrix(_renderer!.AspectRatio);

        // Blades of grass are smaller than a brush stroke: they would only flicker.
        bool withGrass = !_painting!.HasBrushstrokes;
        DrawScene(deferred, _camera, _renderList.Opaque.Where(node => withGrass || node.Material != _grassMaterial));
        deferred.ToneMapToScreen();
        deferred.ImageEffect = _painting.Style == PaintingStyle.None ? null : _painting;
        deferred.EndFrame();

        if (_showText) DrawText();
        if (_isHidden) Capture();
    }

    private void DrawScene(DeferredRendering deferred, Camera camera, IEnumerable<SceneNode> nodes)
    {
        deferred.BeginGeometryPass();
        foreach (SceneNode node in nodes) _renderer!.Draw(node, camera);
        deferred.DrawEnvironmentLight(_skies[_mood], camera);
        deferred.DrawDirectionalLight(camera, _shadows);

        _clouds.ColorTexture = deferred.GBuffer.ColorTexture;
        _clouds.PositionTexture = deferred.GBuffer.PositionTexture;
        _clouds.InverseViewProjection = (camera.ViewMatrix * camera.GetProjectionMatrix(_renderer!.AspectRatio)).Inverted();
        _clouds.ShadowsOnGround = true;
        // below closed clouds there are no single shadows
        if (Moods[_mood].CloudCover == 0) deferred.DrawFullscreen(_clouds, camera);       // darkens the light of sun and sky, but not the fire

        deferred.DrawPointLight(_people!.FireLight, camera);
        _huts!.DrawLights(deferred, camera);
        deferred.DrawFog(Moods[_mood].HazeColor, Moods[_mood].HazeDensity, camera);

        _clouds.ShadowsOnGround = false;
        deferred.DrawFullscreen(_clouds, camera);
        if (_lightning.Strength > 0)
        {
            _lightningMaterial.ColorTexture = deferred.GBuffer.ColorTexture;
            _lightningMaterial.InverseViewProjection = _clouds.InverseViewProjection;
            deferred.DrawFullscreen(_lightningMaterial, camera, additive: true);
        }
    }

    private void DrawText()
    {
        _spriteBatch!.Begin(_canvas);
        string camera = _steering switch
        {
            Steering.Ride => "C: walk",
            Steering.Walk => "mouse, WASD, Shift: walk   ·   C: fly",
            _ => "right mouse button, WASD, Q/E: fly   ·   C: ride"
        };
        _spriteBatch.DrawText(_font!, $"{_framesPerSecond:0} fps   ·   {_plants!.Count} plants   ·   V: {_painting!.Style}   ·   R: vignette   ·   N: {(TimeOfDay)_mood}   ·   G: lake / people / hut   ·   F: faces   ·   {camera}   ·   Tab: hide text",
            new Vector2(24, _canvas.Height - 50), 26, Vector4.One, new TextStyle { OutlineWidth = 0.15f });
        _spriteBatch.End();
    }

    private void Capture()
    {
        if (_start.Benchmark > 0)
        {
            // wait until the graphics card has really drawn the frame; the first frames also load and compile
            GL.Finish();
            if (_measured == WarmUpFrames) _stopwatch.Restart();
            if (_measured++ < WarmUpFrames + _start.Benchmark) return;
            double milliseconds = _stopwatch.Elapsed.TotalMilliseconds / _start.Benchmark;
            Console.WriteLine(FormattableString.Invariant($"{_painting!.Style}, {FramebufferSize.X}x{FramebufferSize.Y}: {milliseconds:0.00} ms per frame = {1000 / milliseconds:0} fps"));
            Close();
        }
        else if (StepsRemaining == 0)
        {
            if (_options.ScreenshotPath is string path) Screenshot.SavePng(path, FramebufferSize.X, FramebufferSize.Y);
            Close();
        }
    }

    protected override void Shutdown()
    {
        _terrain?.Dispose();
        _plants?.Dispose();
        _people?.Dispose();
        _huts?.Dispose();
        _grass?.Dispose();
        _water?.Dispose();
        foreach (EnvironmentMap? sky in _skies) sky?.Dispose();
        _shadows?.Dispose();
        _font?.Dispose();
        _spriteBatch?.Dispose();
        _painting?.Dispose();
        _mirror?.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
