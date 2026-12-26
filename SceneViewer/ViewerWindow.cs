using Engine;
using Engine.AI;
using Engine.UI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Painting;

namespace SceneViewer;

// Draws a scene file with the deferred renderer of the engine. As soon as the scene file, one of its
// material files or an image changes, the scene is built again; if there is an error in the file, the
// last working scene stays and the error is shown.
// Keys: right mouse button + mouse = look around, WASD = move, Q/E = down/up, Shift = faster,
// 1 = final image, 2-6 = G-buffer views, V = normal / oil / watercolor, C = back to the camera of the file,
// R = restart the movement, P = pause, . = one time step, Tab = text on/off, Escape = quit.
internal sealed class ViewerWindow : Application
{
    private const float ReloadInterval = 0.25f;     // seconds between two looks at the files

    private readonly AgentOptions _options;
    private SceneFile _file;
    private BuiltScene? _scene;
    private SceneSimulation? _simulation;       // spin, move and physics

    // hot reload: all files of the scene with the time of their last change
    private readonly Dictionary<string, DateTime> _watchedFiles = new();
    private float _timeUntilCheck = ReloadInterval;
    private IReadOnlyList<string> _errors = [];

    private SceneRenderer? _renderer;
    private SceneBuilder? _builder;
    private readonly PaintingStyle _startStyle;
    private PaintingEffect? _painting;

    // The camera of the scene file, until it is moved with mouse and keyboard
    private readonly Camera _camera = new(Vector3.Zero, -Vector3.UnitZ);
    private MouseCamera _mouseCamera = new(Vector3.Zero);
    private CameraData? _cameraData;

    private readonly Canvas _canvas = new(1920, 1080);
    private SpriteBatch? _spriteBatch;
    private Font? _font;
    private bool _showText = true;
    private int _view;

    public ViewerWindow(NativeWindowSettings windowSettings, SceneFile file, AgentOptions options, PaintingStyle style)
        : base(GameWindowSettings.Default, windowSettings)
    {
        _file = file;
        _options = options;
        _view = options.View;
        _startStyle = style;
    }

    protected override void Initialize()
    {
        VSync = VSyncMode.On;

        _renderer = new SceneRenderer(FramebufferSize.X, FramebufferSize.Y);
        _painting = new PaintingEffect(_renderer.Renderer) { Style = _startStyle, Camera = _camera };
        _builder = new SceneBuilder();
        _spriteBatch = new SpriteBatch();
        _font = Font.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "fonts", "Roboto-Regular.ttf"));

        Watch(_file.Files);
        Use(_builder.Build(_file));
        ResetCamera();
        if (_options.HasCapture) _simulation!.Advance(_options.Time);
    }

    protected override void FramebufferResized(int width, int height)
    {
        _renderer!.Resize(width, height);
        _canvas.Resize(width, height);
    }

    // ----- hot reload ---------------------------------------------------------------------------------

    private void Use(BuiltScene scene)
    {
        _scene = scene;
        Restart();
        _file = scene.File;
        // keep the position the user has moved to, unless the camera in the file has changed
        if (_cameraData != scene.File.Data.Camera) ResetCamera();
    }

    // Back to the state of the file
    private void Restart()
    {
        _simulation?.Dispose();
        _simulation = new SceneSimulation(_scene!);
    }

    private void ResetCamera()
    {
        // a copy: the data of the file can be changed later
        _cameraData = _file.Data.Camera is CameraData camera ? camera with { } : null;
        SceneBuilder.ApplyCamera(_cameraData, _camera);
        Vector3 forward = (_camera.Target - _camera.Position).Normalized();
        _mouseCamera = new MouseCamera(_camera.Position, MathF.Atan2(forward.X, -forward.Z), MathF.Asin(Math.Clamp(forward.Y, -1, 1)));
    }

    // File.GetLastWriteTimeUtc also works for missing files: when they appear, the time changes.
    private void Watch(IEnumerable<string> files)
    {
        foreach (string file in files) _watchedFiles[file] = File.GetLastWriteTimeUtc(file);
    }

    private void ReloadIfChanged()
    {
        if (_watchedFiles.All(file => File.GetLastWriteTimeUtc(file.Key) == file.Value)) return;

        // remember the times before reading: if a file changes while it is read, it is read again
        Watch(_watchedFiles.Keys.ToList());
        IEnumerable<string> files;
        try
        {
            SceneFile file = SceneFile.Load(_file.Path);
            files = file.Files;
            Use(_builder!.Build(file));
            _errors = [];
            Console.WriteLine("Scene loaded again.");
        }
        catch (SceneFileException exception)
        {
            files = exception.Files;
            ShowErrors(exception.Errors);
        }
        catch (Exception exception)
        {
            // the scene file is fine, but one of its images or meshes cannot be read (e.g. half written)
            files = [];
            ShowErrors([exception.Message]);
        }
        Watch(files.Except(_watchedFiles.Keys).ToList());
    }

    private void ShowErrors(IReadOnlyList<string> errors)
    {
        _errors = errors;
        foreach (string error in errors) Console.Error.WriteLine(error);
    }

    // ----- frame --------------------------------------------------------------------------------------

    protected override void Update(float deltaTime)
    {
        Camera camera = _camera;
        if (!_options.HasCapture)
        {
            if (KeyboardState.IsKeyPressed(Keys.Escape)) Close();
            for (int i = 0; i < SceneRenderer.Views.Length; i++)
                if (KeyboardState.IsKeyPressed(Keys.D1 + i)) _view = i;
            if (KeyboardState.IsKeyPressed(Keys.C)) ResetCamera();
            if (KeyboardState.IsKeyPressed(Keys.R)) Restart();
            if (KeyboardState.IsKeyPressed(Keys.V))
                _painting!.Style = (PaintingStyle)(((int)_painting.Style + 1) % Enum.GetValues<PaintingStyle>().Length);
            if (KeyboardState.IsKeyPressed(Keys.P)) Paused = !Paused;
            if (KeyboardState.IsKeyPressed(Keys.Period)) Step();
            // after a long stutter the simulation continues a little later instead of catching up
            _simulation!.Advance(Math.Min(deltaTime, 0.1f));

            if (KeyboardState.IsKeyPressed(Keys.Tab)) _showText = !_showText;

            _timeUntilCheck -= UnscaledDeltaTime;
            if (_timeUntilCheck <= 0)
            {
                _timeUntilCheck = ReloadInterval;
                ReloadIfChanged();
            }

            _mouseCamera.Update(KeyboardState, MouseState, UnscaledDeltaTime);
            camera.LookAt(_mouseCamera.Camera.Position, _mouseCamera.Camera.Target);
        }

        _renderer!.Update(_scene!, camera);
    }

    protected override void Render()
    {
        _renderer!.ImageEffect = _painting!.Style == PaintingStyle.None ? null : _painting;
        _renderer.Render(_scene!, _camera, _view);

        if (_options.HasCapture)
        {
            if (_options.ScreenshotPath is not null)
                Screenshot.SavePng(_options.ScreenshotPath, FramebufferSize.X, FramebufferSize.Y);
            if (_options.DumpPath is not null) _renderer.Dump(_scene!, _camera, _options.Time).Write(_options.DumpPath);
            Close();
        }
        else if (_showText || _errors.Count > 0) DrawText();
    }

    private void DrawText()
    {
        var style = new TextStyle { OutlineWidth = 0.15f };
        _spriteBatch!.Begin(_canvas);
        if (_showText)
            _spriteBatch.DrawText(_font!, $"{Path.GetFileName(_file.Path)}   ·   right mouse button + WASD: move   ·   1-6: views   ·   V: painted   ·   C: camera of the file   ·   R: restart   ·   P: pause",
                new Vector2(24, _canvas.Height - 50), 26, Vector4.One, style);
        if (_errors.Count > 0)
        {
            string text = "The file has errors, this is the last working scene:\n" + string.Join("\n", _errors);
            Vector2 size = _font!.MeasureText(text, 28);
            _spriteBatch.DrawRectangle(new Box2(12, 12, 36 + size.X, 36 + size.Y), new Vector4(0.45f, 0.05f, 0.05f, 0.85f));
            _spriteBatch.DrawText(_font, text, new Vector2(24, 24), 28, Vector4.One);
        }
        _spriteBatch.End();
    }

    protected override void Shutdown()
    {
        _simulation?.Dispose();
        _font?.Dispose();
        _spriteBatch?.Dispose();
        _builder?.Dispose();
        _painting?.Dispose();
        _renderer?.Dispose();
    }
}
