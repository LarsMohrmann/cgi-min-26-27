using System.Diagnostics;
using Engine;
using Engine.AI;
using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using Engine.Scenes;
using Engine.UI;
using Landscape;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Painting;

namespace Village;

// What the command line says about the start. Look = camera position and target, Drift = how far the camera
// moves from one screenshot to the next, Frames = number of screenshots
internal sealed record StartOptions(PaintingStyle Style, TimeOfDay Time, int Place, float[]? Look, float[] Drift, bool Vignette, int Frames, int Benchmark, bool OpenDoors);

// A village at a river, to walk around in. Mouse = look around, WASD = move, Shift = faster.
// Keys: 1 to 6 = jump to a place, 7 = the village from above, C = walk / fly (right mouse button + mouse, WASD, Q/E = down/up).
// E = open and close a door.
// As in Landscape: V = painted looks, R = vignette, N = time of day, Tab = text, Escape = quit. F = fullscreen.
internal sealed class VillageWindow : Application
{
    private readonly AgentOptions _options;
    private readonly StartOptions _start;
    private readonly bool _isHidden;

    private OpenGlRenderer? _renderer;
    private DeferredRendering? _deferred;
    private PaintingEffect? _painting;
    private CascadedShadowMap? _shadows;

    private static LandscapeWindow.Mood[] Moods => VillageMoods.Moods;
    private readonly EnvironmentMap[] _skies = new EnvironmentMap[Moods.Length];
    private int _mood;
    private readonly CloudMaterial _clouds = new(volumetric: false);
    private readonly AirMaterial _air = new();
    private readonly WindowLightMaterial _windowLight = new();
    private readonly LightningMaterial _lightningMaterial = new();
    private Lightning _lightning;

    private readonly Scene _scene = new();
    private readonly RenderList _renderList = new();
    private readonly RenderList[] _shadowCasters = [new(), new(), new()];
    private VillageScene? _village;

    // the mirror image in the river, in half the size
    private DeferredRendering? _mirror;
    private readonly Camera _mirrorCamera = new(Vector3.Zero, -Vector3.UnitZ);
    private readonly RenderList _mirrorList = new();

    private readonly Camera _camera = new(Vector3.Zero, -Vector3.UnitZ) { FarPlane = 2000 };
    private MouseCamera _mouseCamera = new(Vector3.Zero);
    private bool _isFlying;
    private const float MouseSensitivity = 0.0022f;     // radians per pixel
    private bool _ignoreMouse;                          // when the mouse is caught, its position jumps once
    private float _time;
    private float _inside;                              // 0 = outside, 1 = in a room; in between the eyes get used to it

    private const float ThoughtSeconds = 5;
    private readonly string[] _thoughts = Thoughts.Load();
    private string _thought = "";
    private float _thoughtTime;                         // how long it is still shown

    private readonly Canvas _canvas = new(1920, 1080);
    private SpriteBatch? _spriteBatch;
    private Font? _font;
    private bool _showText;
    private float _framesPerSecond;

    private const float Vignette = 0.55f;
    private const int WarmUpFrames = 60;
    private int _measured, _saved;
    private readonly Stopwatch _stopwatch = new();

    public VillageWindow(NativeWindowSettings settings, AgentOptions options, StartOptions start)
        : base(GameWindowSettings.Default, settings)
    {
        _options = options;
        _start = start;
        _isHidden = options.HasCapture || start.Benchmark > 0;
        _mood = (int)start.Time;
        _showText = options.ShowUi;
    }

    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    protected override void Initialize()
    {
        VSync = _isHidden ? VSyncMode.Off : VSyncMode.On;
        if (_options.HasCapture) Step((int)Math.Round(_options.Time / FixedDeltaTime) + _start.Frames - 1);

        _renderer = new OpenGlRenderer();
        _deferred = new DeferredRendering(_renderer, FramebufferSize.X, FramebufferSize.Y)
        {
            ToneMappingOperator = ToneMappingOperator.Aces, Fxaa = true
        };
        _mirror = new DeferredRendering(_renderer, FramebufferSize.X / 2, FramebufferSize.Y / 2);
        _painting = new PaintingEffect(_renderer) { Style = _start.Style, Vignette = _start.Vignette ? Vignette : 0, SpeedStrokes = false, Camera = _camera, WatercolorPaperAge = 0.85f };
        _shadows = new CascadedShadowMap([35, 130, 500], 2048) { CasterDistance = 400 };
        for (int i = 0; i < Moods.Length; i++) _skies[i] = EnvironmentMap.FromHdrFile(Asset(Moods[i].Sky));
        ApplyMood();

        _village = new VillageScene(_scene);
        _spriteBatch = new SpriteBatch();
        _font = Font.FromFile(Asset("fonts/Roboto-Regular.ttf"));

        if (_start.OpenDoors) foreach (Door door in _village.Doors) door.OpenAtOnce();
        if (_start.Place == 0) LookFromAbove();
        else JumpTo(Layout.Places[_start.Place - 1]);
        MoveCamera();
    }

    private void ApplyMood()
    {
        LandscapeWindow.Mood mood = Moods[_mood];
        (_clouds.SunDirection, _clouds.LitColor, _clouds.ShadowColor) = (mood.SunDirection, mood.CloudLit, mood.CloudShadow);
        (_clouds.Cover, _clouds.Horizon) = (mood.CloudCover, mood.Horizon);
        _deferred!.BloomIntensity = VillageMoods.Airs[_mood]?.Bloom ?? 0.04f;
        ApplyLight();
    }

    // Sun or moon. For a moment lightning is the brightest light: then shadows fall away from it.
    private void ApplyLight()
    {
        LandscapeWindow.Mood mood = Moods[_mood];
        _lightning = mood.HasLightning ? Lightning.At(_time) : default;
        _clouds.Lightning = _lightningMaterial.Lightning = _lightning;
        bool isFlash = _lightning.Strength > 0.08f;
        _renderer!.DirectionalLight = new DirectionalLight
        {
            Direction = isFlash ? _lightning.Direction : mood.SunDirection, AmbientColor = Vector3.Zero,
            DiffuseColor = isFlash ? new Vector3(0.75f, 0.85f, 1.15f) * _lightning.Strength : mood.SunColor
        };
        if (_village is not null)
        {
            foreach (TreeMaterial material in _village.TreeMaterials.Values)
                (material.Sun, material.Time, material.Wind) = (_renderer.DirectionalLight, _time, VillageMoods.Winds[_mood]);
            Vector3 roomFire = VillageMoods.RoomFireColors[_mood];
            foreach (HouseMaterial material in _village.HouseMaterials)
                (material.GlassLight, material.WindowLight) = (VillageMoods.GlassLights[_mood], material.IsInside ? roomFire * new Vector3(0.22f, 0.15f, 0.07f) : VillageMoods.WindowLights[_mood]);
            _village.Fires.RoomColor = roomFire;
            _village.ShowGoods(VillageMoods.Goods[_mood]);
            _village.Villagers.Show((TimeOfDay)_mood);
            _village.Fires.Color = VillageMoods.FireColors[_mood];
        }
        _deferred!.Exposure = mood.Exposure * MathHelper.Lerp(1, VillageMoods.RoomExposures[_mood], _inside);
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
        _village!.RiverMaterial.Time = _time;
        _clouds.Time = _time * Moods[_mood].Wind;
        ApplyLight();
        _thoughtTime -= UnscaledDeltaTime;
        if (!_isHidden) Keyboard();
        foreach (Door door in _village.Doors) door.Update(deltaTime);
        MoveCamera();
        _inside = MathHelper.Lerp(_inside, _village.IsInside(_camera.Position) ? 1 : 0, 1 - MathF.Exp(-3 * deltaTime));
        _village.Update(_camera.Position, _time);
        _village.Villagers.Update(deltaTime, _camera.Position);
        // the brush strokes turn with the wheel
        _painting!.MovingObjects.Clear();
        _painting.MovingObjects.Add(new MovingObject(_village.MillWheel.LocalMatrix, Vector3.Zero, new Vector3(MillWheel.Radius, MillWheel.Radius, MillWheel.Width / 2 + 0.05f)));

        foreach ((Matrix4 place, Vector3 middle, Vector3 half) in _village.MovingDoors().Concat(_village.Villagers.Walking())) _painting.MovingObjects.Add(new MovingObject(place, middle, half));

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
        if (KeyboardState.IsKeyPressed(Keys.Tab)) _showText = !_showText;
        if (KeyboardState.IsKeyPressed(Keys.F)) ToggleFullscreen();
        if (KeyboardState.IsKeyPressed(Keys.E) && DoorInReach is Door door) door.Toggle(_village!.Walker.Position);
        if (KeyboardState.IsKeyPressed(Keys.N))
        {
            _mood = (_mood + 1) % Moods.Length;
            ApplyMood();
        }
        for (int i = 0; i < Layout.Places.Length; i++)
            if (KeyboardState.IsKeyPressed(Keys.D1 + i)) JumpTo(Layout.Places[i]);
        if (KeyboardState.IsKeyPressed(Keys.D7)) LookFromAbove();
        if (KeyboardState.IsKeyPressed(Keys.C))
        {
            // continues where the camera is now
            if (_isFlying) Walk(_camera.Position.Xz, _camera.Target - _camera.Position, _camera.Position.Y - Walker.EyeHeight);
            else Fly(_camera.Position, _village!.Walker.Yaw, _village.Walker.Pitch);
        }

        if (_isFlying) _mouseCamera.Update(KeyboardState, MouseState, UnscaledDeltaTime);
        else MoveWalker(_village!.Walker);
    }

    private Door? DoorInReach => _isFlying ? null : _village!.Doors.FirstOrDefault(door => door.IsInReach(_camera.Position, _camera.Target - _camera.Position));

    // in the resolution of the desktop; the window comes back with its old size
    private void ToggleFullscreen()
    {
        WindowState = WindowState == WindowState.Fullscreen ? WindowState.Normal : WindowState.Fullscreen;
        _ignoreMouse = true;        // the mouse position jumps with the new size
    }

    private void JumpTo(Place place)
    {
        Vector2 position = Layout.ToWorld(place.Position), way = Layout.ToWorld(place.Target) - position;
        Walk(position, new Vector3(way.X, 0, way.Y));
    }

    // almost straight down (therefore not exactly above the middle), north is at the top as on the plan
    private void LookFromAbove() => Fly(new Vector3(0, 235, 4.1f), 0, MathHelper.DegreesToRadians(-89));

    private void Walk(Vector2 position, Vector3 direction, float feet = Buildings.GroundHeight)
    {
        _village!.Walker.Place(position, direction, feet);
        _isFlying = false;
        // the near plane has to be closer than the wall one stands at
        (_camera.NearPlane, _camera.FieldOfViewDegrees) = (0.1f, 60);
        // while walking the mouse is invisible and cannot leave the window
        if (!_isHidden) CursorState = CursorState.Grabbed;
        _ignoreMouse = true;
    }

    private void Fly(Vector3 position, float yaw, float pitch)
    {
        _mouseCamera = new MouseCamera(position, yaw, pitch) { MoveSpeed = 12 };
        _isFlying = true;
        (_camera.NearPlane, _camera.FieldOfViewDegrees) = (0.5f, 50);
        if (!_isHidden) CursorState = CursorState.Normal;
    }

    private void MoveWalker(Walker walker)
    {
        if (!_ignoreMouse) walker.Look(MouseState.Delta.X * MouseSensitivity, -MouseState.Delta.Y * MouseSensitivity);
        _ignoreMouse = false;
        float Pressed(Keys key) => KeyboardState.IsKeyDown(key) ? 1 : 0;
        // after a long pause of the program not a jump over the whole village
        walker.Walk(Pressed(Keys.D) - Pressed(Keys.A), Pressed(Keys.W) - Pressed(Keys.S), KeyboardState.IsKeyDown(Keys.LeftShift), MathF.Min(UnscaledDeltaTime, 0.1f));
        if (walker.Exit is int exit) Think(exit);
    }

    private void Think(int exit) => (_thought, _thoughtTime) = (_thoughts[exit % _thoughts.Length], ThoughtSeconds);

    private void MoveCamera()
    {
        if (_start.Look is float[] look)
        {
            Vector3 moved = new Vector3(_start.Drift[0], _start.Drift[1], _start.Drift[2]) * _saved;
            _camera.LookAt(new Vector3(look[0], look[1], look[2]) + moved, new Vector3(look[3], look[4], look[5]) + moved);
            return;
        }
        Vector3 position = _isFlying ? _mouseCamera.Position : _village!.Walker.Eye;
        if (_isFlying) position.Y = MathF.Max(position.Y, MathF.Max(_village!.Terrain.Height(position.Xz), 0) + 1);     // never below the ground
        _camera.LookAt(position, position + (_isFlying ? _mouseCamera.Forward : _village!.Walker.Forward));
    }

    protected override void Render()
    {
        // for a screenshot at a later time only the last frames are drawn; brush strokes need some of them to become calm
        if (_options.HasCapture && StepsRemaining > _start.Frames + 20) return;

        DeferredRendering deferred = _deferred!;
        VillageScene village = _village!;
        for (int i = 0; i < _shadows!.CascadeCount; i++) deferred.DrawShadowMap(_shadows, i, _shadowCasters[i].Opaque);

        // First the mirror image, without the river. Only its light buffer is needed: it is not shown on the screen.
        village.GroundMaterial.OnlyAboveWater = true;
        DrawScene(_mirror!, _mirrorCamera, _mirrorList.Opaque.Where(node => node != village.RiverSurface));
        village.GroundMaterial.OnlyAboveWater = false;
        _windowLight.EmissionTexture = _mirror!.GBuffer.EmissionTexture;
        _mirror.DrawFullscreen(_windowLight, _mirrorCamera, additive: true);
        village.RiverMaterial.MirrorImage = _mirror!.LightBuffer.HdrTexture;
        village.RiverMaterial.MirrorViewProjection = _mirrorCamera.ViewMatrix * _mirrorCamera.GetProjectionMatrix(_renderer!.AspectRatio);

        DrawScene(deferred, _camera, _renderList.Opaque);
        deferred.ToneMapToScreen();
        deferred.ImageEffect = _painting!.Style == PaintingStyle.None ? null : _painting;
        deferred.EndFrame();

        DrawText();
        if (_isHidden) Capture();
    }

    private void DrawScene(DeferredRendering deferred, Camera camera, IEnumerable<SceneNode> nodes)
    {
        deferred.BeginGeometryPass();
        foreach (SceneNode node in nodes) _renderer!.Draw(node, camera);
        deferred.DrawEnvironmentLight(_skies[_mood], camera);
        deferred.DrawDirectionalLight(camera, _shadows);
        _village!.Fires.Draw(deferred, camera, _renderer!.GetFrustum(camera));

        _clouds.ColorTexture = deferred.GBuffer.ColorTexture;
        _clouds.PositionTexture = deferred.GBuffer.PositionTexture;
        _clouds.InverseViewProjection = (camera.ViewMatrix * camera.GetProjectionMatrix(_renderer!.AspectRatio)).Inverted();
        _clouds.ShadowsOnGround = true;
        // below closed clouds there are no single shadows
        if (Moods[_mood].CloudCover == 0) deferred.DrawFullscreen(_clouds, camera);

        _clouds.ShadowsOnGround = false;
        if (VillageMoods.Airs[_mood] is Air air)
        {
            (_air.Air, _air.InverseViewProjection) = (air, _clouds.InverseViewProjection);
            (_air.ColorTexture, _air.PositionTexture) = (deferred.GBuffer.ColorTexture, deferred.GBuffer.PositionTexture);
            _air.IsBehindClouds = true;
            deferred.DrawFullscreen(_air, camera);
            deferred.DrawFullscreen(_clouds, camera);
            _air.IsBehindClouds = false;
            deferred.DrawFullscreen(_air, camera);
        }
        else
        {
            deferred.DrawFog(Moods[_mood].HazeColor, Moods[_mood].HazeDensity, camera);
            deferred.DrawFullscreen(_clouds, camera);
        }
        if (_lightning.Strength > 0)
        {
            _lightningMaterial.ColorTexture = deferred.GBuffer.ColorTexture;
            _lightningMaterial.InverseViewProjection = _clouds.InverseViewProjection;
            deferred.DrawFullscreen(_lightningMaterial, camera, additive: true);
        }
    }

    private void DrawText()
    {
        var style = new TextStyle { OutlineWidth = 0.15f };
        _spriteBatch!.Begin(_canvas);
        if (_showText)
        {
            Vector2 plan = Layout.ToPlan(_camera.Position.Xz);
            string places = string.Join("   ", Layout.Places.Select((place, i) => $"{i + 1}: {place.Name}"));
            string moving = _isFlying ? "right mouse button, WASD, Q/E, Shift: fly   ·   C: walk" : "mouse, WASD, Shift: walk   ·   C: fly";
            string[] lines =
            [
                FormattableString.Invariant($"x {plan.X:0.0}   z {plan.Y:0.0}   height {_camera.Position.Y:0.0}   ·   {_framesPerSecond:0} fps"),
                $"{places}   7: from above",
                $"{moving}   ·   V: {_painting!.Style}   ·   R: vignette   ·   N: {(TimeOfDay)_mood}   ·   F: fullscreen   ·   Tab: hide text   ·   Esc: quit"
            ];
            for (int i = 0; i < lines.Length; i++)
                _spriteBatch.DrawText(_font!, lines[i], new Vector2(24, _canvas.Height - 114 + 32 * i), 26, Vector4.One, style);
        }
        if (!_isHidden && DoorInReach is Door door)
        {
            string text = door.IsOpen ? "E: close the door" : "E: open the door";
            _spriteBatch.DrawText(_font!, text, new Vector2((_canvas.Width - _font!.MeasureText(text, 30).X) / 2, _canvas.Height * 0.62f), 30, new Vector4(1, 0.96f, 0.86f, 0.9f), style);
        }
        if (_thoughtTime > 0)
        {
            const float size = 44;
            float alpha = MathF.Min(_thoughtTime, 1);       // fades out in the last second
            var position = new Vector2((_canvas.Width - _font!.MeasureText(_thought, size).X) / 2, _canvas.Height * 0.72f);
            _spriteBatch.DrawText(_font, _thought, position, size, new Vector4(1, 0.96f, 0.86f, alpha), new TextStyle { OutlineWidth = 0.15f, OutlineColor = new Vector4(0, 0, 0, alpha) });
        }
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
        else if (StepsRemaining < _start.Frames && _options.ScreenshotPath is string path)
        {
            // several frames: out-0.png, out-1.png, ...
            if (_start.Frames > 1) path = Path.ChangeExtension(path, null) + $"-{_saved++}" + Path.GetExtension(path);
            Screenshot.SavePng(path, FramebufferSize.X, FramebufferSize.Y);
        }
        if (_options.HasCapture && StepsRemaining == 0) Close();
    }

    protected override void Shutdown()
    {
        _village?.Dispose();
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
