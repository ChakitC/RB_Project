using System.Collections;
using System.Text;
using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    IEnumerator ValidateProductionIntegration(StringBuilder report)
    {
        startDistance = 8; autoParry = false; ResetTrial();
        yield return new WaitForSecondsRealtime(1f);
        Player.Targeting.enabled = false;
        typeof(PlayerTargetingController).GetMethod("CommitTarget", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(Player.Targeting, new object[] { null });
        StartCharge();
        var facing = Rector.transform.rotation;
        Rector.transform.rotation = Quaternion.Euler(0, 90, 0);
        bool rejectsPassing = !Player.interruptionCommand.TrySelectDefensiveParryAttack(out _);
        Rector.transform.rotation = facing;
        yield return new WaitForSecondsRealtime(.05f);
        var readyCue = Player.GetComponentInChildren<DefensiveParryReadyCue>();
        bool selectsWithoutAim = Player.Targeting.CurrentTarget == null &&
            Player.interruptionCommand.TrySelectDefensiveParryAttack(out var automatic) && automatic == Rector.DefensiveParryAttack;
        bool cueAgrees = readyCue != null && readyCue.IsReady && readyCue.ReadyAttack == Rector.DefensiveParryAttack;
        float playerHp = Player.HealthSystem.currentHealth, allyHp = Ally.HealthSystem.currentHealth;
        var automaticResult = Player.interruptionCommand.TryExecuteInterruptionCommand();
        yield return new WaitForSecondsRealtime(3f);
        bool noAimImpact = automaticResult == InterruptionCommandResult.Success && Rector.DefensiveParryAttack.SuccessCount == 1 &&
            Mathf.Approximately(playerHp, Player.HealthSystem.currentHealth) && Mathf.Approximately(allyHp, Ally.HealthSystem.currentHealth);
        report.AppendLine($"{(rejectsPassing ? "PASS" : "FAIL")} automatic selection rejects a charge passing beside Player");
        report.AppendLine($"{(selectsWithoutAim && cueAgrees ? "PASS" : "FAIL")} no committed target: command and ready cue select the same incoming attack");
        report.AppendLine($"{(noAimImpact ? "PASS" : "FAIL")} normal command without aiming blocks once with no Player/Aires HP loss");

        startDistance = 8; autoParry = false; ResetTrial();
        yield return new WaitForSecondsRealtime(1f);
        var second = partySpawn.CurrentParty.GetActor(ChainActorRole.PartySlot2).Context as AllyContext;
        second.gameObject.SetActive(false);
        StartCharge();
        bool configured = partySpawn.CurrentParty.Actors.Count == 4 && Player.CharacterLoad != null &&
            Ally.CharacterLoad != null && Player.interruptionCommand.defensiveParryEnabled &&
            chargeSkill.defensiveParry != null && chargeSkill == Rector.DefensiveParryAttack.skill && LiveCamera != null;
        report.AppendLine($"{(configured ? "PASS" : "FAIL")} real party loader, skill, command and camera bindings");
        object reservation = new object();
        bool reserved = Ally.FieldAllyMember.TryReserve(reservation);
        bool blockedByReservation = reserved && Rector.DefensiveParryAttack.CanRequestParry(Player) &&
            Player.interruptionCommand.TrySelectDefensiveParryDefender(Rector.DefensiveParryAttack, out var fallback) &&
            fallback == Player.DefensiveParry;
        Ally.FieldAllyMember.ReleaseReservation(reservation);
        report.AppendLine($"{(blockedByReservation ? "PASS" : "FAIL")} reserved companion selects Player fallback");
        var originalDefinition = Ally.baseStats;
        var unsupported = Instantiate(originalDefinition); unsupported.defensiveParry = null;
        Ally.baseStats = unsupported;
        bool noCapability = Rector.DefensiveParryAttack.CanRequestParry(Player) &&
            Player.interruptionCommand.TrySelectDefensiveParryDefender(Rector.DefensiveParryAttack, out fallback) &&
            fallback == Player.DefensiveParry;
        Ally.baseStats = originalDefinition; Destroy(unsupported);
        report.AppendLine($"{(noCapability ? "PASS" : "FAIL")} unsupported companion selects Player fallback");
        int layers = Ally.rb != null ? Ally.rb.excludeLayers.value : 0;
        bool vulnerable = !Ally.HealthSystem.IsInvincible;
        var result = Rector.DefensiveParryAttack.RequestParry(Player);
        bool protectedGuard = result == InterruptionCommandResult.Success && vulnerable && Ally.HealthSystem.IsInvincible && Player.HealthSystem.IsInvincible &&
            (Ally.rb == null || Ally.rb.excludeLayers.value == layers);
        report.AppendLine($"{(protectedGuard ? "PASS" : "FAIL")} parry protects damage while keeping collision eligibility");
        Player.interruptionCommand.defensiveParryEnabled = false;
        yield return null;
        bool toggleClean = !Ally.DefensiveParry.IsExecuting && !Ally.FieldAllyMember.IsReserved;
        report.AppendLine($"{(toggleClean ? "PASS" : "FAIL")} disabling feature cancels accepted parry and releases reservation");

        ResetTrial(); yield return new WaitForSecondsRealtime(1f);
        bool shotSeen = false; Vector3 arrival = Vector3.zero;
        Ally.DefensiveParry.Arrived += guard => { arrival = guard.transform.position; };
        float recoil = 0f;
        StartCharge(); Rector.DefensiveParryAttack.RequestParry(Player);
        float deadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < deadline)
        {
            shotSeen |= LiveCamera != null && LiveCamera.IsDefensiveParryShotActive;
            if (arrival != Vector3.zero && Ally.DefensiveParry.IsExecuting)
                recoil = Mathf.Max(recoil, arrival.z - Ally.transform.position.z);
            yield return null;
        }
        bool slid = Rector.DefensiveParryAttack.SuccessCount == 1 && recoil > 0.05f && recoil <= 1.55f;
        report.AppendLine($"{(slid ? "PASS" : "FAIL")} production trigger footprint recoil={recoil:0.###}m");
        report.AppendLine($"{(shotSeen && CameraReturned ? "PASS" : "FAIL")} production Cinemachine shot enters and returns");

        // Another caster may reuse the same request number, but cannot intercept this guard.
        ResetTrial(); yield return new WaitForSecondsRealtime(1f);
        second = partySpawn.CurrentParty.GetActor(ChainActorRole.PartySlot2).Context as AllyContext;
        second.gameObject.SetActive(false);
        var other = Instantiate(rectorPrefab, new Vector3(3, 0, 8), Quaternion.Euler(0,180,0), actors).GetComponent<EnemyContext>();
        other.ResolveReferences(); PauseAI(other);
        yield return null;
        StartCharge(); Rector.DefensiveParryAttack.RequestParry(Player);
        other.SkillManager.TryStartExternalSkill(chargeSkill, "ParryIsolationValidation", usePlanarRootMotion:true, primaryTarget:SkillTargetHandle.For(Player));
        bool isolated = !Ally.DefensiveParry.IsReadyFor(other.DefensiveParryAttack, Ally.DefensiveParry.RequestId) &&
            other.DefensiveParryAttack.RequestParry(Player) != InterruptionCommandResult.Success;
        report.AppendLine($"{(isolated ? "PASS" : "FAIL")} equal request ids on different casters cannot steal guard");
        other.gameObject.SetActive(false);
        // Replacement must cancel synchronously for contact eligibility and release on Update.
        originalDefinition = Ally.baseStats;
        unsupported = Instantiate(originalDefinition); unsupported.defensiveParry = null;
        Ally.baseStats = unsupported;
        bool rejectedStale = !Ally.DefensiveParry.IsReadyFor(Rector.DefensiveParryAttack, Ally.DefensiveParry.RequestId);
        yield return null;
        bool swapped = rejectedStale && !Ally.DefensiveParry.IsExecuting && !Ally.FieldAllyMember.IsReserved;
        Ally.baseStats = originalDefinition; Destroy(unsupported);
        report.AppendLine($"{(swapped ? "PASS" : "FAIL")} party character replacement invalidates accepted session");

        ResetTrial(); yield return new WaitForSecondsRealtime(1f);
        Ally.BehaviorTree.enabled = true;
        if (Ally.AgentMoveDriver != null) Ally.AgentMoveDriver.enabled = true;
        StartCharge();
        var liveResult = Rector.DefensiveParryAttack.RequestParry(Player);
        bool suspended = liveResult == InterruptionCommandResult.Success && !Ally.BehaviorTree.enabled &&
            (Ally.AgentMoveDriver == null || !Ally.AgentMoveDriver.enabled);
        yield return new WaitForSecondsRealtime(2f);
        bool resumed = Ally.BehaviorTree.enabled && (Ally.AgentMoveDriver == null || Ally.AgentMoveDriver.enabled) &&
            !Ally.FieldAllyMember.IsReserved && !Ally.DefensiveParry.IsExecuting;
        report.AppendLine($"{(suspended && resumed ? "PASS" : "FAIL")} active companion AI suspends and resumes after its own reaction");
        yield return ValidateReactionClocks(report);
    }

    IEnumerator ValidateReactionClocks(StringBuilder report)
    {
        foreach (bool exempt in new[] { false, true })
        {
            startDistance = 8; autoParry = false; ResetTrial();
            yield return new WaitForSecondsRealtime(1f);
            var guard = Ally;
            var enemy = Rector;
            int slow = 0, pause = 0;
            if (exempt) { guard.PushWorldSlowExemption(); enemy.PushWorldSlowExemption(); }
            try
            {
                StartCharge();
                var command = Player.interruptionCommand.TryExecuteInterruptionCommand();
                float deadline = Time.realtimeSinceStartup + 3f;
                while (guard.AnimBrain.ParryPhase != ParryAnimationPhase.Impact && Time.realtimeSinceStartup < deadline)
                    yield return null;
                bool impacted = guard.AnimBrain.ParryPhase == ParryAnimationPhase.Impact;
                Vector3 origin = guard.transform.position;
                slow = TimeSlowManager.Instance.StartSlow(.25f, 10f, AnimationCurve.Constant(0, 1, 1));
                GlobalTimeScaleManager.Instance.RequestHitLag(.15f, .1f, AnimationCurve.Constant(0, 1, 1));
                yield return new WaitForSecondsRealtime(.7f);
                float recoil = Vector3.Distance(origin, guard.transform.position);
                bool matched = exempt
                    ? !enemy.KnockbackMotor.IsActive && !guard.DefensiveParry.IsExecuting
                    : enemy.KnockbackMotor.IsActive && guard.AnimBrain.ParryPhase == ParryAnimationPhase.Impact && recoil > .05f && recoil < 1f;
                if (!exempt)
                {
                    pause = GlobalTimeScaleManager.Instance.AcquirePauseToken();
                    yield return null;
                    Vector3 guardPaused = guard.transform.position, enemyPaused = enemy.transform.position;
                    yield return new WaitForSecondsRealtime(.2f);
                    bool held = Vector3.Distance(guardPaused, guard.transform.position) < .001f &&
                        Vector3.Distance(enemyPaused, enemy.transform.position) < .001f && enemy.KnockbackMotor.IsActive &&
                        guard.AnimBrain.ParryPhase == ParryAnimationPhase.Impact;
                    report.AppendLine($"{(impacted && held ? "PASS" : "FAIL")} pause holds Parry recoil and knockback during World Slow");
                    GlobalTimeScaleManager.Instance.ReleasePauseToken(pause); pause = 0;
                }
                TimeSlowManager.Instance.StopSlow(slow); slow = 0;
                yield return new WaitForSecondsRealtime(2f);
                bool clean = !guard.DefensiveParry.IsExecuting && !guard.FieldAllyMember.IsReserved &&
                    !enemy.KnockbackMotor.IsActive && CameraReturned;
                report.AppendLine($"{(command == InterruptionCommandResult.Success && impacted && matched && clean ? "PASS" : "FAIL")} reaction clocks WorldSlow+HitLag exempt={exempt} matched={matched} recoil={recoil:0.###} clean={clean}");
            }
            finally
            {
                if (pause != 0) GlobalTimeScaleManager.Instance.ReleasePauseToken(pause);
                if (slow != 0) TimeSlowManager.Instance.StopSlow(slow);
                if (exempt) { guard.PopWorldSlowExemption(); enemy.PopWorldSlowExemption(); }
            }
        }

        ResetTrial(); yield return new WaitForSecondsRealtime(1f);
        int playerSlow = TimeSlowManager.Instance.StartSlow(.1f, 10f, AnimationCurve.Constant(0, 1, 1));
        try
        {
            Vector3 before = Player.transform.position;
            var push = KnockbackData.FromOrigin(before + Vector3.forward, before, 1f, .4f, ImpactReactionKind.MiniStun, true, null);
            bool accepted = Player.KnockbackMotor.ApplyKnockback(push, forceReplace: true);
            yield return new WaitForSecondsRealtime(.7f);
            bool finished = !Player.KnockbackMotor.IsActive && Vector3.Distance(before, Player.transform.position) > .9f;
            report.AppendLine($"{(accepted && !Player.UsesWorldSlow && finished ? "PASS" : "FAIL")} Player knockback respects World Slow exemption");
        }
        finally { TimeSlowManager.Instance.StopSlow(playerSlow); }
    }
}
