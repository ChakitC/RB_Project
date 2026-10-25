#if UNITY_EDITOR
using System;
using UnityEngine;

// Window preferences and selection are separate from undoable authoring data.
[Serializable]
public sealed class SkillHitboxWorkspaceState
{
    public float browserWidth = 240, detailsWidth = 360, compactTopFraction = .52f;
    public int payloadIndex, groupIndex, shapeIndex;
    public string hitId, groupKey;
    public bool hitExpanded = true, groupExpanded = true, shapeExpanded = true;
    public bool advanced, unusedExpanded, solo;
    public SkillHitboxSceneHandles.EditMode editMode;
    public Vector2 browserScroll, detailsScroll, timelineScroll;

    public void FitColumns(float width)
    {
        browserWidth = Mathf.Clamp(browserWidth, 200, 360);
        detailsWidth = Mathf.Clamp(detailsWidth, 320, 520);
        if (width >= 1200)
        {
            float excess = browserWidth + detailsWidth + 424 - width;
            if (excess > 0) detailsWidth = Mathf.Max(320, detailsWidth - excess);
            excess = browserWidth + detailsWidth + 424 - width;
            if (excess > 0) browserWidth = Mathf.Max(200, browserWidth - excess);
        }
        compactTopFraction = Mathf.Clamp(compactTopFraction, .30f, .70f);
    }
}
#endif
