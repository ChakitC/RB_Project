#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    internal const string HitClipboardKey = "RB.Timeline.HitClipboard";
    internal static bool HasCopiedHit => !string.IsNullOrEmpty(SessionState.GetString(HitClipboardKey, ""));
    internal Func<float> CurrentTime;

    [Serializable] sealed class HitCopy
    {
        public float seconds;
        public PrefabHitboxSkillPayloadDef.HitboxStep step;
        public List<SkillHitboxLayoutData.HitBoxGroupData> groups;
        public string startVfx, impactVfx;
    }
    [Serializable] sealed class CopiedKeys { public string[] groupKeys; }

    static bool TryHitCopy(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft,
        string id, out HitCopy copy, out string error)
    {
        copy = null; error = null;
        if (session == null || !session.payloads.Contains(draft) || draft.source == null)
        { error = "Choose a Hit in the current draft."; return false; }
        var window = session.Windows(draft).Find(w => w.Start.id == id);
        var step = StepFor(draft, id); float length = session.skill?.skillClip?.Clip != null ? session.skill.skillClip.Clip.length : 0;
        if (window.Start == null || step == null || length <= 0 || window.End.time <= window.Start.time)
        { error = "Choose a complete Hit with a valid animation."; return false; }
        var groups = new List<SkillHitboxLayoutData.HitBoxGroupData>();
        foreach (string key in step.GroupKeys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matches = draft.hitboxLayout.Groups.Where(g => g != null && SameKey(g.GroupKey, key)).ToArray();
            if (matches.Length != 1)
            { error = "Repair the missing or ambiguous group '" + key + "' before copying this Hit."; return false; }
            groups.Add(JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(JsonUtility.ToJson(matches[0])));
        }
        if (groups.Count == 0) { error = "Assign a group before copying this Hit."; return false; }
        if (!TryPrefabId(step.StepStartVfx.Prefab, out string startVfx) || !TryPrefabId(step.ImpactVfx.Prefab, out string impactVfx))
        { error = "Hit VFX must reference saved prefab assets before copying."; return false; }
        copy = new HitCopy { seconds = (window.End.time - window.Start.time) * length,
            step = JsonUtility.FromJson<PrefabHitboxSkillPayloadDef.HitboxStep>(JsonUtility.ToJson(step)),
            groups = groups, startVfx = startVfx, impactVfx = impactVfx };
        return true;
    }

    static bool TryPrefabId(GameObject prefab, out string id)
    {
        id = "";
        if (prefab == null) return true;
        if (!EditorUtility.IsPersistent(prefab)) return false;
        id = GlobalObjectId.GetGlobalObjectIdSlow(prefab).ToString(); return true;
    }
    static bool RestorePrefab(object settings, string id)
    {
        GameObject prefab = null;
        if (!string.IsNullOrEmpty(id))
        {
            if (!GlobalObjectId.TryParse(id, out var globalId)) return false;
            prefab = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalId) as GameObject;
            if (prefab == null) return false;
        }
        JsonUtility.FromJsonOverwrite("{\"prefab\":{\"instanceID\":" + (prefab != null ? prefab.GetInstanceID() : 0) + "}}", settings);
        return true;
    }

    internal bool CopyHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        if (!TryHitCopy(session, draft, id, out var copy, out var error)) { HitCopyNotice(error); return false; }
        // Store values and persistent VFX identities, never references to a live draft.
        SessionState.SetString(HitClipboardKey, JsonUtility.ToJson(copy)); Repaint?.Invoke(); return true;
    }

    internal bool PasteHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft,
        float time, out string error)
    {
        error = null;
        if (EditorApplication.isPlayingOrWillChangePlaymode || session == null || !session.payloads.Contains(draft) || draft.source == null)
        { error = "Choose a Hitbox in Edit Mode."; return false; }
        HitCopy copy;
        try { copy = JsonUtility.FromJson<HitCopy>(SessionState.GetString(HitClipboardKey, "")); }
        catch (ArgumentException) { copy = null; }
        float length = session.skill?.skillClip?.Clip != null ? session.skill.skillClip.Clip.length : 0;
        if (copy?.step == null || copy.groups == null || copy.groups.Count == 0 || length <= 0 ||
            !float.IsFinite(copy.seconds) || copy.seconds <= 0)
        { error = "Copy a complete Hit first and choose a destination animation."; return false; }
        if (session.SharedTimingPayloads(draft).Count != 1)
        { error = "This Hitbox shares timing with other payloads. Use Copy as New Hit to copy all affected payloads together."; return false; }
        float end = time + copy.seconds / length;
        if (!session.CanAddWindow(draft, time, end, out error)) return false;
        if (!RestorePrefab(copy.step.StepStartVfx, copy.startVfx) || !RestorePrefab(copy.step.ImpactVfx, copy.impactVfx))
        { error = "A copied Hit VFX prefab is missing. Restore it or copy the Hit again."; return false; }
        var groups = draft.hitboxLayout.Groups.ToList();
        var keys = AppendCopiedGroups(groups, copy.groups);
        SetCopiedKeys(copy.step, copy.step.GroupKeys.Select(k => keys[k]).ToArray());
        var oldIds = new HashSet<string>(draft.startIds);
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        session.Record("Paste Hit"); session.AddWindow(draft, time, end);
        string id = draft.startIds.Single(k => !oldIds.Contains(k));
        draft.steps[draft.startIds.IndexOf(id)] = copy.step;
        draft.hitboxLayout.ReplaceGroups(groups);
        Undo.CollapseUndoOperations(undo);
        PayloadIndex = session.payloads.IndexOf(draft); GroupIndex = ShapeIndex = -1;
        SelectHit(session, id, true); return true;
    }

    internal bool CopyAsNewHit(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string id)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || session == null || !session.payloads.Contains(draft)) return false;
        var window = session.Windows(draft).Find(w => w.Start.id == id);
        if (window.Start == null || !session.TryDuplicatePlacement(window, out _))
        { HitCopyNotice("No free gap fits this Hit, or its timing needs repair."); return false; }
        var connected = session.ConnectedWindowMarkers(window);
        var copies = new Dictionary<SkillHitboxAuthoringSession.PayloadDraft, List<SkillHitboxLayoutData.HitBoxGroupData>>();
        foreach (var payload in session.payloads)
            foreach (string start in payload.startIds.Where(connected.Contains))
            {
                if (!TryHitCopy(session, payload, start, out var copy, out var error)) { HitCopyNotice(error); return false; }
                if (!copies.TryGetValue(payload, out var groups)) copies[payload] = groups = new();
                foreach (var group in copy.groups)
                    if (!groups.Any(g => SameKey(g.GroupKey, group.GroupKey))) groups.Add(group);
            }
        var oldIds = new HashSet<string>(session.markers.Select(m => m.id));
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        string newId = session.DuplicateWindow(window);
        foreach (var pair in copies)
        {
            var groups = pair.Key.hitboxLayout.Groups.ToList(); var keys = AppendCopiedGroups(groups, pair.Value);
            pair.Key.hitboxLayout.ReplaceGroups(groups);
            for (int i = 0; i < pair.Key.startIds.Count; i++)
                if (!oldIds.Contains(pair.Key.startIds[i]))
                    SetCopiedKeys(pair.Key.steps[i], pair.Key.steps[i].GroupKeys.Select(k => keys[k]).ToArray());
        }
        Undo.CollapseUndoOperations(undo);
        PayloadIndex = session.payloads.IndexOf(draft); GroupIndex = ShapeIndex = -1;
        SelectHit(session, newId, true); return true;
    }

    static Dictionary<string, string> AppendCopiedGroups(List<SkillHitboxLayoutData.HitBoxGroupData> destination,
        List<SkillHitboxLayoutData.HitBoxGroupData> copies)
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in copies)
        {
            string original = group.GroupKey, stem = original + "_Copy", key = stem;
            for (int suffix = 2; destination.Any(g => g != null && SameKey(g.GroupKey, key)); suffix++) key = stem + suffix;
            group.GroupKey = key; keys.Add(original, key); destination.Add(group);
        }
        return keys;
    }
    static void SetCopiedKeys(PrefabHitboxSkillPayloadDef.HitboxStep step, string[] keys) =>
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new CopiedKeys { groupKeys = keys }), step);
    void HitCopyNotice(string error) { EditorWindow.focusedWindow?.ShowNotification(new GUIContent(error), 6); Repaint?.Invoke(); }
    void PasteHitWithNotice(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, float time)
    { if (!PasteHit(session, draft, time, out var error)) HitCopyNotice(error); }
    void AddPasteHitItem(GenericMenu menu, SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, float time, string label)
    {
        if (HasCopiedHit && !EditorApplication.isPlayingOrWillChangePlaymode)
            menu.AddItem(new GUIContent(label), false, () => PasteHitWithNotice(session, draft, time));
        else menu.AddDisabledItem(new GUIContent(label));
    }
}
#endif
