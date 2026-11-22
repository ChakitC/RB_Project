#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed partial class SkillAnimationVfxEditorWindow
{
    internal readonly struct EventDetailsTarget
    {
        internal readonly UnityEngine.Object Owner;
        internal readonly string Prefix;
        internal readonly bool Hit;
        internal readonly SkillHitboxAuthoringSession.PayloadDraft Payload;
        internal EventDetailsTarget(UnityEngine.Object owner, string prefix, bool hit, SkillHitboxAuthoringSession.PayloadDraft payload = null)
        { Owner = owner; Prefix = prefix; Hit = hit; Payload = payload; }
    }

    [SerializeField] bool editWholeSlot;
    [SerializeField] bool selectedVfxExpanded = true, selectedHitExpanded, selectedPlaybackExpanded, selectedTransformExpanded;

    List<EventDetailsTarget> CollectEventTargets(IAnimationVfxTimelineSource source, bool activeOnly = false)
    {
        var result = new List<EventDetailsTarget>();
        if (source == null || timelineDraft == null || authoringTarget == null ||
            (!activeOnly && !IsGroupMarkerSelected(source, selectedEventId))) return result;
        var events = source.Transition?.SerializedEvents;
        if (events?.Names == null) return result;
        var selected = activeOnly ? new HashSet<string> { selectedEventId } : new HashSet<string>(selectedMarkerIds);
        if (hitboxSession != null && hitboxSession.skill == source.SourceAsset && source.EntryId != "cutscene" && !IsRushPrefix(source))
        {
            for (int p = 0; p < hitboxSession.payloads.Count; p++)
            {
                var payload = hitboxSession.payloads[p];
                if (payload.source == null || IsEventReadOnly(source, payload.source.HitboxStartEventName)) continue;
                var windows = hitboxSession.Windows(payload);
                for (int step = 0; step < payload.startIds.Count && step < payload.steps.Count; step++)
                {
                    string start = payload.startIds[step];
                    bool included = selected.Contains("hit:" + start) || windows.Any(w =>
                        w.Start.id == start && selected.Contains("hit:" + w.End.id));
                    if (included) result.Add(new EventDetailsTarget(hitboxSession, $"payloads.Array.data[{p}].steps.Array.data[{step}].", true, payload));
                }
            }
        }
        string previous = authoringTarget.ActiveAuthoringEntryId;
        try
        {
            authoringTarget.SetActiveAuthoringEntry(source.EntryId);
            int cue = 0;
            for (int i = 0; i < events.NormalizedTimes.Length - 1 && i < events.Names.Length; i++)
            {
                if (events.Names[i]?.name != "Vfx") continue;
                int ordinal = cue++;
                if (!selected.Contains(timelineDraft.IdAt(source, i)) || IsEventReadOnly(source, CombatTimelineEventName.Vfx)) continue;
                var slot = authoringTarget.FindSlot(ordinal);
                if (slot == null) continue;
                foreach (var entry in slot.GetComponentsInChildren<SkillVfxAuthoringEntry>(true))
                    result.Add(new EventDetailsTarget(entry, "", false));
            }
        }
        finally { authoringTarget.SetActiveAuthoringEntry(previous); }
        return result;
    }

    void DrawSelectionDetails(IAnimationVfxTimelineSource source)
    {
        var all = CollectEventTargets(source);
        var hits = all.Where(t => t.Hit).ToList();
        var effects = all.Where(t => !t.Hit).Select(t => (SkillVfxAuthoringEntry)t.Owner).ToArray();
        var shake = all.Where(t => t.Hit || ((SkillVfxAuthoringEntry)t.Owner).RequiresPrefab).ToList();
        var audio = new List<AnimationAudioCue>();
        foreach (var id in selectedMarkerIds)
            if (TryGetAudioIndex(source, id, out int index) && ((IAnimationAudioTimelineSource)source).AudioTrack.cues[index] is { } cue)
                audio.Add(cue);
        GUILayout.Label($"EVENT DETAILS · {selectedMarkerIds.Count} markers", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawBatchCameraShake(shake);
            DrawBatchHitLag(hits);
            if (effects.Length > 0)
            {
                selectedVfxExpanded = EditorGUILayout.Foldout(selectedVfxExpanded, $"VFX ({effects.Length} effects)", true);
                if (selectedVfxExpanded) DrawSelectedVfx(source, effects);
            }
            if (hits.Count > 0)
            {
                selectedHitExpanded = EditorGUILayout.Foldout(selectedHitExpanded, $"Hit settings ({hits.Count})", true);
                if (selectedHitExpanded) DrawHitStepFields(hits);
            }
            if (audio.Count > 0)
            {
                GUILayout.Label($"AudioCue ({audio.Count})", EditorStyles.boldLabel);
                DrawAudioFields(source, audio);
            }
            if (GUILayout.Button("Align selected markers to playhead")) AlignMarkersToPlayhead(source);
            if (all.Count + audio.Count == 0)
                EditorGUILayout.HelpBox("Drag the selected markers to move their timing together.", MessageType.Info);
        }
        if (GUILayout.Button("Edit Active Event Only")) { ClearMarkerGroup(); Repaint(); }
    }

    bool EditSelection(string label, Action edit)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(label);
        try
        {
            edit();
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
        }
        catch (Exception ex)
        {
            Undo.FlushUndoRecordObjects();
            Undo.RevertAllDownToGroup(group);
            timelineSaveError = ex.Message;
            Repaint();
            return false;
        }
        InvalidateAuthoringStatus();
        RefreshVfxPreviewAtPlayhead();
        Repaint();
        return true;
    }

    static void SelectionField<TTarget, TValue>(IList<TTarget> targets, Func<TTarget, TValue> read,
        Func<TValue, TValue> draw, Action<TValue> apply)
    {
        if (targets.Count == 0) return;
        var first = read(targets[0]);
        bool old = EditorGUI.showMixedValue;
        try
        {
            EditorGUI.showMixedValue = targets.Any(t => !EqualityComparer<TValue>.Default.Equals(read(t), first));
            EditorGUI.BeginChangeCheck();
            var next = draw(first);
            if (EditorGUI.EndChangeCheck()) apply(next);
        }
        finally { EditorGUI.showMixedValue = old; }
    }

    void DrawAudioFields(IAnimationVfxTimelineSource source, IList<AnimationAudioCue> cues)
    {
        void Field<T>(Func<AnimationAudioCue, T> get, Func<T, T> draw, Action<AnimationAudioCue, T> set)
        {
            SelectionField(cues, get, draw, value => EditSelection("Edit AudioCue", () =>
            {
                timelineDraft.Record(source, "Edit AudioCue");
                foreach (var cue in cues) set(cue, value);
            }));
        }
        Field(c => c.action, v => (AnimationAudioCue.Action)EditorGUILayout.EnumPopup("Action", v), (c, v) => c.action = v);
        Field(c => c.cue, v => (AudioCue)EditorGUILayout.ObjectField("Audio Cue", v, typeof(AudioCue), false), (c, v) => c.cue = v);
        Field(c => c.loopKey, v => EditorGUILayout.DelayedTextField("Loop Key", v ?? ""), (c, v) => c.loopKey = v);
        Field(c => c.followCaster, v => EditorGUILayout.Toggle("Follow Character", v), (c, v) => c.followCaster = v);
        Field(c => c.volume, v => EditorGUILayout.DelayedFloatField("Volume", v), (c, v) => { if (float.IsFinite(v)) c.volume = Mathf.Max(.001f, v); });
        Field(c => c.pitch, v => EditorGUILayout.DelayedFloatField("Pitch", v), (c, v) => { if (float.IsFinite(v)) c.pitch = Mathf.Max(.01f, v); });
    }

    void DrawHitStepFields(List<EventDetailsTarget> hits)
    {
        using var so = new SerializedObject(hitboxSession);
        void Field(string path, string label)
        {
            var properties = hits.Select(t => so.FindProperty(t.Prefix + path)).ToArray();
            var first = properties[0];
            bool mixed = EditorGUI.showMixedValue;
            try
            {
                bool initialPrefab = path == "impactVfx.prefab";
                var initialize = initialPrefab ? properties.Select(p => p.objectReferenceValue == null).ToArray() : null;
                EditorGUI.showMixedValue = properties.Any(p => !SerializedProperty.DataEquals(first, p));
                EditorGUI.BeginChangeCheck();
                object next = first.propertyType switch
                {
                    SerializedPropertyType.Boolean => EditorGUILayout.Toggle(label, first.boolValue),
                    SerializedPropertyType.Enum => EditorGUILayout.Popup(label, first.enumValueIndex, first.enumDisplayNames),
                    SerializedPropertyType.AnimationCurve => EditorGUILayout.CurveField(label, first.animationCurveValue),
                    SerializedPropertyType.ObjectReference => EditorGUILayout.ObjectField(label, first.objectReferenceValue, typeof(GameObject), false),
                    _ => EditorGUILayout.DelayedFloatField(label, first.floatValue)
                };
                if (!EditorGUI.EndChangeCheck()) return;
                for (int i = 0; i < properties.Length; i++)
                {
                    var property = properties[i];
                    switch (property.propertyType)
                    {
                        case SerializedPropertyType.Boolean: property.boolValue = (bool)next; break;
                        case SerializedPropertyType.Enum: property.enumValueIndex = (int)next; break;
                        case SerializedPropertyType.AnimationCurve: property.animationCurveValue = (AnimationCurve)next; break;
                        case SerializedPropertyType.ObjectReference: property.objectReferenceValue = (GameObject)next; break;
                        default:
                            float value = (float)next;
                            if (!float.IsFinite(value)) return;
                            property.floatValue = path.EndsWith(".scale", StringComparison.Ordinal) ? Mathf.Max(.01f, value) : value;
                            break;
                    }
                    if (initialPrefab && initialize[i] && first.objectReferenceValue != null)
                    {
                        var scale = so.FindProperty(hits[i].Prefix + "impactVfx.scale");
                        var policy = so.FindProperty(hits[i].Prefix + "impactVfx.spawnPolicy");
                        if (scale.floatValue <= 0) scale.floatValue = 1;
                        if (policy.intValue == 0) policy.intValue = (int)PrefabHitboxSkillPayloadDef.ImpactSpawnPolicy.EveryHit;
                    }
                }
                if (so.ApplyModifiedProperties()) { InvalidateAuthoringStatus(); Repaint(); }
            }
            finally { EditorGUI.showMixedValue = mixed; }
        }
        var keys = hits.SelectMany(t => t.Payload.hitboxLayout.Groups).Where(g => g != null)
            .Select(g => g.GroupKey).Where(key => !string.IsNullOrEmpty(key)).Distinct().ToArray();
        foreach (string key in keys)
        {
            var eligible = hits.Where(t => t.Payload.hitboxLayout.Groups.Any(g => g != null && g.GroupKey == key)).ToArray();
            var arrays = eligible.Select(t => so.FindProperty(t.Prefix + "groupKeys")).ToArray();
            int Index(SerializedProperty array)
            {
                for (int i = 0; i < array.arraySize; i++)
                    if (array.GetArrayElementAtIndex(i).stringValue == key) return i;
                return -1;
            }
            SelectionField(arrays, a => Index(a) >= 0, v => EditorGUILayout.Toggle($"Group {key} ({eligible.Length})", v), next =>
            {
                foreach (var array in arrays)
                {
                    int index = Index(array);
                    if (!next && index >= 0) array.DeleteArrayElementAtIndex(index);
                    if (next && index < 0)
                    {
                        int added = array.arraySize++;
                        array.GetArrayElementAtIndex(added).stringValue = key;
                    }
                }
                if (so.ApplyModifiedProperties()) { InvalidateAuthoringStatus(); Repaint(); }
            });
        }
        Field("damageMultiplier", "Damage Multiplier");
        Field("hitPolicy", "Hit Policy");
        Field("clearHitCacheOnEnter", "Clear Hit Cache On Enter");
        Field("overrideKnockback", "Override Knockback");
        Field("knockbackDistance", "Knockback Distance");
        Field("knockbackDuration", "Knockback Duration");
        Field("knockbackProgressCurve", "Knockback Curve");
        Field("knockbackReaction", "Knockback Reaction");
        Field("knockbackInterruptsActions", "Interrupt Actions");
        Field("stepStartVfx.prefab", "Step Start VFX");
        Field("stepStartVfx.scale", "Step Start Scale");
        Field("impactVfx.prefab", "Impact VFX");
        Field("impactVfx.scale", "Impact Scale");
        Field("impactVfx.spawnPolicy", "Impact Spawn Policy");
    }
}
#endif
