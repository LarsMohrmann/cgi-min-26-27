using Engine.Gltf;
using Engine.Lighting;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Racing;

// Everything that belongs to one track: the landscape, the cars, the lamps and what moves beside the road.
// It is loaded when the track is selected for the first time.
internal sealed class World
{
    private static readonly string[] CarNames = ["red", "blue", "yellow", "green", "purple", "teal"];

    private readonly GltfResources _landscape;
    private readonly Scenery _scenery;
    private readonly CarModel[] _cars;

    // name: of the files, e.g. "coast"
    public World(string name, Track track, Func<string, GltfResources> load)
    {
        Track = track;
        Line = new RacingLine(track);

        _landscape = load($"{name}.glb");
        SceneNode landscape = Scene.Add(_landscape.CreateNode("Landscape"));
        foreach (SceneNode part in landscape.Children)
            if (part.Mesh?.Name is "water" or "glow" or "always") part.CastShadows = false;
        _scenery = new Scenery(Scene, name, track, load);
        GltfResources wheel = load("wheel.glb");
        _cars = CarNames.Select(color => new CarModel(Scene, load($"car_{color}.glb"), wheel)).ToArray();

        Lamps = track.Lamps.Select(p => new PointLight { Position = p, DiffuseColor = new Vector3(1, 0.68f, 0.36f) * 420, Radius = 38 }).ToArray();
        TunnelLamps = track.TunnelLamps.Select(p => new PointLight { Position = p, DiffuseColor = new Vector3(1, 0.9f, 0.72f) * 110, Radius = 20 }).ToArray();
    }

    public Scene Scene { get; } = new();
    public Track Track { get; }
    public RacingLine Line { get; }
    public IReadOnlyList<PointLight> Lamps { get; }         // only in the evening and at night
    public IReadOnlyList<PointLight> TunnelLamps { get; }   // always on

    public IEnumerable<Matrix4> CarMatrices => _cars.Select(car => car.WorldMatrix);
    public IEnumerable<SpotLight> Headlights => _cars.SelectMany(car => car.Headlights);

    // Street lamps and lit windows: 0 = off
    public void SetLampStrength(float strength)
    {
        _landscape.Materials["glow"].EmissionStrength = strength;
        // only the city has these; a window is less bright than a lamp
        if (_landscape.Materials.TryGetValue("windows", out var windows)) windows.EmissionStrength = strength * 0.28f;
        _scenery.SetLampStrength(strength);
    }

    public void Update(Race race, float time, float deltaTime)
    {
        for (int i = 0; i < _cars.Length; i++)
        {
            Car car = race.Racers[i].Car;
            float gap = race.Racers.Select(r => Track.Difference(car.Place.Distance, r.Car.Place.Distance)).Where(d => d > 1).DefaultIfEmpty(1000).Min();
            _cars[i].Update(car, gap, deltaTime);
        }
        // the crowd jumps at the start, and whenever the player passes the grandstands
        float toStart = MathF.Abs(Track.Difference(0, race.Player.Car.Place.Distance));
        _scenery.Update(time, race.Phase == RacePhase.Countdown ? 0.35f : Math.Clamp(1.5f - toStart / 200, 0.1f, 1));
        Scene.Update();
    }
}
