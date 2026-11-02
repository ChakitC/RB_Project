#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillHitboxTimelineAdapter
{
    internal const string GroupClipboardKey = "RB.Timeline.HitboxGroupClipboard";
    internal static bool HasCopiedGroup => !string.IsNullOrEmpty(SessionState.GetString(GroupClipboardKey, ""));

    internal bool CopyGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string key)
    {
        if (session == null || !session.payloads.Contains(draft)) return false;
        var group = draft.hitboxLayout.Groups.FirstOrDefault(g => g != null && SameKey(g.GroupKey, key));
        if (group == null) return false;
        // Keep a value snapshot across source switches and script reloads. The
        // clipboard must not retain a draft or share shapes with later pastes.
        SessionState.SetString(GroupClipboardKey, JsonUtility.ToJson(group));
        Repaint?.Invoke();
        return true;
    }

    internal bool PasteGroup(SkillHitboxAuthoringSession session, SkillHitboxAuthoringSession.PayloadDraft draft, string hitId)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || session == null || !session.payloads.Contains(draft) ||
            draft.source == null || StepFor(draft, hitId) == null || !session.Windows(draft).Any(w => w.Start.id == hitId)) return false;
        string json = SessionState.GetString(GroupClipboardKey, "");
        if (string.IsNullOrEmpty(json)) return false;
        var copy = JsonUtility.FromJson<SkillHitboxLayoutData.HitBoxGroupData>(json);
        string stem = (string.IsNullOrEmpty(copy.GroupKey) ? "Group" : copy.GroupKey) + "_Copy";
        string key = stem;
        for (int suffix = 2; draft.hitboxLayout.Groups.Any(g => g != null && SameKey(g.GroupKey, key)); suffix++)
            key = stem + suffix;
        copy.GroupKey = key;

        Undo.IncrementCurrentGroup();
        session.Record("Paste Hitbox Group");
        var groups = draft.hitboxLayout.Groups.ToList(); groups.Add(copy);
        draft.hitboxLayout.ReplaceGroups(groups);
        using (var so = new SerializedObject(session))
        {
            var keys = SerializedStep(so, session, draft, hitId).FindPropertyRelative("groupKeys");
            keys.arraySize++;
            keys.GetArrayElementAtIndex(keys.arraySize - 1).stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        PayloadIndex = session.payloads.IndexOf(draft);
        GroupIndex = groups.Count - 1; ShapeIndex = copy.Shapes.Count > 0 ? 0 : -1;
        SelectHit(session, hitId, false);
        return true;
    }

    void AddPasteGroupItem(GenericMenu menu, SkillHitboxAuthoringSession session,
        SkillHitboxAuthoringSession.PayloadDraft draft, string hitId)
    {
        if (HasCopiedGroup && !EditorApplication.isPlayingOrWillChangePlaymode)
            menu.AddItem(new GUIContent("Paste Group"), false, () => PasteGroup(session, draft, hitId));
        else menu.AddDisabledItem(new GUIContent("Paste Group"));
    }
}
#endif
