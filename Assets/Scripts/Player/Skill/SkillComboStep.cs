using System;
using UnityEngine;

[Serializable]
public struct SkillComboStep
{
    public SkillDefinition executionSkill;
    [Header("Graph")]
    public ComboNodeKind graphKind;
    public MeleeType graphMeleeType;
    public Vector2 graphPosition;
    public string[] graphReleaseButtons;
    public string upgradeSlotId;
    public string upgradeOptionId;
    [SerializeField, HideInInspector] string entryId;
    public Vector2 chainWindowN;
    [Tooltip("Normalized time range in which an accepted Dash cancels this action and its buffered combo. Equal endpoints disable it.")]
    public Vector2 dashWindowN;
    public Vector2[] additionalDashWindowsN;
    [Tooltip("Normalized invincibility range during this action. Equal endpoints disable it. Independent of Dash Window.")]
    public Vector2 iFrameWindowN;
    public Vector2[] additionalIFrameWindowsN;
    public bool dropBufferOnWindowExpire;
    public bool playerParryEnabled;
    public Vector2[] playerParryWindowsN;
    [Tooltip("Player approach timing in normalized Action time (0 to 1). Equal endpoints disable it.")]
    public Vector2 approachWindowN;
    [Min(0), Tooltip("Maximum extra planar travel in metres. A larger missing distance receives no assist.")]
    public float approachMaxDistance;
    [Min(0), Tooltip("Minimum distance in metres from the player root to the target body's near edge. Limits inward root motion throughout this Action, even with extra slide disabled. Already-closer actors are not pushed back.")]
    public float approachStopDistance;
    public string EntryId => entryId;
#if UNITY_EDITOR
    internal void AssignEntryId(string id) => entryId = id;
#endif

    public SkillComboStep(SkillDefinition skill, string id, Vector2 chainWindow, bool dropBuffer, Vector2 dashWindow = default, Vector2 iFrameWindow = default)
    {
        executionSkill = skill;
        graphKind = ComboNodeKind.Melee;
        graphMeleeType = MeleeType.Light;
        graphPosition = Vector2.zero;
        graphReleaseButtons = Array.Empty<string>();
        upgradeSlotId = upgradeOptionId = string.Empty;
        entryId = id;
        chainWindowN = chainWindow;
        dashWindowN = dashWindow;
        additionalDashWindowsN = Array.Empty<Vector2>();
        iFrameWindowN = iFrameWindow;
        additionalIFrameWindowsN = Array.Empty<Vector2>();
        dropBufferOnWindowExpire = dropBuffer;
        playerParryEnabled = false;
        playerParryWindowsN = Array.Empty<Vector2>();
        approachWindowN = Vector2.zero;
        approachMaxDistance = approachStopDistance = 0f;
    }

    public bool IsPlayerParryWindowOpen(float time)
    {
        if (!playerParryEnabled || playerParryWindowsN == null || !float.IsFinite(time)) return false;
        foreach (var range in playerParryWindowsN)
            if (range.x >= 0 && range.y <= 1 && range.y > range.x && time >= range.x && time < range.y) return true;
        return false;
    }

    // Keep the original serialized ranges as window 1 for existing assets/APIs.
    public int ActionWindowCount(bool iFrame) => 1 + ((iFrame ? additionalIFrameWindowsN : additionalDashWindowsN)?.Length ?? 0);
    public Vector2 GetActionWindow(bool iFrame, int index) => index == 0
        ? (iFrame ? iFrameWindowN : dashWindowN)
        : (iFrame ? additionalIFrameWindowsN : additionalDashWindowsN)[index - 1];

    public bool IsActionWindowOpen(bool iFrame, float time)
    {
        for (int i = 0; i < ActionWindowCount(iFrame); i++)
        {
            Vector2 window = GetActionWindow(iFrame, i);
            if (window.x >= 0f && window.y <= 1f && window.y > window.x && time >= window.x && time < window.y)
                return true;
        }
        return false;
    }
}
