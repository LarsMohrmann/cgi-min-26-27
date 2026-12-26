using Engine.Gltf;
using Engine.Materials.Deferred;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Racing;

// The nodes that draw a car: the body leans in curves, the wheels turn and steer.
internal sealed class CarModel
{
    private static readonly Vector3[] WheelPositions = [new(1.3f, 0.34f, 0.91f), new(1.3f, 0.34f, -0.91f), new(-1.3f, 0.34f, 0.91f), new(-1.3f, 0.34f, -0.91f)];

    private readonly SceneNode _root = new("Car");
    private readonly SceneNode _body;
    private readonly GBufferMaterial _brakeLights;
    private readonly SceneNode[] _wheels;
    private readonly float[] _bumps = new float[4];     // how far every wheel is lifted at the moment
    private readonly float[] _roughness = new float[4];     // of the ground under every wheel, follows slowly
    private float _way, _bodyHeight, _bodyRoll, _bodyPitch;

    public CarModel(Scene scene, GltfResources body, GltfResources wheel)
    {
        _brakeLights = body.Materials["brake"];
        _body = _root.AddChild(body.CreateNode("Body"));
        _wheels = WheelPositions.Select((position, i) =>
        {
            SceneNode node = _root.AddChild(wheel.CreateNode($"Wheel {i}"));
            node.Position = position;
            return node;
        }).ToArray();
        scene.Add(_root);
    }

    public void Update(Car car, float deltaTime)
    {
        // the axes of the car on the ground: x = forwards, y = up, z = right
        Vector3 up = Vector3.Cross(car.Place.Right, car.Place.Forward).Normalized();
        Vector3 right = Vector3.Cross(car.Forward, up).Normalized();
        Vector3 forward = Vector3.Cross(up, right);
        _root.Position = car.Position;
        // OpenTK's FromMatrix expects the axes in the columns
        _root.Rotation = Quaternion.FromMatrix(Matrix3.Transpose(new Matrix3(forward, up, right)));

        // Every wheel moves on its own over the bumps of the ground. The body stands on springs: it follows only
        // a little and slowly. Above 60 km/h the bumps do not become faster, that would only flicker.
        _way += MathF.Min(MathF.Abs(car.Speed), 17) * deltaTime;
        float strength = MathF.Min(1, MathF.Abs(car.Speed) / 17);
        for (int i = 0; i < 4; i++)
        {
            float roughness = car.WheelGrounds[i] switch { Ground.Grass => 0.042f, Ground.Kerb => 0.014f, _ => 0 };
            _roughness[i] += (roughness - _roughness[i]) * (1 - MathF.Exp(-10 * deltaTime));
            _bumps[i] = strength * _roughness[i] * Bump(_way + (i < 2 ? 2.6f : 0), i % 2);
        }
        float follow = 1 - MathF.Exp(-7 * deltaTime);
        _bodyHeight += ((_bumps[0] + _bumps[1] + _bumps[2] + _bumps[3]) / 4 * 0.5f - _bodyHeight) * follow;
        _bodyRoll += ((_bumps[1] + _bumps[3] - _bumps[0] - _bumps[2]) / 2 / 1.7f * 0.25f - _bodyRoll) * follow;
        _bodyPitch += ((_bumps[0] + _bumps[1] - _bumps[2] - _bumps[3]) / 2 / 2.6f * 0.25f - _bodyPitch) * follow;

        _body.Rotation = Quaternion.FromAxisAngle(Vector3.UnitX, -car.SideForce * 0.06f + _bodyRoll)
                       * Quaternion.FromAxisAngle(Vector3.UnitZ, car.ForwardForce * 0.035f + _bodyPitch);
        _body.Position = new Vector3(0, _bodyHeight, 0);

        _brakeLights.EmissionStrength = car.IsBraking ? 2.2f : 0.12f;

        Quaternion spin = Quaternion.FromAxisAngle(Vector3.UnitZ, -car.WheelAngle % MathF.Tau);
        Quaternion steer = Quaternion.FromAxisAngle(Vector3.UnitY, -car.Steering * 0.4f);
        for (int i = 0; i < 4; i++)
        {
            _wheels[i].Rotation = i < 2 ? steer * spin : spin;
            _wheels[i].Position = WheelPositions[i] + new Vector3(0, _bumps[i], 0);
        }
    }

    // The height of the bumps after 'way' meters, 0 to 1. The back wheels go over the same bumps as the front wheels.
    private static float Bump(float way, int side)
    {
        float phase = side * 1.9f;      // left and right are different
        // two waves of different length, so that it does not look regular
        return 0.5f + 0.3f * MathF.Sin(way * 1.3f + phase) + 0.2f * MathF.Sin(way * 0.55f + phase * 2);
    }
}
