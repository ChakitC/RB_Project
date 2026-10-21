#if UNITY_EDITOR
using UnityEngine;

// Cutscene VFX entry for a cutscene SkillDefinition (its CutsceneDef lives inline on the skill).
public sealed class CutsceneSkillVfxTimelineSource : CutsceneVfxTimelineSourceBase
{
    readonly SkillDefinition _skill;

    public CutsceneSkillVfxTimelineSource(SkillDefinition skill)
    {
        _skill = skill;
        LoadSavedCues();
    }

    protected override ScriptableObject Owner => _skill;
    protected override CutsceneDef Cutscene => _skill?.CutsceneDef;
}
#endif
