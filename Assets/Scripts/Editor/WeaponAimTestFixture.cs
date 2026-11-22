#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class WeaponAimTestFixture
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> owned = new();
    T Own<T>(T obj) where T : Object { owned.Add(obj); return obj; }
    public void Cleanup()
    {
        for (int i = owned.Count - 1; i >= 0; i--) if (owned[i]) Object.DestroyImmediate(owned[i]);
        owned.Clear();
    }

    public void CloseAndElevatedTargetsConverge()
    {
        Vector3 muzzle = new(-0.5f, 1f, 0.7f);
        foreach (Vector3 point in new[] { new Vector3(0, 1, .8f), new Vector3(0, 15, 20), new Vector3(0, -10, 30) })
        {
            var sample = new WeaponAimSample(point, point.normalized);
            Assert.That(WeaponAimResolver.TryResolveDirection(muzzle, sample, 0, out var direction), Is.True);
            Assert.That(Vector3.Angle(direction, point - muzzle), Is.LessThan(.02f));
        }
        var reverse = new WeaponAimSample(muzzle - Vector3.forward, Vector3.forward);
        Assert.That(WeaponAimResolver.TryResolveDirection(muzzle, reverse, 0, out var forward), Is.True);
        Assert.That(Vector3.Dot(forward, Vector3.forward), Is.GreaterThan(.99f));
        Assert.That(WeaponAimResolver.TryResolveDirection(muzzle, default, 0, out _), Is.False);
        Assert.That(WeaponAimResolver.TryResolveDirection(new Vector3(float.NaN, 0, 0), reverse, 0, out _), Is.False);
    }

    public void PlayerAndAISourcesUseSameSpread()
    {
        var actor = Own(new GameObject("Aim sources"));
        var enemy = actor.AddComponent<EnemyContext>();
        var ai = actor.AddComponent<AIAimTargetDriver>();
        var playerObject = Own(new GameObject("Camera source"));
        var player = playerObject.AddComponent<ThirdPersonAimController>();
        Vector3 point = new(2, 3, 20);
        ai.SetOverridePoint(point);
        Assert.That(ai.TryGetAimSample(out var sample), Is.True);
        typeof(ThirdPersonAimController).GetProperty("AimPoint").SetValue(player, point);
        typeof(ThirdPersonAimController).GetProperty("CameraRayDirection").SetValue(player, sample.ReferenceDirection);
        var muzzle = Own(new GameObject("Muzzle")).transform;
        muzzle.position = new(-.5f, 1, .5f);
        var saved = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(123);
            Vector3 playerDirection = player.ResolveShotDirection(muzzle, 4);
            UnityEngine.Random.InitState(123);
            Assert.That(WeaponAimResolver.TryResolveDirection(muzzle.position, sample, 4, out var aiDirection), Is.True);
            Assert.That(Vector3.Distance(playerDirection, aiDirection), Is.LessThan(.00001f));
            Assert.That(Vector3.Angle(aiDirection, point - muzzle.position), Is.GreaterThan(.001f));
        }
        finally { UnityEngine.Random.state = saved; }
    }

    public void AIRejectsMissingTargetAndOldLifetime()
    {
        var actor = Own(new GameObject("AI owner"));
        actor.AddComponent<EnemyContext>();
        var source = actor.AddComponent<AIAimTargetDriver>();
        Assert.That(source.TryGetAimSample(out _), Is.False);
        source.SetOverridePoint(new Vector3(0, 4, 10));
        Assert.That(source.TryGetAimSample(out _), Is.True);
        source.ClearOverride();
        Assert.That(source.TryGetAimSample(out _), Is.False);
        var target = Own(new GameObject("Target"));
        var ctx = target.AddComponent<EnemyContext>();
        target.transform.position = Vector3.forward * 10;
        source.SetOverrideTarget(target.transform);
        Assert.That(source.TryGetAimSample(out _), Is.True);
        typeof(CharacteContext).GetField("_lifeGeneration", Hidden).SetValue(ctx, ctx.LifeGeneration + 1);
        Assert.That(source.TryGetAimSample(out _), Is.False);
    }

    public void AuthoringBindingsAreComplete()
    {
        Assert.That(WeaponMuzzleAuthoringValidator.Validate(false), Is.Empty);
        var issues = WeaponMuzzleAuthoringValidator.Validate(true);
        Assert.That(issues.Count, Is.EqualTo(4));
        Assert.That(issues.All(i => i.Contains("WeaponPrefab is missing")), Is.True);
    }

    public void ExistingHurtboxAndCoverRegressions()
    {
        // Test Runner already owns a temporary scene; use the self-cleaning cases directly.
        var check = typeof(ThirdPersonAimRegressionChecks).GetMethod("CheckColliderLayout", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (bool nested in new[] { false, true })
            Assert.That((int)check.Invoke(null, new object[] { nested }), Is.EqualTo(7));
    }

    public void SpreadUsesMovementStabilityAndBloom()
    {
        var root = Own(new GameObject("Spread owner"));
        root.SetActive(false);
        var owner = root.AddComponent<EnemyContext>();
        var weapon = root.AddComponent<WeaponSystem>();
        weapon.ctx = owner; owner.WeaponSystem = weapon;
        WeaponAimTestSource.Bind(weapon, root.transform);
        var source = (WeaponAimTestSource)owner.WeaponAim;
        var gun = Own(ScriptableObject.CreateInstance<GunConfig>());
        gun.hipSpreadDegrees = 2; gun.aimSpreadDegrees = .5f; gun.moveSpreadPenaltyDegrees = 1;
        typeof(WeaponSystem).GetField("currentWeapon", Hidden).SetValue(weapon, gun);
        source.Movement = 1;
        typeof(WeaponSystem).GetField("spreadBloom", Hidden).SetValue(weapon, 2f);
        weapon.stability = 50;
        Assert.That(weapon.CurrentSpreadDegrees, Is.EqualTo(2.5f).Within(.001));
        weapon.stability = 100;
        Assert.That(weapon.CurrentSpreadDegrees, Is.Zero);
    }

    public IEnumerator PlayerSwitchAndPool() => ProductionSwitchAndPool("Assets/Prefab/Player/Player.prefab", true);
    public IEnumerator AllySwitchAndPool() => ProductionSwitchAndPool("Assets/Prefab/Player/Ally_Stryker.prefab", false);
    public IEnumerator EnemySwitchAndPool() => ProductionSwitchAndPool("Assets/Prefab/GameEnemy/Enemy_Base.prefab", false);
    public IEnumerator TurretSwitchAndPool() => ProductionSwitchAndPool("Assets/Prefab/Player/MinigunTerret_Summon.prefab", false);

    public IEnumerator PlayerAimIK() => AimIKMatrix(true);
    public IEnumerator AllyAimIK() => AimIKMatrix(false);

    public IEnumerator RomaReviewResumesPoseAfterReload()
    {
        var root = Own(new GameObject("Roma reload review"));
        var review = root.AddComponent<WeaponAimReview>();
        var character = AssetDatabase.LoadAssetAtPath<CharacterStats>(
            "Assets/Scripts/CharacterStats/Asosiation/ChaDef.Roma.asset");
        review.loadouts = new[] { new WeaponAimReview.Loadout
        {
            character = character,
            weapon = AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/Scripts/WeponStats/Smg_Roma/SMG_RB01.asset")
        } };
        review.target = Own(new GameObject("Reload review target")).transform;
        review.target.position = new Vector3(0f, 1.4f, 8f);
        typeof(WeaponAimReview).GetField("cycle", Hidden).SetValue(review, false);
        yield return null;
        var brain = root.GetComponentInChildren<CharacterAnimBrain>();
        var upper = brain.GetComponent<Animancer.AnimancerComponent>().Layers[1];
        foreach (int pose in new[] { 0, 1, 2 })
        {
            review.SetPose(pose);
            float speed = brain.MoveSpeed01;
            Vector2 direction = brain.MoveDirLocal;
            bool sliding = brain.IsSliding;
            review.SetPose(3);
            Assert.That(brain.DesiredFireHold, Is.False);
            Assert.That(brain.MoveSpeed01, Is.EqualTo(speed));
            Assert.That(brain.IsSliding, Is.EqualTo(sliding));
            yield return new WaitForSeconds(.6f);
            Assert.That(brain.DesiredFireHold, Is.False, "The reload must finish before fire resumes.");
            yield return new WaitForSeconds(2.5f);
            Assert.That(brain.DesiredFireHold, Is.True);
            Assert.That(brain.MoveSpeed01, Is.EqualTo(speed));
            Assert.That(brain.MoveDirLocal, Is.EqualTo(direction));
            Assert.That(brain.IsSliding, Is.EqualTo(sliding));
            Assert.That(upper.CurrentState?.Clip, Is.SameAs(character.animProfile.shootHoldLoop.Clip));
            Assert.That(upper.Weight, Is.EqualTo(1f).Within(.01f));
        }
    }

    IEnumerator AimIKMatrix(bool player)
    {
        string actorPath = player ? "Assets/Prefab/Player/Player.prefab" : "Assets/Prefab/Player/Ally_Stryker.prefab";
        var cameraObject = Own(new GameObject("Aim matrix camera"));
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        var guns = new[] { "WeponStats/Smg_Roma/SMG_RB01", "ScriptableObject/Weapon/AR/SMG_RB02",
            "ScriptableObject/Weapon/HMG/HMG.RB.01" };
        var characters = new[] { "Roma", "Aires", "Feno" };
        for (int index = 0; index < characters.Length; index++)
        {
            var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>(
                $"Assets/Scripts/CharacterStats/Asosiation/ChaDef.{characters[index]}.asset");
            var parent = Own(new GameObject("Aim matrix actor"));
            parent.SetActive(false);
            var actor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(actorPath), parent.transform);
            var ctx = actor.GetComponent<CharacteContext>();
            actor.GetComponentInChildren<CharacterContextPartyLoader>(true).ConfigureRuntimeDefinitionOverride(stats);
            foreach (var agent in actor.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
            foreach (var component in actor.GetComponentsInChildren<MonoBehaviour>(true))
                if (component is UnityEngine.InputSystem.PlayerInput || component is CharacterVerticalMotor ||
                    component is AgentMoveDriver || component.GetType().Name == "BehaviorTree") component.enabled = false;
            parent.SetActive(true);
            yield return null;
            yield return null;
            ctx.ResolveReferences();
            ctx.WeaponSystem.Equip(AssetDatabase.LoadAssetAtPath<GunConfig>("Assets/Scripts/" + guns[index] + ".asset"), null);
            var brain = ctx.AnimBrain;
            // Drive the normal Brain commands and the real actor's aim source at a deterministic graph rate.
            ctx.AnimDriver.enabled = false;
            Vector3 point = ctx.transform.TransformPoint(new Vector3(.7f, 1.7f, 12f));
            camera.transform.position = ctx.transform.TransformPoint(new Vector3(0, 1.6f, -3f));
            camera.transform.LookAt(point);
            if (!player) ((AIAimTargetDriver)ctx.WeaponAim).SetOverridePoint(point);
            var visual = ctx.Visual;
            var graph = visual.animancer.Graph;
            var aimMap = brain.BoundAnimator.GetComponent<ThirdPersonAimBoneMap>();
            var romaUpperArm = characters[index] == "Roma"
                ? aimMap.primaryChain[aimMap.primaryChain.Length - 1].transform : null;
            GameObject firingSource = null;
            Transform sourceMount = null, sourceLeftHand = null, modelLeftHand = null;
            var firingClip = stats.animProfile.shootHoldLoop.Clip;
            if (characters[index] == "Feno")
            {
                firingSource = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GetAssetPath(firingClip))));
                firingSource.SetActive(false);
                var sourceBones = firingSource.GetComponentsInChildren<Transform>(true);
                sourceMount = sourceBones.Single(t => t.name == "Weapon.R");
                sourceLeftHand = sourceBones.Single(t => t.name == "hand.l");
                modelLeftHand = aimMap.transform.Find(AnimationUtility.CalculateTransformPath(sourceLeftHand, firingSource.transform));
                Assert.That(aimMap.rightFiringHand && modelLeftHand, Is.True);
            }
            var apply = typeof(ThirdPersonAimRigController).GetMethod("LateUpdate", Hidden);
            foreach (int hz in new[] { 30, 60 })
            {
                var tick = typeof(CharacterAnimBrain).GetMethod("Update", Hidden);
                brain.MoveSpeed01 = 1f;
                brain.MoveDirLocal = new Vector2(1, 1).normalized;
                brain.SetFireHoldContext(false, true);
                ctx.WeaponSystem.OnAim(true);
                int ammoBeforeAim = ctx.WeaponSystem.CurrentAmmo;
                for (int frame = 0; frame < hz; frame++)
                {
                    tick.Invoke(brain, null);
                    graph.Evaluate(1f / hz);
                    apply.Invoke(ctx.AimRig, null);
                }
                var upper = visual.animancer.Layers[1];
                Assert.That(upper.Weight, Is.GreaterThan(.99f), "ADS without a shot must raise the gun.");
                Assert.That(upper.CurrentState.Clip, Is.SameAs(firingClip));
                Assert.That(upper.CurrentState.NormalizedTime, Is.EqualTo(0f).Within(.001f));
                Assert.That(brain.DesiredFireHold, Is.False);
                Assert.That(ctx.WeaponSystem.CurrentAmmo, Is.EqualTo(ammoBeforeAim));
                if (firingSource)
                {
                    firingClip.SampleAnimation(firingSource, 0f);
                    Assert.That(Vector3.Distance(aimMap.rightMount.InverseTransformPoint(modelLeftHand.position),
                        sourceMount.InverseTransformPoint(sourceLeftHand.position)), Is.LessThan(.015f));
                    // A reticle just beyond a long barrel must converge without folding the torso back.
                    var muzzle = visual.RightMuzzle.FirePoint;
                    var pivot = aimMap.Chest.position;
                    Vector3 nearPoint = pivot + Quaternion.AngleAxis(25f, ctx.transform.up) *
                        (muzzle.position + muzzle.forward * .35f - pivot);
                    var grip = stats.animProfile.firingRecoil.Single(s => s.clip == firingClip).rightGrip[0];
                    typeof(ThirdPersonAimRigController).GetMethod("ApplyWeaponAim", Hidden).Invoke(ctx.AimRig,
                        new object[] { ctx.transform, nearPoint, 1f, Quaternion.identity, Quaternion.identity, grip, 1f });
                    Assert.That(Vector3.Angle(muzzle.forward, nearPoint - muzzle.position), Is.LessThan(2f));
                }
                ctx.WeaponSystem.OnAim(false);
                int releaseFrames = Mathf.CeilToInt(stats.animProfile.aimReleaseFade * hz);
                for (int frame = 0; frame < releaseFrames; frame++)
                {
                    tick.Invoke(brain, null);
                    graph.Evaluate(1f / hz);
                }
                Assert.That(upper.Weight, Is.LessThan(.01f), "Releasing ADS must return the arms to locomotion.");
                brain.SetFireHoldContext(true, true);
                for (int pose = 0; pose < 10; pose++)
                {
                    bool sliding = pose == 9;
                    if (sliding && !stats.animProfile.slide.IsValid) continue;
                    float angle = (pose - 1) * Mathf.PI / 4f;
                    brain.MoveDirLocal = pose == 0 ? Vector2.zero : new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                    brain.MoveSpeed01 = pose == 0 ? 0 : 1;
                    brain.IsSliding = sliding;
                    for (int frame = 0; frame < hz; frame++)
                    {
                        tick.Invoke(brain, null);
                        graph.Evaluate(1f / hz);
                        apply.Invoke(ctx.AimRig, null);
                    }
                    var state = visual.animancer.Layers[1].CurrentState;
                    Assert.That(state.Clip, Is.EqualTo(stats.animProfile.shootHoldLoop.Clip));
                    foreach (float phase in new[] { 0f, .25f, .5f, .75f })
                    {
                        state.NormalizedTime = phase;
                        graph.Evaluate(0);
                        var animatedArm = romaUpperArm ? romaUpperArm.localRotation : Quaternion.identity;
                        apply.Invoke(ctx.AimRig, null);
                        if (firingSource)
                        {
                            firingClip.SampleAnimation(firingSource, phase * firingClip.length);
                            Assert.That(Vector3.Distance(aimMap.rightFiringHand.InverseTransformPoint(aimMap.rightMount.position),
                                sourceMount.localPosition), Is.LessThan(.01f), "Trigger hand must hold the authored grip.");
                            Assert.That(Vector3.Distance(aimMap.rightMount.InverseTransformPoint(modelLeftHand.position),
                                sourceMount.InverseTransformPoint(sourceLeftHand.position)), Is.LessThan(.015f),
                                $"Support hand left the HMG: pose={pose} phase={phase} rate={hz}");
                        }
                        if (romaUpperArm && pose > 0 && !sliding)
                            Assert.That(Quaternion.Angle(animatedArm, romaUpperArm.localRotation), Is.LessThan(8f),
                                $"Roma walking fire distorted the right upper arm: pose={pose} phase={phase} rate={hz}");
                        Assert.That(ctx.WeaponAim.TryGetAimSample(out var sample), Is.True);
                        var map = brain.BoundAnimator.GetComponent<ThirdPersonAimBoneMap>();
                        Check(visual.RightMuzzle, map.rightMount, false);
                        if (stats.weaponHandMode == CharacterWeaponHandMode.BothHands)
                            Check(visual.LeftMuzzle, map.leftMount, true);
                        void Check(WeaponMuzzleBinding binding, Transform mount, bool left)
                        {
                            Assert.That(binding && binding.IsValid, Is.True);
                            var muzzle = binding.FirePoint;
                            var kick = stats.animProfile.SampleRecoil(state.Clip, phase, left);
                            var barrel = Quaternion.Inverse(mount.rotation) * muzzle.rotation;
                            Vector3 neutral = mount.rotation * Quaternion.Inverse(kick) * barrel * Vector3.forward;
                            float error = Vector3.Angle(neutral, sample.Point - muzzle.position);
                            Assert.That(error, Is.LessThanOrEqualTo(2f),
                                $"{characters[index]} player={player} pose={pose} phase={phase} rate={hz} left={left} angle={error}");
                        }
                    }
                }
                // Losing the aim source while the firing animation is still visible must release all solved bones.
                var source = ctx.WeaponAim;
                source.enabled = false;
                var barrel = visual.RightMuzzle.FirePoint;
                for (int frame = 0; frame < hz; frame++)
                {
                    graph.Evaluate(1f / hz);
                    var sampled = barrel.rotation;
                    if (firingSource && frame == hz - 1)
                    {
                        // The firing pose still owns the grip without a target. Only aim correction should be gone.
                        float phase = Mathf.Repeat(visual.animancer.Layers[1].CurrentState.NormalizedTime, 1f);
                        firingClip.SampleAnimation(firingSource, phase * firingClip.length);
                        sampled = aimMap.transform.rotation * Quaternion.Inverse(firingSource.transform.rotation) *
                            sourceMount.rotation * Quaternion.Inverse(aimMap.rightMount.rotation) * barrel.rotation;
                    }
                    apply.Invoke(ctx.AimRig, null);
                    if (frame == hz - 1)
                        Assert.That(Quaternion.Angle(sampled, barrel.rotation), Is.LessThan(firingSource ? 1f : .1f));
                }
                source.enabled = true;
                if (source is AIAimTargetDriver ai) ai.SetOverridePoint(point);
                brain.SetFireHoldContext(false, false);
                brain.NotifyShotFired();
                graph.Evaluate(1f / hz);
                brain.PlayReload(1f);
                graph.Evaluate(.6f);
                Assert.That(brain.GetWeaponAim(true, out _, out _), Is.LessThan(.01f));
                brain.StopReloadAction();
                brain.IsSliding = false;
                graph.Evaluate(.6f);
                if (stats.animProfile.commanParry.IsValid)
                {
                    Assert.That(brain.TryPlayCommanParry());
                    for (int frame = 0; frame < hz / 5; frame++) graph.Evaluate(1f / hz);
                    Assert.That(brain.GetWeaponAim(true, out _, out _), Is.LessThan(.01f));
                    graph.Evaluate(stats.animProfile.commanParry.Clip.length + 1f);
                    graph.Evaluate(.6f);
                }
            }
            if (stats.CharacterWeaponType == WeaponType.Hmg)
            {
                var original = ctx.WeaponSystem.CurrentWeapon;
                var turret = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Character/Feno/Porp/MinigunTerret 1.prefab");
                var turretProfile = AssetDatabase.LoadAssetAtPath<CharacterAnimProfileSO>(
                    "Assets/Data/Animation/Feno/MinigunTerret_AnimProfile.asset");
                brain.SetAnimProfileOverride(turretProfile);
                visual.ApplyFormOverride(turret);
                ctx.WeaponSystem.Equip(AssetDatabase.LoadAssetAtPath<GunConfig>(
                    "Assets/Scripts/ScriptableObject/Weapon/HMG/HMG.RB.MiniGunTerret.asset"), null);
                yield return null;
                Assert.That(brain.ActiveProfile, Is.SameAs(turretProfile));
                var integrated = ctx.WeaponSystem.FirePoint;
                Assert.That(integrated, Is.Not.Null);
                Assert.That(visual.RightMuzzle, Is.Null);
                Assert.That(integrated.IsChildOf(visual.ModelAnimator.transform));
                brain.ClearAnimProfileOverride();
                visual.RestoreDefaultForm();
                ctx.WeaponSystem.Equip(original, null);
                yield return null;
                Assert.That(brain.ActiveProfile, Is.SameAs(stats.animProfile));
                Assert.That(ctx.WeaponSystem.FirePoint, Is.SameAs(visual.RightMuzzle.FirePoint));
                Assert.That(ctx.WeaponSystem.FirePoint.IsChildOf(visual.ModelAnimator.transform));
            }
            parent.SetActive(false);
            Object.DestroyImmediate(parent);
        }
    }

    IEnumerator ProductionSwitchAndPool(string path, bool player)
    {
        Assert.That(Application.isPlaying, Is.True);
        var parent = Own(new GameObject("Weapon aim production fixture"));
        parent.SetActive(false);
        var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), parent.transform);
        var owner = root.GetComponent<CharacteContext>();
        var loader = root.GetComponentInChildren<CharacterContextPartyLoader>(true);
        if (loader != null)
            loader.ConfigureRuntimeDefinitionOverride(AssetDatabase.LoadAssetAtPath<CharacterStats>(
                "Assets/Scripts/CharacterStats/Asosiation/ChaDef.Roma.asset"));
        foreach (var agent in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            if (behaviour is UnityEngine.InputSystem.PlayerInput || behaviour is CharacterVerticalMotor ||
                behaviour.GetType().Name == "BehaviorTree" || behaviour is AgentMoveDriver) behaviour.enabled = false;
        Camera camera = null;
        if (player)
        {
            var cameraObject = Own(new GameObject("Weapon test camera")); cameraObject.tag = "MainCamera";
            camera = cameraObject.AddComponent<Camera>(); camera.transform.position = new Vector3(0, 2, -4);
        }
        parent.SetActive(true);
        yield return null;
        yield return null;
        owner.ResolveReferences();
        var weapon = owner.WeaponSystem;
        Assert.That(weapon, Is.Not.Null);
        var gunPaths = new[] {
            "Assets/Scripts/WeponStats/Smg_Roma/SMG_RB01.asset",
            "Assets/Scripts/ScriptableObject/Weapon/AR/SMG_RB02.asset",
            "Assets/Scripts/ScriptableObject/Weapon/HMG/HMG.RB.01.asset",
            "Assets/Scripts/ScriptableObject/Weapon/SP/SR_RB_01.asset",
            "Assets/Scripts/ScriptableObject/Weapon/SMG/Enemy_SMG_GR01.asset"
        };
        Transform previous = null;
        foreach (string gunPath in gunPaths)
        {
            var gun = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GunConfig>(gunPath)));
            gun.hipSpreadDegrees = gun.aimSpreadDegrees = gun.moveSpreadPenaltyDegrees = gun.spreadPerShotDegrees = 0;
            weapon.Equip(gun, null);
            Assert.That(weapon.FirePoint, Is.Not.Null, path + " " + gunPath);
            Assert.That(weapon.FirePoint.GetComponentInParent<WeaponMuzzleBinding>().IsValid, Is.True);
            if (!path.Contains("Terret") && previous != null) Assert.That(weapon.FirePoint, Is.Not.SameAs(previous));
            previous = weapon.FirePoint;
            Vector3 aimPoint = weapon.FirePoint.position + new Vector3(1, 3, 20);
            if (player) camera.transform.LookAt(aimPoint);
            else ((AIAimTargetDriver)owner.WeaponAim).SetOverridePoint(aimPoint);
            yield return null;
            Assert.That(owner.WeaponAim.TryGetAimSample(out var sample), Is.True);
            Assert.That(WeaponAimResolver.TryResolveDirection(weapon.FirePoint.position, sample, 0, out var direction), Is.True);
            Assert.That(Vector3.Distance(direction, (sample.Point - weapon.FirePoint.position).normalized), Is.LessThan(.0001f));
            if (owner.EnegySystem != null) Assert.That(owner.EnegySystem.CastOrigin, Is.SameAs(weapon.FirePoint));
            // Real admission, ammo, passive notifications, pool spawn and explicit shot direction.
            weapon.magazine = Mathf.Max(1, weapon.MagazineSize);
            typeof(WeaponSystem).GetField("nextFireTime", Hidden).SetValue(weapon, 0f);
            int ammoBefore = weapon.magazine;
            var boundMuzzle = weapon.FirePoint;
            weapon.BindFirePoint(null);
            Assert.That(weapon.TryShoot(), Is.False, "Missing muzzle must reject the shot.");
            Assert.That(weapon.magazine, Is.EqualTo(ammoBefore));
            Assert.That(weapon.BindFirePoint(boundMuzzle), Is.True);
            owner.WeaponAim.enabled = false;
            Assert.That(weapon.TryShoot(), Is.False, "Missing aim must reject the shot.");
            Assert.That(weapon.magazine, Is.EqualTo(ammoBefore));
            owner.WeaponAim.enabled = true;
            if (!player) ((AIAimTargetDriver)owner.WeaponAim).SetOverridePoint(aimPoint);
            Vector3 muzzlePosition = weapon.FirePoint.position;
            var existing = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None).ToHashSet();
            Assert.That(weapon.TryShoot(), Is.True, "Production actor could not fire: " + path);
            var spawned = Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None)
                .Where(p => !existing.Contains(p)).ToArray();
            Assert.That(spawned, Is.Not.Empty);
            Assert.That(spawned.Any(p => Vector3.Distance(p.transform.position, muzzlePosition) < .001f &&
                Vector3.Distance(p.Direction.normalized, direction) < .0001f), Is.True,
                "A real projectile must use the current muzzle position and resolved aim direction.");
        }
        if (!path.Contains("Terret"))
        {
            var visual = owner.Visual;
            // Enemy definitions can reference a full actor prefab for spawning; that is not a form model.
            var form = owner.baseStats.CharacterPrefab;
            if (form != null && form.GetComponent<CharacteContext>() == null)
            {
                var oldMuzzle = weapon.FirePoint;
                visual.ApplyFormOverride(form);
                Assert.That(weapon.FirePoint, Is.Not.Null);
                Assert.That(weapon.FirePoint, Is.Not.SameAs(oldMuzzle), "Model rebuild retained the old muzzle.");
                visual.RestoreDefaultForm();
                Assert.That(weapon.FirePoint, Is.Not.Null);
            }
            if (!visual.IsSlot)
            {
                owner.baseStats = Own(Object.Instantiate(owner.baseStats));
                foreach (var hand in new[] { CharacterWeaponHandMode.LeftHand, CharacterWeaponHandMode.BothHands })
                {
                    owner.baseStats.weaponHandMode = hand;
                    visual.BuildModelFromWeaponDef();
                    var primary = (GameObject)typeof(CharacterVisualController)
                        .GetField(hand == CharacterWeaponHandMode.LeftHand ? "_leftObj" : "_rightObj", Hidden).GetValue(visual);
                    Assert.That(primary, Is.Not.Null);
                    Assert.That(weapon.FirePoint.IsChildOf(primary.transform), Is.True,
                        "LeftHand uses left muzzle; BothHands uses right muzzle.");
                }
            }
        }
        root.SetActive(false);
        Assert.That(weapon.FirePoint, Is.Null);
        root.SetActive(true);
        yield return null;
        Assert.That(weapon.FirePoint, Is.Not.Null, "Pool re-enable did not rebind the weapon muzzle.");
        weapon.Equip(AssetDatabase.LoadAssetAtPath<GunConfig>(
            "Assets/Scripts/ScriptableObject/Weapon/AR/Rifle_GR02.asset"), null);
        Assert.That(weapon.FirePoint, Is.Null, "An incomplete gun must not borrow the integrated turret muzzle.");
        Assert.That(weapon.TryShoot(), Is.False);
        weapon.Equip(null, null);
        Assert.That(weapon.FirePoint, Is.Null);
        Assert.That(weapon.TryShoot(), Is.False);
    }
}
#endif
