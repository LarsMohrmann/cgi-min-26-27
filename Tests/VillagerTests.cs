using Engine.Animation;
using Engine.Gltf;
using OpenTK.Mathematics;
using Village;

namespace Tests;

public class VillagerTests
{
    private static readonly GltfModel Farmer = Load("farmer.glb"), Maid = Load("maid.glb");

    private static GltfModel Load(string name) => GltfModel.Load(Path.Combine(Repository.Root, "Village", "Assets", name));

    // Where the vertices are, calculated as in gbuffer.vert.glsl
    private static IEnumerable<Vector3> Bend(GltfModel model, Animator animator, string? only = null)
    {
        foreach (GltfPart part in model.Parts.Where(part => only is null || part.Name == only))
            for (int i = 0; i < part.Mesh.Vertices.Length; i++)
            {
                BoneWeights bones = part.Bones![i];
                Vector4 position = Vector4.Zero;
                for (int k = 0; k < 4; k++) position += new Vector4(part.Mesh.Vertices[i].Position, 1) * animator.Matrices[bones.Bones[k]] * bones.Weights[k];
                yield return position.Xyz;
            }
    }

    [Fact]
    public void FigureHasSkeletonAndAnimations()
    {
        foreach (GltfModel model in new[] { Farmer, Maid })
        {
            Assert.Empty(model.Warnings);
            Assert.Equal(65, model.Skeleton!.Bones.Length);
            Assert.Equal(["Idle_Loop", "Idle_Talking_Loop", "Walk_Loop"], model.Animations.Keys.Order());
            Assert.InRange(model.Bounds.Max.Y, 1.6f, 1.95f);
        }
    }

    [Fact]
    public void RestPoseChangesNothing()
    {
        Vector3[] modelled = Farmer.Parts.SelectMany(p => p.Mesh.Vertices).Select(v => v.Position).ToArray();
        Assert.All(Bend(Farmer, new Animator(Farmer.Skeleton!)).Zip(modelled), pair => Assert.True((pair.First - pair.Second).Length < 0.002f));
    }

    [Theory]
    [InlineData("Idle_Loop")]
    [InlineData("Idle_Talking_Loop")]
    [InlineData("Walk_Loop")]
    public void FeetStayOnTheGround(string animation)
    {
        foreach (GltfModel model in new[] { Farmer, Maid })
        {
            var animator = new Animator(model.Skeleton!);
            animator.Play(model.Animations[animation]);
            for (int step = 0; step < 12; step++)
            {
                animator.Update(0.21f);
                Assert.InRange(Bend(model, animator).Min(p => p.Y), -0.05f, 0.05f);
            }
        }
    }

    [Fact]
    public void AnimationsChangeSoftlyAndRepeat()
    {
        var animator = new Animator(Farmer.Skeleton!);
        AnimationClip idle = Farmer.Animations["Idle_Loop"], walk = Farmer.Animations["Walk_Loop"];
        int foot = Array.FindIndex(Farmer.Skeleton!.Bones, bone => bone.Name == "foot_l");
        Vector3 Foot() => animator.Matrices[foot].Row3.Xyz;

        animator.Play(idle);
        animator.Update(0.5f);
        Vector3 before = Foot();
        animator.Update(idle.Duration);
        Assert.True((Foot() - before).Length < 0.001f);

        animator.Play(walk);
        for (int i = 0; i < 60; i++)
        {
            before = Foot();
            animator.Update(1 / 60f);
            Assert.True((Foot() - before).Length < 0.15f);
        }
    }

    // The hands of Baxmann lie on his hips, those of the blind man on his thighs, and the arms of the farmer's wife are crossed, the boy holds a stick, the innkeeper his keys, also while they breathe and sway
    [Theory]
    [InlineData("baxmann.glb", "Idle_Loop", "pelvis")]
    [InlineData("blindman_sitting.glb", "Sitting_Idle_Loop", "pelvis")]
    [InlineData("farmwife.glb", "Idle_Loop", "spine_03")]
    [InlineData("boy_sitting.glb", "Sitting_Idle_Loop", "pelvis")]
    [InlineData("innkeeper.glb", "Idle_Loop", "root")]
    public void HandsStayWhereTheyLie(string figure, string animation, string body)
    {
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", figure));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations[animation]);
        int Bone(string name) => Array.FindIndex(model.Skeleton!.Bones, bone => bone.Name == name);
        foreach (string name in new[] { "hand_l", "hand_r", "index_03_l", "index_03_r" })
        {
            Vector3 rest = model.Skeleton!.Bones[Bone(name)].ToBone.Inverted().Row3.Xyz;
            var places = new List<Vector3>();
            for (int i = 0; i < 200; i++)
            {
                animator.Update(1 / 30f);
                Matrix4 toBody = animator.Matrices[Bone(body)].Inverted();
                places.Add((new Vector4(rest, 1) * animator.Matrices[Bone(name)] * toBody).Xyz);
            }
            Assert.All(places, place => Assert.True((place - places[0]).Length < 0.002f, $"{name} moves {(place - places[0]).Length * 100:F2} cm"));
        }
    }

    // The spear stands on the ground and the cloth lies on the table, while the body breathes and sways
    [Theory]
    [InlineData("barmaid.glb", "hand_r", "pelvis")]      // the jug on her hip
    [InlineData("guard.glb", "hand_r")]       // his spear
    [InlineData("merchant.glb", "hand_l")]    // a heap of cloth
    [InlineData("elsbeth.glb", "hand_r")]     // the counter of the bakery
    [InlineData("heinrich.glb", "hand_l")]    // the top of his hoe
    public void HandsStayAtThingsThatDoNotMove(string figure, string name, string holder = "root")
    {
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", figure));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations["Idle_Loop"]);
        int hand = Array.FindIndex(model.Skeleton!.Bones, bone => bone.Name == name), root = Array.FindIndex(model.Skeleton!.Bones, bone => bone.Name == holder);
        Vector3 rest = model.Skeleton!.Bones[hand].ToBone.Inverted().Row3.Xyz;
        var places = new List<Vector3>();
        for (int i = 0; i < 200; i++)
        {
            animator.Update(1 / 30f);
            places.Add((new Vector4(rest, 1) * animator.Matrices[hand] * animator.Matrices[root].Inverted()).Xyz);
        }
        Assert.All(places, place => Assert.True((place - places[0]).Length < 0.002f, $"the hand moves {(place - places[0]).Length * 100:F2} cm"));
    }

    // Where the elbow and the hand of a villager are, seen from a building. floor: of a villager who is inside
    private static (Vector3 Elbow, Vector3 Hand) Arm(string name, string side, Building building, float? floor = null)
    {
        Villager villager = Layout.Villagers.Single(v => v.Name == name);
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", villager.Model));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations["Idle_Loop"]);
        animator.Update(0.01f);
        Vector2 position = Layout.ToWorld(villager.Position);
        Matrix4 place = Matrix4.CreateRotationY(MathHelper.DegreesToRadians(180 - villager.Angle)) * Matrix4.CreateTranslation(position.X, floor is null ? new Terrain(new River()).Height(position) : Buildings.GroundHeight + floor.Value, position.Y);
        Matrix4 toBuilding = (Matrix4.CreateRotationY(building.Radians) * Matrix4.CreateTranslation(building.WorldPosition.X, Buildings.GroundHeight, building.WorldPosition.Y)).Inverted();
        Vector3 Bone(string start)
        {
            int bone = Array.FindIndex(model.Skeleton!.Bones, b => b.Name == start + side);
            return Vector3.TransformPosition(model.Skeleton!.Bones[bone].ToBone.Inverted().Row3.Xyz, animator.Matrices[bone] * place * toBuilding);
        }
        return (Bone("lowerarm_"), Bone("hand_"));
    }

    [Fact]
    public void ElsbethLeansOnTheCounter()
    {
        (Vector3 elbow, Vector3 hand) = Arm("Elsbeth", "r", Layout.Buildings.Single(building => building.Inside == Inside.Bakery), OpenHouse.Floor);
        // the counter is 1.09 m high and ends at x = 2.875: the forearm lies on it, the hand is at its edge
        const float top = OpenHouse.Floor + 1.09f;
        Assert.InRange(hand.Y, top + 0.02f, top + 0.06f);
        Assert.InRange(elbow.Y, top + 0.03f, top + 0.10f);
        Assert.InRange(elbow.X, 2.5f, 2.85f);
        Assert.InRange(hand.X, 2.84f, 2.95f);
        Assert.InRange(hand.Z, 5.2f, 6.0f);
    }

    [Fact]
    public void HeinrichLeansOnHisHoe()
    {
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "heinrich.glb"));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations["Idle_Loop"]);
        animator.Update(0.01f);
        Vector3 Bone(string name)
        {
            int bone = Array.FindIndex(model.Skeleton!.Bones, b => b.Name == name);
            return Vector3.TransformPosition(model.Skeleton!.Bones[bone].ToBone.Inverted().Row3.Xyz, animator.Matrices[bone]);
        }
        Vector3[] wood = Bend(model, animator, "hoe").ToArray();
        Vector3 top = wood.MaxBy(p => p.Y), elbow = Bone("lowerarm_l"), hand = Bone("hand_l");
        Assert.InRange(wood.Min(p => p.Y), -0.02f, 0.02f);          // stands on the ground
        // the forearm lies across its top: the distance to the middle of the arm is about the thickness of it
        float t = Math.Clamp(Vector3.Dot(top - elbow, hand - elbow) / (hand - elbow).LengthSquared, 0, 1);
        Vector3 above = Vector3.Lerp(elbow, hand, t) - top;
        Assert.InRange(t, 0.4f, 0.95f);
        Assert.InRange(above.Y, 0.015f, 0.05f);
        Assert.InRange(above.Xz.Length, 0, 0.03f);
    }

    [Fact]
    public void TheBoySitsOnTheStepsOfTheChurch()
    {
        Villager boy = Layout.Villagers.Single(v => v.Name == "Boy");
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", boy.Model));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations["Sitting_Idle_Loop"]);
        animator.Update(0.01f);
        Vector2 position = Layout.ToWorld(boy.Position);
        float seat = Buildings.StepAt(position)!.Value;
        Matrix4 place = Matrix4.CreateRotationY(MathHelper.DegreesToRadians(180 - boy.Angle)) * Matrix4.CreateTranslation(position.X, seat, position.Y);
        Vector3[] Part(string name) => Bend(model, animator, name).Select(p => Vector3.TransformPosition(p, place)).ToArray();

        Assert.Equal(Buildings.GroundHeight + 0.54f, seat, 0.001f);                 // the uppermost step
        Vector3 lowest = Part("shoes").MinBy(p => p.Y), end = Part("stick").MinBy(p => p.Y);
        Assert.InRange(lowest.Y - (seat - 0.36f), -0.02f, 0.02f);                   // the feet are two steps lower
        Assert.InRange(end.Y - (seat - 0.36f), -0.01f, 0.02f);                      // and so is the end of his stick
        Assert.Equal(seat - 0.36f, Buildings.StepAt(lowest.Xz)!.Value, 0.001f);
        // his legs are in front of the steps: only the wide trousers touch an edge, less than 2 cm
        Vector2 forward = Vector3.TransformNormal(Vector3.UnitZ, place).Xz * 0.02f;
        foreach (string name in new[] { "shoes", "trousers" })
            Assert.All(Part(name), p => Assert.True(p.Y > (Buildings.StepAt(p.Xz + forward) ?? 0) - 0.02f, $"{name} is in a step: {Vector3.TransformPosition(p, place.Inverted())}"));
    }

    [Fact]
    public void TheHandOfTheInnkeeperLiesOnHisCounter()
    {
        (_, Vector3 hand) = Arm("Innkeeper", "l", Layout.Buildings.Single(building => building.Inside == Inside.Inn), OpenHouse.Floor);
        // the counter is 1.09 m high, its top reaches from x = 3.7 to 4.5 and ends at z = 1.025
        Assert.InRange(hand.Y - OpenHouse.Floor, 1.11f, 1.15f);
        Assert.InRange(hand.X, 3.8f, 4.35f);
        Assert.InRange(hand.Z, 0.5f, 0.97f);
    }

    [Fact]
    public void MerchantLeansOnHisCloth()
    {
        (Vector3 elbow, Vector3 hand) = Arm("Merchant", "l", Layout.Buildings.Last(building => building.Kind == BuildingKind.Stall));
        // the heap is 21 cm high and ends 1.425 m in front of the middle of the stall: the forearm lies on it, the hand hangs over its edge
        Assert.InRange(hand.Y, 1.20f, 1.23f);
        Assert.InRange(elbow.Y, 1.23f, 1.27f);
        Assert.InRange(elbow.Z, 1.0f, 1.40f);
        Assert.InRange(hand.Z, 1.40f, 1.60f);
    }

    [Fact]
    public void NobodyStandsInAWall()
    {
        var terrain = new Terrain(new River());
        var buildings = new Buildings(terrain);
        foreach (Villager villager in Layout.Villagers)
        {
            bool isFree = !buildings.Obstacles.Any(obstacle => obstacle.Touches(Layout.ToWorld(villager.Position), villager.Sits ? 0.05f : 0.3f));
            Assert.Equal(!villager.Sits || Buildings.StepAt(Layout.ToWorld(villager.Position)) is not null, isFree);       // who sits needs a bench or a step
            if (villager.Way is null) continue;
            var stroll = new Stroll(Layout.ToWorld(villager.Way));
            for (float walked = 0; walked < stroll.Length; walked += 0.1f * Stroll.Speed)
            {
                Vector2 before = stroll.Position;
                stroll.Update(0.1f, new Vector2(1000));
                Assert.True((stroll.Position - before).Length < 0.11f);
                Assert.DoesNotContain(buildings.Obstacles, obstacle => obstacle.Touches(stroll.Position, 0.3f));
            }
        }
    }

    [Fact]
    public void WhoWalksWaitsForTheHero()
    {
        var stroll = new Stroll([new(0, 0), new(20, 0), new(20, 20), new(0, 20)]);
        for (int i = 0; i < 120; i++) stroll.Update(1 / 60f, new Vector2(1000));
        Vector2 inFront = stroll.Position + stroll.Direction * 1.2f, behind = stroll.Position - stroll.Direction * 0.8f;
        stroll.Update(1 / 60f, behind);
        Assert.False(stroll.IsWaiting);
        for (int i = 0; i < 300; i++) stroll.Update(1 / 60f, inFront);
        Assert.True(stroll.IsWaiting);
        Assert.True((stroll.Position - inFront).Length > 0.7f);
    }

    [Fact]
    public void AgnesLooksAtTheHeroButNotTooFar()
    {
        GltfModel model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", "agnes_sitting.glb"));
        var animator = new Animator(model.Skeleton!);
        animator.Play(model.Animations["Sitting_Idle_Loop"]);
        var gaze = new Gaze(animator, model.Skeleton!);
        float Yaw() => MathHelper.RadiansToDegrees(MathF.Atan2(gaze.Direction.X, gaze.Direction.Z));
        // from one place to another one: she never turns faster than a person
        float LookAt(Vector3 hero)
        {
            for (int i = 0; i < 240; i++)
            {
                float before = Yaw();
                animator.Update(1 / 60f);
                gaze.Update(1 / 60f, hero);
                if (i > 1) Assert.True(MathF.Abs(Yaw() - before) < 2.5f);
            }
            return Yaw();
        }
        float alone = LookAt(new(0, 1.7f, 20));
        Assert.False(gaze.IsLooking);
        Assert.Equal(0, LookAt(new(0, 1.7f, 3)), 2.0f);
        Assert.True(gaze.Direction.Y > 0);                                  // the hero stands, she sits
        Assert.Equal(30, LookAt(new(1.5f, 1.7f, 2.6f)), 2.0f);
        Assert.Equal(46, LookAt(new(3, 1.7f, 0.8f)), 2.0f);                 // not further
        Assert.Equal(alone, LookAt(new(0.5f, 1.7f, -3)), 2.0f);             // behind her
        LookAt(new(0, 1.7f, 3));
        gaze.IsAllowed = false;
        Assert.Equal(alone, LookAt(new(0, 1.7f, 3)), 2.0f);                 // she does not want to
    }
}
