using UnityEngine;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;

[Opsive.Shared.Utility.Category("Ally/Follow")]
[Opsive.Shared.Utility.Description("Moves an ally to its stable party formation slot.")]
public class MoveToFormationSlotNavMesh : Action
{
    public SharedVariable<CharacteContext> context;
    public SharedVariable<bool> InCombat;
    public SharedVariable<GameObject> player;
    public SharedVariable<FormationFollowState> formationState = new();

    readonly PartyFormationFollowRuntime _formationRuntime = new();
    bool resuming;

    public override void OnBehaviorTreeStarted()
    {
        if (!resuming && formationState != null) formationState.Value = null;
        resuming = false;
    }

    public override void OnBehaviorTreeStopped(bool paused)
    {
        resuming = paused;
        if (!paused) _formationRuntime.Reset();
    }

    public override void OnStart()
    {
        _formationRuntime.TryBegin(AIContextBinding.Read(context), ResolvePlayerObject(), InCombat);
    }

    public override TaskStatus OnUpdate()
    {
        var ctx = AIContextBinding.Read(context);
        return _formationRuntime.TryTick(ctx, ResolvePlayerObject(), InCombat, out TaskStatus status,
                FormationFollowState.Resolve(formationState, ctx), splitWarp: true)
            ? status
            : TaskStatus.Failure;
    }

    public override void OnEnd()
    {
        _formationRuntime.End();
    }

    public override void Reset()
    {
        _formationRuntime.Reset();
        player = null;
    }

    protected virtual GameObject ResolvePlayerObject()
    {
        return player != null ? player.Value : null;
    }
}
