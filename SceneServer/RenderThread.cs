using System.Collections.Concurrent;
using Engine;
using Engine.AI;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;

namespace SceneServer;

// Draws scenes in an invisible window. OpenGL may only be used by the thread that owns the window, so the
// tools hand over their work: Run executes it on the main thread, Invoke waits for the result.
internal sealed class RenderThread : IDisposable
{
    private readonly BlockingCollection<Action> _work = new();

    // created with the first image: changing a scene works without a graphics card
    private NativeWindow? _window;
    private SceneRenderer? _renderer;
    private SceneBuilder? _builder;

    public void Run()
    {
        foreach (Action action in _work.GetConsumingEnumerable()) action();
    }

    public void Stop() => _work.CompleteAdding();

    // The scene as JPEG image, 'time' seconds after the start; view is an index into SceneRenderer.Views.
    public Task<byte[]> Screenshot(SceneFile file, int width, int height, int view, double time, Vector3? cameraPosition, Vector3? cameraTarget) =>
        Invoke(() =>
        {
            (BuiltScene scene, Camera camera) = Prepare(file, width, height, time, cameraPosition, cameraTarget);
            _renderer!.Render(scene, camera, view);
            return Engine.AI.Screenshot.ToJpeg(width, height);
        });

    // The scene as JSON, with the same camera and size as a screenshot
    public Task<string> Dump(SceneFile file, int width, int height, double time, Vector3? cameraPosition, Vector3? cameraTarget) =>
        Invoke(() =>
        {
            (BuiltScene scene, Camera camera) = Prepare(file, width, height, time, cameraPosition, cameraTarget);
            return _renderer!.Dump(scene, camera, time, withMaterials: false).ToJson();
        });

    // Runs the scene without drawing it: where is every node at the given times (in ascending order)?
    public Task<Dictionary<string, List<Vector3>>> Simulate(SceneFile file, IReadOnlyList<double> times) =>
        Invoke(() =>
        {
            CreateWindow(64, 64);       // loading meshes needs OpenGL
            BuiltScene scene = _builder!.Build(file);
            using var simulation = new SceneSimulation(scene);
            var positions = scene.Nodes.ToDictionary(n => n.Value.Name, _ => new List<Vector3>());
            foreach (double time in times)
            {
                simulation.Advance(time - simulation.Time);
                scene.Update();
                foreach (var (node, data) in scene.Nodes) positions[data.Name].Add(node.WorldPosition);
            }
            return positions;
        });

    private Task<T> Invoke<T>(Func<T> function)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try { result.SetResult(function()); }
            catch (Exception exception) { result.SetException(exception); }
        });
        return result.Task;
    }

    private void CreateWindow(int width, int height)
    {
        if (_window is not null) return;
        _window = new NativeWindow(new NativeWindowSettings
        {
            ClientSize = new Vector2i(width, height),
            StartVisible = false,
            WindowBorder = WindowBorder.Hidden,     // can be larger than the monitor
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core
        });
        _window.MakeCurrent();
        _renderer = new SceneRenderer(width, height);
        _builder = new SceneBuilder();
    }

    private (BuiltScene, Camera) Prepare(SceneFile file, int width, int height, double time, Vector3? position, Vector3? target)
    {
        CreateWindow(width, height);
        if (_window!.ClientSize != new Vector2i(width, height))
        {
            _window.ClientSize = new Vector2i(width, height);
            _window.ProcessEvents(0);
        }
        if (_window.FramebufferSize != new Vector2i(width, height))
            throw new InvalidOperationException($"The image size {width}x{height} is not possible on this computer.");
        _renderer!.Resize(width, height);

        BuiltScene scene = _builder!.Build(file);
        using (var simulation = new SceneSimulation(scene)) simulation.Advance(time);
        var camera = new Camera(Vector3.Zero, -Vector3.UnitZ);
        SceneBuilder.ApplyCamera(file.Data.Camera, camera);
        camera.LookAt(position ?? camera.Position, target ?? camera.Target);
        _renderer.Update(scene, camera);
        return (scene, camera);
    }

    public void Dispose()
    {
        _builder?.Dispose();
        _renderer?.Dispose();
        _window?.Dispose();
        _work.Dispose();
    }
}
