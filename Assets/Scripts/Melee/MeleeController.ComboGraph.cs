using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class MeleeController
{
    CharacterStats _graphOwner;
    int _graphLife;
    public bool IsGraphActive => _session.IsActive && _session.IsGraph;
    public string CurrentGraphNodeId => IsGraphActive ? _session.CurrentNodeId : ComboGraphEdge.Start;
    public SkillDefinition ActiveGraph => IsGraphActive ? _session.Combo : null;
    public SkillComboStep CurrentGraphStep => IsGraphActive ? _session.CurrentStep : default;

    void Update()
    {
        if (!IsGraphActive || _changingStep) return;
        if (ctx == null || ctx.baseStats != _graphOwner || ctx.LifeGeneration != _graphLife || ctx.stateHub == null ||
            !ctx.stateHub.CanContinue(IsMeleeActionActive ? CharacterAction.Melee : CharacterAction.Skill)) InterruptMelee();
    }

    public bool TryStartGraph(SkillDefinition graph, string nodeId, double inputTime)
    {
        ResolveRefs();
        if (_session.IsActive || !isActiveAndEnabled || ctx == null || brain == null || stateHub == null ||
            ctx.SkillManager == null || graph == null || !graph.ValidateComboGraph(ctx.baseStats, out _) ||
            !_session.StartGraph(graph, nodeId, inputTime)) return false;
        _graphOwner = ctx.baseStats;
        _graphLife = ctx.LifeGeneration;
        if (!PlayCurrentStep()) return false;
        if (IsMeleeActionActive) stateHub.ReportMeleeStarted(CurrentMeleeType);
        return true;
    }

    public bool TryQueueGraphEdge(ComboGraphEdge edge, double inputTime)
    {
        if (!IsGraphActive || _changingStep || edge == null || edge.from != CurrentGraphNodeId ||
            ctx.baseStats != _graphOwner || !brain.TryGetSkillAnimationPhase(_requestId, out var phase, out float time) ||
            phase != SkillAnimationPhase.Hit) return false;
        return _session.QueueGraphChoice(edge.to, inputTime, time);
    }

    public bool TryReleaseGraphSkill(InputControl control)
    {
        if (!IsGraphActive || IsMeleeActionActive || ctx.baseStats != _graphOwner ||
            !brain.IsAerialSkillActive || (!brain.IsAerialSkillStart && !brain.IsAerialSkillLoop) ||
            !SkillDefinition.MatchesGraphButton(_session.CurrentStep.graphReleaseButtons, control)) return false;
        // Consume the authored release button even if the cast is temporarily unable to advance.
        ctx.SkillManager.TryReleaseGraphSkill(_session.CurrentStep.executionSkill);
        return true;
    }
}
