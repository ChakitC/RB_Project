using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Opsive.BehaviorDesigner.Runtime.Tasks;

public sealed partial class AICombatP0Checks
{
    const string ZoneFixtures = "Assets/Tests/SkillActivationZone/";
    const string RectorZonePrefab = ZoneFixtures + "Rector_SkillZones.prefab";
    const string XgrhZonePrefab = ZoneFixtures + "XGRH01_TestUnit.prefab";

    public IEnumerator Xgrh01VariantsUseCharacterStaggerProfile()
    {
        Setup(navigation: true);
        var definition = AssetDatabase.LoadAssetAtPath<CharacterStats>("Assets/Character/XGRH_01/ChaDef.XGRH01.asset");
        Assert.IsNotNull(definition.staggerProfile);
        foreach (var path in new[] { XgrhZonePrefab, "Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab" })
        {
            var actor = Own(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), origin, Quaternion.identity))
                .GetComponent<EnemyContext>();
            yield return null;
            Assert.AreSame(definition, actor.baseStats, path);
            var meter = actor.StaggerMeter;
            Assert.AreEqual(definition.staggerProfile.maxStagger, meter.MaxStagger, path);

            // Use private copies to distinguish character tuning from the prefab's identical defaults.
            actor.baseStats = Own(Object.Instantiate(definition));
            var tuning = Own(Object.Instantiate(definition.staggerProfile));
            actor.baseStats.staggerProfile = tuning;
            tuning.maxStagger = 20f;
            tuning.staggerGainMultiplier = 2f;
            tuning.chainReadyDuration = 7f;
            Assert.IsTrue(meter.ApplyStagger(9f));
            Assert.AreEqual(18f, meter.CurrentStagger);
            Assert.IsFalse(meter.IsChainReady);
            Assert.IsTrue(meter.ApplyStagger(1f));
            Assert.IsTrue(meter.IsChainReady);
            Assert.AreEqual(7f, meter.ChainReadyTimeRemaining);
            actor.gameObject.SetActive(false);
        }
    }

    public IEnumerator Xgrh01VariantsSpawnWithMainHealth()
    {
        Setup(navigation: true);
        var definition = AssetDatabase.LoadAssetAtPath<CharacterStats>("Assets/Character/XGRH_01/ChaDef.XGRH01.asset");
        Assert.IsNotNull(definition);
        foreach (var path in new[] { XgrhZonePrefab, "Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var instance = Own(Object.Instantiate(prefab, origin, Quaternion.identity));
            var actor = instance.GetComponent<EnemyContext>();
            yield return null;
            Assert.AreSame(definition, actor.baseStats, path);
            Assert.AreEqual(definition.maxHP, actor.HealthSystem.maximumHealth, path);
            Assert.AreEqual(definition.maxHP, actor.HealthSystem.currentHealth, path);
            Assert.AreEqual("spine_02.x", actor.TargetInfo.AimPoint.name, path);
            var bars = actor.GetComponentInChildren<CharacterOverheadBarsView>();
            Assert.NotNull(bars, path);
            Assert.AreSame(actor.TargetInfo.AimPoint, bars.transform.parent, path);
            instance.SetActive(false);
        }
    }

    public IEnumerator Xgrh01AllyShotHitsTorsoAfterModelRebuild()
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.SetActive(false);
        var bossPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var allyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Player/Ally_Stryker.prefab");
        var boss = Own(Object.Instantiate(bossPrefab, origin + Vector3.forward * 7f, Quaternion.identity)).GetComponent<EnemyContext>();
        var host = Own(new GameObject("Ally loadout"));
        host.SetActive(false);
        var ally = Object.Instantiate(allyPrefab, origin, Quaternion.identity, host.transform).GetComponent<AllyContext>();
        ally.baseStats = AssetDatabase.LoadAssetAtPath<CharacterStats>("Assets/Character/Dorothy/ChaDef.Dorothy.asset");
        host.SetActive(true);
        foreach (var actor in new CharacteContext[] { boss, ally })
        {
            var tree = actor.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>(true);
            tree.StopBehavior(true);
            tree.enabled = false;
        }
        yield return null;
        var originalBone = boss.TargetInfo.AimPoint;
        Assert.AreEqual("spine_02.x", originalBone.name);
        boss.Visual.RestoreDefaultForm();
        var bone = boss.TargetInfo.AimPoint;
        Assert.AreEqual("spine_02.x", bone.name);
        Assert.AreNotSame(originalBone, bone);
        yield return null;
        yield return new WaitForFixedUpdate();
        ally.AITargetSensor.ForceScan();
        Assert.AreSame(boss, ally.AITargetSensor.CurrentTargetContext);
        Assert.IsTrue(ally.WeaponAim.TryGetAimSample(out var aim));
        Assert.That(Vector3.Distance(aim.Point, bone.position), Is.LessThan(.01f));
        var weapon = ally.WeaponSystem;
        var probe = Own(ScriptableObject.CreateInstance<ProjectileDamageContactProbe>());
        var config = Own(Object.Instantiate(weapon.projectileConfig));
        config.modules.Add(probe);
        weapon.projectileConfig = config;
        float before = boss.HealthSystem.currentHealth;
        Assert.IsTrue(weapon.TryShoot());
        float deadline = Time.realtimeSinceStartup + 2f;
        while (probe.HitCollider == null && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.NotNull(probe.HitCollider, $"No damage contact. Boss HP {before} -> {boss.HealthSystem.currentHealth}.");
        Assert.IsTrue(probe.HitCollider.transform.IsChildOf(boss.transform));
        Assert.That(probe.HitCollider.name, Does.StartWith("HitZone_Torso"));
        Assert.Less(boss.HealthSystem.currentHealth, before);
        Debug.Log($"XGRH01 Ally shot hit {probe.HitCollider.name}, height {probe.HitPoint.y - boss.transform.position.y:F2} m; HP {before} -> {boss.HealthSystem.currentHealth}.");
    }

    public void SkillActivationZoneGeometry()
    {
        var zone = SkillActivationZone.Default;
        zone.enabled = true;
        zone.direction = 90f;
        zone.gap = 0.5f;
        zone.sideOffset = 0.7f;
        var root = Own(new GameObject("Caster")).transform;
        root.SetPositionAndRotation(new Vector3(8, 1, 3), Quaternion.Euler(0, 90, 0));
        root.localScale = Vector3.one * 2f;
        var child = new GameObject("Body").transform;
        child.SetParent(root, false);
        child.localPosition = new Vector3(0.2f, 0, -0.1f);
        var body = child.gameObject.AddComponent<CapsuleCollider>();
        foreach (float radius in new[] { 1.13f, 1.15f })
        {
            body.radius = radius; body.height = 7; body.center = Vector3.up * 3.5f;
            var expectedYaw = Quaternion.Euler(0, 180, 0);
            Vector3 near = child.position + expectedYaw * new Vector3(zone.sideOffset, 0f, radius * 2 + zone.gap);
            Vector3 f = expectedYaw * Vector3.forward;
            Assert.IsTrue(zone.Contains(root, body, near));
            Assert.IsTrue(zone.Contains(root, body, near + f * zone.depth + Vector3.up * zone.maxHeight));
            Assert.IsFalse(zone.Contains(root, body, near - f * .01f));
            Assert.IsFalse(zone.Contains(root, body, near + f * (zone.depth + .01f)));
            Assert.IsFalse(zone.Contains(root, body, near + Vector3.up * (zone.maxHeight + .01f)));
        }
    }

    public void SkillActivationZoneSlotAndTarget()
    {
        Setup(nested: true);
        owner.ColliderRefs = owner.gameObject.AddComponent<CharacterColliderRefs>();
        var capsule = owner.gameObject.AddComponent<CapsuleCollider>();
        capsule.height = 2; capsule.center = Vector3.up;
        owner.ColliderRefs.CharacterPositionCollider = capsule;
        var manager = owner.gameObject.AddComponent<CharacterSkillManager>();
        owner.SkillManager = manager;
        var asset = Own(ScriptableObject.CreateInstance<SkillDefinition>());
        var zone = SkillActivationZone.Default; zone.enabled = true;
        asset.SetActivationZoneForAuthoring(zone);
        Set(manager, "autonomousSlots", new[] { new SkillSlot { skillAsset = asset }, new SkillSlot() });
        var check = Bind(new IsTargetInSkillZone());
        check.OnStart();
        var decoy = Actor<AllyContext>(origin + Vector3.forward, true);
        decoy.gameObject.SetActive(true);
        Assert.AreEqual(opponent, sensor.ReadSnapshot.Target.Context);
        Assert.AreEqual(TaskStatus.Failure, check.OnUpdate(), "Another actor inside must not activate the zone.");
        opponent.transform.position = origin + Vector3.forward;
        Assert.AreEqual(TaskStatus.Success, check.OnReevaluateUpdate());
        zone.gap = -4f;
        asset.SetActivationZoneForAuthoring(zone);
        Assert.AreEqual(TaskStatus.Failure, check.OnReevaluateUpdate(), "Moved zone should no longer reach the front target");
        opponent.transform.position = origin + Vector3.back * 2f;
        Assert.AreEqual(TaskStatus.Success, check.OnReevaluateUpdate(), "Target inside rear zone after moving through caster");
        zone.direction = 180f;
        zone.gap = .5f;
        asset.SetActivationZoneForAuthoring(zone);
        Assert.AreEqual(TaskStatus.Success, check.OnReevaluateUpdate(), "Gap measured from rear body edge");
        Set(check, "SlotIndex", 1);
        Assert.AreEqual(TaskStatus.Failure, check.OnUpdate());
        Set(check, "SlotIndex", 0);
        manager.AssignSkillToSlot(0, Own(ScriptableObject.CreateInstance<SkillDefinition>()));
        Assert.AreEqual(TaskStatus.Failure, check.OnReevaluateUpdate());
        manager.AssignSkillToSlot(0, asset);
        var old = sensor.ReadSnapshot;
        // Edit Mode does not run the actor's play-mode OnEnable callback.
        Set(opponent, "_lifeGeneration", old.Target.Generation + 1);
        Set(sensor, "snapshot", old);
        Assert.AreEqual(TaskStatus.Failure, check.OnReevaluateUpdate(), "Old target life");
    }

    public void SkillActivationZoneTimelineDraft()
    {
        string path = AssetDatabase.GenerateUniqueAssetPath(ZoneFixtures + "Temporary Zone Draft.asset");
        var original = ScriptableObject.CreateInstance<SkillDefinition>();
        original.skillId = System.Guid.NewGuid().ToString("N");
        AssetDatabase.CreateAsset(original, path);
        try
        {
            var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            var draft = Own(AnimationTimelineDraftSession.Create(skill, "main"));
            var working = draft.Working(skill);
            var zone = working.ActivationZone;
            zone.enabled = true;
            zone.gap = -3.75f;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(working, "Edit Skill Activation Zone");
            working.SetActivationZoneForAuthoring(zone);
            Undo.FlushUndoRecordObjects();
            Assert.IsTrue(draft.IsDirty);
            Undo.PerformUndo(); Assert.IsFalse(draft.IsDirty);
            Undo.PerformRedo(); Assert.IsTrue(draft.IsDirty);
            Assert.IsTrue(draft.Commit(out var error), error);
            AssetDatabase.ImportAsset(path);
            Assert.AreEqual(-3.75f, AssetDatabase.LoadAssetAtPath<SkillDefinition>(path).ActivationZone.gap);
            zone.gap = 2f; working.SetActivationZoneForAuthoring(zone);
            zone.gap = 3f; skill.SetActivationZoneForAuthoring(zone);
            Assert.IsTrue(draft.HasConflict); Assert.IsFalse(draft.Commit(out _));
            var reloaded = Own(AnimationTimelineDraftSession.Create(skill, "main"));
            Assert.AreEqual(3f, reloaded.Working(skill).ActivationZone.gap);
        }
        finally { AssetDatabase.DeleteAsset(path); }
    }

    public IEnumerator SkillActivationZoneRectorCasts() => RunZoneActor(RectorZonePrefab, 0, 0f, 2.2f);
    public IEnumerator SkillActivationZoneDisabledScytheDoesNotCast() => RunZoneActor(XgrhZonePrefab, 0, .75f, 2.7f, false);
    public IEnumerator SkillActivationZoneStompCasts() => RunZoneActor(XgrhZonePrefab, 1, -.75f, 1.55f);

    public IEnumerator SkillActivationZoneRoomSwitchAndReset()
    {
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/TestSkill.unity",
            new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
        yield return null;
        var room = Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        Assert.IsNotNull(room);
        yield return WaitForRoom(room);
        var manualPrefab = room.rectorPrefab;
        var manualSkill = room.chargeSkill;
        foreach (var path in new[] { RectorZonePrefab, XgrhZonePrefab })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            room.SetTestControlsOpen(true);
            Assert.IsTrue(room.StartSkillZoneTrial(prefab));
            Assert.IsFalse(room.TestControlsOpen);
            yield return WaitForRoom(room);
            if (path == RectorZonePrefab)
                yield return CheckRoomCast(room, 0, 0f, 2.65f);
            else
                yield return CheckRoomCast(room, 0, .75f, 2.65f, "XGRH01_Action04", zoneEnabled: false);
        }
        room.ResetTrial();
        yield return WaitForRoom(room);
        yield return CheckRoomCast(room, 1, -.75f, 1.55f);
        room.ResetTrial();
        yield return WaitForRoom(room);
        yield return CheckRoomCast(room, 2, -7f, -4f, "XGRH01_Action.b.r", -1);
        room.ResetTrial();
        yield return WaitForRoom(room);
        yield return CheckRoomCast(room, 3, 8f, -3f, "XGRH01_Action.b.l", 1);
        room.ResetTrial();
        yield return WaitForRoom(room);
        yield return CheckRoomCast(room, 4, 0f, 9f, "XGRH01_Action06");
        room.SetTestControlsOpen(true);
        room.ReturnToManualTrial();
        yield return WaitForRoom(room);
        Assert.IsFalse(room.SkillZoneTrialActive);
        Assert.AreSame(manualPrefab, room.rectorPrefab);
        Assert.AreSame(manualSkill, room.chargeSkill);
        Assert.IsTrue(room.TestControlsOpen);
    }

    static IEnumerator WaitForRoom(DefensiveParryTestHarness room)
    {
        float deadline = Time.realtimeSinceStartup + 12f;
        while ((room.IsResetting || room.Player == null) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(room.IsResetting, room.Status);
        Assert.IsNotNull(room.Rector, room.Status);
        yield return null;
    }

    public IEnumerator TrainingBossAimsAction04FromApproach() =>
        CheckTrainingBossApproach(Vector3.right * 18f, "XGRH01_Action04", 12.25f, 15f, 0f);

    public IEnumerator TrainingBossUsesSharedTurnSpeed()
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        opponent.transform.position = origin + Quaternion.Euler(0f, 55f, 0f) * Vector3.forward * 9f;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var boss = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        var tree = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>();
        boss.SkillManager.ClearSlot(9); // Exercise Action06 aiming with no competing shoot-point opener.
        yield return null;
        var speed = tree.GetVariable<float>("Turn Speed");
        var orbitSpeed = tree.GetVariable<float>("Orbit Turn Speed");
        Assert.NotNull(speed);
        Assert.NotNull(orbitSpeed);
        orbitSpeed.Value = 35f;
        speed.Value = 0f;
        foreach (var task in tree.FindTasks<FaceSkillTarget>()) Assert.AreEqual(0f, task.turnSpeed.Value);
        foreach (var task in tree.FindTasks<ApproachTarget>()) Assert.AreEqual(0f, task.turnSpeed.Value);
        var orbits = tree.FindTasks<TargetOrbitNavMesh>();
        Assert.AreEqual(2, orbits.Length);
        foreach (var task in orbits) Assert.AreEqual(35f, task.turnSpeed.Value);
        var heading = boss.transform.rotation;
        ActiveSkillCastInfo cast = default;
        boss.SkillManager.CastStarted += value => cast = value;
        yield return new WaitForSeconds(.15f);
        Assert.AreSame(opponent, boss.AITargetSensor.CurrentTargetContext);
        Assert.That(Quaternion.Angle(heading, boss.transform.rotation), Is.LessThan(.1f));
        Assert.IsFalse(cast.IsValid);
        speed.Value = 360f;
        float deadline = Time.realtimeSinceStartup + 2f;
        while (!cast.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(cast.IsValid);
        Assert.AreEqual("XGRH01_Action06", cast.SkillDef.name);
        Assert.That(Quaternion.Angle(heading, boss.transform.rotation), Is.GreaterThan(20f));
    }

    public IEnumerator TrainingBossAimsAction05FromApproach() =>
        CheckTrainingBossApproach(Vector3.forward * 1.8f, null, 1.5f, 2.1f, 0f);

    public IEnumerator TrainingBossAimsAction06UntilRelease() =>
        CheckTrainingBossApproach(Quaternion.Euler(0f, 35f, 0f) * Vector3.forward * 9f, "XGRH01_Action06", 7.2f, 11.2f, 0f, true);

    public IEnumerator TrainingBossApproachesForBasic(int slot) =>
        CheckTrainingBossApproach(Vector3.forward * 6f, $"XGRH01_Action0{slot - 4}", 3.75f, 4.25f, 0f, basicSlot: slot);

    public IEnumerator TrainingBossBacksUpForBasic() =>
        CheckTrainingBossApproach(Vector3.forward * .7f, "XGRH01_Action01", 3.75f, 4.25f, 0f, basicSlot: 5);

    public IEnumerator ApproachAndOrbitWithoutSkillSlots(bool randomizeRadius)
    {
        Setup(navigation: true);
        Assert.IsNull(owner.SkillManager);
        var stop = Bind(new ApproachTarget { stoppingDistance = 3f });
        float originalStop = owner.NavigationAgent.stoppingDistance;
        stop.OnStart();
        float deadline = Time.realtimeSinceStartup + 6f;
        TaskStatus status = stop.OnUpdate();
        yield return null;
        opponent.transform.position += Vector3.right;
        while (status == TaskStatus.Running && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
            status = stop.OnUpdate();
        }
        stop.OnEnd();
        Assert.AreEqual(TaskStatus.Success, status);
        Assert.That(AICombatTaskUtility.PlanarDistance(owner.transform.position, opponent.transform.position),
            Is.EqualTo(3f).Within(.16f));
        Assert.AreEqual(originalStop, owner.NavigationAgent.stoppingDistance);

        var orbit = Bind(new TargetOrbitNavMesh());
        orbit.Reset();
        orbit.useSensorTarget = true;
        orbit.randomizeRadius = randomizeRadius;
        orbit.minRadius = 3.2f;
        orbit.maxRadius = 2.8f;
        orbit.minTravelDistance = 2f;
        orbit.maxTravelDistance = 3f;
        var previous = owner.transform.position;
        Vector3 initialRadial = previous - opponent.transform.position;
        float walked = 0f;
        orbit.OnStart();
        deadline = Time.realtimeSinceStartup + 6f;
        do
        {
            yield return null;
            var current = owner.transform.position;
            walked += AICombatTaskUtility.PlanarDistance(previous, current);
            previous = current;
            status = orbit.OnUpdate();
        } while (status == TaskStatus.Running && Time.realtimeSinceStartup < deadline);
        orbit.OnEnd();
        Assert.AreEqual(3.2f, orbit.minRadius.Value);
        Assert.AreEqual(2.8f, orbit.maxRadius.Value);
        Assert.AreEqual(TaskStatus.Success, status);
        Assert.That(walked, Is.InRange(1.95f, 3.25f));
        Vector3 radial = owner.transform.position - opponent.transform.position;
        Assert.Greater(Vector3.Angle(initialRadial, radial), 20f);
        Assert.Less(Vector3.Angle(owner.transform.forward, -radial), 15f);
        Assert.AreEqual(originalStop, owner.NavigationAgent.stoppingDistance);
        Assert.IsFalse(owner.NavigationAgent.hasPath);
    }

    public IEnumerator TrainingBossInterruptsOrbitForRearZone() => CheckOrbitRearTarget(2);
    public IEnumerator TrainingBossInterruptsOrbitForLeftRearZone() => CheckOrbitRearTarget(3);

    IEnumerator CheckOrbitRearTarget(int slot)
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        opponent.gameObject.SetActive(false);
        var player = Actor<PlayerContext>(origin + Vector3.forward * 6f, false);
        player.gameObject.layer = LayerMask.NameToLayer("Player");
        player.gameObject.SetActive(true);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var boss = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(2, out var right));
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(3, out var left));
        boss.SkillManager.ClearSlot(9); // The rear-zone scenario needs an idle orbit before entry.
        var rear = slot == 2 ? right : left;
        bool measuringEntry = false;
        ActiveSkillCastInfo first = default;
        boss.SkillManager.CastStarted += cast =>
        {
            if (!first.IsValid && (measuringEntry || cast.SkillDef == right || cast.SkillDef == left)) first = cast;
        };
        float deadline = Time.realtimeSinceStartup + 12f;
        while (boss.AITargetSensor.CurrentTargetContext == null && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreSame(player, boss.AITargetSensor.CurrentTargetContext);
        var tree = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>();
        var orbitTasks = tree.FindTasks<TargetOrbitNavMesh>();
        Assert.IsNotEmpty(orbitTasks);
        Vector3 RearPoint()
        {
            var pose = new Pose(boss.transform.position, boss.transform.rotation);
            Assert.IsTrue(rear.ActivationZone.TryGetBox(boss.transform, boss.ColliderRefs.CharacterPositionCollider,
                pose, out var box, out _));
            return new Vector3(box.position.x, player.transform.position.y, box.position.z);
        }
        // A second targetable actor with a physical body occupies the zone for multiple sensor scans.
        opponent.transform.position = RearPoint();
        opponent.gameObject.AddComponent<CapsuleCollider>().isTrigger = true;
        opponent.gameObject.SetActive(true);
        float bystanderEntered = Time.time;
        while (Time.realtimeSinceStartup < deadline)
        {
            opponent.transform.position = RearPoint();
            Assert.AreSame(player, boss.AITargetSensor.CurrentTargetContext);
            Assert.IsFalse(first.IsValid, $"Unexpected cast while only the bystander occupied the rear zone: {first.SkillDef}");
            bool orbiting = System.Array.Exists(orbitTasks, orbit => orbit.Status == TaskStatus.Running);
            if (orbiting && Time.time - bystanderEntered >= .2f && boss.NavigationAgent.velocity.sqrMagnitude > .01f)
                break;
            yield return null;
        }
        Assert.Less(Time.realtimeSinceStartup, deadline, "Boss must be walking around its target before rear entry.");
        Vector3 beforeEntry = boss.transform.position;
        opponent.gameObject.SetActive(false);
        measuringEntry = true;
        player.transform.position = RearPoint();
        float entered = Time.realtimeSinceStartup;
        deadline = entered + .5f;
        while (!first.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreSame(rear, first.SkillDef, "The rear-zone branch must interrupt the running orbit.");
        Assert.AreEqual(player.GetInstanceID(), first.PrimaryTarget.OriginalInstanceId);
        Debug.Log($"Rear slot {slot} started {(Time.realtimeSinceStartup - entered) * 1000f:F0} ms after entry; boss moved {Vector3.Distance(beforeEntry, boss.transform.position):F2} m.");
    }

    public IEnumerator TrainingBossUsesBasicBetweenStomps()
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        var center = origin + Vector3.forward * 1.8f;
        opponent.transform.position = center;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var boss = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(1, out var stomp));
        var basics = new System.Collections.Generic.HashSet<SkillDefinition>();
        for (int slot = 5; slot <= 7; slot++)
        {
            Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(slot, out var basic));
            basics.Add(basic);
        }
        int stomps = 0;
        int basicsBetween = 0;
        boss.SkillManager.CastStarted += cast =>
        {
            if (cast.SkillDef == stomp) stomps++;
            else if (stomps == 1 && basics.Contains(cast.SkillDef)) basicsBetween++;
        };
        float start = Time.time;
        while (stomps < 2 && Time.time - start < 45f)
        {
            // Close for stomp, strafe through basic range, then close again after the basic.
            opponent.transform.position = basicsBetween > 0
                ? boss.transform.position + boss.transform.forward * 1.8f
                : center + Vector3.right * (3f * Mathf.Sin((Time.time - start) * .75f));
            yield return null;
        }
        Assert.AreEqual(2, stomps, "The boss must regain its stomp after a basic.");
        Assert.GreaterOrEqual(basicsBetween, 1, "A moving target must draw a basic attack between two stomps.");
    }

    public IEnumerator CheckTrainingBackstep(bool cooling, bool closePlayer)
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        // Start outside attack range so an ordinary basic cannot occupy the boss during setup.
        opponent.transform.position = origin + Vector3.right * 20f;
        var player = Actor<PlayerContext>(origin + Vector3.forward * (cooling ? 18f : 1.5f), false);
        CharacteContext closeActor = closePlayer ? (CharacteContext)player : opponent;
        player.gameObject.layer = LayerMask.NameToLayer("Player");
        player.gameObject.SetActive(true);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var boss = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        var skills = boss.SkillManager;
        ActiveSkillCastInfo first = default;
        Vector3 castPosition = default;
        CharacteContext sensorTarget = null;
        skills.CastStarted += cast =>
        {
            if (first.IsValid) return;
            first = cast;
            castPosition = boss.transform.position;
            sensorTarget = boss.AITargetSensor.CurrentTargetContext;
        };
        if (cooling)
        {
            Assert.IsTrue(skills.AutonomousSlots[1].runtimeSkill.TryStampCooldownOnly(boss.EnegySystem, out _));
            yield return new WaitForSeconds(.15f);
            Assert.IsFalse(first.IsValid, $"Unexpected cast {first.SkillDef} before a party member entered backstep range.");
            Assert.AreSame(player, boss.AITargetSensor.CurrentTargetContext);
            closeActor.transform.position = boss.transform.position + Vector3.right * 1.4f;
        }
        float deadline = Time.realtimeSinceStartup + 3f;
        while (!first.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(first.IsValid);
        Assert.IsTrue(skills.TryGetSlotSkillDefinition(cooling ? 8 : 1, out var expected));
        Assert.AreSame(expected, first.SkillDef);
        if (!cooling) yield break;
        Assert.AreSame(player, sensorTarget);
        Assert.AreEqual(closeActor.GetInstanceID(), first.PrimaryTarget.OriginalInstanceId);
        Vector3 away = Vector3.ProjectOnPlane(castPosition - closeActor.transform.position, Vector3.up).normalized;
        while (boss.AnimDriver.TryGetSkillAnimationPhase(first.RequestId, out _, out _) &&
               Time.realtimeSinceStartup < deadline) yield return null;
        float retreat = Vector3.Dot(boss.transform.position - castPosition, away);
        Assert.Greater(retreat, 1f, "The clip must move the boss away from the close actor.");
        Debug.Log($"XGRH01 backstep moved {retreat:F2} m away from {closeActor.TargetIdentity}.");
    }

    IEnumerator CheckTrainingBossApproach(Vector3 startOffset, string expectedSkill, float minRange, float maxRange, float strikeYaw,
        bool moveBeforeRelease = false, int basicSlot = -1)
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        opponent.transform.position = origin + startOffset;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Data/Map/XGRH01Training/XGRH01_TrainingBoss.prefab");
        var boss = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        boss.SkillManager.ClearSlot(9); // Approach tests measure the named attack as the first cast.
        HealthSystem victim = null;
        if (basicSlot >= 0)
        {
            // Place the melee approach band at the distance this hitbox scenario measures.
            var tree = boss.GetComponentInChildren<Opsive.BehaviorDesigner.Runtime.Wrappers.BehaviorTree>();
            tree.GetVariable<float>("Basic Attack Min Range").Value = minRange;
            tree.GetVariable<float>("Basic Attack Max Range").Value = maxRange;
            tree.GetVariable<float>("Approach Stop Distance").Value = (minRange + maxRange) * .5f;
            tree.GetVariable<float>("Patrol Entry Distance").Value = maxRange;
            opponent.baseStats.armor = 0f;
            var hurtbox = opponent.gameObject.AddComponent<CapsuleCollider>();
            hurtbox.isTrigger = true;
            hurtbox.center = Vector3.up * .9f;
            hurtbox.height = 1.8f;
            hurtbox.radius = .32f;
            victim = opponent.gameObject.AddComponent<HealthSystem>();
            Assert.IsTrue(boss.SkillManager.CanStartCastSlot(1));
            Assert.IsTrue(boss.SkillManager.AutonomousSlots[1].runtimeSkill.TryStampCooldownOnly(boss.EnegySystem, out _));
            Assert.IsFalse(boss.SkillManager.CanStartCastSlot(1), "Stomp must yield to a basic attack during cooldown.");
            if (startOffset.magnitude < 2f)
                Assert.IsTrue(boss.SkillManager.AutonomousSlots[8].runtimeSkill.TryStampCooldownOnly(boss.EnegySystem, out _));
            for (int slot = 5; slot <= 7; slot++)
                if (slot != basicSlot) boss.SkillManager.ClearSlot(slot);
        }
        ActiveSkillCastInfo first = default;
        bool secondCast = false;
        float distance = 0f, bearing = 0f;
        boss.SkillManager.CastStarted += cast =>
        {
            if (first.IsValid) { secondCast = true; return; }
            first = cast;
            distance = basicSlot >= 0 ? AICombatTaskUtility.PlanarDistance(boss.transform.position, opponent.transform.position)
                : boss.AITargetSensor.Snapshot.TargetDistance;
            bearing = Vector3.SignedAngle(boss.transform.forward,
                Vector3.ProjectOnPlane(opponent.transform.position - boss.transform.position, Vector3.up), Vector3.up);
        };
        float deadline = Time.realtimeSinceStartup + 12f;
        while (!first.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(first.IsValid, $"No cast while approaching from {startOffset}.");
        if (expectedSkill == null)
        {
            Assert.IsTrue(boss.SkillManager.TryGetSlotSkillDefinition(1, out var stomp));
            Assert.AreSame(stomp, first.SkillDef);
        }
        else Assert.AreEqual(expectedSkill, first.SkillDef.name);
        Assert.That(distance, Is.InRange(minRange, maxRange));
        Assert.That(bearing, Is.EqualTo(strikeYaw).Within(1.1f));
        Assert.AreEqual(opponent.GetInstanceID(), first.PrimaryTarget.OriginalInstanceId);
        if (basicSlot >= 0)
        {
            Assert.Greater(Vector3.Distance(origin, boss.transform.position), 1f, "Boss must reposition before the basic attack.");
            while (!secondCast && victim.currentHealth >= victim.maximumHealth && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.Less(victim.currentHealth, victim.maximumHealth, "The first basic must damage a standing target at cast distance.");
            if (basicSlot == 6)
                Assert.AreEqual(10f, victim.maximumHealth - victim.currentHealth, "Action02 must deal 10 damage to the unarmored fixture.");
            yield break;
        }
        if (expectedSkill == "XGRH01_Action04")
        {
            Vector3 start = boss.transform.position;
            Vector3 toward = (opponent.transform.position - start).normalized;
            while (Vector3.Dot(boss.transform.position - start, toward) < 1f &&
                boss.AnimDriver.TryGetSkillAnimationPhase(first.RequestId, out _, out _) &&
                Time.realtimeSinceStartup < deadline) yield return null;
            Assert.GreaterOrEqual(Vector3.Dot(boss.transform.position - start, toward), 1f, "Scythe must lunge toward the target.");
        }
        if (!moveBeforeRelease)
        {
            int slot = expectedSkill == "XGRH01_Action04" ? 0 : 1;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (boss.SkillManager.TryGetSlotChargeStatus(slot, out var cooldown) && cooldown.NextChargeRemaining > 0f)
                    yield break;
                yield return null;
            }
            Assert.Fail($"{expectedSkill} did not enter cooldown.");
        }

        float releaseAngle = float.NaN;
        boss.SkillManager.ProjectileReleased += (id, marker) =>
        {
            if (id == first.RequestId)
                releaseAngle = Vector3.Angle(boss.transform.forward,
                    Vector3.ProjectOnPlane(opponent.transform.position - boss.transform.position, Vector3.up));
        };
        opponent.transform.position = boss.transform.position + Quaternion.AngleAxis(35f, Vector3.up) *
            (opponent.transform.position - boss.transform.position);
        while (float.IsNaN(releaseAngle) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(releaseAngle, Is.LessThanOrEqualTo(1.1f), "Boss must face the moved target at release.");

        var shot = System.Array.Find(Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None),
            candidate => candidate.SourceSkillDef == first.SkillDef);
        Assert.NotNull(shot, "Expected the training boss to release its own projectile.");
        var heading = boss.transform.rotation;
        var direction = shot.Direction;
        var body = shot.GetComponent<Rigidbody>();
        var from = body.position;
        opponent.transform.position = boss.transform.position + Vector3.right * 8f;
        for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
        Assert.That(Quaternion.Angle(heading, boss.transform.rotation), Is.LessThan(1.1f),
            "Tracking must stop during recovery once the projectile has left.");
        Assert.IsTrue(shot.isActiveAndEnabled);
        Assert.That(Vector3.Distance(from, body.position), Is.GreaterThan(0.1f));
        Assert.That(Vector3.Angle(direction, body.position - from), Is.LessThan(0.5f),
            "The released projectile must travel along its original direction when the target moves.");
        Assert.IsTrue(boss.SkillManager.TryGetSlotChargeStatus(4, out var charge) && charge.NextChargeRemaining > 0f);
    }

    static IEnumerator CheckRoomCast(DefensiveParryTestHarness room, int slot, float x, float z,
        string expectedSkill = null, int turnSign = 0, bool zoneEnabled = true)
    {
        Assert.IsTrue(room.SkillZoneTrialActive);
        var caster = room.Rector;
        Assert.IsTrue(caster.SkillManager.TryGetSlotSkillDefinition(slot, out var skill));
        if (expectedSkill != null) Assert.AreEqual(expectedSkill, skill.name);
        var body = caster.ColliderRefs?.CharacterPositionCollider;
        var player = room.Player;
        Assert.IsFalse(skill.ActivationZone.Contains(caster.transform, body, player.transform.position));
        ActiveSkillCastInfo cast = default;
        void Capture(ActiveSkillCastInfo value) => cast = value;
        caster.SkillManager.CastStarted += Capture;
        try
        {
            yield return new WaitForSeconds(.25f);
            Assert.IsFalse(cast.IsValid, "Cast before player entered the zone");
            Assert.AreSame(player, caster.AITargetSensor.CurrentTargetContext);
            float initialYaw = caster.transform.eulerAngles.y;
            var p = caster.transform.TransformPoint(new Vector3(x, 0, z));
            player.cc.enabled = false;
            player.transform.position = new Vector3(p.x, player.transform.position.y, p.z);
            player.cc.enabled = true;
            CheckZoneAtProbe(skill, caster.transform, body, player.transform.position, zoneEnabled);
            if (!zoneEnabled)
            {
                yield return new WaitForSeconds(.5f);
                Assert.IsFalse(cast.IsValid, "A disabled activation zone must not start a cast.");
                yield break;
            }
            float deadline = Time.realtimeSinceStartup + 6f;
            while (!cast.IsValid && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreSame(skill, cast.SkillDef, room.Status);
            Assert.AreEqual(player.GetInstanceID(), cast.PrimaryTarget.OriginalInstanceId);
            if (turnSign != 0)
            {
                int request = cast.RequestId;
                while (caster.AnimDriver.TryGetSkillAnimationPhase(request, out _, out _) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                float turn = Mathf.DeltaAngle(initialYaw, caster.transform.eulerAngles.y);
                Assert.That(turn * turnSign, Is.InRange(70f, 115f), $"{skill.name} actor yaw delta: {turn:F1} degrees");
                Debug.Log($"{skill.name} actor yaw delta: {turn:F1} degrees");
            }
        }
        finally { caster.SkillManager.CastStarted -= Capture; }
    }

    static void CheckZoneAtProbe(SkillDefinition skill, Transform caster, Collider body, Vector3 position, bool enabled)
    {
        var zone = skill.ActivationZone;
        Assert.AreEqual(enabled, zone.enabled, skill.name);
        Assert.AreEqual(enabled, zone.Contains(caster, body, position));
        // The negative case must probe inside the authored footprint.
        zone.enabled = true;
        Assert.IsTrue(zone.Contains(caster, body, position), skill.name);
    }

    IEnumerator RunZoneActor(string prefabPath, int slot, float x, float z, bool zoneEnabled = true)
    {
        Setup(navigation: true);
        owner.gameObject.SetActive(false);
        opponent.gameObject.layer = LayerMask.NameToLayer("Ally");
        opponent.transform.position = origin + Vector3.forward * 6f;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        var caster = Own(Object.Instantiate(prefab, origin, Quaternion.identity)).GetComponent<EnemyContext>();
        var manager = caster.SkillManager;
        ActiveSkillCastInfo accepted = default;
        manager.CastStarted += info => accepted = info;
        yield return null;
        caster.ResolveReferences();
        Assert.IsNotNull(caster.ColliderRefs?.CharacterPositionCollider, "Missing bound model body");
        Assert.IsTrue(manager.TryGetSlotSkillDefinition(slot, out var skill));
        caster.AITargetSensor.ForceScan();
        Assert.AreEqual(opponent, caster.AITargetSensor.CurrentTargetContext);
        yield return new WaitForSeconds(.2f);
        Assert.IsFalse(accepted.IsValid, "AI started a cast outside both zones");
        opponent.transform.position = caster.transform.position + caster.transform.rotation * new Vector3(x, 0, z);
        CheckZoneAtProbe(skill, caster.transform, caster.ColliderRefs.CharacterPositionCollider, opponent.transform.position, zoneEnabled);
        if (!zoneEnabled)
        {
            yield return new WaitForSeconds(.5f);
            Assert.IsFalse(accepted.IsValid, "Disabled scythe zone started a cast.");
            yield break;
        }
        float until = Time.realtimeSinceStartup + 5f;
        while (!accepted.IsValid && Time.realtimeSinceStartup < until) yield return null;
        Assert.AreEqual(skill, accepted.SkillDef, "Expected the fixture tree to start the tested slot.");
        Assert.AreEqual(opponent.GetInstanceID(), accepted.PrimaryTarget.OriginalInstanceId);
    }
}
