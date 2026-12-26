using Engine;
using OpenTK.Mathematics;

namespace Racing;

// Follows the car a little lazily, so that curves, braking and speed can be seen.
internal sealed class ChaseCamera
{
    private static readonly (float Back, float Up, float LookAhead, float LookUp)[] Views =
        [(6.2f, 2.3f, 6, 0.9f), (10, 4.2f, 8, 0.8f), (-0.4f, 1.05f, 20, 0.7f)];     // near, far, from the hood

    private float _heading = float.NaN;
    private float _height;
    private float _shake;
    private int _view;

    public Camera Camera { get; } = new(Vector3.Zero, Vector3.UnitX) { NearPlane = 0.25f, FarPlane = 2200 };

    public void NextView() => _view = (_view + 1) % Views.Length;

    // For a new race: jumps behind the car instead of flying there
    public void Reset() => _heading = float.NaN;

    // For the menu: slowly around the car
    public void Circle(Car car, float time)
    {
        float angle = time * 0.16f;
        var beside = new Vector3(MathF.Cos(angle) * 8.5f, 3.2f, MathF.Sin(angle) * 8.5f);
        Camera.LookAt(car.Position + beside, car.Position + Vector3.UnitY * 0.8f);
        Camera.FieldOfViewDegrees = 58;
    }

    public void Update(Car car, float deltaTime)
    {
        var view = Views[_view];
        bool onHood = view.Back < 0;
        if (float.IsNaN(_heading)) (_heading, _height) = (car.Heading, car.Position.Y);

        // the rest of the difference shrinks by the same part per second, whatever the frame rate is
        float turn = MathF.IEEERemainder(car.Heading - _heading, MathF.Tau);
        _heading += turn * (onHood ? 1 : 1 - MathF.Exp(-6 * deltaTime));
        _height += (car.Position.Y - _height) * (onHood ? 1 : 1 - MathF.Exp(-12 * deltaTime));

        var forward = new Vector3(MathF.Cos(_heading), 0, MathF.Sin(_heading));
        float slope = Vector3.Dot(forward, car.Place.Forward) * car.Place.Forward.Y;
        Vector3 center = car.Position with { Y = _height };

        // grass and the guard rail shake the picture
        float strength = car.WheelsOnGrass / 4f * MathF.Min(1, MathF.Abs(car.Speed) / 25) * 0.018f + car.Impact * 0.2f;
        _shake += deltaTime * 26;
        var shake = new Vector3(0, MathF.Sin(_shake) * strength, MathF.Sin(_shake * 0.73f) * strength * 0.5f);

        Vector3 position = center - forward * view.Back + Vector3.UnitY * (view.Up - slope * view.Back * 0.8f) + shake;
        Vector3 target = center + forward * view.LookAhead + Vector3.UnitY * (view.LookUp + slope * view.LookAhead) + shake;
        Camera.LookAt(position, target);
        Camera.FieldOfViewDegrees = 52 + MathF.Min(1, MathF.Abs(car.Speed) / 64) * 18;     // wider = feels faster
    }
}
