using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.AI;
using System.Collections;
using System.Text;

// Scene-local controls. Recreates actors on reset so cooldowns, life handles and AI locks reset too.
[DefaultExecutionOrder(100)]
public sealed partial class DefensiveParryTestHarness : MonoBehaviour
{
    public GameObject playerPrefab;
    public GameObject allyPrefab;
    public GameObject rectorPrefab;
    public SkillDefinition chargeSkill;
    public Camera testCamera;
    [UnityEngine.Serialization.FormerlySerializedAs("blockCamera")]
    public DefensiveParryCameraShot parryCamera;
    public PartySpawnPoint partySpawn;
    public bool pauseAutomaticCombat = true;
    public float startDistance = 8f;
    [UnityEngine.Serialization.FormerlySerializedAs("autoBlock")]
    public bool autoParry;
    [UnityEngine.Serialization.FormerlySerializedAs("logDefensiveBlock")]
    public bool logDefensiveParry;
    public PlayerContext Player { get; private set; }
    public AllyContext Ally { get; private set; }
    public EnemyContext Rector { get; private set; }
    public string Status { get; private set; } = "Ready";
    Transform actors;
    bool autoRequested;
    int spawnFrame;
    public string LastDamage { get; private set; }
    public string ValidationReport { get; private set; } = "Not run";
    Coroutine validation;
    CharacterAnimProfileSO validationParryProfile;
    int savedFrameRate, savedVSync;
    Coroutine reset;
    bool resetting;
    GameplayCameraController LiveCamera => GameplayCameraController.Instance;
    bool CameraReturned => LiveCamera != null && !LiveCamera.IsDefensiveParryShotActive;

    [ContextMenu("Run Play Mode Validation")]
    public void RunValidation()
    {
        if (!Application.isPlaying || validation != null || SkillZoneTrialActive || combatTabOpen) return;
        savedFrameRate = Application.targetFrameRate; savedVSync = QualitySettings.vSyncCount;
        ValidationReport = "Running";
        validation = StartCoroutine(ValidateTrials());
    }
    IEnumerator ValidateTrials()
    {
        var report = new StringBuilder();
        if (chargeSkill?.defensiveParry?.mode == DefensiveParryMode.Cooperative)
        {
            yield return ValidateCooperative();
            yield break;
        }
        if (Ally != null && chargeSkill.defensiveParry != null && chargeSkill.defensiveParry.UsesTimedApproach)
        {
            yield return ValidateTimedApproach(report);
            ValidationReport = report.ToString();
            Debug.Log("DefensiveParry timed approach validation\n" + ValidationReport);
            validation = null;
            yield break;
        }
        for (int trial = 0; trial < 6; trial++)
        {
            startDistance = trial == 0 ? 4 : trial == 1 ? 6 : trial == 3 ? 10 : 8;
            autoParry = trial != 4;
            if (trial == 5) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 15; }
            ResetTrial();
            yield return new WaitForSecondsRealtime(0.7f);
            while (Time.frameCount <= spawnFrame + 2) yield return null;
            float playerHp = Player.HealthSystem.currentHealth, allyHp = Ally.HealthSystem.currentHealth;
            StartCharge();
            yield return new WaitForSecondsRealtime(3.2f);
            bool expectedParry = trial != 4;
            bool passed = expectedParry
                ? Rector.DefensiveParryAttack.SuccessCount == 1 && Mathf.Approximately(Player.HealthSystem.currentHealth, playerHp) && Mathf.Approximately(Ally.HealthSystem.currentHealth, allyHp)
                : Rector.DefensiveParryAttack.SuccessCount == 0 && !Ally.DefensiveParry.IsExecuting;
            if (trial == 4) passed &= Player.HealthSystem.currentHealth < playerHp;
            bool cameraReturned = CameraReturned;
            passed &= cameraReturned;
            report.AppendLine($"{(passed ? "PASS" : "FAIL")} trial={trial} distance={startDistance} auto={autoParry} successes={Rector.DefensiveParryAttack.SuccessCount} playerLoss={playerHp - Player.HealthSystem.currentHealth:0.###} allyLoss={allyHp - Ally.HealthSystem.currentHealth:0.###} cameraReturned={cameraReturned} result={Rector.DefensiveParryAttack.LastResult} damage={LastDamage}");
        }
        Application.targetFrameRate = savedFrameRate; QualitySettings.vSyncCount = savedVSync;
        // Place a wall behind the enemy as knockback begins, without obstructing the input LOS.
        startDistance = 8f; autoParry = true; ResetTrial();
        yield return new WaitForSecondsRealtime(0.7f);
        while (Time.frameCount <= spawnFrame + 2) yield return null;
        var wall = GameObject.Find("Knockback Test Wall (move behind Rector)");
        Vector3 wallOriginal = wall.transform.position;
        bool wallContact = false;
        Rector.KnockbackMotor.KnockbackStarted += data =>
        {
            var body = Rector.ColliderRefs.CharacterPositionCollider;
            wall.transform.position = new Vector3(0f, 1.5f, body.bounds.max.z + 0.8f);
            Physics.SyncTransforms(); wallContact = true;
        };
        StartCharge();
        yield return new WaitForSecondsRealtime(3.2f);
        bool wallPassed = wallContact && Rector.DefensiveParryAttack.SuccessCount == 1 && !Rector.KnockbackMotor.IsActive &&
            Rector.ColliderRefs.CharacterPositionCollider.bounds.max.z <= wall.GetComponent<Collider>().bounds.min.z + 0.05f;
        report.AppendLine($"{(wallPassed ? "PASS" : "FAIL")} wall limits Rector knockback");
        wall.transform.position = wallOriginal; Physics.SyncTransforms();

        // Reset during Begin: stale cast callbacks must not affect the newly-created actors.
        autoParry = false; ResetTrial();
        yield return new WaitForSecondsRealtime(0.7f);
        while (Time.frameCount <= spawnFrame + 2) yield return null;
        StartCharge();
        var beginResult = Rector.DefensiveParryAttack.RequestParry(Player);
        bool began = beginResult == InterruptionCommandResult.Success && Ally.AnimBrain.ParryPhase == ParryAnimationPhase.Begin;
        ResetTrial();
        yield return new WaitForSecondsRealtime(0.7f);
        bool resetPassed = began && !Ally.DefensiveParry.IsExecuting && !Ally.DefensiveParry.member.IsReserved && Rector.DefensiveParryAttack.SuccessCount == 0;
        report.AppendLine($"{(resetPassed ? "PASS" : "FAIL")} reset during Begin releases reservation and old execution");
        foreach (string interruption in new[] { "Disable", "Death", "Down", "ControlLoss", "Reset" })
        foreach (ParryAnimationPhase phase in new[] { ParryAnimationPhase.Begin, ParryAnimationPhase.Loop, ParryAnimationPhase.Impact, ParryAnimationPhase.Exit })
        {
            autoParry = false; ResetTrial();
            yield return new WaitForSecondsRealtime(0.7f);
            while (Time.frameCount <= spawnFrame + 2) yield return null;
            // Phase cleanup tests must reach the phase even when Editor GC stalls a frame.
            // Normal trials above and Begin-contact tests retain the real fade timing.
            Ally.DefensiveParry.warpFadeOutSeconds = 0f;
            StartCharge();
            Rector.DefensiveParryAttack.RequestParry(Player);
            // A lateral miss leaves a real Loop available without freezing the enemy's cast.
            if (phase == ParryAnimationPhase.Loop) Rector.transform.position += Vector3.right * 10f;
            // Allow Editor stalls without treating a missed wall-clock deadline as a lifecycle failure.
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Ally.AnimBrain.ParryPhase != phase && Time.realtimeSinceStartup < deadline) yield return null;
            bool reached = Ally.AnimBrain.ParryPhase == phase;
            switch (interruption)
            {
                case "Disable": Ally.gameObject.SetActive(false); break;
                case "Death": Ally.HealthSystem.Die(); break;
                case "Down": Ally.HealthSystem.Down(); break;
                case "ControlLoss": Ally.AnimDriver.InterruptActivePlaybackForExternalControlLoss(); break;
                case "Reset": ResetTrial(); break;
            }
            yield return null;
            while (resetting) yield return null;
            bool clean = !Ally.DefensiveParry.IsExecuting && !Ally.DefensiveParry.member.IsReserved &&
                Ally.AnimBrain.ParryPhase == ParryAnimationPhase.None;
            if (LiveCamera != null && LiveCamera.IsDefensiveParryShotActive)
                yield return new WaitForSecondsRealtime(LiveCamera.parryHoldSeconds + LiveCamera.parryBlendOutSeconds + 0.15f);
            bool cameraReturned = CameraReturned;
            report.AppendLine($"{(reached && clean && cameraReturned ? "PASS" : "FAIL")} {interruption} during {phase} releases reservation and animation ownership; reached={reached} clean={clean} cameraReturned={cameraReturned} result={Rector.DefensiveParryAttack.LastResult}");
        }
        yield return ValidateBeginContacts(report);
        yield return ValidateContactOrder(report);
        yield return ValidateProductionIntegration(report);
        yield return ValidatePlayerFallback(report);
        yield return ValidateChargeWindup(report);
        ResetTrial();
        autoParry = false;
        ValidationReport = report.ToString();
        Debug.Log("DefensiveParry PlayMode validation\n" + ValidationReport);
        validation = null;
    }

    IEnumerator ValidateBeginContacts(StringBuilder report)
    {
        foreach (float distance in new[] { 4f, 8f })
        {
            startDistance = distance; autoParry = false; ResetTrial();
            yield return new WaitForSecondsRealtime(0.7f);
            while (Time.frameCount <= spawnFrame + 2) yield return null;
            float playerHp = Player.HealthSystem.currentHealth, allyHp = Ally.HealthSystem.currentHealth;
            ParryAnimationPhase contactPhase = ParryAnimationPhase.None;
            // Keep contact inside Begin despite variable Editor frame timing. Never edit
            // the shared profile asset: ordinary trials above use its authored duration.
            Ally.DefensiveParry.CanBegin(Player, Rector.DefensiveParryAttack);
            validationParryProfile = Instantiate(Ally.baseStats.animProfile);
            validationParryProfile.parry.beginSeconds = 0.4f;
            Ally.AnimBrain.SetAnimProfileOverride(validationParryProfile);
            bool arrivedAtContact = false, allyKnockedBack = false, impactSeen = false;
            int castRequest = 0;
            bool wrongRequestRejected = false, repeatedImpactRejected = false;
            Rector.SkillManager.CastStarted += cast => castRequest = cast.RequestId;
            Rector.KnockbackMotor.KnockbackStarted += data =>
            {
                contactPhase = Ally.AnimBrain.ParryPhase;
                arrivedAtContact = Ally.DefensiveParry.HasArrived;
                wrongRequestRejected = !Ally.DefensiveParry.IsReadyFor(Rector.DefensiveParryAttack, castRequest + 1) &&
                    !Ally.AnimDriver.TryParryImpact(castRequest + 1);
            };
            Ally.KnockbackMotor.KnockbackStarted += data => allyKnockedBack = true;
            StartCharge();
            // Reproduce the reported landing into an active charge while still raising guard.
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Rector.AnimBrain.TryGetActiveSkillNormalizedTime(castRequest, out float time) && time < 0.06f &&
                Time.realtimeSinceStartup < deadline) yield return null;
            var result = Rector.DefensiveParryAttack.RequestParry(Player);
            while (Time.realtimeSinceStartup < deadline)
            {
                if (!impactSeen && Ally.AnimBrain.ParryPhase == ParryAnimationPhase.Impact)
                {
                    impactSeen = true;
                    repeatedImpactRejected = !Ally.AnimDriver.TryParryImpact(castRequest);
                }
                yield return null;
            }
            bool passed = result == InterruptionCommandResult.Success && arrivedAtContact &&
                contactPhase == ParryAnimationPhase.Begin && impactSeen && !allyKnockedBack &&
                wrongRequestRejected && repeatedImpactRejected &&
                Rector.DefensiveParryAttack.SuccessCount == 1 &&
                Mathf.Approximately(Player.HealthSystem.currentHealth, playerHp) &&
                Mathf.Approximately(Ally.HealthSystem.currentHealth, allyHp) &&
                !Ally.DefensiveParry.IsExecuting && CameraReturned;
            report.AppendLine($"{(passed ? "PASS" : "FAIL")} Begin contact {distance} m skips Loop; contactPhase={contactPhase} arrived={arrivedAtContact} impact={impactSeen} allyKnockback={allyKnockedBack} successes={Rector.DefensiveParryAttack.SuccessCount} wrongRequestRejected={wrongRequestRejected} repeatedImpactRejected={repeatedImpactRejected}");
            Ally.DefensiveParry.Cancel();
            Ally.AnimBrain.ClearAnimProfileOverride();
            Destroy(validationParryProfile);
            validationParryProfile = null;
        }
        startDistance = 8f; ResetTrial();
        yield return new WaitForSecondsRealtime(0.7f);
        while (Time.frameCount <= spawnFrame + 2) yield return null;
        Ally.DefensiveParry.CanBegin(Player, Rector.DefensiveParryAttack);
        Ally.DefensiveParry.warpFadeOutSeconds = 0.5f;
        int pendingRequest = 0;
        Rector.SkillManager.CastStarted += cast => pendingRequest = cast.RequestId;
        StartCharge();
        var pendingResult = Rector.DefensiveParryAttack.RequestParry(Player);
        bool pendingRejected = pendingResult == InterruptionCommandResult.Success &&
            Ally.AnimBrain.ParryPhase == ParryAnimationPhase.Begin && !Ally.DefensiveParry.HasArrived &&
            !Ally.DefensiveParry.IsReadyFor(Rector.DefensiveParryAttack, pendingRequest);
        report.AppendLine($"{(pendingRejected ? "PASS" : "FAIL")} Begin cannot intercept before warp arrival");
        Ally.DefensiveParry.Cancel();
    }

    void Start() { RestoreTestSelections(); ResetTrial(); }
    public void ResetTrial()
    {
        if (!Application.isPlaying) return;
        UnbindZoneCast();
        UnbindTestFacing();
        GetComponent<ThreeBeatParryTestController>()?.CancelRound();
        GetComponent<TargetRushTestController>()?.ResetTrial();
        if (reset != null) StopCoroutine(reset);
        resetting = true;
        reset = StartCoroutine(ResetActors());
    }
    IEnumerator ResetActors()
    {
        Status = "Resetting trial...";
        ReleaseTestInput();
        if (Rector != null) Rector.DefensiveParryAttack?.ResetExecution();
        if (Ally != null) Ally.DefensiveParry?.Cancel();
        if (actors != null) { actors.gameObject.SetActive(false); Destroy(actors.gameObject); }
        if (partySpawn != null) partySpawn.DespawnParty();
        pausedAllyTrees.Clear();
        Player = null; Ally = null; Rector = null;
        if (combatTabOpen && !fightStarted)
        {
            Status = "Choose the fighters and press Start Fight.";
            resetting = false; reset = null; yield break;
        }
        var rush = GetComponent<TargetRushTestController>();
        bool rushTrial = CurrentTab(rush) == TrialTab.TargetRush;
        var enemyPrefab = combatTabOpen ? combatEnemy?.CombatPrefab : SkillZoneTrialActive ? zoneEnemy :
            rushTrial && rush.rushEnemyPrefab != null ? rush.rushEnemyPrefab : rectorPrefab;
        if (partySpawn == null || enemyPrefab == null || enemyPrefab.GetComponentInChildren<EnemyContext>(true) == null)
        { Status = "Assign a PartySpawnPoint and an Enemy prefab with EnemyContext."; resetting = false; reset = null; yield break; }
        yield return null; // Allow deferred destruction before the spawn point validates the scene.
        if (!partySpawn.TrySpawnNow(playerDefinition, out string error))
        { Status = error; Debug.LogError(error, this); resetting = false; reset = null; yield break; }
        actors = new GameObject("Trial Actors").transform;
        Player = partySpawn.CurrentParty.Player;
        Ally = partySpawn.CurrentParty.GetActor(ChainActorRole.PartySlot1).Context as AllyContext;
        float distance = SkillZoneTrialActive ? 5f : startDistance;
        Vector3 position = Player.transform.position + partySpawn.transform.forward * distance;
        Rector = Instantiate(enemyPrefab, position, Quaternion.LookRotation(-partySpawn.transform.forward), actors).GetComponentInChildren<EnemyContext>(true);
        Player.ResolveReferences(); Ally?.ResolveReferences(); Rector.ResolveReferences();
        if (combatTabOpen)
        {
            if (!allyAIEnabled) PauseCombatAllies();
            Status = "Fight started";
            resetting = false; reset = null;
            SetTestControlsOpen(false);
            yield break;
        }
        if (Rector.SkillManager == null)
        { Status = "Selected Enemy has no SkillManager."; resetting = false; reset = null; yield break; }
        Rector.SkillManager.CastStarted += _ => autoRequested = false;
        if (SkillZoneTrialActive)
        {
            ConfigureSkillZoneTrial();
        }
        else
        {
            if (!rushTrial) ConfigureCooperativeTrial();
            BindTestFacing(Rector);
            if (pauseAutomaticCombat || rushTrial)
            {
                PauseAI(Rector);
                foreach (var actor in partySpawn.CurrentParty.Actors) PauseAI(actor.Context);
            }
        }
        LastDamage = "none";
        if (Ally != null && Ally.HealthSystem != null) Ally.HealthSystem.DamageTaken += RecordAllyDamage;
        autoRequested = false;
        autoWindow = -1;
        spawnFrame = Time.frameCount;
        Status = SkillZoneTrialActive ? "Ready: " + ZoneEnemyName : "Ready: " + SelectedEnemyName + " / " + SkillLabel(chargeSkill);
        resetting = false; reset = null;
    }
    static void PauseAI(CharacteContext actor)
    {
        if (actor is AllyContext ally)
        {
            if (ally.BehaviorTree != null) ally.BehaviorTree.enabled = false;
            if (ally.AgentMoveDriver != null) ally.AgentMoveDriver.enabled = false;
            if (ally.agent != null && ally.agent.enabled && ally.agent.isOnNavMesh) ally.agent.isStopped = true;
        }
        if (actor is EnemyContext enemy)
        {
            foreach (var tree in enemy.GetComponentsInChildren<Opsive.BehaviorDesigner.Runtime.BehaviorTree>(true)) tree.enabled = false;
            foreach (var driver in enemy.GetComponentsInChildren<AgentMoveDriver>(true)) driver.enabled = false;
            if (enemy.Agent != null && enemy.Agent.enabled && enemy.Agent.isOnNavMesh) enemy.Agent.isStopped = true;
        }
    }
    void RecordAllyDamage(float amount, GameObject source)
    {
        LastDamage = $"amount={amount:0.##} phase={Ally.AnimBrain.ParryPhase} {Rector?.DefensiveParryAttack?.LastProbe}";
    }
    public void StartCharge()
    {
        if (combatTabOpen || zoneTabOpen || SkillZoneTrialActive) return;
        var rush = GetComponent<TargetRushTestController>();
        if (rush != null && rush.isActiveAndEnabled && rush.showRushPanel) { rush.StartRush(); return; }
        var threeBeat = GetComponent<ThreeBeatParryTestController>();
        if (threeBeat != null && threeBeat.isActiveAndEnabled) { threeBeat.StartRound(); return; }
        if (chargeSkill == null || chargeSkill.IsCombo) { Status = "Select an execution Skill (a combo step), not a combo container."; return; }
        if (!chargeSkill.ValidateExecution(SkillExecutionKind.StandardSkill, out string error))
        { Status = $"Cannot cast {SkillLabel(chargeSkill)}: {error}"; return; }
        if (resetting || Rector == null || Player == null || Rector.SkillManager == null || Time.frameCount <= spawnFrame + 2)
        { Status = "Wait for the trial actors to finish spawning, or Reset the trial."; return; }
        Vector3 direction = Player.transform.position - Rector.transform.position;
        direction.y = 0;
        if (direction.sqrMagnitude > .0001f) Rector.transform.rotation = Quaternion.LookRotation(direction);
        SkillCastStartResult result;
        if (chargeSkill.UsesTargetRush)
        {
            // Rush uses the same standard cast path as the dedicated Rush test panel.
            // Assign only the spawned actor's runtime slot, leaving its stats asset intact.
            Rector.SkillManager.AssignSkillToSlot(0, chargeSkill);
            result = Rector.SkillManager.TryStartCastSlot(0, SkillTargetHandle.For(Player));
        }
        else
        {
            result = Rector.SkillManager.TryStartExternalSkill(chargeSkill, "DefensiveParryTest",
                usePlanarRootMotion: true, stampCooldown: false, primaryTarget: SkillTargetHandle.For(Player));
        }
        if (result.Started)
        {
            SetTestControlsOpen(false);
            autoRequested = false;
            autoWindow = -1;
        }
        Status = $"{SkillLabel(chargeSkill)}: {result.Kind}, request {result.RequestId}";
    }
    public void RequestParry()
    {
        if (!resetting && Player != null && Player.interruptionCommand != null)
            Status = $"Command: {Player.interruptionCommand.TryExecuteInterruptionCommand()}";
    }
    void Update()
    {
        if (Player != null && Player.interruptionCommand != null)
            Player.interruptionCommand.logDefensiveParry = logDefensiveParry;
        HandleTestControlsInput();
        Keyboard keyboard = Keyboard.current;
        if (combatTabOpen)
        {
            if (!allyAIEnabled) PauseCombatAllies();
            if (fightStarted && TrialShortcutsEnabled && keyboard != null && keyboard.rKey.wasPressedThisFrame) StartFight();
            return;
        }
        if (keyboard != null && TrialShortcutsEnabled)
        {
            if (keyboard.cKey.wasPressedThisFrame) StartCharge();
            if (keyboard.rKey.wasPressedThisFrame && (!zoneTabOpen || SkillZoneTrialActive)) ResetTrial();
            if (keyboard.spaceKey.wasPressedThisFrame && TestControlsOpen && UsesParryTab)
                RequestParry();
        }
        if (zoneTabOpen || SkillZoneTrialActive) return;
        TickTestFacing();
        if (GetComponent<TargetRushTestController>() is { isActiveAndEnabled: true, showRushPanel: true }) return;
        var attack = Rector != null ? Rector.DefensiveParryAttack : null;
        if (!resetting && autoParry && attack != null && attack.WindowOpen)
        {
            if (autoWindow != attack.WindowIndex) { autoWindow = attack.WindowIndex; autoRequested = false; }
            if (!autoRequested && attack.CanRequestParry(Player))
            {
                autoRequested = true;
                RequestParry();
            }
        }
    }
    void OnGUI() => DrawTrialPanel();
    void OnDisable()
    {
        ResumeAllyTrees();
        UnbindZoneCast();
        UnbindTestFacing();
        ReleaseTestControls();
        if (reset != null) StopCoroutine(reset);
        reset = null; resetting = false;
        if (parryCamera != null) parryCamera.Bind(null);
        if (validation != null)
        {
            StopCoroutine(validation); validation = null;
            Application.targetFrameRate = savedFrameRate; QualitySettings.vSyncCount = savedVSync;
            ValidationReport = "Interrupted";
        }
        Rector?.DefensiveParryAttack?.ResetExecution();
        Ally?.DefensiveParry?.Cancel();
        if (validationParryProfile != null) Destroy(validationParryProfile);
        validationParryProfile = null;
    }
}
