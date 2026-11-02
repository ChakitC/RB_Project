#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Save preflight reads runtime owners and model assets without instantiating actors,
// invoking their lifecycle, or changing their serialized context bindings.
internal static class SkillHitboxRuntimeAnchorValidation
{
    internal static bool NeedsCharacter(SkillHitboxLayoutData.HitBoxGroupData group) => group != null &&
        (group.Anchor == SkillHitboxLayoutData.AnchorSpace.AnimatorRoot ||
         group.Anchor == SkillHitboxLayoutData.AnchorSpace.CasterRoot && !string.IsNullOrWhiteSpace(group.AnchorPath));

    internal static void CollectIssues(SkillDefinition skill, SetAnimationVfxData preview, GameObject explicitCharacter,
        IEnumerable<SkillHitboxAuthoringSession.PayloadDraft> payloads, List<string> issues)
    {
        var groups = payloads.SelectMany(p => p.hitboxLayout.Groups.Select(g => (payload: p.source, group: g)))
            .Where(item => NeedsCharacter(item.group)).ToArray();
        if (groups.Length == 0) return;
        // With no override, the Timeline Character is the authoring scope, just
        // as it is in Bone Picker. Other loadouts may use a different skeleton.
        if (explicitCharacter == null && preview != null)
        {
            var owner = SkillHitboxCharacterSetup.ResolveCharacter(preview.CharacterRoot.gameObject);
            var modelRoot = SkillHitboxSceneHandles.AnchorRoot(preview, SkillHitboxLayoutData.AnchorSpace.AnimatorRoot);
            foreach (var item in groups)
            {
                if (owner != null)
                {
                    if (!TryResolve(owner, item.group, out var reason))
                        issues.Add($"Hitbox runtime Bones: {skill.name}/{item.payload.name}/{item.group.GroupKey} on {Label(owner)}: " +
                            $"cannot resolve {item.group.Anchor} '{item.group.AnchorPath}'. {reason}");
                    continue;
                }
                if (item.group.Anchor != SkillHitboxLayoutData.AnchorSpace.AnimatorRoot)
                {
                    issues.Add($"Hitbox Bones: {skill.name}/{item.payload.name}/{item.group.GroupKey}: CasterRoot requires an actor context. Assign Runtime Character or choose a Timeline model bone with AnimatorRoot.");
                    continue;
                }
                string path = item.group.AnchorPath?.Trim() ?? "";
                if (modelRoot == null || !string.IsNullOrEmpty(path) && modelRoot.Find(path) == null)
                    issues.Add($"Hitbox Bones: {skill.name}/{item.payload.name}/{item.group.GroupKey}: cannot resolve AnimatorRoot '{path}' on Timeline Character '{preview.name}'. Check its Animator and bone path.");
            }
            return;
        }
        var characters = FindCharacters(skill, preview, explicitCharacter, issues);
        if (characters.Count == 0)
        {
            issues.Add("Hitbox runtime Bones: no runtime character binding found. Assign Runtime Character to the actor prefab (with CharacteContext), not the standalone preview model.");
            return;
        }
        foreach (var ctx in characters.OrderBy(Label, StringComparer.Ordinal))
            foreach (var item in groups)
                if (!TryResolve(ctx, item.group, out var reason))
                    issues.Add($"Hitbox runtime Bones: {skill.name}/{item.payload.name}/{item.group.GroupKey} on {Label(ctx)}: " +
                        $"cannot resolve {item.group.Anchor} '{item.group.AnchorPath}'. {reason}");
    }

    internal static string Label(CharacteContext ctx)
    {
        string path = AssetDatabase.GetAssetPath(ctx);
        return string.IsNullOrEmpty(path) ? $"{ctx.name} (scene: {ctx.gameObject.scene.name})" : $"{ctx.name} ({path})";
    }

    internal static HashSet<CharacteContext> FindCharacters(SkillDefinition skill, SetAnimationVfxData preview,
        GameObject explicitCharacter, List<string> issues)
    {
        var result = new HashSet<CharacteContext>();
        void AddActor(GameObject actor)
        {
            if (actor == null) return;
            var ctx = SkillHitboxCharacterSetup.ResolveCharacter(actor);
            if (ctx != null) result.Add(ctx);
            else issues.Add($"Hitbox runtime Bones: '{actor.name}' needs one unambiguous CharacteContext. Select the owning actor in Runtime Character.");
        }
        if (explicitCharacter != null) AddActor(explicitCharacter);
        if (preview != null)
        {
            var ctx = SkillHitboxCharacterSetup.ResolveCharacter(preview.CharacterRoot.gameObject);
            if (ctx != null) result.Add(ctx);
        }
        bool UsesSkill(CharacteContext ctx) => SkillHitboxCharacterSetup.CollectAttacks(ctx).Any(a => a.Skill == skill);
        foreach (var ctx in UnityEngine.Object.FindObjectsByType<CharacteContext>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (UsesSkill(ctx)) result.Add(ctx);

        // Test-room skills can be explicit overrides absent from the enemy's normal loadout.
        foreach (var room in UnityEngine.Object.FindObjectsByType<DefensiveParryTestHarness>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (room.chargeSkill == skill) AddActor(room.rectorPrefab);
            foreach (var entry in room.testEnemies ?? Array.Empty<DefensiveParryTestEnemy>())
                if (entry?.skills != null && entry.skills.Contains(skill)) AddActor(entry.prefab);
        }

        // Dependency closure includes variants/nested prefabs. Cache the asset graph,
        // but read live loadouts and resolve every discovered character on each Save.
        var owners = new HashSet<string>(StringComparer.Ordinal);
        string skillPath = AssetDatabase.GetAssetPath(skill);
        if (string.IsNullOrEmpty(skillPath)) return result;
        owners.Add(skillPath);
        foreach (string guid in AssetDatabase.FindAssets("t:CharacterStats", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var stats = AssetDatabase.LoadAssetAtPath<CharacterStats>(path);
            if (SkillHitboxCharacterSetup.CollectAttacks(null, stats).Any(a => a.Skill == skill)) owners.Add(path);
        }
        foreach (string path in SkillHitboxPrefabDependencyIndex.FindReferencingPrefabs(owners))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            foreach (var ctx in prefab.GetComponentsInChildren<CharacteContext>(true))
                if (UsesSkill(ctx)) result.Add(ctx);
        }
        return result;
    }

    // Cheap selection for the UI/drag path; full project discovery runs only when
    // opening the picker or saving, never on every IMGUI event.
    internal static CharacteContext PreferredCharacter(SkillDefinition skill, SetAnimationVfxData preview, GameObject explicitCharacter)
    {
        if (explicitCharacter != null) return SkillHitboxCharacterSetup.ResolveCharacter(explicitCharacter);
        var owner = preview != null ? SkillHitboxCharacterSetup.ResolveCharacter(preview.CharacterRoot.gameObject) : null;
        if (owner != null) return owner;
        var selected = UnityEngine.Object.FindObjectsByType<DefensiveParryTestHarness>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(room => room.chargeSkill == skill && room.rectorPrefab != null)
            .Select(room => SkillHitboxCharacterSetup.ResolveCharacter(room.rectorPrefab)).Where(ctx => ctx != null).Distinct().ToArray();
        return selected.Length == 1 ? selected[0] : null;
    }

    static bool BuildsModel(CharacteContext ctx, out GameObject model)
    {
        model = null;
        var visual = ctx.Visual;
        if (visual == null || visual.ModelRoot == null) return false;
        using var serialized = new SerializedObject(visual);
        if (!serialized.FindProperty("buildModelAutomatically").boolValue) return false;
        var stats = visual.IsSlot ? ctx.CharacterLoad?.CurrentContext : ctx.baseStats;
        model = stats != null ? stats.CharacterPrefab : null;
        return true;
    }

    internal static bool TryGetRoot(CharacteContext ctx, SkillHitboxLayoutData.AnchorSpace space, out Transform root, out string reason)
    {
        root = null; reason = null;
        if (ctx == null) { reason = "Choose a Runtime Character with CharacteContext."; return false; }
        if (space == SkillHitboxLayoutData.AnchorSpace.CasterRoot) { root = ctx.transform; return true; }
        if (space == SkillHitboxLayoutData.AnchorSpace.AnimatorRoot && BuildsModel(ctx, out var model))
        {
            if (model == null) { reason = "The runtime Visual has no CharacterStats.CharacterPrefab model to validate."; return false; }
            var animator = model.GetComponent<Animator>();
            if (animator == null)
            {
                var animators = model.GetComponentsInChildren<Animator>(true);
                if (animators.Length != 1)
                { reason = $"Runtime model '{model.name}' must have one unambiguous Animator (found {animators.Length})."; return false; }
                animator = animators[0];
            }
            root = animator.transform; return true;
        }
        if (space == SkillHitboxLayoutData.AnchorSpace.AnimatorRoot && SkillHitboxGroup.TryResolveAnchor(space, "", ctx.transform, ctx, out root)) return true;
        reason = "Check the actor's Visual / AnimBrain bindings and the bone path on its preplaced model.";
        return false;
    }

    internal static bool TryResolve(CharacteContext ctx, SkillHitboxLayoutData.HitBoxGroupData group, out string reason)
    {
        reason = null;
        if (ctx == null) { reason = "Missing runtime character context."; return false; }
        string path = group.AnchorPath?.Trim() ?? "";
        if (group.Anchor == SkillHitboxLayoutData.AnchorSpace.CasterRoot)
        {
            var visual = ctx.Visual;
            var found = string.IsNullOrEmpty(path) ? ctx.transform : ctx.transform.Find(path);
            // BuildModel replaces every child of ModelRoot. A preview/preplaced child
            // that will be destroyed must not make a CasterRoot path pass preflight.
            if (BuildsModel(ctx, out var model) && model != null)
            {
                if (found != null && found != visual.ModelRoot && found.IsChildOf(visual.ModelRoot)) found = null;
                if (visual.ModelRoot == ctx.transform || visual.ModelRoot.IsChildOf(ctx.transform))
                {
                    string parentPath = AnimationUtility.CalculateTransformPath(visual.ModelRoot, ctx.transform);
                    string prefix = (parentPath.Length == 0 ? "" : parentPath + "/") + model.name + "(Clone)";
                    if (path == prefix) found = model.transform;
                    else if (path.StartsWith(prefix + "/", StringComparison.Ordinal)) found = model.transform.Find(path.Substring(prefix.Length + 1));
                }
            }
            if (found != null) return true;
            reason = "CasterRoot is the actor context, not the preview model. For model bones choose AnimatorRoot and a path relative to its Animator.";
            return false;
        }
        if (group.Anchor == SkillHitboxLayoutData.AnchorSpace.AnimatorRoot)
        {
            if (!TryGetRoot(ctx, group.Anchor, out var root, out reason)) return false;
            if (string.IsNullOrEmpty(path) || root.Find(path) != null) return true;
            reason = $"Bone is missing from runtime model relative to Animator '{root.name}'.";
            return false;
        }
        // Preplaced models and directly bound brains use the runtime resolver itself.
        if (SkillHitboxGroup.TryResolveAnchor(group.Anchor, path, ctx.transform, ctx, out _)) return true;
        reason = "Check the actor's Visual / AnimBrain bindings and the bone path on its preplaced model.";
        return false;
    }
}
#endif
