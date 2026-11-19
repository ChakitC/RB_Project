using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class GameplayCameraDirectorTests
{
    const string HolderPath = "Assets/Prefab/System/CameraHolder.prefab";
    const string IntroPath = "Assets/Prefab/MAP/ProtoTypeMap/StageIntro/StageIntroRig.prefab";

    [Test]
    public void EveryTransitionMatchesGameplayPolicy()
    {
        foreach (GameplayCameraShot active in Enum.GetValues(typeof(GameplayCameraShot)))
        foreach (GameplayCameraShot incoming in Enum.GetValues(typeof(GameplayCameraShot)))
        {
            bool expected = incoming != GameplayCameraShot.Gameplay &&
                (active == GameplayCameraShot.Gameplay || active == GameplayCameraShot.Parry ||
                active == GameplayCameraShot.FollowUp && incoming != GameplayCameraShot.Parry);
            Assert.That(GameplayCameraDirector.CanInterrupt(active, incoming), Is.EqualTo(expected),
                $"{active} -> {incoming}");
        }
    }

    [Test]
    public void LateAndDuplicateReleaseCannotEndSuccessor()
    {
        object actor = new object();
        Assert.That(GameplayCameraDirector.TryBeginShot(actor, GameplayCameraShot.Parry, out var parry));
        CameraShotHandle last = parry;
        try
        {
            Assert.That(GameplayCameraDirector.TryBeginShot(actor, GameplayCameraShot.FollowUp, out var follow));
            last = follow;
            GameplayCameraDirector.Release(parry);
            Assert.That(GameplayCameraDirector.IsCurrent(follow));
            Assert.That(GameplayCameraDirector.TryBeginShot(actor, GameplayCameraShot.FollowUp, out var repeat));
            last = repeat;
            GameplayCameraDirector.Release(follow, CameraShotEnd.Immediate);
            Assert.That(GameplayCameraDirector.IsCurrent(repeat));
            GameplayCameraDirector.Release(repeat);
            GameplayCameraDirector.Release(repeat);
            Assert.That(GameplayCameraDirector.CurrentKind, Is.EqualTo(GameplayCameraShot.Gameplay));
        }
        finally { GameplayCameraDirector.Release(last, CameraShotEnd.Immediate); }
    }

    public static IEnumerator MeleeLockAcrossCameraHandoff()
    {
        var holder = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HolderPath));
        var playerRoot = new GameObject("Targeting player");
        var targetRoot = new GameObject("Locked target");
        var combo = ScriptableObject.CreateInstance<SkillDefinition>();
        CameraShotHandle shot = null;
        try
        {
            var player = playerRoot.AddComponent<PlayerContext>();
            targetRoot.AddComponent<HealthSystem>();
            var enemy = targetRoot.AddComponent<EnemyContext>();
            player.ResolveReferences();
            enemy.ResolveReferences();
            targetRoot.transform.position = playerRoot.transform.position + Vector3.forward * 4f;
            yield return null;
            var rig = holder.GetComponent<GameplayCameraController>();
            typeof(GameplayCameraController).GetMethod("BindPlayer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rig, new object[] { player });
            var parry = GameplayCameraDirector.BeginParry(player, player, player.transform, null);
            Assert.That(parry, Is.Not.Null);
            var focus = GameplayCameraDirector.BeginFollowUp(player, player.transform, enemy.transform,
                new PartyFollowUpPresentationProfile { cameraHoldSeconds = .1f, cameraBlendOutSeconds = .1f });
            Assert.That(focus, Is.Not.Null);
            GameplayCameraDirector.Release(parry, CameraShotEnd.Immediate);
            Assert.That(GameplayCameraDirector.IsCurrent(focus));
            yield return null;
            GameplayCameraDirector.Release(focus, CameraShotEnd.HoldAndBlend);
            Assert.That(GameplayCameraDirector.BeginParry(player, player, player.transform, null), Is.Null);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (GameplayCameraDirector.IsCurrent(focus) && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(GameplayCameraDirector.CurrentKind, Is.EqualTo(GameplayCameraShot.Gameplay));
            var selector = player.Targeting;
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var session = typeof(MeleeController).GetField("_session", hidden).GetValue(player.MeleeController);
            var activeCombo = session.GetType().GetField("_combo", hidden);
            typeof(PlayerTargetingController).GetMethod("CommitTarget", hidden).Invoke(selector, new object[] { enemy });
            Assert.That(selector.CurrentTarget, Is.SameAs(enemy));
            activeCombo.SetValue(session, combo);
            try
            {
                Assert.That(GameplayCameraDirector.TryBeginShot(selector, GameplayCameraShot.Npc, out shot));
                // The committed melee handle survives output updates while commands are suppressed.
                typeof(PlayerTargetingController).GetMethod("TickSelection", hidden)
                    .Invoke(selector, new object[] { GameplayCameraDirector.OutputCamera });
                Assert.That(selector.CurrentTarget, Is.Null);
                GameplayCameraDirector.Release(shot);
                Assert.That(selector.CurrentTarget, Is.SameAs(enemy));
            }
            finally { activeCombo.SetValue(session, null); }
        }
        finally
        {
            GameplayCameraDirector.Release(shot);
            Object.DestroyImmediate(targetRoot);
            Object.DestroyImmediate(playerRoot);
            Object.DestroyImmediate(holder);
            Object.DestroyImmediate(combo);
        }
    }

    public static IEnumerator PresentationHandoffs()
    {
        var bootstrap = new GameObject("Other MainCamera", typeof(Camera), typeof(CinemachineBrain));
        bootstrap.tag = "MainCamera";
        var otherCamera = bootstrap.GetComponent<Camera>();
        int otherMask = otherCamera.cullingMask;
        var holder = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HolderPath));
        var rig = holder.GetComponent<GameplayCameraController>();
        var output = rig.GameplayCamera;
        var brain = output.GetComponent<CinemachineBrain>();
        var intro = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(IntroPath)).GetComponent<StageIntroRig>();
        var npc = new GameObject("Test station").AddComponent<NpcPresentationTarget>();
        var shop = new GameObject("Shop", typeof(RectTransform));
        var hudObject = new GameObject("Test HUD", typeof(Canvas));
        var hud = hudObject.GetComponent<Canvas>();
        var manager = hudObject.AddComponent<UIManager>();
        var managerFields = new SerializedObject(manager);
        managerFields.FindProperty("playerHudRoot").objectReferenceValue = hudObject;
        managerFields.ApplyModifiedPropertiesWithoutUndo();
        var actor = new GameObject("Skill presenter");
        var presenter = actor.AddComponent<CutsceneSkillPresenter>();
        var aim = actor.AddComponent<ThirdPersonAimController>();
        var billboard = new GameObject("Facing output").AddComponent<Billboard>();
        var overlay = holder.GetComponentInChildren<WorldUICameraSync>(true);
        bootstrap.transform.SetPositionAndRotation(new Vector3(80f, 10f, -10f), Quaternion.Euler(0f, 95f, 0f));
        var scene = SceneManager.CreateScene("Camera director presenter lifecycle");
        SceneManager.MoveGameObjectToScene(actor, scene);
        bool shown = false;
        int callbacks = 0;
        int reportedFrame = -1;
        bool duplicate = false, wrongCamera = false;
        void Observe(Camera camera)
        {
            duplicate |= reportedFrame == Time.frameCount;
            wrongCamera |= camera != output;
            reportedFrame = Time.frameCount;
        }
        GameplayCameraDirector.OutputUpdated += Observe;
        try
        {
            yield return null;
            float yaw = rig.PlanarYaw;
            int mask = output.cullingMask;
            var pose = holder.transform.position;
            Assert.That(GameplayCameraDirector.OutputCamera, Is.SameAs(output));
            Assert.That(intro.TryPlay(new PartyRuntime(actor), () => callbacks++));
            Assert.That(intro.IntroCamera.gameObject.activeSelf);
            Assert.That(hud.enabled, Is.False);
            Assert.That(NpcPresentationController.TryOpen(npc, shop, () => shown = true, () => shown = false), Is.False);
            Assert.That(NpcPresentationController.IsActive || shown, Is.False);
            intro.enabled = false;
            Assert.That(callbacks, Is.EqualTo(1));
            Assert.That(hud.enabled);
            Assert.That(intro.IntroCamera.gameObject.activeSelf, Is.False);

            // The shop can open during cinematic cooldown. It keeps its lease through both fades.
            Assert.That(NpcPresentationController.TryOpen(npc, shop, () => shown = true, () => shown = false));
            yield return new WaitForSecondsRealtime(.85f);
            Assert.That(shown);
            Assert.That(output.fieldOfView, Is.EqualTo(npc.FieldOfView).Within(1f));
            Assert.That(aim.TryGetAimSample(out _));
            Assert.That(Vector3.Distance(aim.CameraRayOrigin, output.transform.position), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(output.transform.rotation, billboard.transform.rotation), Is.LessThan(.05f));
            Assert.That(overlay.GetComponent<Camera>().projectionMatrix, Is.EqualTo(output.projectionMatrix));
            Assert.That(presenter.TryBeginChainIntro(new CutsceneDef(), 1), Is.False);
            Assert.That(NpcPresentationController.TryClose(shop));
            Assert.That(GameplayCameraDirector.CurrentKind, Is.EqualTo(GameplayCameraShot.Npc));
            yield return new WaitForSecondsRealtime(.85f);
            Assert.That(shown || NpcPresentationController.IsActive, Is.False);
            Assert.That(GameplayCameraDirector.GameplayInputEnabled);

            Assert.That(presenter.TryBeginChainIntro(new CutsceneDef(), 2));
            Assert.That(brain.enabled || rig.enabled, Is.False);
            Assert.That(GameplayCameraDirector.OutputCamera, Is.SameAs(output));
            presenter.EndChainIntro(1);
            Assert.That(GameplayCameraDirector.IsCinematicPlaying);
            presenter.EndChainIntro(2);
            Assert.That(rig.enabled && brain.enabled);
            Assert.That(presenter.TryBeginChainIntro(new CutsceneDef(), 3), Is.False);
            yield return new WaitForSecondsRealtime(.45f);

            // Exercise the branch after the skip action reports a completed hold.
            intro.enabled = true;
            Assert.That(intro.TryPlay(new PartyRuntime(actor), () => callbacks++));
            var skip = typeof(StageIntroRig).GetField("skipInput", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(intro);
            skip.GetType().GetProperty("Completed").SetValue(skip, true);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (intro.IsPlaying && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(callbacks, Is.EqualTo(2));
            Assert.That(intro.IntroCamera.gameObject.activeSelf, Is.False);
            yield return new WaitForSecondsRealtime(.45f);
            // Enter the same Skill branch as a timeline start marker. Deliver the actual
            // cast-cancel payload so this exercises EndStage rather than the chain end API.
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var begin = typeof(CutsceneSkillPresenter).GetMethod("BeginStage", hidden);
            var source = Enum.Parse(begin.GetParameters()[2].ParameterType, "Skill");
            Assert.That((bool)begin.Invoke(presenter, new object[] { new CutsceneDef(), 3, source }));
            var cast = new ActiveSkillCastInfo(3, null, null, null, null, 0, false, true, "Camera test");
            typeof(CutsceneSkillPresenter).GetMethod("HandleCastCancelled", hidden)
                .Invoke(presenter, new object[] { cast, SkillCastCancelReason.AnimationInterrupted });
            Assert.That(rig.enabled && brain.enabled && hud.enabled);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(presenter.TryBeginChainIntro(new CutsceneDef(), 4));
            yield return SceneManager.UnloadSceneAsync(scene);
            Assert.That(rig.enabled && brain.enabled);
            Assert.That(GameplayCameraDirector.GameplayInputEnabled);
            Assert.That(rig.PlanarYaw, Is.EqualTo(yaw));
            Assert.That(holder.transform.position, Is.EqualTo(pose));
            Assert.That(output.cullingMask, Is.EqualTo(mask));
            Assert.That(otherCamera.cullingMask, Is.EqualTo(otherMask));
            Assert.That(reportedFrame, Is.GreaterThanOrEqualTo(0));
            Assert.That(wrongCamera || duplicate, Is.False);
        }
        finally
        {
            GameplayCameraDirector.OutputUpdated -= Observe;
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            var station = Object.FindAnyObjectByType<NpcPresentationController>();
            if (station != null) Object.DestroyImmediate(station.gameObject);
            Object.DestroyImmediate(npc.gameObject);
            Object.DestroyImmediate(shop);
            Object.DestroyImmediate(hudObject);
            Object.DestroyImmediate(billboard.gameObject);
            Object.DestroyImmediate(intro.gameObject);
            Object.DestroyImmediate(holder);
            Object.DestroyImmediate(bootstrap);
        }
    }
}
