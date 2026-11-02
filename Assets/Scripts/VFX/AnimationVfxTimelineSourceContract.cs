using System;
using System.Collections.Generic;
using Animancer;
using UnityEngine;

public enum AnimationVfxTimelineLaneKind
{
    Point,
    Events,
    Range,
}

public readonly struct AnimationVfxTimelineEntry
{
    public string Id { get; }
    public string DisplayName { get; }

    public AnimationVfxTimelineEntry(string id, string displayName)
    {
        Id = id;
        DisplayName = displayName;
    }
}

public sealed class AnimationVfxTimelineLane
{
    public string Label { get; }
    public AnimationVfxTimelineLaneKind Kind { get; }
    public IReadOnlyList<CombatTimelineEventName> EventNames { get; }
    public bool AllowDuplicateEvents { get; }
    public bool ReadOnly { get; }
    readonly Func<float> pointValue;
    readonly Action<float> setPointValue;
    readonly Func<string> pointLabel;
    readonly Func<Vector2> rangeValue;
    readonly Action<Vector2> setRangeValue;
    readonly Action<Vector2> addRange;
    readonly Action removeRange;
    readonly Func<int> rangeCount;
    readonly Func<int, Vector2> indexedRangeValue;
    readonly Action<int, Vector2> setIndexedRangeValue;
    readonly Action<int> removeIndexedRange;
    public int RangeCount => Mathf.Max(1, rangeCount?.Invoke() ?? 1);
    public bool CanAddRange => !ReadOnly && addRange != null;
    public bool CanRemoveRange => !ReadOnly && (removeRange != null || removeIndexedRange != null);

    public AnimationVfxTimelineLane(
        string label,
        AnimationVfxTimelineLaneKind kind,
        IReadOnlyList<CombatTimelineEventName> eventNames = null,
        bool allowDuplicateEvents = false,
        bool readOnly = false,
        Func<float> pointValue = null,
        Action<float> setPointValue = null,
        Func<string> pointLabel = null,
        Func<Vector2> rangeValue = null,
        Action<Vector2> setRangeValue = null,
        Action<Vector2> addRange = null,
        Action removeRange = null,
        Func<int> rangeCount = null,
        Func<int, Vector2> indexedRangeValue = null,
        Action<int, Vector2> setIndexedRangeValue = null,
        Action<int> removeIndexedRange = null)
    {
        Label = label;
        Kind = kind;
        EventNames = eventNames ?? Array.Empty<CombatTimelineEventName>();
        AllowDuplicateEvents = allowDuplicateEvents;
        ReadOnly = readOnly;
        this.pointValue = pointValue;
        this.setPointValue = setPointValue;
        this.pointLabel = pointLabel;
        this.rangeValue = rangeValue;
        this.setRangeValue = setRangeValue;
        this.addRange = addRange;
        this.removeRange = removeRange;
        this.rangeCount = rangeCount;
        this.indexedRangeValue = indexedRangeValue;
        this.setIndexedRangeValue = setIndexedRangeValue;
        this.removeIndexedRange = removeIndexedRange;
    }

    // Existing single-point sources keep their original binding; extra points own theirs.
    public float GetPointValue(IAnimationVfxTimelineSource source) => pointValue != null ? pointValue() : source.PointValue;
    public string GetPointLabel() => pointLabel != null ? pointLabel() : Label;
    public void SetPointValue(IAnimationVfxTimelineSource source, float value)
    {
        if (ReadOnly) return;
        if (setPointValue != null) setPointValue(value);
        else source.SetPointValue(value);
    }

    public Vector2 GetRangeValue(IAnimationVfxTimelineSource source) => GetRangeValue(source, 0);
    public Vector2 GetRangeValue(IAnimationVfxTimelineSource source, int index) => indexedRangeValue != null
        ? indexedRangeValue(Mathf.Clamp(index, 0, RangeCount - 1)) : rangeValue != null ? rangeValue() : source.RangeValue;
    public void AddRange(Vector2 value) { if (CanAddRange) addRange(value); }
    public void RemoveRange() => RemoveRange(0);
    public void RemoveRange(int index)
    {
        if (!CanRemoveRange || index < 0 || index >= RangeCount) return;
        if (removeIndexedRange != null) removeIndexedRange(index);
        else removeRange?.Invoke();
    }
    public void SetRangeValue(IAnimationVfxTimelineSource source, Vector2 value)
        => SetRangeValue(source, 0, value);
    public void SetRangeValue(IAnimationVfxTimelineSource source, int index, Vector2 value)
    {
        if (ReadOnly || index < 0 || index >= RangeCount) return;
        if (setIndexedRangeValue != null) setIndexedRangeValue(index, value);
        else if (setRangeValue != null) setRangeValue(value);
        else source.SetRangeValue(value);
    }
}

public interface IAnimationVfxTimelineMultiMode
{
    string SecondaryModeLabel { get; }
    bool IsSecondaryMode { get; }
    void SetMode(bool secondary);
    ClipTransition ReferenceTransition { get; }
    IAnimationVfxCueSource ReferenceCueSource { get; }
}

public interface IAnimationAudioTimelineSource
{
    AnimationAudioTrack AudioTrack { get; }
}

public interface IAnimationVfxTimelineSource : IAnimationVfxCueSource
{
    ScriptableObject SourceAsset { get; }
    string EntryId { get; }
    string DisplayName { get; }
    ClipTransition Transition { get; }
    int MarkerCount { get; }
    IReadOnlyList<AnimationVfxTimelineLane> Lanes { get; }
    float PointValue { get; }
    Vector2 RangeValue { get; }

    void SetPointValue(float value);
    void SetRangeValue(Vector2 value);
    void ReplaceCues(IReadOnlyList<AnimationVfxCue> cues);
    void MoveCueIndex(int oldCueIndex, int newCueIndex);
    void RemoveCueIndex(int cueIndex);
    void CollectValidationIssues(List<string> issues);
    void Save();
}
