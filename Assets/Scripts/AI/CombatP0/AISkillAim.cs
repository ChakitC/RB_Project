/// <summary>Graph-local handoff from a completed turn to the cast and its windup observer.</summary>
public sealed class AISkillAim
{
    public readonly SkillTargetHandle Target;
    public int? RequestId { get; private set; }

    // Graph Designer constructs a default value when deserializing shared variables.
    public AISkillAim() : this(null) { }
    public AISkillAim(CharacteContext target) => Target = SkillTargetHandle.For(target);

    public void RecordCast(int requestId) => RequestId = requestId;
}
