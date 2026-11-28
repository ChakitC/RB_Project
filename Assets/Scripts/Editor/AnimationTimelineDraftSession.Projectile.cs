using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class AnimationTimelineDraftSession
{
    internal static readonly (string path, string label)[] ProjectilePresentationFields =
    {
        ("projectileSpawnFlashPrefab", "Flash"),
        ("projectileTrailVfxPrefab", "Trail"),
        ("fadeTrailAfterImpact", "Fade Trail After Impact"),
        ("projectileHitVfxPrefab", "Hit"),
        ("projectileHitVfxScale", "Hit VFX Scale")
    };

    static bool TrySyncProjectilePresentation(Owner owner, string sourceJson)
    {
        if (string.IsNullOrEmpty(owner.baseline)) return false;
        var before = JObject.Parse(owner.baseline);
        var source = JObject.Parse(sourceJson);
        var draft = JObject.Parse(EditorJsonUtility.ToJson(owner.working));
        var oldFields = before["MonoBehaviour"] as JObject ?? before;
        var newFields = source["MonoBehaviour"] as JObject ?? source;
        var localFields = draft["MonoBehaviour"] as JObject ?? draft;
        using var saved = new SerializedObject(owner.original);
        using var working = new SerializedObject(owner.working);
        foreach (var (path, _) in ProjectilePresentationFields)
        {
            var old = oldFields[path];
            var next = newFields[path];
            if (next == null || JToken.DeepEquals(old, next)) continue;
            var local = localFields[path];
            if (old == null && path == "fadeTrailAfterImpact" && local != null && !local.Value<bool>())
                old = local;
            // Drafts opened before Spawn Flash existed started with an empty slot.
            bool legacyEmpty = old == null && path == "projectileSpawnFlashPrefab" &&
                local is JObject flash && (int?)flash["instanceID"] == 0;
            if (!legacyEmpty && !JToken.DeepEquals(local, old) && !JToken.DeepEquals(local, next)) return false;
            working.CopyFromSerializedProperty(saved.FindProperty(path));
            oldFields[path] = next.DeepClone();
        }
        // The remaining source must still match the baseline before any staged edits are applied.
        if (!JToken.DeepEquals(before, source)) return false;
        working.ApplyModifiedPropertiesWithoutUndo();
        owner.baseline = sourceJson;
        owner.cachedInput = null;
        return true;
    }

    static string ReleaseAssetName<T>(ProjectileReleaseMarker marker) => $"Release {marker.id} {typeof(T).Name}";

    internal ProjectileReleaseMarker DuplicateRelease(SkillDefinition skill, ProjectileReleaseMarker source, float time)
    {
        var copy = JsonUtility.FromJson<ProjectileReleaseMarker>(JsonUtility.ToJson(source));
        copy.id = System.Guid.NewGuid().ToString("N");
        copy.normalizedTime = time;
        T CopyOverride<T>(T asset) where T : ScriptableObject =>
            asset && asset.name == ReleaseAssetName<T>(source) && owners.Any(o => o.working == asset)
                ? LocalReleaseAsset(skill, copy, null, asset) : asset;

        copy.shotPattern = CopyOverride(source.shotPattern);
        copy.projectileConfig = CopyOverride(source.projectileConfig);
        if (copy.projectileConfig != source.projectileConfig)
            copy.projectileConfig.motion = CopyOverride(source.projectileConfig.motion);
        Working(skill).projectileReleases.Add(copy);
        return copy;
    }

    void TrackReleaseAsset<T>(SkillDefinition skill, ProjectileReleaseMarker marker, T asset) where T : ScriptableObject
    {
        if (asset && asset.name == ReleaseAssetName<T>(marker) && AssetDatabase.IsSubAsset(asset) &&
            AssetDatabase.GetAssetPath(asset) == AssetDatabase.GetAssetPath(skill)) AddOwner(asset);
    }

    T LocalReleaseAsset<T>(SkillDefinition skill, ProjectileReleaseMarker marker, T current, T seed) where T : ScriptableObject
    {
        string name = ReleaseAssetName<T>(marker);
        if (current && current.name == name && owners.Any(o => o.working == current) &&
            !Working(skill).projectileReleases.Any(m => m != marker && m != null &&
                (m.shotPattern == (ScriptableObject)current || m.projectileConfig == (ScriptableObject)current ||
                 (m.projectileConfig && m.projectileConfig.motion == (ScriptableObject)current)))) return current;
        var prototype = seed ? Instantiate(seed) : CreateInstance<T>();
        prototype.name = name;
        prototype.hideFlags = HideFlags.HideAndDontSave;
        var owner = PreparePendingPayload(prototype, skill);
        owners.Add(owner);
        return (T)owner.working;
    }

    ProjectileConfig EditReleaseConfig(SkillDefinition skill, ProjectileSkillPayloadDef payload,
        ProjectileReleaseMarker marker, float? speed, string label)
    {
        bool inherited = !marker.projectileConfig;
        var config = LocalReleaseAsset(skill, marker, marker.projectileConfig, payload.ResolveConfig(marker));
        Undo.RecordObject(config, label);
        if (speed.HasValue)
        {
            config.baseSpeed = speed.Value;
            marker.useSkillSpeed = false;
        }
        else if (inherited)
        {
            config.baseSpeed = Working(skill).projectileSpeed;
            marker.useSkillSpeed = true;
        }
        marker.projectileConfig = config;
        return config;
    }

    internal void SetReleaseSpeed(SkillDefinition skill, ProjectileSkillPayloadDef payload, ProjectileReleaseMarker marker, float speed)
    {
        var working = Working(skill);
        if (!working || !working.projectileReleases.Contains(marker) || !float.IsFinite(speed) || speed <= 0 ||
            speed == payload.ResolveSpeed(marker, working)) return;
        const string label = "Change release projectile speed";
        Undo.RecordObject(this, label);
        Undo.RecordObject(working, label);
        EditReleaseConfig(skill, payload, marker, speed, label);
    }

    internal void SetReleaseLifetime(SkillDefinition skill, ProjectileSkillPayloadDef payload, ProjectileReleaseMarker marker, float seconds)
    {
        var working = Working(skill);
        if (!working || !working.projectileReleases.Contains(marker) || !float.IsFinite(seconds) || seconds <= 0) return;
        var source = payload.ResolveConfig(marker);
        if (seconds == (source ? source.lifeTime : 3f)) return;
        const string label = "Change release projectile lifetime";
        Undo.RecordObject(this, label);
        Undo.RecordObject(working, label);
        var config = EditReleaseConfig(skill, payload, marker, null, label);
        config.lifeTime = seconds;
    }

    // The Designer edits transient values. Only edits enter the Timeline's Save All transaction.
    internal void ApplyReleaseEdit(SkillDefinition skill, ProjectileSkillPayloadDef payload,
        ProjectileReleaseMarker marker, ScriptableObject edited)
    {
        const string label = "Edit release projectile";
        var working = Working(skill);
        if (!working || !working.projectileReleases.Contains(marker)) return;
        Undo.RecordObject(this, label);
        Undo.RecordObject(working, label);
        ScriptableObject destination;
        if (edited is ShotPattern pattern)
        {
            marker.shotPattern = LocalReleaseAsset(skill, marker, marker.shotPattern, pattern);
            destination = marker.shotPattern;
        }
        else if (edited is ProjectileMotion motion)
        {
            var config = EditReleaseConfig(skill, payload, marker, null, label);
            config.motion = LocalReleaseAsset(skill, marker, config.motion, motion);
            destination = config.motion;
        }
        else return;
        string name = destination.name;
        Undo.RecordObject(destination, label);
        EditorUtility.CopySerialized(edited, destination);
        destination.name = name;
        destination.hideFlags = HideFlags.HideAndDontSave;
    }

    internal void ForgetPendingRelease(SkillDefinition skill, ProjectileReleaseMarker marker)
    {
        owners.RemoveAll(o => o.embedOnSave == skill && o.working &&
            (o.working.name == ReleaseAssetName<ShotPattern>(marker) ||
             o.working.name == ReleaseAssetName<ProjectileConfig>(marker) ||
             o.working.name == ReleaseAssetName<ProjectileMotion>(marker)));
    }
}
