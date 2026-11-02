#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Animancer;
using UnityEditor;
using UnityEngine;

public sealed class SkillRushVfxTimelineSource : IAnimationVfxTimelineSource, IAnimationAudioTimelineSource
{
    readonly SkillDefinition skill;
    readonly bool start;
    public SkillRushVfxTimelineSource(SkillDefinition skill, string entryId)
    { this.skill = skill; start = entryId == SkillTargetRushSettings.StartEntry; }
    public ScriptableObject SourceAsset => skill;
    public string EntryId => start ? SkillTargetRushSettings.StartEntry : SkillTargetRushSettings.LoopEntry;
    public string DisplayName => skill.name + (start ? " / Start" : " / Loop");
    public ClipTransition Transition => start ? skill.TargetRush.startClip : skill.TargetRush.loopClip;
    AnimationVfxTrack Track => start ? skill.TargetRush.startVfx : skill.TargetRush.loopVfx;
    public AnimationAudioTrack AudioTrack => start ? skill.TargetRush.startAudio : skill.TargetRush.loopAudio;
    public int MarkerCount => AnimationVfxTimelineSourceFactory.CountMarkers(Transition);
    public IReadOnlyList<AnimationVfxTimelineLane> Lanes => Array.Empty<AnimationVfxTimelineLane>();
    public float PointValue => 0f;
    public Vector2 RangeValue => default;
    public int CueCount => Track?.CueCount ?? 0;
    public IAnimationVfxCue GetCue(int index) => Track?.GetCue(index);
    public void SetPointValue(float value) { }
    public void SetRangeValue(Vector2 value) { }
    public void ReplaceCues(IReadOnlyList<AnimationVfxCue> cues)
    {
        Undo.RecordObject(skill, "Edit Rush VFX");
        if (start) (skill.TargetRush.startVfx ??= new()).ReplaceCues(cues);
        else (skill.TargetRush.loopVfx ??= new()).ReplaceCues(cues);
        EditorUtility.SetDirty(skill);
    }
    public void MoveCueIndex(int oldCueIndex, int newCueIndex)
    { Undo.RecordObject(skill, "Move Rush VFX"); Track?.MoveCueIndex(oldCueIndex, newCueIndex); EditorUtility.SetDirty(skill); }
    public void RemoveCueIndex(int cueIndex)
    { Undo.RecordObject(skill, "Remove Rush VFX"); Track?.RemoveCueIndex(cueIndex); EditorUtility.SetDirty(skill); }
    public void CollectValidationIssues(List<string> issues) => skill.TargetRush.CollectValidationIssues(issues);
    public void Save() { EditorUtility.SetDirty(skill); AssetDatabase.SaveAssetIfDirty(skill); }
}
#endif
