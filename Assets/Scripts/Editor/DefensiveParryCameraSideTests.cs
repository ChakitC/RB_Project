#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;

public sealed class DefensiveParryCameraSideTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<GameObject> objects = new();
    readonly Vector3 origin = new Vector3(6000, 6000, 6000);
    readonly object owner = new object();
    GameplayCameraController camera;
    Camera output;
    PlayerContext player;
    Transform guard, helper, caster;
    DefensiveParryActorProfile profile;

    GameObject Track(string name)
    {
        var value = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        objects.Add(value);
        value.transform.position = origin;
        return value;
    }

    [SetUp] public void SetUp()
    {
        var root = Track("Parry side camera");
        output = root.AddComponent<Camera>();
        camera = root.AddComponent<GameplayCameraController>();
        var virtualRoot = Track("Parry side virtual camera");
        virtualRoot.SetActive(false);
        Set("virtualCamera", virtualRoot.AddComponent<CinemachineCamera>());
        player = Track("Parry side Player").AddComponent<PlayerContext>();
        guard = Track("Parry side guard").transform;
        helper = Track("Parry side helper").transform;
        caster = Track("Parry side caster").transform;
        helper.position += Vector3.right * 1.6f;
        caster.position += Vector3.forward * 3f;
        Set("gameplayCamera", output);
        Set("playerContext", player);
        Set("cameraCollisionMask", (LayerMask)(1 << 30));
        profile = ScriptableObject.CreateInstance<DefensiveParryActorProfile>();
        output.transform.position = origin + new Vector3(4, 2, -4);
    }

    [TearDown] public void TearDown()
    {
        for (int i = objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(objects[i]);
        objects.Clear();
        Object.DestroyImmediate(profile);
    }

    void Set(string name, object value) => typeof(GameplayCameraController).GetField(name, Hidden).SetValue(camera, value);
    object Call(string name, params object[] args) => typeof(GameplayCameraController).GetMethod(name, Hidden).Invoke(camera, args);
    bool Begin(bool cooperative = false) => cooperative
        ? camera.BeginCooperativeParryShot(owner, player, helper, caster, profile)
        : camera.BeginDefensiveParryShot(owner, player, guard, profile);

    BoxCollider Obstacle(float side, float fraction, Transform parent = null)
    {
        var value = Track("Parry side obstacle");
        value.layer = 30;
        value.transform.SetParent(parent, true);
        Vector3 local = profile.cameraLocalPosition; local.x *= side;
        value.transform.position = Vector3.Lerp(origin + Vector3.up * 1.2f, origin + local, fraction);
        return value.AddComponent<BoxCollider>();
    }

    CameraState Sample()
    {
        Set("parryShotWeight", 1f);
        object[] args = { CameraState.Default };
        Call("ApplyDefensiveParryShot", args);
        return (CameraState)args[0];
    }

    [TestCase(DefensiveParryCameraSide.Right, 1f)]
    [TestCase(DefensiveParryCameraSide.Left, -1f)]
    public void ForcedSideKeepsAuthoredLensAndMirrorsTheWholePose(DefensiveParryCameraSide side, float sign)
    {
        profile.cameraSide = side;
        Obstacle(sign, .5f);
        Physics.SyncTransforms();
        Assert.IsTrue(Begin());
        Assert.That(camera.parryLocalPosition, Is.EqualTo(new Vector3(2.65f * sign, 1.55f, -1.91f)));
        Assert.That(camera.parryLocalEulerAngles, Is.EqualTo(new Vector3(-.35f, -35.39f * sign, 10.49f * sign)));
        Assert.That(camera.parryFieldOfView, Is.EqualTo(profile.cameraFieldOfView));
        var state = Sample();
        Assert.That(Vector3.Distance(origin + Vector3.up * 1.2f, state.RawPosition), Is.LessThan(2f), "Forced side still avoids its wall.");
        Assert.That(Quaternion.Angle(state.RawOrientation, Quaternion.Euler(camera.parryLocalEulerAngles)), Is.LessThan(.01f));
    }

    [TestCase(-4f, 0f)]
    [TestCase(4f, 73f)]
    [TestCase(0f, 0f)]
    public void AutoChoosesNearestSideInGuardSpaceWithStableRightTie(float cameraX, float heading)
    {
        profile.cameraSide = DefensiveParryCameraSide.Auto;
        guard.rotation = Quaternion.Euler(0, heading, 0);
        output.transform.position = origin + guard.rotation * new Vector3(cameraX, 2, -4);
        Assert.IsTrue(Begin());
        Assert.That(Mathf.Sign(camera.parryLocalPosition.x), Is.EqualTo(cameraX < 0 ? -1f : 1f));
    }

    [TestCase(-1f)]
    [TestCase(1f)]
    public void AutoPrefersClearSideOverNearestObstructedSide(float blockedSide)
    {
        profile.cameraSide = DefensiveParryCameraSide.Auto;
        output.transform.position = origin + new Vector3(4 * blockedSide, 2, -4);
        Obstacle(blockedSide, .5f);
        Physics.SyncTransforms();
        Assert.IsTrue(Begin());
        Assert.That(Mathf.Sign(camera.parryLocalPosition.x), Is.EqualTo(-blockedSide));
    }

    [Test] public void AutoPrefersMoreClearanceWhenBothSidesAreBlocked()
    {
        profile.cameraSide = DefensiveParryCameraSide.Auto;
        Obstacle(1, .4f); Obstacle(-1, .85f);
        Physics.SyncTransforms();
        Assert.IsTrue(Begin());
        Assert.That(camera.parryLocalPosition.x, Is.LessThan(0f));
    }

    [Test] public void ParticipantCollidersAndTriggersDoNotChooseTheSide()
    {
        profile.cameraSide = DefensiveParryCameraSide.Auto;
        Obstacle(1, .5f, player.transform);
        Obstacle(1, .5f, helper);
        Obstacle(1, .5f, caster);
        Obstacle(1, .5f).isTrigger = true;
        Physics.SyncTransforms();
        Assert.IsTrue(Begin(true));
        Assert.That(camera.parryLocalPosition.x, Is.GreaterThan(0f));
        camera.EndDefensiveParryShot(owner, false);
        Obstacle(1, .5f, guard);
        // Normal guard filtering is independent of Cooperative participant filtering.
        helper.gameObject.SetActive(false); caster.gameObject.SetActive(false);
        Physics.SyncTransforms();
        Assert.IsTrue(Begin());
        Assert.That(camera.parryLocalPosition.x, Is.GreaterThan(0f));
    }

    [Test] public void SideAndHeadingStayFixedThroughMovementProfileEditsAndReturn()
    {
        profile.cameraSide = DefensiveParryCameraSide.Auto;
        output.transform.position = origin + new Vector3(-4, 2, -4);
        Assert.IsTrue(Begin());
        var first = Sample();
        profile.cameraSide = DefensiveParryCameraSide.Right;
        profile.cameraLocalPosition = Vector3.one * 20;
        output.transform.position = origin + new Vector3(4, 2, -4);
        Vector3 movement = new Vector3(1, 0, 2);
        player.transform.position += movement;
        guard.rotation = Quaternion.Euler(0, 120, 0);
        var moved = Sample();
        Assert.That(Vector3.Distance(moved.RawPosition, first.RawPosition + movement), Is.LessThan(.001f));
        Assert.That(Quaternion.Angle(moved.RawOrientation, first.RawOrientation), Is.LessThan(.01f));
        camera.EndDefensiveParryShot(owner, true);
        Assert.That(camera.parryLocalPosition.x, Is.LessThan(0f));
        Assert.That(Quaternion.Angle(Sample().RawOrientation, first.RawOrientation), Is.LessThan(.01f));
    }

    [Test] public void RepeatedLeftShotsDoNotToggleOrModifyTheSharedProfile()
    {
        profile.cameraSide = DefensiveParryCameraSide.Left;
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(Begin());
            Assert.That(camera.parryLocalPosition.x, Is.EqualTo(-2.65f));
            camera.EndDefensiveParryShot(owner, false);
        }
        Assert.That(profile.cameraLocalPosition.x, Is.EqualTo(2.65f));
        profile.cameraSide = DefensiveParryCameraSide.Right;
        Assert.IsTrue(Begin());
        Assert.That(camera.parryLocalPosition.x, Is.EqualTo(2.65f));
    }

    [TestCase(DefensiveParryCameraSide.Left, 1.777778f)]
    [TestCase(DefensiveParryCameraSide.Left, 1f)]
    [TestCase(DefensiveParryCameraSide.Right, 1.777778f)]
    public void CooperativeContactKeepsChosenSideAndBothDefendersInFrame(DefensiveParryCameraSide side, float aspect)
    {
        profile.cameraSide = side;
        output.aspect = aspect;
        Assert.IsTrue(Begin(true));
        float sign = side == DefensiveParryCameraSide.Left ? -1f : 1f;
        Assert.That(camera.parryLocalPosition.x * sign, Is.GreaterThan(0));
        profile.cameraSide = side == DefensiveParryCameraSide.Left ? DefensiveParryCameraSide.Right : DefensiveParryCameraSide.Left;
        profile.cooperativeCameraLocalPosition = Vector3.one * 100;
        camera.BeginCooperativeParryStruggle(owner);
        Call("TickCooperativeFraming", 1f);
        Vector3 expectedEuler = new Vector3(10, -12 * sign, 8 * sign);
        Assert.That(Quaternion.Angle(Quaternion.Euler(camera.parryLocalEulerAngles), Quaternion.Euler(expectedEuler)), Is.LessThan(.01f));
        var bounds = new Bounds(player.transform.position + Vector3.up * 1.1f, new Vector3(1.3f, 2.4f, 1.3f));
        bounds.Encapsulate(new Bounds(helper.position + Vector3.up * 1.1f, new Vector3(1.3f, 2.4f, 1.3f)));
        Vector3 position = origin + camera.parryLocalPosition;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
            Vector3 view = Quaternion.Inverse(Quaternion.Euler(expectedEuler)) * (point - position);
            float halfHeight = view.z * Mathf.Tan(camera.parryFieldOfView * .5f * Mathf.Deg2Rad);
            Assert.That(view.z, Is.GreaterThan(0));
            Assert.That(Mathf.Abs(view.y) / halfHeight, Is.LessThan(.851f));
            Assert.That(Mathf.Abs(view.x) / (halfHeight * aspect), Is.LessThan(.851f));
        }
    }
}
#endif
