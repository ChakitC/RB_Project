using UnityEngine;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Actions;
using Opsive.GraphDesigner.Runtime.Variables;

[Opsive.Shared.Utility.Category("Ally/Follow")]
[Opsive.Shared.Utility.Description("Catches up to the formation using utility warp playback, then releases control.")]
public sealed class WarpToFormation : Action
{
    public SharedVariable<CharacteContext> context;
    public SharedVariable<GameObject> player;
    public SharedVariable<bool> InCombat;
    public SharedVariable<FormationFollowState> formationState = new();
    readonly PartyFormationWarpRuntime runtime = new();
    AllyContext owner;
    int generation;
    TaskStatus result;
    bool resuming;

    public override void OnBehaviorTreeStarted()
    {
        if (!resuming && formationState != null) formationState.Value = null;
        resuming = false;
    }

    public override void OnBehaviorTreeStopped(bool paused)
    {
        resuming = paused;
        if (!paused) runtime.End();
    }

    public override void OnStart()
    {
        result = TaskStatus.Failure;
        owner = AIContextBinding.Read(context) as AllyContext;
        generation = owner != null ? owner.LifeGeneration : 0;
        var data = FormationFollowState.Resolve(formationState, owner);
        if (data == null || player == null || player.Value == null || owner.CharacterLoad == null) return;
        data.Tick(owner);
        if (!PartyFormationWarpRuntime.CanStart(owner, InCombat) || data.RetryRemaining > 0f) return;
        var target = CharacterContextModuleLookup.ResolveContext(player.Value.transform) as PlayerContext;
        var formation = target != null ? target.partyFormation : null;
        if (formation == null || owner.NavigationAgent == null) return;
        if (!data.WarpRequested && formation.TryGetSlotDestination(owner.CharacterLoad.PartyIndex,
            owner.NavigationAgent, out Vector3 destination) &&
            Vector3.ProjectOnPlane(owner.transform.position - destination, Vector3.up).magnitude > formation.TeleportDistance)
            data.Request("Distance");
        if (data.WarpRequested) result = runtime.Begin(owner, formation, InCombat, data);
    }

    public override TaskStatus OnUpdate()
    {
        if (!AIContextBinding.IsCurrent(context, owner, generation))
        { runtime.End(); return TaskStatus.Failure; }
        if (result == TaskStatus.Running) result = runtime.Tick();
        return result;
    }

    public override void OnEnd() => runtime.End();
    public override void Reset() => runtime.End();
}
