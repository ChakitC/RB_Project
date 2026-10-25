using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

[DisallowMultipleComponent]
[HideMonoScript]
public sealed class SkillVfxAuthoringSlot : MonoBehaviour
{
    [SerializeField, Min(0), LabelText("VFX Cue Index")]
    private int cueIndex;

    [SerializeField, AssetsOnly, LabelText("VFX Prefabs To Add")]
    [ListDrawerSettings(ShowFoldout = true, DefaultExpandedState = true)]
    private List<GameObject> prefabsToAdd = new List<GameObject>();

    [ShowInInspector, ReadOnly, LabelText("VFX Entry Count")]
    private int EntryCount => GetComponentsInChildren<SkillVfxAuthoringEntry>(true).Length;

    public int CueIndex => cueIndex;

#if UNITY_EDITOR
    // Authoring identity survives a hierarchy drag and domain reload. It is not
    // runtime VFX data, and must never be inferred from a prefab name or cue index.
    [SerializeField, HideInInspector] SetAnimationVfxData authoringOwner;
    [SerializeField, HideInInspector] ScriptableObject authoringSource;
    [SerializeField, HideInInspector] string authoringEntry;
    public SetAnimationVfxData AuthoringOwner => authoringOwner;
    public ScriptableObject AuthoringSource => authoringSource;
    public string AuthoringEntry => authoringEntry;
    public bool HasAuthoringBinding => !string.IsNullOrEmpty(authoringEntry);
    public void BindAuthoring(SetAnimationVfxData owner, ScriptableObject source, string entry)
    {
        authoringOwner = owner; authoringSource = source; authoringEntry = entry;
    }
    public bool MatchesAuthoring(SetAnimationVfxData owner, string entry) =>
        !HasAuthoringBinding || (authoringOwner == owner && authoringSource == owner.TimelineSourceAsset && authoringEntry == entry);
#endif

    public void Configure(int value)
    {
        cueIndex = Mathf.Max(0, value);
        RefreshName();
    }

    public void SetCueIndex(int value)
    {
        cueIndex = Mathf.Max(0, value);
        RefreshName();
    }

    [Button("Add VFX Prefabs", ButtonSizes.Large)]
    private void AddVfxPrefabs()
    {
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring == null)
        {
            Debug.LogWarning("Could not find SetAnimationVfxData for this VFX slot.", this);
            return;
        }

        authoring.AddPrefabsToSlot(this, prefabsToAdd);
        prefabsToAdd.Clear();
    }

    [Button("Add Empty VFX Entry", ButtonSizes.Large)]
    [PropertyTooltip("Create an entry without a prefab. Use this for Stop Loop or manual setup.")]
    private void AddEmptyVfxEntry()
    {
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring != null)
            authoring.AddEmptyEntryToSlot(this);
    }

    [ButtonGroup("slotPreviewRow")]
    [Button("Play Slot Preview")]
    private void PlaySlotPreview()
    {
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring != null)
            authoring.PlayVfx(cueIndex);
    }

    [ButtonGroup("slotPreviewRow")]
    [Button("Stop Slot Preview")]
    private void StopSlotPreview()
    {
        SetAnimationVfxData authoring = ResolveAuthoring();
        if (authoring != null)
            authoring.StopVfx(cueIndex);
    }

    void RefreshName()
    {
        gameObject.name = $"Vfx_Slot_{cueIndex + 1}";
    }

    public SetAnimationVfxData ResolveAuthoring()
    {
#if UNITY_EDITOR
        if (HasAuthoringBinding)
            return authoringOwner != null && authoringOwner.IsVfxSlotAttached(this) ? authoringOwner : null;
#endif
#if UNITY_EDITOR
        SetAnimationVfxData[] candidates = FindObjectsByType<SetAnimationVfxData>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        SetAnimationVfxData match = null;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i] != null && candidates[i].ContainsAuthoringTransform(transform))
            {
                if (match != null) return null;
                match = candidates[i];
            }
        }
        return match;
#else
        return GetComponentInParent<SetAnimationVfxData>();
#endif
    }
}
