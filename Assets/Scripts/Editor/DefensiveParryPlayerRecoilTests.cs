#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

public sealed class DefensiveParryPlayerRecoilTests
{
    static readonly Vector3 Origin = new Vector3(16000f, 0f, 16000f);
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    NavMeshDataInstance navMesh;
    GameObject actor;
    CharacterMovementMotor motor;
    GameObject Go(string name) { var go = new GameObject(name); created.Add(go); return go; }
    static void Set(object o, string name, object value) => o.GetType().GetField(name, Hidden).SetValue(o, value);
    static void Call(object o, string name) => o.GetType().GetMethod(name, Hidden).Invoke(o, null);
    Vector3 Move(Vector3 delta) => (Vector3)typeof(DefensiveParryController)
        .GetMethod("MovePlayerAlongNavMesh", BindingFlags.Static | BindingFlags.NonPublic)
        .Invoke(null, new object[] { motor, delta });

    [SetUp]
    public void SetUp()
    {
        var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), new List<NavMeshBuildSource> {
            new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.TRS(Origin + Vector3.down * .1f, Quaternion.identity, Vector3.one),
                size = new Vector3(12f, .2f, 12f), area = 0 }
        }, new Bounds(Origin, new Vector3(16f, 8f, 16f)), Vector3.zero, Quaternion.identity);
        Assert.That(data, Is.Not.Null); created.Add(data); navMesh = NavMesh.AddNavMeshData(data);
        var floor = Go("Recoil floor"); floor.transform.position = Origin + Vector3.down * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(12f, .2f, 12f);
        actor = Go("Recoil player");
        Assert.That(NavMesh.SamplePosition(Origin, out var hit, 1f, NavMesh.AllAreas), Is.True);
        actor.transform.position = hit.position;
        var cc = actor.AddComponent<CharacterController>(); cc.center = Vector3.up; cc.height = 2; cc.radius = .3f;
        motor = actor.AddComponent<CharacterMovementMotor>(); motor.Configure(null, actor.transform, cc);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown()
    {
        if (navMesh.valid) navMesh.Remove();
        for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
    }

    [Test]
    public void FollowsRequestedPlanarDistance()
    {
        var delta = Move(Vector3.back * 1.2f);
        Assert.That(delta.z, Is.EqualTo(-1.2f).Within(.02f));
        Assert.That(Mathf.Abs(delta.y), Is.LessThan(.05f));
    }

    [Test] public void CustomWarpValidatesLandingInsteadOfTravelPath()
    {
        var ctx = actor.AddComponent<AllyContext>(); ctx.cc = actor.GetComponent<CharacterController>();
        ctx.MovementMotor = motor; motor.Bind(ctx);
        Assert.IsTrue(CharacterPlacementFootprintUtility.TryGetColliderFootprint(ctx.cc, actor.transform, out var footprint, out _));
        var destination = actor.transform.position + Vector3.forward * 2;
        var request = new CharacterPlacementRequest(actor.transform, ctx.cc, footprint, ctx.TargetIdentity,
            null, default, new[] { new CharacterPlacementRequest.Candidate(destination, Quaternion.identity, 0, 0) },
            null, 0f, null, ~0, ~0, null, ctx, false, false, true,
            runtimePolicy: CharacterPlacementRuntimePolicy.CreateDefault(true, .2f,
                QueryTriggerInteraction.Ignore, collisionPadding: 0f));
        var validate = typeof(DefensiveParryController).GetMethod("TryValidateCustomLanding", BindingFlags.Static | BindingFlags.NonPublic);
        bool LandingSafe() => (bool)validate.Invoke(null, new object[] { request, default(CharacterPlacementResult) });
        var wall = Go("Warp route wall"); wall.transform.position = Origin + new Vector3(0, 1, 1);
        wall.AddComponent<BoxCollider>().size = new Vector3(4, 2, .2f);
        Physics.SyncTransforms();
        Assert.IsTrue(LandingSafe(), "A wall on the route must not prevent a warp to a safe landing.");
        var travel = typeof(DefensiveParryAttack).Assembly.GetType("DefensiveParryApproachMotor")
            .GetMethod("CanTravel", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsFalse((bool)travel.Invoke(null, new object[] { ctx, footprint, destination, (LayerMask)~0 }));
        wall.transform.position = destination + Vector3.up;
        Physics.SyncTransforms();
        Assert.IsFalse(LandingSafe(), "Warp must never admit a blocked landing.");
    }

    [Test] public void ApproachStillRejectsWallsAndMissingFloor()
    {
        var ctx = actor.AddComponent<AllyContext>(); ctx.cc = actor.GetComponent<CharacterController>();
        ctx.MovementMotor = motor; motor.Bind(ctx);
        Assert.IsTrue(CharacterPlacementFootprintUtility.TryGetColliderFootprint(ctx.cc, actor.transform, out var footprint, out _));
        var method = typeof(DefensiveParryAttack).Assembly.GetType("DefensiveParryApproachMotor")
            .GetMethod("CanTravel", BindingFlags.Static | BindingFlags.NonPublic);
        var destination = actor.transform.position + Vector3.forward * 2;
        bool CanTravel() => (bool)method.Invoke(null, new object[] { ctx, footprint, destination, (LayerMask)~0 });
        Assert.IsTrue(CanTravel());
        var wall = Go("Approach wall"); wall.transform.position = Origin + new Vector3(0, 1, 1);
        wall.AddComponent<BoxCollider>().size = new Vector3(4, 2, .2f);
        Assert.IsFalse(CanTravel(), "The custom character sweep must retain solid world collisions.");
        wall.transform.position += Vector3.right * 5;
        Assert.IsTrue(CanTravel(), "A moved obstacle must use its current pose.");
        foreach (var obj in created) if (obj is GameObject go && go.name == "Recoil floor") go.GetComponent<Collider>().enabled = false;
        Assert.IsFalse(CanTravel(), "A baked NavMesh is not a substitute for the physical floor.");
    }

    [Test]
    public void SkillRecoilIsSharedAndCapturedPerGuard()
    {
        var skill = ScriptableObject.CreateInstance<SkillDefinition>(); created.Add(skill);
        skill.defensiveParry = new SkillDefensiveParrySettings { slideDistance = 3f, slideSeconds = .8f };
        var sourceObject = Go("Recoil source"); sourceObject.SetActive(false);
        var source = sourceObject.AddComponent<DefensiveParryAttack>(); source.skill = skill;
        var playerObject = Go("Player guard"); playerObject.SetActive(false);
        var allyObject = Go("Ally guard"); allyObject.SetActive(false);
        var playerGuard = playerObject.AddComponent<DefensiveParryController>();
        var allyGuard = allyObject.AddComponent<DefensiveParryController>();
        var capture = typeof(DefensiveParryController).GetMethod("CaptureRecoil", Hidden);
        capture.Invoke(playerGuard, new object[] { source });
        capture.Invoke(allyGuard, new object[] { source });
        Assert.That(playerGuard.slideDistance, Is.EqualTo(3f));
        Assert.That(allyGuard.slideSeconds, Is.EqualTo(.8f));
        skill.defensiveParry.slideDistance = .5f;
        skill.defensiveParry.slideSeconds = .2f;
        Assert.That(playerGuard.slideDistance, Is.EqualTo(3f));
        Assert.That(allyGuard.slideSeconds, Is.EqualTo(.8f));
        capture.Invoke(playerGuard, new object[] { source });
        Assert.That(playerGuard.slideDistance, Is.EqualTo(.5f));
        Assert.That(playerGuard.slideSeconds, Is.EqualTo(.2f));
    }

    [Test]
    public void SkillRecoilCopyAndValidation()
    {
        var settings = new SkillDefensiveParrySettings { slideDistance = 0f, slideSeconds = .9f };
        var copy = settings.Copy();
        Assert.That(copy.IsConfigured, Is.True);
        Assert.That(copy.slideDistance, Is.Zero);
        Assert.That(copy.slideSeconds, Is.EqualTo(.9f));
        foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
        {
            copy.slideDistance = invalid;
            Assert.That(copy.IsConfigured, Is.False);
        }
        copy.slideDistance = 2f;
        foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            copy.slideSeconds = invalid;
            Assert.That(copy.IsConfigured, Is.False);
        }
    }

    [Test]
    public void WallStopsPlayerBeforePenetration()
    {
        var wall = Go("Recoil wall"); wall.transform.position = Origin + new Vector3(0, 1, -1);
        wall.AddComponent<BoxCollider>().size = new Vector3(4, 2, .2f);
        Physics.SyncTransforms();
        var delta = Move(Vector3.back * 2);
        Assert.That(-delta.z, Is.InRange(.1f, .7f));
    }

    [Test]
    public void NavMeshEdgeCapsRecoil()
    {
        var delta = Move(Vector3.back * 20);
        Assert.That(-delta.z, Is.InRange(1f, 6f));
        Assert.That(NavMesh.SamplePosition(actor.transform.position, out _, .1f, NavMesh.AllAreas), Is.True);
    }

    [Test]
    public void MissingNavMeshDoesNotMovePlayer()
    {
        navMesh.Remove();
        Assert.That(Move(Vector3.back), Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void CustomAllyPreservesPlayerFollowRecoilAfterSourceEnds()
    {
        var cast = new DefensiveParryRangeTests();
        try
        {
            cast.SetUp();
            var source = (DefensiveParryAttack)typeof(DefensiveParryRangeTests).GetField("attack", Hidden).GetValue(cast);
            source.skill.defensiveParry.windows[0].customPosition.enabled = true;
            var player = actor.AddComponent<PlayerContext>(); player.cc = actor.GetComponent<CharacterController>();
            player.MovementMotor = motor; motor.Bind(player);
            player.stateHub = actor.AddComponent<StateHub>();
            player.movement = actor.AddComponent<PlayerMovementCC>();
            var allyObject = Go("Custom recoil ally"); allyObject.SetActive(false);
            var ally = allyObject.AddComponent<AllyContext>();
            var guard = allyObject.AddComponent<DefensiveParryController>();
            Set(guard, "ctx", ally); Set(guard, "player", player);
            var capture = typeof(DefensiveParryController).GetMethod("CaptureRecoil", Hidden);
            capture.Invoke(guard, new object[] { source });
            source.ResetExecution(); // Success stops the source before guard recovery finishes.
            Call(guard, "BeginPlayerRecoil");
            Assert.That(typeof(DefensiveParryController).GetField("playerRecoilMotor", Hidden).GetValue(guard), Is.SameAs(motor));
            Assert.That(player.stateHub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.Move | ControlBlockFlags.Rotate));
            var tokens = (HashSet<int>)typeof(PlayerMovementCC).GetField("suspensionTokens", Hidden).GetValue(player.movement);
            Assert.That(tokens.Count, Is.EqualTo(1));
            Call(guard, "EndPlayerRecoil");
            Assert.That(tokens.Count, Is.Zero);
            source.skill.defensiveParry.windows[0].customPosition.enabled = false;
            capture.Invoke(guard, new object[] { source });
            Call(guard, "BeginPlayerRecoil");
            Assert.That(tokens.Count, Is.EqualTo(1), "Legacy Ally blocking keeps its existing Player recoil.");
            Call(guard, "EndPlayerRecoil");
            Assert.That(tokens.Count, Is.Zero);
        }
        finally { cast.TearDown(); }
    }

    [Test]
    public void RecoilCleanupPreservesOtherControlOwnersAndSkipsSelfGuard()
    {
        var player = actor.AddComponent<PlayerContext>(); player.cc = actor.GetComponent<CharacterController>();
        player.MovementMotor = motor; motor.Bind(player);
        var hub = actor.AddComponent<StateHub>(); player.stateHub = hub;
        var movement = actor.AddComponent<PlayerMovementCC>(); player.movement = movement;
        var allyObject = Go("Recoil ally"); allyObject.SetActive(false);
        var ally = allyObject.AddComponent<AllyContext>();
        var guard = allyObject.AddComponent<DefensiveParryController>();
        Set(guard, "ctx", ally); Set(guard, "player", player);
        int other = hub.AcquireExternalControlBlockToken(ControlBlockFlags.Rotate);
        Call(guard, "BeginPlayerRecoil");
        Call(guard, "BeginPlayerRecoil"); // Replacement releases its old tokens.
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.Move | ControlBlockFlags.Rotate));
        var tokens = (HashSet<int>)typeof(PlayerMovementCC).GetField("suspensionTokens", Hidden).GetValue(movement);
        Assert.That(tokens.Count, Is.EqualTo(1));
        Set(guard, "active", true);
        guard.Cancel();
        Assert.That(tokens.Count, Is.EqualTo(0));
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.Rotate));
        hub.ReleaseExternalControlBlockToken(other);
        Set(guard, "ctx", player); Set(guard, "player", player);
        Call(guard, "BeginPlayerRecoil");
        Assert.That(hub.ActiveControlBlockFlags, Is.EqualTo(ControlBlockFlags.None));
    }
}
#endif
