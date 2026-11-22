#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ProjectileParryChecks
{
    const string SkillPath = "Assets/Data/Skills/Enemies/XGRH01/XGRH01_Action06.asset";
    const string ScenePath = "Assets/Scenes/TestSkill.unity";
    internal const string MixedFlightKey = "ProjectileParryChecks.MixedFlight";

    public static void Timeline()
    {
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(SkillPath);
        Assert.IsTrue(skill.ValidateExecution(SkillExecutionKind.StandardSkill, out string error), error);
        var draft = DefensiveParryTimelineSession.Create(skill);
        var copy = Object.Instantiate(skill);
        try
        {
            Assert.AreEqual(DefensiveParryMode.Projectile, draft.mode);
            Assert.IsNull(draft.ValidationError);
            Assert.IsEmpty(draft.windows[0].hitboxSteps);
            Assert.IsFalse(draft.Contains(86f / 185));
            Assert.IsTrue(draft.Contains(87f / 185));
            Assert.IsTrue(draft.Contains(114f / 185));
            Assert.IsFalse(draft.Contains(115f / 185));
            draft.SetRange(0, .25f, .5f);
            draft.ApplyTo(copy);
            Assert.IsTrue(copy.ParrySettings.IsConfigured);
            Assert.AreEqual(-1, copy.ParrySettings.FindWindow(.51f));
            Assert.AreEqual(0, copy.ParrySettings.FindWindow(.25f));
            draft.Reload();
            Assert.IsFalse(draft.IsDirty);
        }
        finally { Object.DestroyImmediate(draft); Object.DestroyImmediate(copy); }
    }

    public static IEnumerator MixedFlight()
    {
        string path = SessionState.GetString(MixedFlightKey, "");
        Assert.IsNotEmpty(path, "Prepare the Action06 copy with Create First Hitbox before Play Mode.");
        try
        {
            var mixed = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
            Assert.IsNotNull(mixed);
            yield return RunFlight("Mixed", mixed);
        }
        finally
        {
            SessionState.EraseString(MixedFlightKey);
            AssetDatabase.DeleteAsset(path);
        }
    }

    public static IEnumerator Flight(string scenario) => RunFlight(scenario, null);

    static IEnumerator RunFlight(string scenario, SkillDefinition authoredCopy)
    {
        bool customLaunch = scenario == "LaunchPosition";
        bool volley = scenario == "Volley";
        bool barrier = scenario == "Barrier";
        bool wall = scenario == "Wall" || barrier;
        bool cancel = scenario == "Cancel";
        bool nextCast = scenario == "NextCast";
        bool slow = scenario == "WorldSlow";
        bool repeat = scenario == "Repeat";
        bool self = volley || slow || wall || repeat || nextCast;
        bool parry = scenario != "Unguarded" && !customLaunch;
        bool dash = scenario == "TimedDash" || scenario == "EarlyDash" || scenario == "ForwardDash";
        float distance = slow || nextCast || dash ? 10f : 6f;
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        yield return null;
        var room = Object.FindFirstObjectByType<DefensiveParryTestHarness>();
        var skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(SkillPath);
        var enemy = System.Array.Find(room.testEnemies, e => System.Array.IndexOf(e.skills, skill) >= 0);
        Assert.NotNull(enemy, "Action06 must be selectable in TestSkill.");
        room.rectorPrefab = enemy.prefab;
        if (authoredCopy != null) skill = authoredCopy;
        room.chargeSkill = skill;
        room.autoParry = false;
        room.startDistance = scenario.StartsWith("Scythe") ? 16f : distance;
        room.ResetTrial();
        yield return new WaitUntil(() => !room.IsResetting);
        for (int i = 0; i < 5; i++) yield return null;
        var player = room.Player;
        var attack = room.Rector.DefensiveParryAttack;
        var command = player.interruptionCommand;
        if (scenario == "AIThreeReleases")
        {
            yield return CombatFlight(room, skill, enemy);
            yield break;
        }
        if (scenario.StartsWith("Scythe"))
        {
            yield return ScytheContact(room, scenario == "ScytheFirst" ? 0 : 1);
            yield break;
        }
        if (scenario == "ReleaseOverrides")
        {
            yield return ReleaseOverrides(room, skill);
            yield break;
        }
        if (scenario.StartsWith("Schedule"))
        {
            yield return ScheduledFlight(room, skill, scenario);
            yield break;
        }
        if (dash)
        {
            yield return DashFlight(room, skill, scenario == "EarlyDash", scenario == "ForwardDash");
            yield break;
        }
        if (self)
        {
            var so = new SerializedObject(command);
            so.FindProperty("allyParryMinimumDistance").floatValue = 100;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        // These scenarios need a shot to remain in flight past the end of the clip.
        bool needsLongFlight = slow || nextCast;
        // Keep the scythe out of flight-only trials. Cast and interruption checks use the full skill.
        var testSkill = authoredCopy == null && !cancel && scenario != "Unguarded" ? Object.Instantiate(skill) : null;
        if (testSkill != null)
        {
            Assert.IsTrue(skill.TryFindPayload(out ProjectileSkillPayloadDef shotPayload));
            testSkill.payload = shotPayload;
            room.chargeSkill = testSkill;
        }
        // These scenarios exercise two consecutive requests using the same projectile pool.
        if (nextCast || repeat) testSkill.baseCooldown = 0f;
        if (needsLongFlight) testSkill.projectileSpeed = 2f;
        // Keep the stationary target in the second straight shot's path after the first guard.
        if (nextCast) testSkill.ParrySettings.slideDistance = 0f;
        ProjectileSkillPayloadDef testPayload = null;
        Vector3 customOffset = new Vector3(.85f, 1.95f, .55f);
        ProjectileConfig longFlightConfig = null;
        if (volley || customLaunch || needsLongFlight)
        {
            Assert.IsTrue(skill.TryFindPayload(out ProjectileSkillPayloadDef projectile));
            testPayload = Object.Instantiate(projectile);
            var so = new SerializedObject(testPayload);
            if (customLaunch) so.FindProperty("launchOffset").vector3Value = customOffset;
            else if (volley) so.FindProperty("spreadAngle").floatValue = 0;
            if (needsLongFlight)
            {
                var config = so.FindProperty("projectileConfigOverride");
                longFlightConfig = Object.Instantiate(config.objectReferenceValue as ProjectileConfig);
                longFlightConfig.lifeTime = 15f;
                config.objectReferenceValue = longFlightConfig;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            if (volley) testSkill.baseProjectilesCount = 2;
            testSkill.payload = testPayload;
        }

        BarrierRuntime barrierRuntime = null;
        GameObject testWall = null;
        DefensiveParryController receiver = null;
        int slowHandle = 0;
        try
        {
            float hp = player.HealthSystem.currentHealth;
            bool issued = false, launched = false, afterClip = false, selectedSelf = false;
            bool impactPlayed = false, secondStarted = false, secondActiveAtImpact = false;
            Projectile firstShot = null;
            bool sawActiveHitbox = false;
            bool impactAudio = false, impactVfx = false;
            Vector3 soundPosition = default;
            string lastShot = "none";
            System.Action<DefensiveParryController> onImpact = g =>
            {
                receiver = g;
                impactPlayed = true;
                afterClip = !attack.OwnsCurrentSkill;
                selectedSelf = g.IsSelfGuard;
                secondActiveAtImpact = secondStarted && attack.OwnsCurrentSkill;
                var cue = g.Settings.impactCue;
                foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                    if (source.clip != null && cue != null && cue.variations.Exists(v => v.clip == source.clip))
                    { impactAudio = true; soundPosition = source.transform.position; break; }
            };
            player.DefensiveParry.Impacted += onImpact;
            if (room.Ally != null) room.Ally.DefensiveParry.Impacted += onImpact;
            var caster = room.Rector;
            int volleys = 0;
            float sampledRelease = float.NaN;
            caster.SkillManager.ProjectileReleased += (request, id) =>
            {
                volleys++;
                if (caster.AnimDriver.TryGetSkillAnimationPhase(request, out _, out float time)) sampledRelease = time;
                if (room.chargeSkill.HasProjectileReleases)
                    Assert.AreEqual(room.chargeSkill.projectileReleases[0].id, id);
            };
            int releases = 0;
            int commits = 0;
            var closedSteps = new System.Collections.Generic.List<int>();
            SkillHitboxSequenceRuntime windupSequence = null;
            if (scenario == "Unguarded")
            {
                caster.SkillManager.CastCommitted += _ => commits++;
                caster.AnimBrain.SkillTimelineEventRaised += (_, marker) =>
                {
                    if (marker != CombatTimelineEventName.HitEnd) return;
                    var sequence = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                    Assert.IsNotNull(sequence);
                    if (closedSteps.Count == 0) windupSequence = sequence;
                    else Assert.AreSame(windupSequence, sequence);
                    closedSteps.Add(sequence.ActiveStepIndex);
                };
            }
            Vector3 expectedLaunch = default;
            caster.SkillManager.CastReleased += cast =>
            {
                if (cast.SkillDef != room.chargeSkill) return;
                releases++;
                if (scenario == "Unguarded")
                {
                    Assert.IsNotNull(windupSequence);
                    Assert.AreEqual(1, windupSequence.ActiveStepIndex, "The second swing must be open at projectile release.");
                }
                if (customLaunch)
                {
                    var origin = caster.EnegySystem.CastOrigin;
                    expectedLaunch = origin.position + origin.rotation * customOffset;
                }
            };
            room.StartCharge();
            int firstRequest = attack.RequestId;
            float end = Time.realtimeSinceStartup + 70f;
            while (Time.realtimeSinceStartup < end)
            {
                if (authoredCopy != null && !sawActiveHitbox)
                {
                    var sequence = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                    sawActiveHitbox = sequence != null && sequence.ActiveStepIndex >= 0;
                }
                var shot = System.Array.Find(Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None),
                    p => p.SourceSkillDef == room.chargeSkill &&
                        CharacterContextModuleLookup.ResolveContext(((IBarrierBlockableProjectile)p).BarrierSourceActor) == caster);
                if (shot != null)
                {
                    if (!launched && customLaunch)
                        Assert.That(Vector3.Distance(expectedLaunch, ((IBarrierBlockableProjectile)shot).BarrierSpawnPosition),
                            Is.LessThan(.001f), "The pooled shot must spawn at the authored position at release.");
                    if (!launched && slow) slowHandle = TimeSlowManager.Instance.StartSlow(.5f, 6f);
                    if (!launched) firstShot = shot;
                    launched = true;
                    lastShot = shot.transform.position.ToString("F2");
                }
                if (parry && !issued && attack.WindowOpen && (!slow || launched))
                {
                    issued = command.TryExecuteInterruptionCommand() == InterruptionCommandResult.Success;
                    if (issued)
                    {
                        receiver = attack.Defender;
                        if (cancel)
                        {
                            Assert.IsTrue(room.Rector.SkillManager.TryCancelActiveCast(SkillCastCancelReason.Stunned));
                            var sequence = caster.GetComponentInChildren<SkillHitboxSequenceRuntime>();
                            Assert.IsTrue(sequence == null || sequence.ActiveStepIndex < 0, "Cancel must close any windup swing.");
                        }
                        if (wall)
                        {
                            testWall = new GameObject("Wall in projectile path");
                            Assert.IsTrue(room.chargeSkill.TryFindPayload(out ProjectileSkillPayloadDef payload));
                            var launch = payload.ResolveLaunchPosition(caster.EnegySystem.CastOrigin);
                            testWall.transform.position = Vector3.Lerp(launch, player.cc.bounds.center, .45f);
                            testWall.transform.rotation = Quaternion.LookRotation(player.cc.bounds.center - launch);
                            if (barrier)
                            {
                                testWall.layer = ProjectileBarrierGate.BarrierLayer;
                                testWall.AddComponent<SphereCollider>();
                                barrierRuntime = testWall.AddComponent<BarrierRuntime>();
                                Assert.IsTrue(barrierRuntime.Initialize(new BarrierSpawnRequest {
                                    Owner = player, AnchorMode = BarrierAnchorMode.CastPosition,
                                    FallbackPosition = testWall.transform.position, Radius = 1.25f, MaxHealth = 50f, Lifetime = 15f }));
                            }
                            else testWall.AddComponent<BoxCollider>().size = new Vector3(4f, 4f, .3f);
                            Physics.SyncTransforms();
                        }
                    }
                }
                if (nextCast && launched && !impactPlayed && !secondStarted && !attack.OwnsCurrentSkill)
                {
                    room.StartCharge();
                    secondStarted = attack.OwnsCurrentSkill && attack.RequestId != firstRequest;
                }
                if (impactPlayed && impactAudio && !impactVfx)
                    foreach (var fx in Object.FindObjectsByType<PooledVfxHandle>(FindObjectsSortMode.None))
                        if (fx.SourcePrefab == receiver.Settings.impactVfx && Vector3.Distance(fx.transform.position, soundPosition) < .15f)
                        { impactVfx = true; break; }
                if ((launched || cancel && issued) && shot == null && !attack.OwnsCurrentSkill &&
                    (receiver == null || !receiver.IsExecuting)) break;
                yield return null;
            }
            string detail = $"distance={distance} parry={parry} accepted={issued} fired={launched} impact={impactPlayed} afterClip={afterClip} lastShot={lastShot} player={player.transform.position} hp={hp}->{player.HealthSystem.currentHealth} room={room.Status} attack={attack.LastResult} releases={releases}";
            Debug.Log("Action06 trial " + detail);
            Assert.AreEqual(cancel ? 0 : nextCast ? 2 : 1, releases, detail);
            Assert.AreEqual(releases, volleys, detail);
            Assert.AreEqual(!cancel, launched, detail);
            if (scenario == "Unguarded")
            {
                Assert.That(sampledRelease, Is.InRange(.5341144f - .001f, .5341144f + .05f));
                CollectionAssert.AreEqual(new[] { 0, 1 }, closedSteps, "Both scythe swings must run once in authored order.");
                Assert.AreEqual(1, commits, "The swings and projectile share one cast cost.");
            }
            if (authoredCopy != null) Assert.IsTrue(sawActiveHitbox, "HitStart must activate a hit in the same cast.");
            if (barrier) Assert.Less(barrierRuntime.CurrentHealth, 50f, detail);
            Assert.AreEqual(parry, issued, detail);
            bool expectImpact = parry && !wall && !cancel;
            Assert.AreEqual(expectImpact, impactPlayed, detail);
            if (expectImpact && scenario == "Ally")
            {
                Assert.IsTrue(impactAudio, "Expected the defender's impact cue on an AudioSource.");
                Assert.IsTrue(impactVfx, "Expected impact VFX at the same position as the impact cue.");
            }
            Assert.IsFalse(receiver != null && receiver.IsExecuting, detail);
            Assert.AreEqual(expectImpact ? 1 : 0, attack.SuccessCount, detail);
            if (impactPlayed) Assert.AreEqual(self, selectedSelf, detail);
            if (slow) Assert.IsTrue(afterClip, detail);
            if (nextCast) Assert.IsTrue(secondActiveAtImpact, detail);
            if (!parry || volley || nextCast) Assert.Less(player.HealthSystem.currentHealth, hp, detail);
            else Assert.AreEqual(hp, player.HealthSystem.currentHealth, detail);
            if (repeat)
            {
                room.StartCharge();
                bool reused = false;
                float deadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < deadline && player.HealthSystem.currentHealth >= hp)
                {
                    if (firstShot != null && firstShot.isActiveAndEnabled) reused = true;
                    yield return null;
                }
                Assert.IsTrue(reused, "The next cast should reacquire the first shot from the pool.");
                Assert.Less(player.HealthSystem.currentHealth, hp, "A reused shot must not inherit a guard.");
                Assert.AreEqual(1, attack.SuccessCount);
            }
        }
        finally
        {
            if (testWall != null) Object.Destroy(testWall);
            if (slowHandle != 0) TimeSlowManager.Instance.StopSlow(slowHandle);
            if (testSkill != null)
            {
                room.chargeSkill = skill;
                Object.Destroy(testSkill);
            }
            if (testPayload != null) Object.Destroy(testPayload);
            if (longFlightConfig != null) Object.Destroy(longFlightConfig);
        }
    }
    static IEnumerator ScytheContact(DefensiveParryTestHarness room, int step)
    {
        var player = room.Player;
        var boss = room.Rector;
        int strikes = 0, commits = 0, shots = 0;
        float hp = player.HealthSystem.currentHealth;
        Vector3 hitPosition = default;
        float travel = 0f;
        player.KnockbackMotor.KnockbackStarted += data =>
        {
            var sequence = boss.GetComponentInChildren<SkillHitboxSequenceRuntime>();
            if (sequence != null && sequence.ActiveStepIndex == step)
            { strikes++; hitPosition = player.transform.position; }
        };
        boss.SkillManager.CastCommitted += _ => commits++;
        boss.SkillManager.ProjectileReleased += (_, _) => shots++;
        room.StartCharge();
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < deadline)
        {
            var sequence = boss.GetComponentInChildren<SkillHitboxSequenceRuntime>();
            if (strikes == 0 && sequence != null && sequence.ActiveStepIndex == step)
            {
                var cc = player.cc;
                var blade = System.Array.Find(boss.GetComponentsInChildren<BoxCollider>(), box =>
                    box.enabled && box.GetComponentInParent<SkillHitboxGroup>() != null);
                Assert.NotNull(blade, "Expected the active scythe blade collider.");
                var delta = Vector3.ProjectOnPlane(blade.bounds.center - player.ColliderRefs.CharacterPositionCollider.bounds.center, Vector3.up);
                cc.enabled = false;
                player.transform.position += delta;
                cc.enabled = true;
                Physics.SyncTransforms();
            }
            if (strikes > 0)
                travel = Mathf.Max(travel, Vector3.ProjectOnPlane(player.transform.position - hitPosition, Vector3.up).magnitude);
            if (shots == 1 && strikes > 0 && travel > .5f) break;
            yield return null;
        }
        Assert.Greater(strikes, 0, "Missing physical scythe contact on step " + step);
        Assert.Less(player.HealthSystem.currentHealth, hp);
        Assert.Greater(travel, .5f);
        Assert.AreEqual(1, shots);
        Assert.AreEqual(1, commits);
    }

    static IEnumerator CombatFlight(DefensiveParryTestHarness room, SkillDefinition asset, DefensiveParryTestEnemy enemy)
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var switchTab = room.GetType().GetMethod("SwitchTab", flags);
        switchTab.Invoke(room, new object[] { System.Enum.Parse(switchTab.GetParameters()[0].ParameterType, "AICombat"),
            room.GetComponent<TargetRushTestController>() });
        yield return new WaitUntil(() => !room.IsResetting);
        Assert.IsTrue(room.SelectEnemy(System.Array.IndexOf(room.testEnemies, enemy)));
        room.startDistance = 9f;
        room.SendMessage("StartFight");
        yield return new WaitUntil(() => !room.IsResetting);
        var boss = room.Rector;
        var player = room.Player;
        foreach (var ally in Object.FindObjectsByType<AllyContext>(FindObjectsSortMode.None)) ally.gameObject.SetActive(false);
        var skill = Object.Instantiate(asset);
        Assert.IsTrue(asset.TryFindPayload(out ProjectileSkillPayloadDef projectile));
        skill.payload = projectile;
        skill.ParrySettings.enabled = false;
        skill.projectileSpeed = 2f;
        skill.projectileReleases.Clear();
        foreach (float time in new[] { .22f, skill.GetCastPointNormalized(), .78f })
            skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "shot" + skill.projectileReleases.Count, normalizedTime = time });
        boss.SkillManager.AssignSkillToSlot(4, skill);
        int request = 0;
        var headings = new System.Collections.Generic.List<Vector3>();
        var dirs = new System.Collections.Generic.List<Vector3>();
        var shots = new System.Collections.Generic.HashSet<Projectile>();
        Projectile first = null;
        Vector3 from = default;
        bool locked = false;
        boss.SkillManager.CastStarted += cast =>
        {
            if (cast.SkillDef != skill || request != 0) return;
            request = cast.RequestId;
            locked = cast.PrimaryTarget.OriginalInstanceId == player.GetInstanceID();
        };
        boss.SkillManager.ProjectileReleased += (id, marker) =>
        {
            if (id != request) return;
            var shot = System.Array.Find(Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None),
                p => p.SourceSkillDef == skill && !shots.Contains(p));
            if (shot == null) return;
            shots.Add(shot);
            headings.Add(boss.transform.forward);
            dirs.Add(shot.Direction);
            if (first == null) { first = shot; from = shot.transform.position; }
        };
        try
        {
            float deadline = Time.realtimeSinceStartup + 18f;
            while (headings.Count < 3 && Time.realtimeSinceStartup < deadline)
            {
                if (request > 0)
                {
                    Vector3 radius = player.transform.position - boss.transform.position;
                    player.cc.Move(Vector3.Cross(Vector3.up, radius).normalized * (2f * Time.deltaTime));
                }
                yield return null;
            }
            Assert.IsTrue(locked, room.Status);
            Assert.AreEqual(3, headings.Count, room.Status);
            for (int i = 1; i < 3; i++)
            {
                Assert.Greater(Vector3.Angle(headings[i - 1], headings[i]), 2f);
                Assert.Greater(Vector3.Angle(dirs[i - 1], dirs[i]), 2f);
            }
            Assert.IsTrue(first.isActiveAndEnabled);
            Assert.Less(Vector3.Angle(dirs[0], first.transform.position - from), 1f);
        }
        finally { Object.Destroy(skill); }
    }

    static IEnumerator ReleaseOverrides(DefensiveParryTestHarness room, SkillDefinition original)
    {
        Assert.IsTrue(original.TryFindPayload(out ProjectileSkillPayloadDef payload));
        var skill = Object.Instantiate(original);
        var left = Object.Instantiate(payload.DefaultProjectileConfig);
        var right = Object.Instantiate(payload.DefaultProjectileConfig);
        left.baseSpeed = 2f;
        right.baseSpeed = 5f;
        skill.payload = payload;
        skill.baseProjectilesCount = 2;
        skill.ParrySettings.enabled = false;
        skill.ParrySettings.windows = System.Array.Empty<DefensiveParryWindow>();
        var rightOffset = new Vector3(-2, 2, 1);
        skill.projectileReleases = new()
        {
            new() { id = "left", normalizedTime = .2f, overrideLaunchOffset = true, launchOffset = Vector3.zero, projectileConfig = left },
            new() { id = "right", normalizedTime = .5f, overrideLaunchOffset = true, launchOffset = rightOffset, projectileConfig = right },
            new() { id = "inherit", normalizedTime = .75f }
        };
        var manager = room.Rector.SkillManager;
        var ids = new System.Collections.Generic.List<string>();
        var matches = new System.Collections.Generic.List<int>();
        var speed = typeof(Projectile).GetProperty("FlightSpeed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        void Record(int request, string id)
        {
            ids.Add(id);
            var origin = room.Rector.EnegySystem.CastOrigin;
            var offset = id == "left" ? Vector3.zero : id == "right" ? rightOffset : payload.LaunchOffset;
            var expectedConfig = id == "left" ? left : id == "right" ? right : payload.DefaultProjectileConfig;
            float expectedSpeed = id == "inherit" ? skill.projectileSpeed : expectedConfig.baseSpeed;
            var position = origin.position + origin.rotation * offset;
            int count = 0;
            foreach (var shot in Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None))
                if (shot.SourceSkillDef == skill && shot.config == expectedConfig &&
                    Mathf.Approximately((float)speed.GetValue(shot), expectedSpeed) &&
                    Vector3.Distance(((IBarrierBlockableProjectile)shot).BarrierSpawnPosition, position) < .001f)
                    count++;
            matches.Add(count);
        }
        try
        {
            room.chargeSkill = skill;
            manager.ProjectileReleased += Record;
            room.StartCharge();
            float deadline = Time.realtimeSinceStartup + 15f;
            while (ids.Count < 3 && Time.realtimeSinceStartup < deadline) yield return null;
            CollectionAssert.AreEqual(new[] { "left", "right", "inherit" }, ids, room.Status);
            CollectionAssert.AreEqual(new[] { 2, 2, 2 }, matches, "Every shot must use its release origin, config and speed.");
        }
        finally
        {
            manager.ProjectileReleased -= Record;
            room.chargeSkill = original;
            Object.Destroy(skill);
            Object.Destroy(left);
            Object.Destroy(right);
        }
    }

    static IEnumerator ScheduledFlight(DefensiveParryTestHarness room, SkillDefinition asset, string scenario)
    {
        var skill = Object.Instantiate(asset);
        Assert.IsTrue(asset.TryFindPayload(out ProjectileSkillPayloadDef projectile));
        skill.payload = projectile;
        bool legacy = scenario == "ScheduleLegacy";
        bool cancel = scenario == "ScheduleCancel";
        bool parry = scenario == "ScheduleParry";
        // These synthetic releases straddle the cast point regardless of the current boss tuning.
        if (!legacy) skill.castPointNormalized = .5f;
        float point = skill.GetCastPointNormalized();
        skill.projectileReleases.Clear();
        var profile = skill.ParrySettings;
        var template = profile.windows[0];
        if (scenario == "ScheduleRefund")
        {
            skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "late", normalizedTime = .85f });
            profile.enabled = false;
            room.chargeSkill = skill;
            var caster = room.Rector.SkillManager;
            int shots = 0, costs = 0;
            bool refunded = false;
            caster.ProjectileReleased += (_, _) => shots++;
            caster.CastCommitted += _ => costs++;
            caster.CastReleased += _ => refunded = caster.TryCancelActiveCast(SkillCastCancelReason.Stunned);
            try
            {
                room.StartCharge();
                float deadline = Time.realtimeSinceStartup + 10f;
                while (!refunded && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(refunded, room.Status);
                Assert.IsTrue(caster.TryGetExternalSkillChargeStatus(skill, out var charge));
                Assert.AreEqual(charge.Max, charge.Available);
                Assert.IsFalse(charge.IsRecharging);
                yield return new WaitForSeconds(2f);
                Assert.AreEqual(0, shots);
                Assert.AreEqual(0, costs);
            }
            finally { room.chargeSkill = asset; Object.Destroy(skill); }
            yield break;
        }
        if (!legacy)
        {
            // Last is deliberately authored first. The clustered case crosses three events in one animation update.
            float gap = parry ? .33f : cancel ? .16f : .000001f;
            skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "last", normalizedTime = point + gap });
            skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "first", normalizedTime = point - gap });
            skill.projectileReleases.Add(new ProjectileReleaseMarker { id = "middle", normalizedTime = point });
            var last = template.Copy();
            template.projectileReleaseId = "first";
            last.projectileReleaseId = "last";
            template.startNormalized = .01f;
            template.endNormalized = parry ? .23f : point;
            last.startNormalized = parry ? .01f : point;
            last.endNormalized = .95f;
            profile.windows = new[] { last, template };
        }
        else template.projectileReleaseId = null;
        room.chargeSkill = skill;
        float hp = room.Player.HealthSystem.currentHealth;
        var manager = room.Rector.SkillManager;
        var releases = new System.Collections.Generic.List<string>();
        var frames = new System.Collections.Generic.List<int>();
        var pointsAtRelease = new System.Collections.Generic.List<int>();
        int points = 0, commits = 0, commands = 0, activeId = 0;
        bool cancelled = false;
        manager.CastStarted += info => activeId = info.RequestId;
        manager.CastReleased += info => points++;
        manager.CastCommitted += info => commits++;
        manager.ProjectileReleased += (id, marker) =>
        {
            if (id != activeId) return;
            releases.Add(marker);
            pointsAtRelease.Add(points);
            frames.Add(Time.frameCount);
            if (cancel && releases.Count == 1) cancelled = manager.TryCancelActiveCast(SkillCastCancelReason.Stunned);
        };
        try
        {
            room.StartCharge();
            float deadline = Time.realtimeSinceStartup + 18f;
            var attack = room.Rector.DefensiveParryAttack;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool readyForNext = commands == 0 || room.Rector.AnimDriver.TryGetSkillAnimationPhase(activeId, out _, out float time) && time > .69f;
                if (parry && commands == 0 && attack.WindowOpen)
                    Assert.AreEqual(1, attack.WindowIndex, "The earlier arrival must win overlapping windows even when stored last.");
                if (parry && commands < 2 && readyForNext && attack.WindowOpen &&
                    room.Player.interruptionCommand.TryExecuteInterruptionCommand() == InterruptionCommandResult.Success) commands++;
                if (activeId > 0 && !attack.OwnsCurrentSkill && (attack.Defender == null || !attack.Defender.IsExecuting) &&
                    (room.Player.HealthSystem.currentHealth < hp || parry && attack.SuccessCount == 2)) break;
                yield return null;
            }
            Assert.Greater(activeId, 0, room.Status);
            Assert.AreEqual(cancel, cancelled);
            Assert.AreEqual(cancel ? 0 : 1, points);
            Assert.AreEqual(1, commits);
            CollectionAssert.AreEqual(legacy ? new string[] { null } : cancel ? new[] { "first" } :
                new[] { "first", "middle", "last" }, releases);
            if (!legacy && !cancel)
            {
                Assert.AreEqual(0, pointsAtRelease[0]);
                Assert.AreEqual(1, pointsAtRelease[2]);
                if (!parry) Assert.AreEqual(frames[0], frames[2]);
            }
            if (legacy) Assert.AreEqual(1, pointsAtRelease[0]);
            Assert.AreEqual(parry ? 2 : 0, commands);
            Assert.AreEqual(commands, attack.SuccessCount);
            Assert.Less(room.Player.HealthSystem.currentHealth, hp, "An unguarded released shot must still hit.");
        }
        finally { room.chargeSkill = asset; Object.Destroy(skill); }
    }

    static IEnumerator DashFlight(DefensiveParryTestHarness room, SkillDefinition asset, bool early, bool forward)
    {
        var skill = Object.Instantiate(asset);
        Assert.IsTrue(asset.TryFindPayload(out ProjectileSkillPayloadDef projectile));
        skill.payload = projectile;
        var player = room.Player;
        float hp = player.HealthSystem.currentHealth;
        // This release has no Parry window. Dodge still follows the shot's physical path.
        skill.ParrySettings.enabled = false;
        skill.projectileSpeed = early ? 10f : 5f;
        room.chargeSkill = skill;
        int dodges = 0, prevented = 0;
        string lastEvent = "none";
        void Observe(PassiveEventContext evt)
        {
            if (evt.Source == null || CharacterContextModuleLookup.ResolveContext(evt.Source) != room.Rector) return;
            lastEvent = $"{evt.Type} {evt.EventSourceId} {evt.AttackId}";
            if (evt.Type == PassiveEventType.DamagePrevented) prevented++;
            if (evt.Type == PassiveEventType.PerfectDodge)
            {
                dodges++;
                Assert.AreEqual(player.DashSystem.ExecutionId, evt.Metadata.DashExecutionId);
            }
        }
        player.CombatEventBus.EventPublished += Observe;
        try
        {
            room.StartCharge();
            Projectile shot = null;
            float deadline = Time.realtimeSinceStartup + 70f;
            while (shot == null && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                shot = System.Array.Find(Object.FindObjectsByType<Projectile>(FindObjectsSortMode.None),
                    p => p.SourceSkillDef == skill);
            }
            Assert.NotNull(shot, "Action06 did not launch.");
            Rigidbody body = shot.GetComponent<Rigidbody>();
            Vector3 from = body.position;
            yield return new WaitForFixedUpdate();
            Vector3 previous = body.position;
            yield return new WaitForFixedUpdate();
            float measuredSpeed = Vector3.Distance(previous, body.position) / Time.fixedDeltaTime;
            Assert.That(measuredSpeed, Is.EqualTo(skill.projectileSpeed * TimeSlowManager.Instance.WorldTimeScale).Within(.05f));

            Vector3 target = player.cc.bounds.center;
            Vector3 dir = shot.Direction;
            float dashDistance = forward ? 3.5f : 1.6f;
            while (!early && Vector3.Dot(target - body.position, dir) > dashDistance &&
                   shot.isActiveAndEnabled && Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            Assert.IsTrue(shot.isActiveAndEnabled);
            Vector3 input = forward ? Vector3.ProjectOnPlane(-dir, Vector3.up).normalized : Vector3.Cross(Vector3.up, dir).normalized;
            Transform basis = GameplayCameraDirector.OutputCamera ? GameplayCameraDirector.OutputCamera.transform : player.transform;
            player.moveInput = new Vector2(Vector3.Dot(input, Vector3.ProjectOnPlane(basis.right, Vector3.up).normalized),
                Vector3.Dot(input, Vector3.ProjectOnPlane(basis.forward, Vector3.up).normalized));
            Assert.IsTrue(player.DashSystem.TryDash(), "Production dash was rejected.");
            while (shot.isActiveAndEnabled && Vector3.Dot(target - body.position, dir) > -1f &&
                   Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            if (!forward)
                Assert.IsTrue(shot.isActiveAndEnabled && Vector3.Dot(body.position - target, dir) >= 1f,
                    $"Shot must fly past the vacated position. Launch={from}, target={target}, last={body.position}");
            Assert.AreEqual(early ? 0 : 1, dodges);
            if (!forward) Assert.AreEqual(0, prevented, "The sideways dash should be a physical miss.");
            Assert.AreEqual(hp, player.HealthSystem.currentHealth, lastEvent);
            Assert.AreEqual(0, room.Rector.DefensiveParryAttack.SuccessCount);
        }
        finally
        {
            player.CombatEventBus.EventPublished -= Observe;
            room.chargeSkill = asset;
            Object.Destroy(skill);
        }
    }
}
#endif
