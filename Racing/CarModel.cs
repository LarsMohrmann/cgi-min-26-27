using Engine.Gltf;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Racing;

// The nodes that draw a car: the body leans in curves, the wheels turn and steer.
internal sealed class CarModel
{
    private static readonly Vector3[] WheelPositions = [new(1.3f, 0.34f, 0.84f), new(1.3f, 0.34f, -0.84f), new(-1.3f, 0.34f, 0.84f), new(-1.3f, 0.34f, -0.84f)];

    private readonly SceneNode _root = new("Car");
    private readonly SceneNode _body;
    private readonly SceneNode[] _wheels;

    public CarModel(Scene scene, GltfResources body, GltfResources wheel)
    {
        _body = _root.AddChild(body.CreateNode("Body"));
        _wheels = WheelPositions.Select((position, i) =>
        {
            SceneNode node = _root.AddChild(wheel.CreateNode($"Wheel {i}"));
            node.Position = position;
            return node;
        }).ToArray();
        scene.Add(_root);
    }

    public void Update(Car car)
    {
        // the axes of the car on the ground: x = forwards, y = up, z = right
        Vector3 up = Vector3.Cross(car.Place.Right, car.Place.Forward).Normalized();
        Vector3 right = Vector3.Cross(car.Forward, up).Normalized();
        Vector3 forward = Vector3.Cross(up, right);
        _root.Position = car.Position;
        // OpenTK's FromMatrix expects the axes in the columns
        _root.Rotation = Quaternion.FromMatrix(Matrix3.Transpose(new Matrix3(forward, up, right)));

        float bumps = car.WheelsOnGrass > 0 ? MathF.Sin(car.WheelAngle * 2.3f) * 0.012f * car.WheelsOnGrass : 0;
        _body.Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, -car.SideForce * 0.06f + bumps * 0.5f)
                       * Quaternion.FromAxisAngle(Vector3.UnitZ, car.ForwardForce * 0.035f);
        _body.Position = new Vector3(0, bumps, 0);

        Quaternion spin = Quaternion.FromAxisAngle(Vector3.UnitZ, -car.WheelAngle % MathF.Tau);
        Quaternion steer = Quaternion.FromAxisAngle(Vector3.UnitY, -car.Steering * 0.4f);
        for (int i = 0; i < 4; i++) _wheels[i].Rotation = i < 2 ? steer * spin : spin;
    }
}
