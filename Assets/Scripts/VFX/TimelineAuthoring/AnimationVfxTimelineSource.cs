#if UNITY_EDITOR
using System.Collections.Generic;
using Animancer;
using UnityEditor;
using UnityEngine;

public static class AnimationVfxTimelineSourceFactory
{
    public static IAnimationVfxTimelineSource Create(ScriptableObject asset, string entryId)
    {
        if (asset is SkillDefinition skill)
        {
            if (skill.IsCombo) return new SkillComboVfxTimelineSource(skill, entryId);
            if (skill.UsesTargetRush && (entryId == SkillTargetRushSettings.StartEntry || entryId == SkillTargetRushSettings.LoopEntry))
                return new SkillRushVfxTimelineSource(skill, entryId);
            if (string.Equals(entryId, "cutscene", System.StringComparison.Ordinal) && skill.IsCutsceneSkill)
                return new CutsceneSkillVfxTimelineSource(skill);
            return skill.IsCutsceneSkill
                ? (IAnimationVfxTimelineSource)new CombinedCutsceneSkillVfxTimelineSource(skill)
                : new SkillVfxTimelineSource(skill);
        }
        if (asset is CharacterAnimProfileSO profile)
            return new CharacterAnimProfileVfxTimelineSource(profile, entryId);
        if (asset is CutsceneDefSO cutsceneDef)
            return new CutsceneDefVfxTimelineSource(cutsceneDef);
        return null;
    }

    public static List<AnimationVfxTimelineEntry> GetEntries(ScriptableObject asset)
    {
        var entries = new List<AnimationVfxTimelineEntry>();
        if (asset is SkillDefinition comboSkill && comboSkill.IsCombo)
        {
            for (int i = 0; i < comboSkill.MeleeStepCount; i++)
            {
                var step = comboSkill.GetMeleeStep(i);
                if (string.IsNullOrWhiteSpace(step.EntryId)) continue;
                string clip = step.executionSkill?.skillClip?.Clip != null ? step.executionSkill.skillClip.Clip.name : "No Clip";
                entries.Add(new AnimationVfxTimelineEntry(step.EntryId, $"Step {i + 1}: {clip}"));
            }
        }
        else if (asset is SkillDefinition skill)
        {
            if (skill.UsesTargetRush)
            {
                entries.Add(new AnimationVfxTimelineEntry(SkillTargetRushSettings.StartEntry, "Start"));
                entries.Add(new AnimationVfxTimelineEntry(SkillTargetRushSettings.LoopEntry, "Loop"));
            }
            entries.Add(new AnimationVfxTimelineEntry("main", skill.UsesTargetRush ? "Hit" : "Main Skill"));
            if (skill.IsCutsceneSkill)
                entries.Add(new AnimationVfxTimelineEntry("cutscene", "Cutscene VFX"));
        }
        else if (asset is CharacterAnimProfileSO profile)
        {
            AddProfileEntry(entries, profile, CharacterAnimProfileSO.DashForwardVfxEntryId);
            AddProfileEntry(entries, profile, CharacterAnimProfileSO.DashBackwardVfxEntryId);
            AddProfileEntry(entries, profile, CharacterAnimProfileSO.ReloadVfxEntryId);
        }
        else if (asset is CutsceneDefSO)
        {
            entries.Add(new AnimationVfxTimelineEntry("cutscene", "Cutscene VFX"));
        }
        return entries;
    }

    static void AddProfileEntry(
        List<AnimationVfxTimelineEntry> entries,
        CharacterAnimProfileSO profile,
        string entryId)
    {
        profile.TryGetAnimationVfxEntry(entryId, out ClipTransition transition, out _);
        entries.Add(new AnimationVfxTimelineEntry(
            entryId,
            CharacterAnimProfileVfxTimelineSource.GetEntryLabel(entryId, transition)));
    }

    internal static AnimationVfxCue CopyCue(IAnimationVfxCue cue)
    {
        if (cue == null)
            return null;
        return new AnimationVfxCue
        {
            cueIndex = cue.CueIndex,
            action = cue.Action,
            prefab = cue.Prefab,
            anchor = cue.Anchor,
            anchorMode = cue.AnchorMode,
            customAnchorPath = cue.CustomAnchorPath,
            humanoidBone = cue.HumanoidBone,
            localPosition = cue.LocalPosition,
            localEulerAngles = cue.LocalEulerAngles,
            localScale = cue.LocalScale,
            loopKey = cue.LoopKey,
            lifetimeMode = cue.LifetimeMode,
            explicitLifetime = cue.ExplicitLifetime,
            sessionEndMode = cue.SessionEndMode,
            extraLife = cue.ExtraLife,
            allowParticlesToFinish = cue.AllowParticlesToFinish,
            animClip = cue.AnimClip,
            cameraShakeStrength = cue.CameraShakeStrength,
            cameraShakeDuration = cue.CameraShakeDuration,
            cameraShakeDisabled = cue.CameraShakeDisabled,
            cameraShakeFrequency = cue.CameraShakeFrequency,
            cameraShakeStrengthMode = cue.CameraShakeStrengthMode,
            cameraShakeStrengthCurve = CameraShakeImpulseSignal.CloneCurve(cue.CameraShakeStrengthCurve),
        };
    }

    internal static int CountMarkers(ClipTransition transition)
    {
        AnimancerEvent.Sequence events = transition != null ? transition.Events : null;
        StringReference vfxName = CombatTimelineEventNames.ToStringReference(CombatTimelineEventName.Vfx);
        if (events == null || vfxName == null)
            return 0;
        int count = 0;
        int index = -1;
        while ((index = events.IndexOf(vfxName, index + 1)) >= 0)
            count++;
        return count;
    }

    internal static void RemapCueIndices(List<AnimationVfxCue> cues, int oldCueIndex, int newCueIndex)
    {
        var track = new AnimationVfxTrack();
        track.ReplaceCues(cues);
        track.MoveCueIndex(oldCueIndex, newCueIndex);
    }
}
#endif
