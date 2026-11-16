using UnityEngine;

public partial class CharacterSkillManager
{
    internal SkillCastStartResult TryStartGraphStep(SkillComboStep step)
    {
        CacheReferences();
        if (ctx == null || ctx.stateHub == null || animDriver == null || skillUser == null ||
            step.executionSkill == null || step.executionSkill.IsCombo ||
            !ComboGraphUpgradeResolver.TryCreateSnapshot(ctx, step, out var upgrades, out _))
            return new SkillCastStartResult(SkillCastStartKind.Rejected, 0);
        bool melee = step.graphKind == ComboNodeKind.Melee;
        CharacterAction action = melee ? CharacterAction.Melee : CharacterAction.Skill;
        var admission = ctx.stateHub.GetAdmission(action);
        if (!admission.Allowed) return new SkillCastStartResult(SkillCastStartKind.Rejected, 0);
        // Per-execution instance: a graph's unselected upgrade option must never replace a slot or Helper snapshot.
        // Free execution does not bind, resize or reserve the ordinary skill's shared charge pool.
        var runtime = new SkillInstance { def = step.executionSkill, upgradeSnapshot = upgrades };
        CharacterStats owner = ctx.baseStats;
        int life = ctx.LifeGeneration;
        CharacteContext target = null;
        if (ctx is PlayerContext player) player.Targeting?.TryGetTarget(out target);
        var handle = SkillTargetHandle.For(target);
        EnsureCastOrchestrator();
        return castOrchestrator.TryStartCast(new SkillCastRequest(runtime, skillUser, animDriver,
            canProceed: () => isActiveAndEnabled && ctx != null && ctx.baseStats == owner && ctx.LifeGeneration == life &&
                ctx.stateHub != null && ctx.stateHub.CanContinue(action),
            onAccepted: () => ctx.stateHub.ApplyAcceptedAction(admission),
            allowImmediateFallback: false, stampCooldown: false, costPolicy: SkillCastCostPolicy.IgnoreEnergyAndCharge,
            executionKind: melee ? SkillExecutionKind.BasicMelee : SkillExecutionKind.StandardSkill,
            meleeType: step.graphMeleeType, meleeChainWindow: step.chainWindowN,
            debugSource: "ComboGraph", primaryTarget: handle,
            facingSnapshot: melee ? default : CapturePlayerFacingSnapshot(runtime, handle), allowTargetRush: !melee));
    }

    internal bool TryReleaseGraphSkill(SkillDefinition skill) => animBrain != null && animBrain.TryRequestAerialCast(skill);
}
