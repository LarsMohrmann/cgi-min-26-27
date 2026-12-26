using OpenTK.Mathematics;

namespace Racing;

// What a driver does: 0 to 1, steering from -1 (left) to 1 (right)
internal readonly record struct Controls(float Throttle, float Brake, float Steering);

// Arcade driving: no real physics of tires and springs, but a few rules that feel right.
// The velocity is a vector of its own and does not have to point where the car looks: the tires pull it into this
// direction, but only with a limited force (grip). Too fast for a curve = the car slides outwards.
internal sealed class Car
{
    // the character of the car; all speeds in m/s, accelerations in m/s²
    private const float TopSpeed = 64;              // 230 km/h
    private const float Acceleration = 13;
    private const float Braking = 24;
    private const float SideGrip = 25;              // how fast it can go through curves
    private const float TurnRadius = 9;             // the tightest curve when driving slowly
    private const float GrassGrip = 0.45f;          // part of the grip that is left on grass
    private const float GrassDrag = 0.75f;          // how strongly grass slows down
    private const float HalfWidth = 0.95f;

    private static readonly Vector2[] Wheels = [new(1.3f, 0.86f), new(1.3f, -0.86f), new(-1.3f, 0.86f), new(-1.3f, -0.86f)];

    private readonly Track _track;

    public Car(Track track, float startDistance, float offset = 0)
    {
        _track = track;
        int index = track.Wrap((int)MathF.Round(startDistance / track.Spacing));
        Place = track.Locate(track.At(index, offset), index);
        Position = Place.OnGround;
        Heading = MathF.Atan2(Place.Forward.Z, Place.Forward.X);
        TotalDistance = track.Difference(0, Place.Distance);
    }

    public Vector3 Position { get; private set; }
    public Vector3 Velocity { get; private set; }       // horizontal
    public float Heading { get; private set; }          // 0 = along +x, growing to the right
    public TrackPosition Place { get; private set; }

    // Meters driven along the track since the start line; driving backwards counts negative
    public double TotalDistance { get; private set; }

    public float Speed { get; private set; }            // forward, negative = backwards
    public float Slide { get; private set; }            // sideways, positive = to the right
    public float Steering { get; private set; }         // the wheels follow the driver with a small delay
    public float WheelAngle { get; private set; }       // turning of the wheels in radians
    public int WheelsOnGrass { get; private set; }
    public float Impact { get; private set; }           // strength of the last contact with the guard rail, fades out
    public float SideForce { get; private set; }        // -1 to 1, for leaning
    public float ForwardForce { get; private set; }     // -1 to 1, for diving and squatting

    public Vector3 Forward => new(MathF.Cos(Heading), 0, MathF.Sin(Heading));
    public Vector3 Right => new(-MathF.Sin(Heading), 0, MathF.Cos(Heading));

    public void Update(Controls controls, float deltaTime)
    {
        // small steps of the same size: the driving does not depend on the frame rate
        int steps = Math.Max(1, (int)MathF.Ceiling(deltaTime / 0.01f - 0.001f));
        for (int i = 0; i < steps && deltaTime > 0; i++) Step(controls, deltaTime / steps);
    }

    private void Step(Controls controls, float dt)
    {
        // every wheel on its own ground: with two wheels on the grass it is half as bad
        WheelsOnGrass = 0;
        foreach (Vector2 wheel in Wheels)
        {
            float offset = Place.Offset + Vector3.Dot(Forward * wheel.X + Right * wheel.Y, Place.Right);
            if (_track.GroundAt(Place.Index, offset) == Ground.Grass) WheelsOnGrass++;
        }
        float grass = WheelsOnGrass / 4f;
        float grip = MathHelper.Lerp(1, GrassGrip, grass);

        Speed = Vector3.Dot(Velocity, Forward);
        Slide = Vector3.Dot(Velocity, Right);

        // ---- forwards: engine, brake, resistance, slope
        float force = controls.Throttle * Acceleration * MathHelper.Lerp(1, 0.6f, grass);
        // the resistance of the air grows with the square of the speed; at top speed it is as strong as the engine
        force -= Acceleration * Speed * MathF.Abs(Speed) / (TopSpeed * TopSpeed);
        if (controls.Throttle < 0.05f) force -= Math.Clamp(Speed, -1, 1) * 2;
        force -= Speed * GrassDrag * grass;
        force -= 9.81f * Vector3.Dot(Forward, Place.Forward) * Place.Forward.Y;
        if (controls.Brake > 0)
        {
            if (Speed > 0.5f) force -= controls.Brake * Braking * grip;
            else if (Speed > -9) force -= controls.Brake * 7;               // reverse gear
        }
        ForwardForce = Approach(ForwardForce, Math.Clamp(force / Braking, -1, 1), 8 * dt);

        // ---- steering: at low speed limited by the angle of the wheels, at high speed by the grip
        Steering = Approach(Steering, Math.Clamp(controls.Steering, -1, 1), 5.5f * dt);
        float speed = MathF.Abs(Speed);
        float turn = Steering * MathF.Min(speed / TurnRadius, SideGrip * grip * 1.12f / MathF.Max(speed, 1)) * MathF.Sign(Speed);
        Heading += turn * dt;

        // ---- sideways: the tires stop the sliding, but only with limited force
        float wanted = -Slide / 0.09f;
        float limit = SideGrip * grip * (1 - 0.35f * controls.Brake);
        float side = Math.Clamp(wanted, -limit, limit);
        SideForce = Approach(SideForce, Math.Clamp(turn * Speed / SideGrip, -1, 1), 6 * dt);

        Velocity += (Forward * force + Right * side) * dt;
        Position += Velocity * dt;

        // ---- back onto the surface of the track
        TrackPosition before = Place;
        Place = _track.Locate(Position, before.Index);
        HitGuardRail();
        Position = Place.OnGround;
        TotalDistance += _track.Difference(before.Distance, Place.Distance);
        WheelAngle += Vector3.Dot(Velocity, Forward) / 0.34f * dt;
        Impact = MathF.Max(0, Impact - 3 * dt);
    }

    private void HitGuardRail()
    {
        float room = _track.Limit - HalfWidth - 0.2f;
        float outside = MathF.Abs(Place.Offset) - room;
        if (outside <= 0) return;

        Vector3 outwards = new Vector3(Place.Right.X, 0, Place.Right.Z).Normalized() * MathF.Sign(Place.Offset);
        Position -= outwards * outside;
        float hit = Vector3.Dot(Velocity, outwards);
        if (hit > 0)
        {
            // bounces off a little and loses speed, more in a head-on crash than when scraping along
            Velocity -= outwards * hit * 1.3f;
            Velocity *= 1 - MathF.Min(0.5f, hit * 0.025f);
            if (hit > 1) Impact = MathF.Max(Impact, MathF.Min(1, hit / 15));
        }
        Place = _track.Locate(Position, Place.Index);
    }

    private static float Approach(float value, float target, float step) =>
        MathF.Abs(target - value) <= step ? target : value + MathF.Sign(target - value) * step;
}
