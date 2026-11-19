#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;
using ZLZ.AnimeShader;

public sealed class CameraOcclusionFadeTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> owned = new();
    readonly Vector3 origin = new Vector3(8000, 8000, 8000);

    T Own<T>(T value) where T : Object { owned.Add(value); return value; }
    GameObject Root(string name)
    {
        var root = Own(new GameObject(name));
        root.SetActive(false);
        root.transform.position = origin;
        return root;
    }
    GameObject Model(GameObject parent, out ZLZ_CharacterVFX vfx, out Renderer body, out Material source)
    {
        var model = new GameObject("Visual");
        model.transform.SetParent(parent.transform, false);
        var mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mesh.name = "Body";
        mesh.transform.SetParent(model.transform, false);
        mesh.GetComponent<Collider>().enabled = false;
        body = mesh.GetComponent<Renderer>();
        source = Own(new Material(Shader.Find("ZLZ/AnimeToon/Character")));
        body.sharedMaterial = source;
        vfx = model.AddComponent<ZLZ_CharacterVFX>();
        typeof(ZLZ_DitherFX).GetField("_enabled", Hidden).SetValue(vfx.Dither, true);
        return model;
    }
    AllyContext Actor(bool nested, out CharacterVisibilityController visibility, out ZLZ_CharacterVFX vfx, out Renderer body)
    {
        var root = Root("Fade actor");
        var actor = root.AddComponent<AllyContext>();
        GameObject peer = root;
        if (nested)
        {
            peer = new GameObject("Presentation");
            peer.transform.SetParent(root.transform, false);
        }
        var model = Model(peer, out vfx, out body, out _);
        visibility = peer.AddComponent<CharacterVisibilityController>();
        visibility.BindVisual(model);
        actor.ResolveReferences();
        Assert.That(actor.Visibility, Is.SameAs(visibility));
        root.SetActive(true);
        return actor;
    }
    static float Occlusion(Renderer renderer) => renderer.sharedMaterial.GetFloat("_DitherOcclusionAlpha");
    static float Manual(Renderer renderer) => renderer.sharedMaterial.GetFloat("_DitherAlpha");
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Hidden).SetValue(target, value);
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Hidden).Invoke(target, args);

    public void Cleanup()
    {
        // VFX owns runtime material instances; retain their handles before destroying the fixture.
        var instances = new HashSet<Material>();
        foreach (var value in owned)
            if (value is GameObject root && root != null)
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        if (material != null && !owned.Contains(material)) instances.Add(material);
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
        foreach (var material in instances) if (material != null) Object.DestroyImmediate(material);
        owned.Clear();
    }

    public IEnumerator CameraFadeComposesWithTeleportAndOtherOwners(bool nested)
    {
        Actor(nested, out var visibility, out var vfx, out var body);
        yield return null;
        var first = new object(); var second = new object();
        visibility.ConcealForTeleport();
        vfx.WriteOcclusionAlpha(.25f);
        visibility.SetCameraOcclusion(first, .8f);
        visibility.SetCameraOcclusion(second, .6f);
        Assert.That(Occlusion(body), Is.EqualTo(.8f).Within(.001f));
        Assert.That(Manual(body), Is.EqualTo(1f));
        visibility.SetCameraOcclusion(first, 0f);
        Assert.That(Occlusion(body), Is.EqualTo(.6f).Within(.001f));
        vfx.WriteOcclusionAlpha(0f);
        Assert.That(Occlusion(body), Is.EqualTo(.6f).Within(.001f), "Legacy manager cannot clear the camera owner.");
        vfx.WriteOcclusionAlpha(.25f);
        visibility.SetCameraOcclusion(second, 0f);
        Assert.That(Occlusion(body), Is.EqualTo(.25f).Within(.001f));
        Assert.That(Manual(body), Is.EqualTo(1f), "Camera cleanup must not reveal a teleported actor.");
        visibility.RevealAfterTeleport();
        Assert.That(Manual(body), Is.Zero);
        Assert.That(Occlusion(body), Is.EqualTo(.25f).Within(.001f));
        vfx.WriteOcclusionAlpha(0f);
        Assert.That(Occlusion(body), Is.Zero);
        var block = new MaterialPropertyBlock(); body.GetPropertyBlock(block);
        Assert.IsTrue(block.isEmpty, "ZLZ camera fade must not replace the renderer's lighting property block.");
    }

    public IEnumerator ModelReplacementAndWeaponRefreshRetainOnlyCurrentModelFade()
    {
        var actor = Actor(true, out var visibility, out var oldVfx, out var oldBody);
        yield return null;
        visibility.SetCameraOcclusion(this, .75f);
        var newRoot = Root("Replacement visual holder");
        var model = Model(newRoot, out var newVfx, out var newBody, out var source);
        newRoot.SetActive(true);
        visibility.BindVisual(model);
        Assert.That(Occlusion(oldBody), Is.Zero);
        Assert.That(Occlusion(newBody), Is.EqualTo(.75f).Within(.001f));
        var weapon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        weapon.transform.SetParent(model.transform, false);
        weapon.GetComponent<Collider>().enabled = false;
        var weaponRenderer = weapon.GetComponent<Renderer>(); weaponRenderer.sharedMaterial = source;
        visibility.RefreshVisualRenderers();
        Assert.That(Occlusion(weaponRenderer), Is.EqualTo(.75f).Within(.001f));
        Assert.That(source.GetFloat("_DitherOcclusionAlpha"), Is.Zero, "Shared material must remain unchanged.");
        visibility.SetCameraOcclusion(this, 0f);
        Assert.That(Occlusion(newBody), Is.Zero);
        Assert.That(Occlusion(weaponRenderer), Is.Zero);
    }

    public IEnumerator DisabledDitherAndPooledActorsCannotKeepAStaleCameraFade()
    {
        var actor = Actor(false, out var visibility, out var vfx, out var body);
        yield return null;
        visibility.ConcealForTeleport();
        visibility.SetCameraOcclusion(this, 1f);
        typeof(ZLZ_DitherFX).GetField("_enabled", Hidden).SetValue(vfx.Dither, false);
        yield return null;
        Assert.That(Occlusion(body), Is.Zero);
        typeof(ZLZ_DitherFX).GetField("_enabled", Hidden).SetValue(vfx.Dither, true);
        yield return null;
        Assert.That(Occlusion(body), Is.EqualTo(1f));
        actor.gameObject.SetActive(false);
        Assert.That(Occlusion(body), Is.Zero);
        actor.gameObject.SetActive(true);
        yield return null;
        yield return null;
        Assert.That(Occlusion(body), Is.Zero, "A pooled life needs a new camera request.");
        Assert.That(Manual(body), Is.EqualTo(1f), "Existing gameplay concealment is separate.");
    }

    public IEnumerator FollowCameraPassesEnemyButStopsAtWall()
    {
        var player = Root("Orbit pivot").transform;
        var rig = Root("Orbit rig");
        var controller = rig.AddComponent<GameplayCameraController>();
        var shot = Root("Orbit camera");
        var vcam = shot.AddComponent<CinemachineCamera>();
        var follow = shot.AddComponent<CinemachineThirdPersonFollow>();
        var aim = shot.AddComponent<CinemachineThirdPersonAim>();
        vcam.Follow = player;
        Set(controller, "profile", ThirdPersonCharacterProfile.CreateDefault());
        Set(controller, "thirdPersonFollow", follow);
        Set(controller, "thirdPersonAim", aim);
        Set(controller, "virtualCamera", vcam);
        Call(controller, "TickCameraProperties");
        shot.SetActive(true);
        yield return null;

        player.rotation = Quaternion.Euler(0f, 180f, 0f);
        vcam.InternalUpdateCameraState(Vector3.up, -1f);
        var clearPosition = vcam.State.RawPosition;
        Assert.That(clearPosition.z - player.position.z, Is.GreaterThan(3f));
        var blocker = Root("Collider on the orbit path");
        blocker.transform.position = (player.position + clearPosition) * .5f;
        blocker.AddComponent<BoxCollider>().size = new Vector3(2f, 2f, .25f);
        blocker.SetActive(true);

        foreach (string layer in new[] { "Enemy", "EnemyHitbox", "Ally" })
        {
            blocker.layer = LayerMask.NameToLayer(layer);
            Physics.SyncTransforms();
            vcam.InternalUpdateCameraState(Vector3.up, -1f);
            Assert.That(Vector3.Distance(vcam.State.RawPosition, clearPosition), Is.LessThan(.01f), layer);
            Assert.That(aim.AimCollisionFilter.value & (1 << blocker.layer), Is.Not.Zero, layer);
        }

        blocker.layer = LayerMask.NameToLayer("Default");
        Physics.SyncTransforms();
        vcam.InternalUpdateCameraState(Vector3.up, -1f);
        Assert.That(follow.CurrentObstacle, Is.SameAs(blocker.GetComponent<BoxCollider>()));
        Assert.That(vcam.State.RawPosition.z, Is.LessThan(blocker.transform.position.z));
    }

    public IEnumerator CameraPipelineFadesBystandersAndProtectsParryParticipants()
    {
        var bystander = Actor(true, out var visibility, out var vfx, out var body);
        var helper = Actor(false, out var helperVisibility, out var helperVfx, out var helperBody);
        yield return null;
        var playerRoot = Root("Camera Player"); var player = playerRoot.AddComponent<PlayerContext>();
        playerRoot.transform.position = origin + Vector3.forward * 4;
        var cameraRoot = Root("Camera fade pipeline");
        var output = cameraRoot.AddComponent<Camera>();
        var camera = cameraRoot.AddComponent<GameplayCameraController>();
        Set(camera, "parryShotOwner", this); Set(camera, "parryShotActor", player.transform);
        Set(camera, "cooperativeShotAlly", helper.transform);
        var fader = cameraRoot.AddComponent<ThirdPersonOcclusionFader>();
        cameraRoot.SetActive(true); // Register the fixture output through the production Awake path.
        Set(fader, "gameplayCamera", output);
        Set(fader, "playerContext", player); Set(fader, "companionLayerMask", 1 << 30);
        Set(fader, "fadeSpeed", 10000f);
        Call(fader, "AddFadeActor", bystander); Call(fader, "AddFadeActor", helper);
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.EqualTo(1f), "A hat at the lens fades without a solid collider or aim.");
        Assert.That(Occlusion(helperBody), Is.Zero, "The defender remains visible.");
        vfx.WriteOcclusionAlpha(.3f);
        Call(fader, "ReleaseAllFades");
        Assert.That(Occlusion(body), Is.EqualTo(.3f).Within(.001f));
        vfx.WriteOcclusionAlpha(0f);
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        bystander.transform.position += Vector3.right * 10;
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.Zero, "Leaving the lens restores the model.");
        bystander.transform.position -= Vector3.right * 10;
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.EqualTo(1f));
        Call(fader, "OnDisable");
        Assert.That(Occlusion(body), Is.Zero, "Disabling the camera releases its owner.");
    }

    public IEnumerator CloseAllyStaysVisibleThroughGuardRecovery(bool nested)
    {
        var actor = Actor(nested, out var visibility, out var vfx, out var body);
        var guard = actor.gameObject.AddComponent<DefensiveParryController>();
        actor.DefensiveParry = guard;
        // Solid geometry at the player-facing end of the camera corridor reproduces
        // the near-player overlap even after the parry camera owner has released.
        body.GetComponent<Collider>().enabled = true;
        body.gameObject.layer = 30;
        body.transform.localPosition = Vector3.up;
        var bystander = Actor(false, out _, out _, out var bystanderBody);
        bystanderBody.GetComponent<Collider>().enabled = true;
        bystanderBody.gameObject.layer = 30;
        bystanderBody.transform.localPosition = Vector3.up;
        yield return null;
        var playerRoot = Root("Close guard player"); var player = playerRoot.AddComponent<PlayerContext>();
        playerRoot.transform.position = origin + Vector3.forward * .3f;
        var cameraRoot = Root("Close guard camera");
        cameraRoot.transform.position = origin + new Vector3(0, 1, -4);
        var output = cameraRoot.AddComponent<Camera>();
        var camera = cameraRoot.AddComponent<GameplayCameraController>();
        var fader = cameraRoot.AddComponent<ThirdPersonOcclusionFader>();
        cameraRoot.SetActive(true); // Register the fixture output through the production Awake path.
        Set(fader, "gameplayCamera", output);
        Set(fader, "playerContext", player); Set(fader, "companionLayerMask", 1 << 30);
        Set(fader, "fadeSpeed", 10000f);
        Call(fader, "AddFadeActor", actor); Call(fader, "AddFadeActor", bystander);
        Physics.SyncTransforms();
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.EqualTo(1f), "Close idle ally starts fully occluded.");

        visibility.ConcealForTeleport();
        Set(guard, "active", true);
        Set(fader, "fadeSpeed", .01f);
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.Zero, "Guard acceptance clears old camera fade immediately, even without a camera shot.");
        Assert.That(Manual(body), Is.EqualTo(1f), "The guard's warp fade remains owned by visibility.");
        visibility.RevealAfterTeleport();

        Set(camera, "parryShotOwner", this); Set(camera, "parryShotActor", actor.transform);
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.Zero);
        camera.EndDefensiveParryShot(this, false);
        Assert.IsFalse(camera.IsDefensiveParryParticipant(actor));
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.Zero, "Impact/Exit stays visible after camera ownership ends.");
        Assert.That(Occlusion(bystanderBody), Is.EqualTo(1f), "Unrelated overlapping allies still fade.");

        Set(guard, "active", false);
        Set(fader, "fadeSpeed", 10000f);
        Call(fader, "ResolveDesiredFades"); Call(fader, "ApplyFades");
        Assert.That(Occlusion(body), Is.EqualTo(1f), "Ordinary occlusion resumes once guard execution finishes.");
        Call(fader, "ReleaseAllFades");
    }

    public IEnumerator ReplacedVisibilityBindingReleasesThePreviousController()
    {
        var actor = Actor(false, out var oldVisibility, out var oldVfx, out var oldBody);
        var replacement = Actor(true, out var newVisibility, out var newVfx, out var newBody);
        yield return null;
        var root = Root("Camera binding test");
        var fader = root.AddComponent<ThirdPersonOcclusionFader>();
        Call(fader, "ApplyDithering", actor, .8f);
        Assert.That(Occlusion(oldBody), Is.EqualTo(.8f).Within(.001f));
        actor.Visibility = newVisibility;
        Call(fader, "ApplyDithering", actor, .5f);
        Assert.That(Occlusion(oldBody), Is.Zero);
        Assert.That(Occlusion(newBody), Is.EqualTo(.5f).Within(.001f));
        Call(fader, "ReleaseAllFades");
        Assert.That(Occlusion(newBody), Is.Zero);
        Object.DestroyImmediate(newVisibility);
        Call(fader, "ApplyDithering", actor, .5f);
        Call(fader, "ReleaseAllFades");
        actor.Visibility = oldVisibility;
    }
}
#endif
