using Opsive.GraphDesigner.Runtime.Variables;
using Opsive.BehaviorDesigner.Runtime.Tasks;
using Opsive.BehaviorDesigner.Runtime.Tasks.Conditionals;

[Opsive.Shared.Utility.Category("AI/Combat")]
public sealed class HasSelfStatusEffect : Conditional
{
    public SharedVariable<CharacteContext> context;
    public StatusEffectDef effect;
    public bool waitForCurrentSkill;
    public override TaskStatus OnUpdate()
    {
        var actor = AIContextBinding.Read(context);
        return actor != null && (!waitForCurrentSkill || actor.AnimBrain == null || !actor.AnimBrain.IsSkillPlaybackActive) &&
            actor.StatusEffects != null && actor.StatusEffects.HasEffect(effect)
            ? TaskStatus.Success : TaskStatus.Failure;
    }
    public override TaskStatus OnReevaluateUpdate() => OnUpdate();
}
