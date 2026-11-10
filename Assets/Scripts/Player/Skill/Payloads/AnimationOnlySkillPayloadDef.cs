/// <summary>
/// Explicitly opts a skill into animation-only execution while its gameplay effects are unauthored.
/// The skill request owns playback; this payload does not create hitboxes or apply damage.
/// </summary>
public sealed class AnimationOnlySkillPayloadDef : SkillPayloadDef
{
    public override SkillExecutionResult ExecuteWithResult(SkillCastContext context)
    {
        if (context == null || context.AnimBrain == null || context.RequestId <= 0 ||
            context.SkillDef == null || context.SkillDef.skillClip == null || !context.SkillDef.skillClip.IsValid)
        {
            return SkillExecutionResult.Failed(
                SkillExecutionFailureReason.MissingRuntimeContext,
                "Animation-only execution requires a skill animation request and a valid clip.");
        }

        return SkillExecutionResult.Succeeded;
    }
}
