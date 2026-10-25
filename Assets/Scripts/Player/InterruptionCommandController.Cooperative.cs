using System;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed partial class InterruptionCommandController
{
    public CooperativeParrySession ActiveCooperativeParry { get; private set; }
    public string ParryBindingLabel { get; internal set; } = "Parry";
    public event Action<CooperativeParrySession> CooperativeParryStarted;

    public InterruptionCommandResult TryExecuteParryInput(double eventTime)
    {
        if (playerContext == null || playerContext.stateHub == null ||
            !playerContext.stateHub.GetAdmission(CharacterAction.Parry).Allowed) return InterruptionCommandResult.SkillRejected;
        return ActiveCooperativeParry != null
            ? (ActiveCooperativeParry.PressAt(eventTime) ? InterruptionCommandResult.Success : InterruptionCommandResult.SkillRejected)
            : TryExecuteInterruptionCommand();
    }

    internal void SetCooperativeSession(CooperativeParrySession session)
    {
        AcceptParryCommand();
        ActiveCooperativeParry = session;
        var input = playerContext.GetComponentInChildren<PlayerInput>(true);
        var action = input != null ? input.actions?.FindAction("Parry") : null;
        if (action != null) ParryBindingLabel = action.GetBindingDisplayString();
        CooperativeParryHud.Ensure(playerContext, this);
        CooperativeParryStarted?.Invoke(session);
    }
    internal void ClearCooperativeSession(CooperativeParrySession session)
    {
        if (ReferenceEquals(ActiveCooperativeParry, session)) ActiveCooperativeParry = null;
    }
    internal bool TrySelectCooperativeAlly(DefensiveParryAttack attack, out DefensiveParryController selected)
        => TrySelectCooperativeAlly(attack, out selected, out _);

    internal bool TrySelectCooperativeAlly(DefensiveParryAttack attack, out DefensiveParryController selected, out string reason)
    {
        selected = null;
        reason = "Cooperative command unavailable or another session active";
        if (!defensiveParryEnabled || playerContext == null || playerContext.fieldAllyManager == null ||
            ActiveCooperativeParry != null || !attack.CanAcceptCommand(playerContext)) return false;
        int bestRole = int.MaxValue;
        reason = "No Cooperative Ally in party";
        foreach (var member in playerContext.fieldAllyManager.RegisteredMembers)
        {
            if (member == null || member.ActorRole == ChainActorRole.Player || member.ActorContext == null ||
                member.ActorContext.TargetIdentity != AITargetIdentity.Companion || (int)member.ActorRole >= bestRole) continue;
            var guard = member.ActorContext.DefensiveParry;
            if (guard == null) { reason = "Party Ally has no Parry controller"; continue; }
            if (!attack.TryPlanCooperative(playerContext, guard, out _, out _, out _, out _, out string candidateReason))
            { reason = candidateReason; continue; }
            selected = guard; bestRole = (int)member.ActorRole;
        }
        if (selected != null) reason = "Ready";
        return selected != null;
    }
    void OnDisable()
    {
        ClearParryOffers();
        ActiveCooperativeParry?.Cancel();
    }
}
