using Engine;
using Engine.AI;
using Engine.Deferred;
using Engine.Gltf;
using Engine.Lighting;
using Engine.OpenGL;
using Engine.Scenes;
using Engine.UI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;

namespace Racing;

// A small arcade racing game in low-poly style.
// Keys: arrow keys or WASD = drive, C = camera, N = day / evening, R = back to the start, B = the test driver takes
// over, P = pause, Escape = quit.
internal sealed class RacingGame : Application
{
    private sealed record Mood(string Sky, Vector3 SunDirection, Vector3 SunColor, Vector3 FogColor, float FogDensity,
        float Exposure, float LampStrength, Vector3 SmokeLight, Vector3 SmokeShadow);

    private static readonly Mood[] Moods =
    [
        new("sky_day.hdr", new(0.55f, 0.62f, 0.55f), new(3.4f, 3.1f, 2.6f), new(0.62f, 0.82f, 0.93f), 0.0011f, 0.8f, 0, new(1, 1, 0.98f), new(0.7f, 0.76f, 0.84f)),
        new("sky_dusk.hdr", new(0.75f, 0.30f, 0.5f), new(1.5f, 0.75f, 0.42f), new(0.36f, 0.15f, 0.09f), 0.0016f, 1.05f, 1, new(0.95f, 0.68f, 0.52f), new(0.45f, 0.33f, 0.4f))
    ];

    // on the map, in the order of the racers
    private static readonly Vector4[] CarColors =
        [new(0.95f, 0.15f, 0.1f, 1), new(0.25f, 0.45f, 1, 1), new(1, 0.8f, 0.2f, 1), new(0.2f, 0.75f, 0.35f, 1), new(0.6f, 0.35f, 0.85f, 1), new(0.15f, 0.75f, 0.72f, 1)];

    private readonly AgentOptions _options;
    private readonly Track _track;
    private readonly RacingLine _line;
    private bool _botDrives;
    private Race _race;
    private Car PlayerCar => _race.Player.Car;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private CascadedShadowMap? _shadows;
    private readonly Scene _scene = new();
    private readonly RenderList _renderList = new();
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private readonly List<GltfResources> _models = new();
    private GltfResources? _landscape;
    private CarModel[] _carModels = [];
    private readonly ChaseCamera _camera = new();
    private Effects? _effects;
    private Scenery? _scenery;
    private float _sceneryTime;

    private readonly EnvironmentMap[] _skies = new EnvironmentMap[Moods.Length];
    private readonly List<PointLight> _lamps = new();
    private readonly List<PointLight> _tunnelLamps = new();     // always on
    private readonly List<PointLight> _visibleLamps = new();
    private readonly PointLight _headlights = new() { DiffuseColor = new Vector3(1, 0.93f, 0.8f) * 42, Radius = 20 };
    private int _mood;
    private int _frames;
    private float _titleTime;

    private readonly Canvas _canvas = new(1920, 1080);
    private SpriteBatch? _spriteBatch;
    private Font? _font;

    // For screenshots: looks at the world from this point instead of following the car
    public Vector3? LookFrom { get; init; }
    public Vector3 LookAt { get; init; }

    // For screenshots of the effects: the test driver steers a little too far to the right
    private readonly bool _clumsy;

    public RacingGame(NativeWindowSettings settings, AgentOptions options, Track track, bool evening, bool clumsy = false) : base(GameWindowSettings.Default, settings)
    {
        _options = options;
        _clumsy = clumsy;
        _track = track;
        _mood = evening ? 1 : 0;
        _line = new RacingLine(track);
        _botDrives = options.HasCapture;
        _race = new Race(track, _line);
    }

    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    protected override void Initialize()
    {
        VSync = _options.HasCapture ? VSyncMode.Off : VSyncMode.On;
        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces, BloomIntensity = 0.05f, Fxaa = true
        };
        _shadows = new CascadedShadowMap([18, 60, 190], 2048);

        _landscape = LoadModel("coast.glb");
        SceneNode landscape = _scene.Add(_landscape.CreateNode("Landscape"));
        foreach (SceneNode part in landscape.Children)
            if (part.Mesh?.Name is "water" or "glow" or "always") part.CastShadows = false;
        _scenery = new Scenery(_scene, _track, LoadModel);
        GltfResources wheel = LoadModel("wheel.glb");
        _carModels = new[] { "red", "blue", "yellow", "green", "purple", "teal" }
            .Select(color => new CarModel(_scene, LoadModel($"car_{color}.glb"), wheel)).ToArray();

        _effects = new Effects(_landscape.Materials["palette"], Asset("palette.json"));

        for (int i = 0; i < Moods.Length; i++) _skies[i] = EnvironmentMap.FromHdrFile(Asset(Moods[i].Sky));
        foreach (Vector3 position in _track.Lamps)
            _lamps.Add(new PointLight { Position = position, DiffuseColor = new Vector3(1, 0.68f, 0.36f) * 420, Radius = 38 });
        foreach (Vector3 position in _track.TunnelLamps)
            _tunnelLamps.Add(new PointLight { Position = position, DiffuseColor = new Vector3(1, 0.9f, 0.72f) * 110, Radius = 20 });
        ApplyMood();

        _spriteBatch = new SpriteBatch();
        _font = Font.FromFile(Asset("fonts/Roboto-Regular.ttf"));

        // for a screenshot: the test driver drives until the requested moment, without drawing
        if (!_options.HasCapture) return;
        for (int i = 0; i < Math.Round(_options.Time * 60); i++) Simulate(1 / 60f);
        Paused = true;
    }

    private GltfResources LoadModel(string name)
    {
        GltfResources model = GltfModel.Load(Asset(name)).Upload();
        _models.Add(model);
        return model;
    }

    private void ApplyMood()
    {
        Mood mood = Moods[_mood];
        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = mood.SunDirection, DiffuseColor = mood.SunColor, AmbientColor = Vector3.Zero
        };
        _deferred!.Exposure = mood.Exposure;
        _landscape!.Materials["glow"].EmissionStrength = mood.LampStrength;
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
        _race.Update(_clumsy ? Clumsy() : _botDrives ? null : Keyboard(), deltaTime);
        _camera.Update(PlayerCar, deltaTime);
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

    protected override void Update(float deltaTime)
    {
        if (!_options.HasCapture)
        {
            if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
            if (KeyboardState.IsKeyPressed(Keys.C)) _camera.NextView();
            if (KeyboardState.IsKeyPressed(Keys.R))
            {
                _race = new Race(_track, _line);
                _effects!.Clear();
            }
            if (KeyboardState.IsKeyPressed(Keys.B)) _botDrives = !_botDrives;
            if (KeyboardState.IsKeyPressed(Keys.P)) Paused = !Paused;
            if (KeyboardState.IsKeyPressed(Keys.N))
            {
                _mood = (_mood + 1) % Moods.Length;
                ApplyMood();
            }
        }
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

        for (int i = 0; i < _carModels.Length; i++) _carModels[i].Update(_race.Racers[i].Car, deltaTime);
        // the crowd jumps at the start, and whenever the player passes the grandstands
        float toStart = MathF.Abs(_track.Difference(0, PlayerCar.Place.Distance));
        _scenery!.Update(_sceneryTime, _race.Phase == RacePhase.Countdown ? 0.35f : Math.Clamp(1.5f - toStart / 200, 0.1f, 1));
        _scene.Update();
        if (LookFrom is Vector3 from) _camera.Camera.LookAt(from, LookAt);
        Camera camera = _camera.Camera;
        _effects!.Build(PlayerCar, camera);
        Frustum frustum = _renderer!.GetFrustum(camera);
        _scene.CollectVisible(frustum, camera.Position, _renderList);
        _shadows!.Update(camera, _renderer.DirectionalLight.Direction, _renderer.AspectRatio);
        for (int i = 0; i < _shadows.CascadeCount; i++)
            _scene.CollectVisible(_shadows.GetFrustum(i), camera.Position, _shadowCasters[i]);

        _visibleLamps.Clear();
        _visibleLamps.AddRange(_tunnelLamps.Where(lamp => frustum.SphereInFrustum(lamp.Position, lamp.Radius)));
        if (Moods[_mood].LampStrength > 0)     // it is evening
        {
            _visibleLamps.AddRange(_lamps.Where(lamp => frustum.SphereInFrustum(lamp.Position, lamp.Radius)));
            // The engine has no spotlights: a point light in front of the car does the job.
            _headlights.Position = PlayerCar.Position + PlayerCar.Forward * 8 + Vector3.UnitY * 1.6f;
            _visibleLamps.Add(_headlights);
        }
    }

    // ----- drawing ------------------------------------------------------------------------------------

    protected override void Render()
    {
        Camera camera = _camera.Camera;
        DeferredRendering deferred = _deferred!;
        Mood mood = Moods[_mood];

        for (int i = 0; i < _shadows!.CascadeCount; i++) deferred.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);
        deferred.BeginGeometryPass();
        foreach (SceneNode node in _renderList.Opaque) _renderer!.Draw(node, camera);
        _effects!.Draw(_renderer!, camera);

        deferred.DrawEnvironmentLight(_skies[_mood], camera);
        deferred.DrawDirectionalLight(camera, _shadows);
        foreach (PointLight lamp in _visibleLamps) deferred.DrawPointLight(lamp, camera);
        deferred.DrawFog(mood.FogColor, mood.FogDensity, camera);
        deferred.ToneMapToScreen();
        deferred.BeginTransparentPass();
        _effects!.DrawTransparent(_renderer!, camera, mood.SunDirection, mood.SmokeLight, mood.SmokeShadow);
        deferred.EndFrame();
        if (_options.ShowUi) DrawHud();

        if (!_options.HasCapture) return;
        if (_options.ScreenshotPath is not null) Screenshot.SavePng(_options.ScreenshotPath, FramebufferSize.X, FramebufferSize.Y);
        Close();
    }

    private void DrawHud()
    {
        SpriteBatch batch = _spriteBatch!;
        var style = new TextStyle { OutlineWidth = 0.18f };
        var white = Vector4.One;
        var yellow = new Vector4(1, 0.8f, 0.2f, 1);
        batch.Begin(_canvas);

        void Right(string text, float y, float size, Vector4 color) =>
            batch.DrawText(_font!, text, new Vector2(_canvas.Width - 40 - _font!.MeasureText(text, size).X, y), size, color, style);

        void Centered(string text, float y, float size, Vector4 color) =>
            batch.DrawText(_font!, text, new Vector2((_canvas.Width - _font!.MeasureText(text, size).X) / 2, y), size, color, style);

        LapTimer timer = _race.Player.Timer;
        batch.DrawText(_font!, $"LAP {Math.Min(timer.LapNumber, _race.Laps)}/{_race.Laps}", new Vector2(40, 30), 44, yellow, style);
        batch.DrawText(_font!, LapTimer.Format(timer.Current), new Vector2(40, 78), 64, white, style);
        batch.DrawText(_font!, $"last {LapTimer.Format(timer.Last)}    best {LapTimer.Format(timer.Best)}", new Vector2(40, 150), 30, white, style);
        batch.DrawText(_font!, $"{_race.PositionOf(_race.Player)}", new Vector2(40, 200), 120, yellow, style);
        batch.DrawText(_font!, $"/ {_race.Racers.Count}", new Vector2(110, 262), 48, white, style);

        if (_race.Phase == RacePhase.Countdown)
        {
            int count = (int)MathF.Ceiling((float)-_race.Time);
            if (count <= 3) Centered($"{count}", 300, 260, yellow);
        }
        else if (_race.Time < 1.2) Centered("GO!", 300, 260, new Vector4(0.4f, 1, 0.4f, 1));
        else if (_race.Phase == RacePhase.Finished) DrawResults(batch, Centered);

        Right($"{MathF.Abs(PlayerCar.Speed) * 3.6f:0}", _canvas.Height - 170, 120, white);
        Right("km/h", _canvas.Height - 62, 34, yellow);
        if (_botDrives) batch.DrawText(_font!, "test driver (B)", new Vector2(40, _canvas.Height - 60), 30, yellow, style);

        // map: the track from above, north is up
        const float MapSize = 0.33f;
        Vector2 ToMap(Vector3 p) => new(_canvas.Width - 170 + (p.X + 10) * MapSize, 150 + (p.Z + 30) * MapSize);
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < _track.PointCount; i += 3)
                Dot(ToMap(_track.Point(i)), pass == 0 ? 4.5f : 2.5f, pass == 0 ? new Vector4(0, 0, 0, 0.7f) : white);
        Dot(ToMap(_track.Point(0)), 5, yellow);
        for (int i = _race.Racers.Count - 1; i >= 0; i--) Dot(ToMap(_race.Racers[i].Car.Position), i == 0 ? 8 : 6, CarColors[i]);
        batch.End();

        void Dot(Vector2 center, float size, Vector4 color) =>
            batch.DrawRectangle(new Box2(center - new Vector2(size), center + new Vector2(size)), color);
    }

    private void DrawResults(SpriteBatch batch, Action<string, float, float, Vector4> centered)
    {
        var center = new Vector2(_canvas.Width / 2, 520);
        batch.DrawRectangle(new Box2(center - new Vector2(420, 290), center + new Vector2(420, 290)), new Vector4(0.05f, 0.07f, 0.12f, 0.82f));
        int place = _race.PositionOf(_race.Player);
        centered(place == 1 ? "YOU WIN!" : $"FINISHED {place}.", 250, 84, new Vector4(1, 0.8f, 0.2f, 1));
        IReadOnlyList<Racer> standings = _race.Standings;
        for (int i = 0; i < standings.Count; i++)
        {
            float y = 365 + i * 58;
            Vector4 color = standings[i].IsPlayer ? new Vector4(1, 0.8f, 0.2f, 1) : Vector4.One;
            batch.DrawText(_font!, $"{i + 1}", new Vector2(center.X - 340, y), 44, color);
            batch.DrawText(_font!, standings[i].Name, new Vector2(center.X - 260, y), 44, color);
            batch.DrawText(_font!, LapTimer.Format(standings[i].FinishTime), new Vector2(center.X + 150, y), 44, color);
        }
        centered("R = race again", 735, 36, Vector4.One);
    }

    protected override void Shutdown()
    {
        _effects?.Dispose();
        _font?.Dispose();
        _spriteBatch?.Dispose();
        foreach (GltfResources model in _models) model.Dispose();
        foreach (EnvironmentMap sky in _skies) sky?.Dispose();
        _shadows?.Dispose();
        _deferred?.Dispose();
        _renderer?.Dispose();
    }
}
