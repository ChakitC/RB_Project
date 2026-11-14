using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// Scene-local sequencing only: damage, input, receiver selection and Parry remain gameplay-owned.
[RequireComponent(typeof(DefensiveParryTestHarness))]
public sealed class ThreeBeatParryTestController : MonoBehaviour
{
    public SkillDefinition[] beats = new SkillDefinition[3];
    public float meleeDistance = 2.8f;
    public float recoveryGap = .35f;
    public int Beat { get; private set; }
    public bool Running => round != null;
    public string Status { get; private set; } = "Ready";
    public string Results { get; private set; } = "";
    public string Receiver { get; private set; } = "Waiting";
    DefensiveParryTestHarness harness;
    Coroutine round;
    EnemyContext enemy;
    PlayerContext player;
    bool moving, previousDriverEnabled;
    float previousStoppingDistance;
    string failure;
    float playerHp, allyHp;
    void Awake() => harness = GetComponent<DefensiveParryTestHarness>();

    public void StartRound()
    {
        if (!Application.isPlaying || Running || harness.IsResetting) return;
        if (beats == null || beats.Length != 3 || System.Array.Exists(beats, b => b == null))
        { Status = "Assign all three test skills."; return; }
        enemy = harness.Rector; player = harness.Player;
        if (!Alive() || enemy.SkillManager == null) { Status = "Wait for actors to spawn."; return; }
        harness.autoParry = false;
        harness.SetTestControlsOpen(false);
        Beat = 0; Results = ""; Receiver = "Waiting"; failure = null;
        playerHp = player.HealthSystem.currentHealth;
        allyHp = harness.Ally != null ? harness.Ally.HealthSystem.currentHealth : 0;
        round = StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        // Always yield once so even an early failure clears the stored coroutine handle.
        yield return null;
        for (int i = 0; i < beats.Length && failure == null; i++)
        {
            Beat = i + 1;
            Status = $"Beat {Beat}/3: waiting for recovery";
            float elapsed = 0f;
            while (!Ready() && failure == null)
            {
                CheckActors(); elapsed += Delta;
                if (elapsed > 15f) failure = "Actor recovery timed out";
                yield return null;
            }
            if (failure != null) break;
            if (i > 0)
            {
                elapsed = 0;
                while (elapsed < recoveryGap && failure == null)
                { CheckActors(); elapsed += Delta; yield return null; }
                if (failure == null) yield return FollowIntoRange();
            }
            if (failure != null) break;
            Vector3 direction = player.transform.position - enemy.transform.position; direction.y = 0;
            if (direction.sqrMagnitude > .001f) enemy.transform.rotation = Quaternion.LookRotation(direction);
            harness.chargeSkill = beats[i];
            int successes = enemy.DefensiveParryAttack.SuccessCount;
            float hp = player.HealthSystem.currentHealth;
            Receiver = "Waiting";
            var result = enemy.SkillManager.TryStartExternalSkill(beats[i], "ThreeBeatParryTest",
                usePlanarRootMotion: true, primaryTarget: SkillTargetHandle.For(player),
                onCancelled: (_, reason) =>
                {
                    if (reason != SkillCastCancelReason.Parried) failure = "Skill cancelled: " + reason;
                }, onExecutionFailed: (_, reason) => failure = "Skill execution failed: " + reason);
            if (!result.Started) { failure = "Skill rejected: " + beats[i].name; break; }
            Status = $"Beat {Beat}/3: " + (i == 0 ? "Windup / charge" : "Melee");
            elapsed = 0;
            do
            {
                var guard = enemy.DefensiveParryAttack.Defender;
                if (guard != null) Receiver = guard.ActorContext == player ? "Player" : guard.ActorContext.name;
                CheckActors(); elapsed += Delta;
                if (elapsed > 15f) failure = "Skill playback timed out";
                yield return null;
            }
            while (failure == null && (enemy.AnimBrain.TryGetActiveSkillNormalizedTime(result.RequestId, out _) || !Ready()));
            if (!Alive()) break;
            bool parried = enemy.DefensiveParryAttack.SuccessCount > successes;
            Results += $"{Beat}/3: {(parried ? "Parried" : "Not parried")} | {Receiver} | Player damage {hp - player.HealthSystem.currentHealth:0.#}\n";
        }
        StopFollowing();
        if (failure != null) CleanupCombat();
        Status = failure == null ? "Finished — R resets, C repeats" : "Stopped: " + failure;
        round = null;
    }

    float Delta => enemy != null && enemy.UsesWorldSlow ? TimeSlowManager.Instance.WorldDeltaTime : Time.deltaTime;
    bool Alive() => enemy != null && player != null && enemy.HealthSystem != null && player.HealthSystem != null &&
        enemy.HealthSystem.IsAlive && player.HealthSystem.IsAlive;
    void CheckActors()
    {
        if (!Alive() || harness.Rector != enemy || harness.Player != player) failure = "Actor unavailable";
        else if (CutsceneDirector.IsCinematicPlaying || NpcPresentationController.IsActive) failure = "Cinematic takeover";
    }
    bool Ready()
    {
        if (!Alive() || enemy.AnimBrain == null || player.AnimBrain == null) return false;
        if (enemy.SkillManager.TryGetActiveCast(out _) || enemy.DefensiveParryAttack.OwnsCurrentSkill) return false;
        if (enemy.KnockbackMotor != null && enemy.KnockbackMotor.IsActive ||
            player.KnockbackMotor != null && player.KnockbackMotor.IsActive) return false;
        if (player.stateHub != null && (!player.stateHub.GetAdmission(CharacterAction.Parry).Allowed ||
            !player.stateHub.CanUseSkill() || !player.stateHub.CanMove())) return false;
        if (!CharacterAnimationTransitionPolicy.CanStart(player.AnimBrain.CurrentAnimationMode, CharacterAnimationMode.Parry,
            CharacterAnimationTransitionReason.NormalCommand, player.AnimBrain.IsDowned)) return false;
        if (GameplayCameraController.Instance != null && !GameplayCameraController.Instance.GameplayInputEnabled) return false;
        if (Beat > 0 && !enemy.SkillManager.CanStartExternalSkill(beats[Beat - 1], SkillCastCostPolicy.Normal)) return false;
        foreach (var actor in harness.partySpawn.CurrentParty.Actors)
            if (actor.Context != null && actor.Context.DefensiveParry != null && actor.Context.DefensiveParry.IsExecuting) return false;
        return true;
    }

    IEnumerator FollowIntoRange()
    {
        var agent = enemy.Agent;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
        { failure = "Enemy is not on NavMesh"; yield break; }
        previousStoppingDistance = agent.stoppingDistance;
        previousDriverEnabled = enemy.AgentMoveDriver != null && enemy.AgentMoveDriver.enabled;
        moving = true;
        if (enemy.AgentMoveDriver != null) enemy.AgentMoveDriver.enabled = true;
        agent.stoppingDistance = meleeDistance;
        Status = $"Beat {Beat}/3: following into melee range";
        var path = new NavMeshPath();
        float elapsed = 0f, repath = 0f;
        while (failure == null)
        {
            CheckActors();
            if (failure != null) break;
            Vector3 offset = player.transform.position - enemy.transform.position; offset.y = 0;
            if (offset.magnitude <= meleeDistance + .1f) break;
            if (repath <= 0f)
            {
                if (!agent.CalculatePath(player.transform.position, path) || path.status != NavMeshPathStatus.PathComplete)
                { failure = "No complete path to Player"; break; }
                agent.isStopped = false;
                if (!agent.SetPath(path)) { failure = "Follow path rejected"; break; }
                repath = .2f;
            }
            elapsed += Delta; repath -= Delta;
            if (elapsed > 8f) failure = "Follow obstructed or timed out";
            yield return null;
        }
        StopFollowing();
    }
    void StopFollowing()
    {
        if (!moving) return;
        moving = false;
        if (enemy == null) return;
        if (enemy.Agent != null && enemy.Agent.enabled && enemy.Agent.isOnNavMesh)
        { enemy.Agent.isStopped = true; enemy.Agent.ResetPath(); enemy.Agent.stoppingDistance = previousStoppingDistance; }
        if (enemy.AgentMoveDriver != null) enemy.AgentMoveDriver.enabled = previousDriverEnabled;
    }
    void CleanupCombat()
    {
        enemy?.SkillManager?.TryCancelActiveCast(SkillCastCancelReason.Disabled);
        enemy?.DefensiveParryAttack?.ResetExecution();
        if (harness.partySpawn != null && harness.partySpawn.CurrentParty != null)
            foreach (var actor in harness.partySpawn.CurrentParty.Actors) actor.Context?.DefensiveParry?.Cancel();
    }
    public void CancelRound()
    {
        if (round != null) StopCoroutine(round);
        round = null;
        StopFollowing(); CleanupCombat();
        Status = "Ready — C starts a new round"; Beat = 0;
        Results = ""; Receiver = "Waiting";
        enemy = null; player = null;
    }
    void OnDisable() { if (harness != null) CancelRound(); }
    public void DrawPanel()
    {
        float width = Mathf.Min(460, Screen.width - 30);
        GUILayout.BeginArea(new Rect(Screen.width - width - 15, 15, width, Mathf.Min(650, Screen.height - 30)), GUI.skin.box);
        GUILayout.Label("THREE BEAT PARRY — Charge / Melee / Melee");
        if (GUILayout.Button(harness.TestControlsOpen ? "F1: Resume control" : "F1: Release mouse"))
            harness.SetTestControlsOpen(!harness.TestControlsOpen);
        GUILayout.Label("C: Start combo   R: Reset   Parry: current gameplay binding");
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && !Running && !harness.IsResetting;
        harness.DrawPlayerSelection();
        harness.DrawTestFacingControls();
        if (GUILayout.Button("Start combo")) StartRound();
        GUI.enabled = enabled;
        if (GUILayout.Button("Reset")) harness.ResetTrial();
        GUILayout.Label(Status);
        GUILayout.Label($"Receiver: {Receiver}");
        GUILayout.Label(Results);
        if (player != null) GUILayout.Label($"Player HP lost: {playerHp - player.HealthSystem.currentHealth:0.#}");
        if (harness.Ally != null && player != null) GUILayout.Label($"Ally HP lost: {allyHp - harness.Ally.HealthSystem.currentHealth:0.#}");
        GUILayout.EndArea();
    }
}
