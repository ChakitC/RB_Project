using System.Text;
using UnityEngine;

public sealed partial class InterruptionCommandController
{
    [UnityEngine.Serialization.FormerlySerializedAs("logDefensiveBlock")]
    [Header("Defensive Parry Diagnostics")]
    [Tooltip("Log each command's rejected candidates and accepted guard lifecycle to Console and a session file. Does not change Parry eligibility.")]
    public bool logDefensiveParry;

    public void LogDefensiveParry(string message)
    {
        if (logDefensiveParry) DefensiveParryDiagnostics.Write(message, this);
    }

    [ContextMenu("Open Defensive Parry Log Folder")]
    public void OpenDefensiveParryLogFolder() => DefensiveParryDiagnostics.OpenFolder();

    [ContextMenu("Capture Defensive Parry State")]
    public void CaptureDefensiveParryState() => LogDefensiveParryAttempt(_attemptCounter, true);

    void LogDefensiveParryAttempt(int attempt, bool snapshot = false)
    {
        if (!logDefensiveParry) return;
        var text = new StringBuilder($"{(snapshot ? "Snapshot after attempt" : "Attempt")} {attempt} player='{playerContext?.name}' " +
            $"position={playerContext?.transform.position} enabled={defensiveParryEnabled} " +
            $"legacyExecuting={playerInterruptionController != null && playerInterruptionController.IsExecuting}");
        int enemies = 0;
        foreach (var actor in CharacterContextRegistry.ActiveContexts)
        {
            if (actor == null || actor.TargetIdentity != AITargetIdentity.Enemy) continue;
            enemies++;
            var attack = actor.DefensiveParryAttack;
            text.Append($"\n Enemy '{actor.name}' id={actor.GetInstanceID()} position={actor.transform.position}: ");
            if (attack == null) { text.Append("Missing DefensiveParryAttack"); continue; }
            text.Append(attack.DescribeParryCommand(playerContext));
            if (playerContext == null) continue;
            if (IsTooCloseForAllyParry(attack))
                text.Append($"\n  Ally Parry excluded: body gap={GetParryBodyGap(playerContext, attack.CasterContext):F2} m, threshold={allyParryMinimumDistance:F2} m.");
            var party = playerContext.fieldAllyManager;
            int allies = 0;
            if (party != null) foreach (var member in party.RegisteredMembers)
            {
                if (member == null || member.ActorRole == ChainActorRole.Player) continue;
                allies++;
                var ally = member.ActorContext;
                text.Append($"\n  Ally '{ally?.name}' character='{ally?.baseStats?.characterName}' role={member.ActorRole} busy={member.IsBusy} " +
                    $"reserved={member.IsReserved} knockback={member.IsInKnockback}: ");
                text.Append(ally is AllyContext && ally.DefensiveParry != null
                    ? ally.DefensiveParry.DescribeParryReadiness(playerContext, attack)
                    : "Missing actor/DefensiveParryController");
            }
            if (allies == 0) text.Append("\n  No registered companion candidates");
            text.Append("\n  Player fallback: " + (playerContext.DefensiveParry != null
                ? playerContext.DefensiveParry.DescribeParryReadiness(playerContext, attack)
                : "Missing DefensiveParryController"));
        }
        if (enemies == 0) text.Append("\n No active enemy contexts");
        LogDefensiveParry(text.ToString());
    }
}
