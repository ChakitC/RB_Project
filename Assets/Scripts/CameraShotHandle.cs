public enum GameplayCameraShot
{
    Gameplay, Parry, FollowUp, Npc, StageIntro, SkillCutscene, Dialogue
}

public enum CameraShotEnd
{
    BlendOut, HoldAndBlend, Immediate
}

/// <summary>A single grant. Identity stays unique even when an owner requests the same shot twice.</summary>
public sealed class CameraShotHandle
{
    internal CameraShotHandle(object owner, GameplayCameraShot kind)
    {
        Owner = owner;
        Kind = kind;
    }

    internal object Owner { get; }
    public GameplayCameraShot Kind { get; }
}
