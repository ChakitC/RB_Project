using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    ProjectileDesigner releaseDesigner;
    Pose sampledOrigin;
    Quaternion sampledCharacter;
    float sampledReleaseTime, releaseClipLength;
    float releaseTailSeconds;

    void OpenDesignerForRelease(IAnimationVfxTimelineSource source, ProjectileSkillPayloadDef payload,
        ProjectileReleaseMarker marker)
    {
        var skill = ReleaseSkill(source);
        if (!skill || !authoringTarget || !authoringTarget.CharacterRoot || !GetClip(source)) return;
        SelectLaunchPositionPreview(payload, marker.normalizedTime, skill, marker.id);
        // ScrubTo normally coalesces drag samples. Capture this exact pose before the playhead moves.
        PerformPendingScrubSample();
        var root = authoringTarget.CharacterRoot;
        var origin = SkillVfxAnchorResolver.CreateContext(root).CastOrigin ?? root;
        sampledOrigin = new Pose(origin.position, origin.rotation);
        sampledCharacter = root.rotation;
        sampledReleaseTime = marker.normalizedTime;
        releaseClipLength = GetClip(source).length;
        releaseDesigner = ProjectileDesigner.OpenRelease(this);
    }

    internal void DetachReleaseDesigner(ProjectileDesigner window)
    {
        if (releaseDesigner != window) return;
        releaseDesigner = null;
        releaseTailSeconds = 0f;
        if (launchPreviewPayload) CleanupParryPositionPreview();
    }

    internal bool ReleaseContext(out ProjectileReleaseMarker marker, out ProjectileSkillPayloadDef payload,
        out SkillDefinition skill, out Pose cast, out Quaternion character, out float seconds, out float age)
    {
        payload = launchPreviewPayload;
        skill = launchPreviewSkill;
        cast = sampledOrigin;
        character = sampledCharacter;
        seconds = sampledReleaseTime * releaseClipLength;
        age = (normalizedTime - sampledReleaseTime) * releaseClipLength + releaseTailSeconds;
        marker = skill ? skill.projectileReleases.Find(m => m.id == selectedRelease) : null;
        return !EditorApplication.isPlayingOrWillChangePlaymode && timelineDraft && timelineDraft == launchPreviewTimeline &&
            authoringTarget && authoringTarget == positionPreviewTarget && authoringTarget.TimelineEntryId == launchPreviewEntry &&
            payload && marker != null && selectedRelease == launchPreviewReleaseId;
    }

    internal void PublishReleaseEdit(ScriptableObject edited)
    {
        if (!(edited is ShotPattern || edited is ProjectileMotion) ||
            !ReleaseContext(out var marker,out var payload,out var skill,out _,out _,out _,out _)) return;
        timelineDraft.ApplyReleaseEdit((SkillDefinition)timelineDraft.Original(skill), payload, marker, edited);
        UpdateAuthoringDirtyState();
        Repaint();
    }

    internal void SetReleaseSpeed(float speed)
    {
        if (!ReleaseContext(out var marker, out var payload, out var skill, out _, out _, out _, out _)) return;
        timelineDraft.SetReleaseSpeed((SkillDefinition)timelineDraft.Original(skill), payload, marker, speed);
        UpdateAuthoringDirtyState();
        Repaint();
        SceneView.RepaintAll();
    }

    internal void SetReleaseLifetime(float seconds)
    {
        if (!ReleaseContext(out var marker, out var payload, out var skill, out _, out _, out _, out _)) return;
        timelineDraft.SetReleaseLifetime((SkillDefinition)timelineDraft.Original(skill), payload, marker, seconds);
        releaseTailSeconds = Mathf.Min(releaseTailSeconds, Mathf.Max(0, seconds - (1f - sampledReleaseTime) * releaseClipLength));
        UpdateAuthoringDirtyState();
        RepaintViews();
    }

    internal void UseSkillSpeed()
    {
        if (!ReleaseContext(out var marker, out _, out var skill, out _, out _, out _, out _) || marker.useSkillSpeed) return;
        Undo.RecordObject(skill, "Use skill projectile speed");
        marker.useSkillSpeed = true;
        UpdateAuthoringDirtyState();
        RepaintViews();
    }

    internal void ScrubReleaseAge(float age)
    {
        if (!ReleaseContext(out var marker, out var payload, out _, out _, out _, out float seconds, out _)) return;
        var config = payload.ResolveConfig(marker);
        float clipTime = seconds + Mathf.Clamp(age, 0, config ? config.lifeTime : 3f);
        ScrubTo(clipTime / releaseClipLength);
        releaseTailSeconds = Mathf.Max(0, clipTime - releaseClipLength);
        RepaintViews();
    }

    internal void DrawReleaseScrubber()
    {
        if (!ReleaseContext(out var marker, out var payload, out _, out _, out _, out _, out float age)) return;
        var config = payload.ResolveConfig(marker);
        float lifetime = config ? config.lifeTime : 3f;
        EditorGUI.BeginChangeCheck();
        age = EditorGUILayout.Slider("Time after release (s)", Mathf.Clamp(age, 0, lifetime), 0, lifetime);
        if (EditorGUI.EndChangeCheck()) ScrubReleaseAge(age);
    }

    float ReleaseTailDuration()
    {
        if (!releaseDesigner || !ReleaseContext(out var marker, out var payload, out _, out _, out _, out _, out _)) return 0;
        var config = payload.ResolveConfig(marker);
        return Mathf.Max(0, (config ? config.lifeTime : 3f) - (1f - sampledReleaseTime) * releaseClipLength);
    }

    internal void SetReleaseFacing(ProjectileReleaseMarker.Facing facing)
    {
        if (!ReleaseContext(out var marker,out _,out var skill,out _,out _,out _,out _)) return;
        Undo.RecordObject(skill, "Change projectile release direction");
        marker.launchFacing = facing;
        UpdateAuthoringDirtyState();
        SceneView.RepaintAll();
    }
}
