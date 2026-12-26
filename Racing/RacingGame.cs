using System.Diagnostics;
using Engine;
using Engine.AI;
using Engine.Deferred;
using Engine.Gltf;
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

namespace Racing;

// What the command line says about the start; Track, Difficulty and Time are the numbers of the choices in the menu
internal sealed record StartOptions(int Track, int Difficulty, int Time, bool Menu, bool Clumsy,
    PaintingStyle Style = PaintingStyle.None, int Frames = 1, int Benchmark = 0)
{
    // For screenshots and measurements the test driver drives, without a visible window
    public bool IsHidden(AgentOptions options) => options.HasCapture || Benchmark > 0;
}

// A small arcade racing game in low-poly style.
// Keys: arrow keys or WASD = drive, C = camera, N = day / evening / night, V = normal / oil / watercolor, R = back to the start, B = the test driver takes
// over, P = pause, Escape = menu.
internal sealed class RacingGame : Application
{
    private sealed record Mood(string Sky, Vector3 SunDirection, Vector3 SunColor, Vector3 FogColor, float FogDensity,
        float Exposure, float LampStrength, Vector3 SmokeLight, Vector3 SmokeShadow);

    private static readonly Mood[] Moods =
    [
        new("sky_day.hdr", new(0.55f, 0.62f, 0.55f), new(3.4f, 3.1f, 2.6f), new(0.62f, 0.82f, 0.93f), 0.0011f, 0.8f, 0, new(1, 1, 0.98f), new(0.7f, 0.76f, 0.84f)),
        new("sky_dusk.hdr", new(0.75f, 0.30f, 0.5f), new(1.5f, 0.75f, 0.42f), new(0.36f, 0.15f, 0.09f), 0.0016f, 1.05f, 1, new(0.95f, 0.68f, 0.52f), new(0.45f, 0.33f, 0.4f)),
        new("sky_night.hdr", new(-0.5f, 0.5f, -0.6f), new(0.10f, 0.13f, 0.22f), new(0.006f, 0.010f, 0.026f), 0.0016f, 1.25f, 1, new(0.42f, 0.45f, 0.55f), new(0.16f, 0.18f, 0.26f))
    ];

    private readonly AgentOptions _options;
    private readonly StartOptions _start;
    private readonly bool _isHidden;
    private readonly (string Name, Track Track)[] _tracks;
    private readonly World?[] _worlds;          // loaded when they are needed
    private World _world = null!;               // the selected one
    private Race _race = null!;
    private readonly Menu _menu;
    private bool _isInMenu;
    private bool _botDrives;
    private Car PlayerCar => _race.Player.Car;
    private Difficulty Difficulty => Difficulty.All[_menu[DifficultyRow]];
    private int MoodIndex => _menu[MoodRow];

    // rows of the menu
    private const int TrackRow = 0, DifficultyRow = 1, MoodRow = 2;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private CascadedShadowMap? _shadows;
    private PaintingEffect? _painting;
    private readonly RenderList _renderList = new();
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private readonly Dictionary<string, GltfResources> _models = new();
    private readonly ChaseCamera _camera = new();
    private Effects? _effects;
    private float _sceneryTime;

    private readonly EnvironmentMap[] _skies = new EnvironmentMap[Moods.Length];
    private readonly List<PointLight> _visibleLamps = new();
    private readonly List<SpotLight> _visibleHeadlights = new();
    private int _frames;
    private const int WarmUpFrames = 60;
    private int _captured;                  // frames without a visible window
    private readonly Stopwatch _stopwatch = new();
    private float _titleTime;

    private readonly Canvas _canvas = new(1920, 1080);
    private Hud? _hud;
    private Font? _font;

    // For screenshots: looks at the world from this point instead of following the car
    public Vector3? LookFrom { get; init; }
    public Vector3 LookAt { get; init; }

    // For screenshots of the effects: the test driver steers a little too far to the right
    private readonly bool _clumsy;

    public RacingGame(NativeWindowSettings settings, AgentOptions options, (string Name, Track Track)[] tracks, StartOptions start)
        : base(GameWindowSettings.Default, settings)
    {
        _options = options;
        _start = start;
        _isHidden = start.IsHidden(options);
        _clumsy = start.Clumsy;
        _tracks = tracks;
        _worlds = new World?[tracks.Length];
        _menu = new Menu(("TRACK", tracks.Select(t => t.Track.Name).ToArray()), ("OPPONENTS", Difficulty.All.Select(d => d.Name).ToArray()), ("TIME", ["Day", "Evening", "Night"]))
        {
            [TrackRow] = start.Track, [DifficultyRow] = start.Difficulty, [MoodRow] = start.Time
        };
        _isInMenu = start.Menu;
        _botDrives = _isHidden;
    }

    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    protected override void Initialize()
    {
        VSync = _isHidden ? VSyncMode.Off : VSyncMode.On;
        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces, BloomIntensity = 0.05f, Fxaa = true
        };
        _painting = new PaintingEffect(_renderer) { Style = _start.Style };
        _shadows = new CascadedShadowMap([18, 60, 190], 2048);

        _effects = new Effects(LoadModel("coast.glb").Materials["palette"], Asset("palette.json"));

        for (int i = 0; i < Moods.Length; i++) _skies[i] = EnvironmentMap.FromHdrFile(Asset(Moods[i].Sky));
        SelectWorld();

        _font = Font.FromFile(Asset("fonts/Roboto-Regular.ttf"));
        _hud = new Hud(_font, _canvas);

        // for a screenshot: the test driver drives until the requested moment, without drawing
        if (!_isHidden) return;
        for (int i = 0; i < Math.Round(_options.Time * 60); i++) Simulate(1 / 60f);
        Paused = true;
    }

    private GltfResources LoadModel(string name)
    {
        if (!_models.TryGetValue(name, out GltfResources? model))
            _models[name] = model = GltfModel.Load(Asset(name)).Upload();
        return model;
    }

    // Loads the track that is selected in the menu, if necessary, and starts a new race there
    private void SelectWorld()
    {
        int index = _menu[TrackRow];
        _world = _worlds[index] ??= new World(_tracks[index].Name, _tracks[index].Track, LoadModel);
        ApplyMood();
        StartRace();
    }

    private void StartRace()
    {
        _race = new Race(_world.Track, _world.Line, Difficulty);
        _effects!.Clear();
        _effects.Gravel = _world.Track.IsGravel;
        _camera.Reset();
    }

    private void ApplyMood()
    {
        Mood mood = Moods[MoodIndex];
        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = mood.SunDirection, DiffuseColor = mood.SunColor, AmbientColor = Vector3.Zero
        };
        _deferred!.Exposure = mood.Exposure;
        _world.SetLampStrength(mood.LampStrength);
    }

    protected override void FramebufferResized(int width, int height)
    {
        _renderer!.Resize(width, height);
        _deferred!.Resize(width, height);
        _canvas.Resize(width, height);
    }

    // ----- game ---------------------------------------------------------------------------------------

    private void Simulate(float deltaTime)
    {
        _race.Update(_clumsy ? Clumsy() : _botDrives || _isInMenu ? null : Keyboard(), deltaTime);
        // behind the menu the test drivers drive a race, seen from all sides
        if (_isInMenu) _camera.Circle(PlayerCar, _sceneryTime);
        else _camera.Update(PlayerCar, deltaTime);
        if (deltaTime <= 0) return;
        _sceneryTime += deltaTime;
        foreach (Racer racer in _race.Racers)
        {
            // far away nobody sees them
            if (Vector3.DistanceSquared(racer.Car.Position, PlayerCar.Position) < 150 * 150) _effects!.Emit(racer.Car, deltaTime);
        }
        _effects!.EmitWind(PlayerCar, _camera.Camera, deltaTime);
        _effects.Update(deltaTime);
    }

    private Controls Clumsy()
    {
        _race.Player.Driver.BesideRoad = 0.4f;
        return _race.Player.Driver.Drive(PlayerCar) with { Throttle = 1, Brake = 0 };
    }

    private Controls Keyboard()
    {
        float Key(Keys a, Keys b) => KeyboardState.IsKeyDown(a) || KeyboardState.IsKeyDown(b) ? 1 : 0;
        return new Controls(Key(Keys.Up, Keys.W), Key(Keys.Down, Keys.S), Key(Keys.Right, Keys.D) - Key(Keys.Left, Keys.A));
    }

    private void MenuKeys()
    {
        if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
        if (KeyboardState.IsKeyPressed(Keys.Up)) _menu.MoveRow(-1);
        if (KeyboardState.IsKeyPressed(Keys.Down)) _menu.MoveRow(1);
        int step = (KeyboardState.IsKeyPressed(Keys.Right) ? 1 : 0) - (KeyboardState.IsKeyPressed(Keys.Left) ? 1 : 0);
        if (step != 0)
        {
            _menu.Change(step);
            if (_menu.SelectedRow == TrackRow) SelectWorld();
            else ApplyMood();
        }
        if (KeyboardState.IsKeyPressed(Keys.Enter) || KeyboardState.IsKeyPressed(Keys.KeyPadEnter))
        {
            _isInMenu = false;
            StartRace();
        }
    }

    private void NextStyle() => _painting!.Style = (PaintingStyle)(((int)_painting.Style + 1) % Enum.GetValues<PaintingStyle>().Length);

    private void RaceKeys()
    {
        bool isFinished = _race.Phase == RacePhase.Finished;
        if (KeyboardState.IsKeyPressed(Keys.Escape) || (isFinished && KeyboardState.IsKeyPressed(Keys.Enter)))
        {
            _isInMenu = true;
            Paused = false;
            StartRace();
            return;
        }
        if (KeyboardState.IsKeyPressed(Keys.C)) _camera.NextView();
        if (KeyboardState.IsKeyPressed(Keys.R)) StartRace();
        if (KeyboardState.IsKeyPressed(Keys.B)) _botDrives = !_botDrives;
        if (KeyboardState.IsKeyPressed(Keys.P)) Paused = !Paused;
        if (KeyboardState.IsKeyPressed(Keys.N))
        {
            _menu[MoodRow] = (MoodIndex + 1) % Moods.Length;
            ApplyMood();
        }
    }

    protected override void Update(float deltaTime)
    {
        if (!_isHidden)
        {
            if (KeyboardState.IsKeyPressed(Keys.V)) NextStyle();
            if (_isInMenu) MenuKeys();
            else RaceKeys();
        }
        // several screenshots or a measurement: one step per frame, always the same
        else if (_captured > 0) deltaTime = 1 / 60f;

        // frame rate in the title, twice per second
        _frames++;
        _titleTime += UnscaledDeltaTime;
        if (_titleTime > 0.5f)
        {
            Title = $"Racing — {_frames / _titleTime:0} fps";
            (_frames, _titleTime) = (0, 0);
        }

        // after a long stutter the game continues a little later instead of jumping
        Simulate(MathF.Min(deltaTime, 0.05f));

        _world.Update(_race, _sceneryTime, deltaTime);
        if (LookFrom is Vector3 from) _camera.Camera.LookAt(from, LookAt);
        Camera camera = _camera.Camera;
        _effects!.Build(PlayerCar, camera);
        Frustum frustum = _renderer!.GetFrustum(camera);
        _world.Scene.CollectVisible(frustum, camera.Position, _renderList);
        _shadows!.Update(camera, _renderer.DirectionalLight.Direction, _renderer.AspectRatio);
        for (int i = 0; i < _shadows.CascadeCount; i++)
            _world.Scene.CollectVisible(_shadows.GetFrustum(i), camera.Position, _shadowCasters[i]);

        _visibleLamps.Clear();
        _visibleHeadlights.Clear();
        _visibleLamps.AddRange(_world.TunnelLamps.Where(lamp => frustum.SphereInFrustum(lamp.Position, lamp.Radius)));
        if (Moods[MoodIndex].LampStrength > 0)     // it is evening or night
        {
            _visibleLamps.AddRange(_world.Lamps.Where(lamp => frustum.SphereInFrustum(lamp.Position, lamp.Radius)));
            _visibleHeadlights.AddRange(_world.Headlights.Where(light => frustum.SphereInFrustum(light.BoundingSphere.Center, light.BoundingSphere.Radius)));
        }
    }

    // ----- drawing ------------------------------------------------------------------------------------

    protected override void Render()
    {
        Camera camera = _camera.Camera;
        DeferredRendering deferred = _deferred!;
        Mood mood = Moods[MoodIndex];

        for (int i = 0; i < _shadows!.CascadeCount; i++) deferred.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);
        // the boxes around the cars begin a little above the road, so that the road is not in them
        _painting!.Camera = camera;
        _painting.MovingObjects.Clear();
        foreach (Matrix4 car in _world.CarMatrices) _painting.MovingObjects.Add(new MovingObject(car, new Vector3(0, 1.1f, 0), new Vector3(2.4f, 0.95f, 1.2f)));
        deferred.ImageEffect = _painting.Style == PaintingStyle.None ? null : _painting;

        deferred.BeginGeometryPass();
        foreach (SceneNode node in _renderList.Opaque) _renderer!.Draw(node, camera);
        _effects!.Draw(_renderer!, camera);

        deferred.DrawEnvironmentLight(_skies[MoodIndex], camera);
        deferred.DrawDirectionalLight(camera, _shadows);
        foreach (PointLight lamp in _visibleLamps) deferred.DrawPointLight(lamp, camera);
        foreach (SpotLight light in _visibleHeadlights) deferred.DrawSpotLight(light, camera);
        deferred.DrawFog(MoodIndex == 0 ? _world.Track.Fog ?? mood.FogColor : mood.FogColor, mood.FogDensity, camera);
        deferred.ToneMapToScreen();
        deferred.BeginTransparentPass();
        _effects!.DrawTransparent(_renderer!, camera, mood.SunDirection, mood.SmokeLight, mood.SmokeShadow);
        deferred.EndFrame();
        if (_options.ShowUi)
        {
            if (_isInMenu) _hud!.DrawMenu(_menu, _world.Track);
            else _hud!.DrawRace(_race, _world.Track, Difficulty.Name, _botDrives);
        }

        if (_isHidden) Capture();
    }

    // For images and measurements, at the end of every frame
    private void Capture()
    {
        if (_start.Benchmark > 0)
        {
            // wait until the graphics card has really drawn the frame; the first frames also load and compile
            GL.Finish();
            if (_captured == WarmUpFrames) _stopwatch.Restart();
            if (_captured++ < WarmUpFrames + _start.Benchmark) return;
            double milliseconds = _stopwatch.Elapsed.TotalMilliseconds / _start.Benchmark;
            Console.WriteLine(FormattableString.Invariant($"{_painting!.Style}, {FramebufferSize.X}x{FramebufferSize.Y}: {milliseconds:0.00} ms per frame = {1000 / milliseconds:0} fps"));
            Close();
            return;
        }

        if (_options.ScreenshotPath is string path)
        {
            string file = _start.Frames == 1 ? path : Path.ChangeExtension(path, null) + $"-{_captured}" + Path.GetExtension(path);
            Screenshot.SavePng(file, FramebufferSize.X, FramebufferSize.Y);
        }
        if (++_captured >= _start.Frames) Close();
    }

    protected override void Shutdown()
    {
        _painting?.Dispose();
        _effects?.Dispose();
        _font?.Dispose();
        _hud?.Dispose();
        foreach (GltfResources model in _models.Values) model.Dispose();
        foreach (EnvironmentMap sky in _skies) sky?.Dispose();
        _shadows?.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
