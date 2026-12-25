using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuUtilities;

namespace Engine.Physics;

internal record struct Surface(float Friction, float Bounciness);

// Two objects that may hit each other in this step, before the contact is solved.
// Normal: from B to A. Offset: contact point relative to the center of A. Depth: negative = still a gap.
internal readonly record struct Touch(CollidablePair Pair, Vector3 Normal, Vector3 Offset, float Depth, float Bounciness);

// Bepu asks here how two touching objects behave.
internal struct ContactCallbacks(CollidableProperty<Surface> surfaces, List<Touch> touches) : INarrowPhaseCallbacks
{
    public void Initialize(Simulation simulation) => surfaces.Initialize(simulation);

    // two objects that are both not moved by the physics need no contacts
    public bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float speculativeMargin) =>
        a.Mobility == CollidableMobility.Dynamic || b.Mobility == CollidableMobility.Dynamic;

    public bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB) => true;

    public bool ConfigureContactManifold<TManifold>(int workerIndex, CollidablePair pair, ref TManifold manifold,
        out PairMaterialProperties material) where TManifold : unmanaged, IContactManifold<TManifold>
    {
        Surface a = surfaces[pair.A], b = surfaces[pair.B];
        material = new PairMaterialProperties
        {
            // Bepu divides the coefficient by the number of contact points, so that a box would slide four
            // times as far as it should
            FrictionCoefficient = MathF.Sqrt(a.Friction * b.Friction) * manifold.Count,
            // objects that overlap are pushed apart slowly instead of being shot away
            MaximumRecoveryVelocity = 2.0f,
            // a contact is a very stiff spring (30 oscillations per second), damped so that it does not swing back
            SpringSettings = new SpringSettings(30, 1)
        };

        // bouncing is calculated after the step, see PhysicsWorld.Bounce
        float bounciness = MathF.Max(a.Bounciness, b.Bounciness);
        if (bounciness > 0 && manifold.Count > 0) touches.Add(FindTouch(pair, ref manifold, bounciness));
        return true;
    }

    // Combines the contact points (up to four, e.g. the corners of a box) into one.
    private static Touch FindTouch<TManifold>(CollidablePair pair, ref TManifold manifold, float bounciness)
        where TManifold : unmanaged, IContactManifold<TManifold>
    {
        Vector3 deepestNormal = Vector3.UnitY;
        float deepest = float.MinValue;
        for (int i = 0; i < manifold.Count; i++)
        {
            manifold.GetContact(i, out _, out Vector3 normal, out float depth, out _);
            if (depth > deepest) (deepest, deepestNormal) = (depth, normal);
        }

        // the center of all points that lie (almost) as deep on the same surface
        Vector3 sum = Vector3.Zero;
        int count = 0;
        for (int i = 0; i < manifold.Count; i++)
        {
            manifold.GetContact(i, out Vector3 offset, out Vector3 normal, out float depth, out _);
            if (depth < deepest - 0.01f || Vector3.Dot(normal, deepestNormal) < 0.99f) continue;
            sum += offset;
            count++;
        }
        return new Touch(pair, deepestNormal, sum / count, deepest, bounciness);
    }

    public bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childIndexA, int childIndexB, ref ConvexContactManifold manifold) => true;

    public void Dispose() => surfaces.Dispose();
}

// Bepu asks here how the velocity changes between the contacts: only through gravity.
internal struct GravityCallbacks(Vector3 gravity) : IPoseIntegratorCallbacks
{
    private Vector3Wide _gravityStep;

    public readonly AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
    public readonly bool AllowSubstepsForUnconstrainedBodies => false;
    public readonly bool IntegrateVelocityForKinematics => false;

    public readonly void Initialize(Simulation simulation) { }

    public void PrepareForIntegration(float dt) => _gravityStep = Vector3Wide.Broadcast(gravity * dt);

    // several objects at once ("wide": one vector register per coordinate)
    public readonly void IntegrateVelocity(Vector<int> bodyIndices, Vector3Wide position, QuaternionWide orientation,
        BodyInertiaWide localInertia, Vector<int> integrationMask, int workerIndex, Vector<float> dt, ref BodyVelocityWide velocity) =>
        velocity.Linear += _gravityStep;
}
