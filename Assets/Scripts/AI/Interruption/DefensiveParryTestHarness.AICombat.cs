using System.Collections.Generic;
using Opsive.BehaviorDesigner.Runtime;
using UnityEngine;

public sealed partial class DefensiveParryTestHarness
{
    bool combatTabOpen, fightStarted;
    bool allyAIEnabled = true;
    DefensiveParryTestEnemy combatEnemy;
    readonly HashSet<BehaviorTree> pausedAllyTrees = new();

    void StartFight()
    {
        if (!combatTabOpen || resetting || validation != null || combatEnemy == null) return;
        ClosePicker();
        fightStarted = true;
        ResetTrial();
    }

    void SetAllyAIEnabled(bool enabled)
    {
        if (allyAIEnabled == enabled) return;
        allyAIEnabled = enabled;
        if (enabled) ResumeAllyTrees();
        else PauseCombatAllies();
    }

    void PauseCombatAllies()
    {
        if (!fightStarted || partySpawn == null || partySpawn.CurrentParty == null) return;
        foreach (var actor in partySpawn.CurrentParty.Actors)
        {
            if (actor.Context is not AllyContext ally || ally.BehaviorTree == null || !ally.BehaviorTree.enabled) continue;
            pausedAllyTrees.Add(ally.BehaviorTree);
            ally.BehaviorTree.enabled = false;
            if (ally.agent != null && ally.agent.isActiveAndEnabled && ally.agent.isOnNavMesh)
                ally.agent.ResetPath();
        }
    }

    void ResumeAllyTrees()
    {
        foreach (var tree in pausedAllyTrees)
            if (tree != null) tree.enabled = true;
        pausedAllyTrees.Clear();
    }

    string CombatResult()
    {
        if (resetting || !fightStarted || Rector == null) return Status;
        var target = Rector.AITargetSensor != null ? Rector.AITargetSensor.ReadSnapshot.CurrentTargetContext : null;
        string targetName = target == null ? "Searching" : target == Player ? "Player" : target.name;
        string skill = Rector.SkillManager != null && Rector.SkillManager.TryGetActiveCast(out var cast) && cast.SkillDef != null
            ? SkillLabel(cast.SkillDef) : "Idle";
        return $"Target   {targetName}     Skill   {skill}";
    }
}
